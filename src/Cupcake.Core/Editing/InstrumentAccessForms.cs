using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Editing;

internal sealed class InstrumentAccessForms(BrowseSource source)
{
    private const string Path = "instrument-permissions/";
    private const string People = "people";
    private const string View = "view";
    private const string Book = "book";
    private const string Manage = "manage";

    public EditForm Give(long instrumentServerId) => new()
    {
        Title = "Give Access",
        SubmitLabel = "Give Access",
        Fields =
        [
            new PeopleField(People, "People", []) { IsRequired = true, Search = PeopleDirectory.For(source) },
            .. Switches(canView: true, canBook: true, canManage: false),
        ],
        Check = values => values.Chosen(People).Count == 0 ? "Choose at least one person." : ProblemWith(values),
        Submit = async (values, token) =>
        {
            await source.OnServerAsync(
                async (connection, _, running) =>
                {
                    var existing = await connection.GetAllAsync<InstrumentPermissionDto>(Path, "instrument", instrumentServerId, running)
                        .ConfigureAwait(false);
                    foreach (var person in LabGroupOptions.ServerIds(values.Chosen(People)))
                    {
                        var known = existing.FirstOrDefault(permission => permission.User == person);
                        await (known is null
                            ? connection.PostAsync<CreateInstrumentPermissionRequest, InstrumentPermissionDto>(
                                Path,
                                new CreateInstrumentPermissionRequest
                                {
                                    User = person,
                                    Instrument = instrumentServerId,
                                    CanView = values.IsOn(View),
                                    CanBook = values.IsOn(Book),
                                    CanManage = values.IsOn(Manage),
                                },
                                running)
                            : ChangeAsync(connection, known.Id, values, running)).ConfigureAwait(false);
                    }
                },
                token).ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    public async Task<EditForm> ChangeAsync(long serverId, CancellationToken cancellationToken)
    {
        InstrumentPermissionDto? permission = null;
        await source.OnServerAsync(
            async (connection, _, running) =>
                permission = await connection.GetAsync<InstrumentPermissionDto>($"{Path}{serverId}/", running).ConfigureAwait(false),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Change Access",
            Destination = permission!.UserUsername ?? "",
            SubmitLabel = "Save",
            Fields = Switches(permission.CanView, permission.CanBook, permission.CanManage),
            Check = ProblemWith,
            Submit = async (values, token) =>
            {
                await source.OnServerAsync((connection, _, running) => ChangeAsync(connection, serverId, values, running), token)
                    .ConfigureAwait(false);
                return new EditResult { Refreshes = true };
            },
        };
    }

    public EditForm Remove(RecordEdit.RemoveInstrumentAccess edit) => new()
    {
        Title = "Remove Access?",
        Message = $"{edit.Person} will lose the access given to them on this instrument.",
        SubmitLabel = "Remove",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            await source.OnServerAsync((connection, _, running) => connection.DeleteAsync($"{Path}{edit.ServerId}/", running), token)
                .ConfigureAwait(false);
            return new EditResult { Refreshes = true };
        },
    };

    private static RowList<FormField> Switches(bool canView, bool canBook, bool canManage) =>
    [
        new SwitchField(View, "Can view", canView),
        new SwitchField(Book, "Can book", canBook),
        new SwitchField(Manage, "Can manage", canManage),
    ];

    private static string? ProblemWith(FormValues values) =>
        values.IsOn(View) || values.IsOn(Book) || values.IsOn(Manage) ? null : "Turn on at least one kind of access.";

    private static Task<InstrumentPermissionDto> ChangeAsync(
        SyncConnection connection, long serverId, FormValues values, CancellationToken cancellationToken) =>
        connection.PatchAsync<UpdateInstrumentPermissionRequest, InstrumentPermissionDto>(
            $"{Path}{serverId}/",
            new UpdateInstrumentPermissionRequest
            {
                CanView = values.IsOn(View), CanBook = values.IsOn(Book), CanManage = values.IsOn(Manage),
            },
            cancellationToken);
}
