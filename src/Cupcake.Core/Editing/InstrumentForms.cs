using Cupcake.Core.Browsing;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class InstrumentForms(BrowseSource source)
{
    private const string Name = "name";
    private const string Description = "description";
    private const string Enabled = "enabled";
    private const string Bookable = "bookable";
    private const string Overlapping = "overlapping";

    public EditForm New() => new()
    {
        Title = "New Instrument",
        SubmitLabel = "Create",
        Fields = Fields("", "", isEnabled: true, isBookable: true, allowsOverlap: false),
        Submit = async (values, token) =>
        {
            RecordLink? created = null;
            await source.OnServerAsync(
                async (connection, services, running) =>
                {
                    var dto = await connection.PostAsync<CreateInstrumentRequest, InstrumentDto>(
                        "instruments/",
                        new CreateInstrumentRequest
                        {
                            InstrumentName = values.Text(Name),
                            InstrumentDescription = values.Text(Description),
                            Enabled = values.IsOn(Enabled),
                            AcceptsBookings = values.IsOn(Bookable),
                            AllowOverlappingBookings = values.IsOn(Overlapping),
                        },
                        running).ConfigureAwait(false);
                    await services.Instruments.StoreInstrumentAsync(dto, running).ConfigureAwait(false);
                    created = new RecordLink.Instrument(dto.Id);
                },
                token).ConfigureAwait(false);
            return new EditResult(created);
        },
    };

    public async Task<EditForm> EditAsync(long serverId, CancellationToken cancellationToken)
    {
        var instrument = await RequireAsync(serverId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Edit Instrument",
            SubmitLabel = "Save",
            Fields = Fields(
                instrument.InstrumentName,
                instrument.InstrumentDescription ?? "",
                instrument.Enabled,
                instrument.AcceptsBookings,
                instrument.AllowOverlappingBookings),
            Submit = async (values, token) =>
            {
                await UpdateAsync(
                    serverId,
                    new UpdateInstrumentRequest
                    {
                        InstrumentName = values.Text(Name),
                        InstrumentDescription = values.Text(Description),
                        Enabled = values.IsOn(Enabled),
                        AcceptsBookings = values.IsOn(Bookable),
                        AllowOverlappingBookings = values.IsOn(Overlapping),
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> SwitchAsync(RecordEdit.SwitchInstrument edit, CancellationToken cancellationToken)
    {
        var instrument = await RequireAsync(edit.ServerId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = edit.IsEnabled ? "Enable Instrument" : "Disable Instrument",
            SubmitLabel = edit.IsEnabled ? "Enable" : "Disable",
            RunsAtOnce = true,
            Submit = async (_, token) =>
            {
                await UpdateAsync(
                    edit.ServerId,
                    new UpdateInstrumentRequest
                    {
                        InstrumentName = instrument.InstrumentName,
                        InstrumentDescription = instrument.InstrumentDescription,
                        Enabled = edit.IsEnabled,
                        AcceptsBookings = instrument.AcceptsBookings,
                        AllowOverlappingBookings = instrument.AllowOverlappingBookings,
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> DeleteAsync(long serverId, CancellationToken cancellationToken)
    {
        var instrument = await RequireAsync(serverId, cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Delete Instrument?",
            Message = $"\"{instrument.InstrumentName}\" will be deleted for everyone, with its bookings, maintenance logs and files. This can't be undone.",
            SubmitLabel = "Delete",
            IsDestructive = true,
            Submit = async (_, token) =>
            {
                await source.OnServerAsync(
                    (connection, _, running) => connection.DeleteAsync($"instruments/{serverId}/", running), token).ConfigureAwait(false);
                await source.WriteAsync(context => LocalRemoval.InstrumentAsync(context, serverId, token), token).ConfigureAwait(false);
                return new EditResult(ClosesRecord: true);
            },
        };
    }

    private static RowList<FormField> Fields(string name, string description, bool isEnabled, bool isBookable, bool allowsOverlap) =>
    [
        new TextField(Name, "Name", name) { IsRequired = true },
        new TextField(Description, "Description (optional)", description) { IsMultiline = true },
        new SwitchField(Enabled, "Enabled", isEnabled),
        new SwitchField(Bookable, "Accepts bookings", isBookable),
        new SwitchField(Overlapping, "Allow overlapping bookings", allowsOverlap) { ShownWhen = Bookable },
    ];

    private Task UpdateAsync(long serverId, UpdateInstrumentRequest request, CancellationToken cancellationToken) => source.OnServerAsync(
        async (connection, services, running) =>
        {
            var dto = await connection.PatchAsync<UpdateInstrumentRequest, InstrumentDto>($"instruments/{serverId}/", request, running)
                .ConfigureAwait(false);
            await services.Instruments.StoreInstrumentAsync(dto, running).ConfigureAwait(false);
        },
        cancellationToken);

    private Task<CachedInstrument> RequireAsync(long serverId, CancellationToken cancellationToken) => source.ReadAsync(
        (context, _) => context.RequireInstrumentAsync(serverId, cancellationToken), cancellationToken);
}
