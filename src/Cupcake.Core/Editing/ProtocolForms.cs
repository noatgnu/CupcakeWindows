using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class ProtocolForms(BrowseSource source)
{
    private const string Title = "title";
    private const string Description = "description";
    private const string Public = "public";
    private const string Address = "url";
    private const string Complexity = "complexity";
    private const string Duration = "duration";
    private const int BestRating = 10;

    public EditForm New() => new()
    {
        Title = "New Protocol",
        SubmitLabel = "Create",
        Fields = Fields("", "", false),
        Submit = async (values, token) =>
        {
            var protocol = new CachedProtocol
            {
                ProtocolTitle = values.Text(Title),
                ProtocolDescription = values.Html(Description) is { Length: > 0 } text ? text : null,
                Enabled = values.IsOn(Public),
                IsLocallyAuthored = true,
                CreatedAt = source.Clock.GetUtcNow(),
            };
            await source.WriteAsync(
                async context =>
                {
                    context.Add(protocol);
                    await source.SendLaterAsync(context, OutboxOperationType.CreateProtocol, protocol.ClientId, token).ConfigureAwait(false);
                },
                token).ConfigureAwait(false);
            return new EditResult(new RecordLink.Protocol(protocol.ClientId));
        },
    };

    public EditForm Import() => new()
    {
        Title = "Import from protocols.io",
        Message = "Paste a protocols.io link to import its title, sections, and steps.",
        SubmitLabel = "Import",
        Fields = [new TextField(Address, "protocols.io link") { IsRequired = true }],
        Submit = async (values, token) =>
        {
            var imported = Guid.Empty;
            await source.OnServerAsync(
                async (_, services, running) =>
                    imported = await services.Protocols.ImportAsync(values.Text(Address), running).ConfigureAwait(false),
                token).ConfigureAwait(false);
            return new EditResult(new RecordLink.Protocol(imported));
        },
    };

    public async Task<EditForm> EditAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var protocol = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Protocol",
            Message = StepTextNotice.For(protocol.ProtocolDescription),
            SubmitLabel = "Save",
            Fields = Fields(protocol.ProtocolTitle, protocol.ProtocolDescription ?? "", protocol.Enabled),
            Submit = async (values, token) =>
            {
                await source.ChangeAsync<CachedProtocol>(
                    clientId,
                    row =>
                    {
                        row.ProtocolTitle = values.Text(Title);
                        row.ProtocolDescription = values.Html(Description);
                        row.Enabled = values.IsOn(Public);
                    },
                    (_, services, running) => services.Protocols.UpdateAsync(
                        clientId,
                        new UpdateProtocolRequest
                        {
                            ProtocolTitle = values.Text(Title),
                            ProtocolDescription = values.Html(Description),
                            Enabled = values.IsOn(Public),
                        },
                        running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> DeleteAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var protocol = await RequireAsync(clientId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Delete Protocol?",
            Message = $"\"{protocol.ProtocolTitle}\" and its steps will be deleted, along with the notes and timers "
                + "that sessions recorded on those steps. This can't be undone.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.RemoveAsync<CachedProtocol>(
                    clientId, "protocols", context => LocalRemoval.ProtocolAsync(context, clientId, token), token).ConfigureAwait(false);
                return new EditResult(ClosesRecord: true);
            },
        };
    }

    public async Task<EditForm> RateAsync(Guid clientId, CancellationToken cancellationToken)
    {
        var (protocol, user, rating) = await source.ReadAsync(
            async (context, viewer) =>
            {
                var id = await context.RequireServerIdAsync<CachedProtocol>(clientId, cancellationToken).ConfigureAwait(false);
                return (id, viewer.UserId, await context.ProtocolRatings
                    .FirstOrDefaultAsync(row => row.ProtocolServerId == id, cancellationToken).ConfigureAwait(false));
            },
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Rate Protocol",
            Message = "0 = not at all, 10 = extremely.",
            SubmitLabel = "Save",
            Fields =
            [
                new SliderField(Complexity, "Complexity", 0, BestRating, rating?.ComplexityRating ?? 0),
                new SliderField(Duration, "Duration accuracy", 0, BestRating, rating?.DurationRating ?? 0),
            ],
            Submit = async (values, token) =>
            {
                var rater = user ?? throw new SyncException("Sync once before rating, so Cupcake knows which account is yours.");
                var request = new RateProtocolRequest
                {
                    Protocol = protocol, ComplexityRating = Rating(values, Complexity), DurationRating = Rating(values, Duration),
                };
                await source.OnServerAsync((_, services, running) => services.Protocols.RateAsync(request, rater, running), token)
                    .ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public EditForm Export(Guid clientId) => new()
    {
        Title = "Export as Web Page",
        SubmitLabel = "Export",
        RunsAtOnce = true,
        Submit = async (_, token) =>
        {
            var address = "";
            await source.OnServerAsync(
                async (connection, _, running) =>
                {
                    var id = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedProtocol>(clientId, running))
                        .ConfigureAwait(false);
                    address = (await connection.GetAsync<ExportUrlResponse>($"protocols/{id}/get_export_url/", running).ConfigureAwait(false))
                        .DownloadUrl;
                },
                token).ConfigureAwait(false);
            return new EditResult
            {
                OpensPage = Uri.TryCreate(address, UriKind.Absolute, out var page) && page.Scheme is "http" or "https"
                    ? page
                    : throw new SyncException("The server sent an export link that Cupcake can't open."),
            };
        },
    };

    private static int Rating(FormValues values, string key) => (int)Math.Round(values.Number(key) ?? 0);

    private static RowList<FormField> Fields(string title, string description, bool isPublic) =>
    [
        new TextField(Title, "Title", title) { IsRequired = true },
        new RichTextField(Description, "Description", description),
        new SwitchField(Public, "Public", isPublic),
    ];

    private Task<CachedProtocol> RequireAsync(Guid clientId, CancellationToken cancellationToken) =>
        source.ReadAsync((context, _) => context.RequireAsync<CachedProtocol>(clientId, cancellationToken), cancellationToken);
}
