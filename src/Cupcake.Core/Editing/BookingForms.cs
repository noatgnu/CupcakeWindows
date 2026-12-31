using System.Globalization;
using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class BookingForms(BrowseSource source)
{
    private const string Instrument = "instrument";
    private const string Start = "start";
    private const string End = "end";
    private const string Description = "description";
    private const string HasEnd = "hasEnd";
    private const string Maintenance = "maintenance";

    public async Task<EditForm> ForInstrumentAsync(long serverId, bool isAccessKnown, CancellationToken cancellationToken)
    {
        var instrument = await source.ReadAsync(
            (context, _) => context.RequireInstrumentAsync(serverId, cancellationToken), cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Book Instrument",
            SubmitLabel = "Save",
            Destination = instrument.InstrumentName,
            Message = isAccessKnown ? "" : "Cupcake couldn't check whether you can book this instrument. The server may turn the booking down.",
            Fields = [.. TimeFields(), new SwitchField(Maintenance, "Maintenance", false)],
            Check = TimeProblem,
            Submit = async (values, token) =>
            {
                var usage = new CachedInstrumentUsage
                {
                    InstrumentServerId = serverId,
                    InstrumentName = instrument.InstrumentName,
                    TimeStarted = ApiDate.Format(values.Moment(Start)),
                    TimeEnded = EndOf(values),
                    UsageDescription = values.Text(Description),
                    Approved = false,
                    Maintenance = values.IsOn(Maintenance),
                };
                await source.WriteAsync(
                    async context =>
                    {
                        context.Add(usage);
                        await source.SendLaterAsync(context, OutboxOperationType.CreateInstrumentUsage, usage.ClientId, token).ConfigureAwait(false);
                    },
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> ForJobAsync(Guid jobClientId, CancellationToken cancellationToken)
    {
        var (job, instruments) = await source.ReadAsync(
            async (context, _) => (
                await context.RequireAsync<CachedInstrumentJob>(jobClientId, cancellationToken).ConfigureAwait(false),
                await context.Instruments
                    .Where(row => row.MissingSince == null && row.Enabled && row.AcceptsBookings)
                    .OrderBy(row => row.InstrumentName)
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        return new EditForm
        {
            Title = "Book Instrument",
            SubmitLabel = "Save",
            Destination = Labels.JobName(job.JobName),
            Fields =
            [
                InstrumentField(
                    instruments.Select(row => (row.ServerId, row.InstrumentName)),
                    instruments.Any(row => row.ServerId == job.InstrumentServerId) ? job.InstrumentServerId : null),
                .. TimeFields(),
            ],
            Check = TimeProblem,
            Submit = async (values, token) =>
            {
                var instrument = long.Parse(values.Text(Instrument), CultureInfo.InvariantCulture);
                await source.OnServerAsync(
                    (connection, services, running) => BookForJobAsync(
                        connection,
                        services,
                        jobClientId,
                        new CreateInstrumentUsageRequest
                        {
                            Instrument = instrument,
                            TimeStarted = ApiDate.Format(values.Moment(Start)),
                            TimeEnded = EndOf(values),
                            Description = values.Text(Description),
                            Maintenance = false,
                        },
                        $"Instrument booking for {instruments.Single(row => row.ServerId == instrument).InstrumentName}",
                        running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public async Task<EditForm> ForStepAsync(Guid sessionClientId, Guid stepClientId, CancellationToken cancellationToken)
    {
        var (instruments, destination) = await source.ReadAsync(
            async (context, _) => (
                await context.Instruments
                    .Where(row => row.MissingSince == null && row.AcceptsBookings)
                    .OrderBy(row => row.InstrumentName)
                    .Select(row => new { row.ServerId, row.InstrumentName })
                    .ToListAsync(cancellationToken)
                    .ConfigureAwait(false),
                await NoteForms.DestinationAsync(
                    context, new RecordEdit.AddNote(sessionClientId, stepClientId, NoteInput.Booking), cancellationToken).ConfigureAwait(false)),
            cancellationToken).ConfigureAwait(false);
        var now = source.Clock.GetUtcNow();
        return new EditForm
        {
            Title = "Book Instrument",
            SubmitLabel = "Save",
            Destination = destination,
            Fields =
            [
                InstrumentField(instruments.Select(row => (row.ServerId, row.InstrumentName)), null),
                new MomentField(Start, "Start time", now.AddHours(1)),
                new MomentField(End, "End time", now.AddHours(3)),
                new TextField(Description, "Description") { IsMultiline = true },
            ],
            Check = values => values.Moment(End) > values.Moment(Start) ? null : "The end time must be after the start time.",
            Submit = async (values, token) =>
            {
                var instrument = long.Parse(values.Text(Instrument), CultureInfo.InvariantCulture);
                await source.OnServerAsync(
                    (connection, services, running) => BookAsync(
                        connection,
                        services,
                        sessionClientId,
                        stepClientId,
                        new CreateInstrumentUsageRequest
                        {
                            Instrument = instrument,
                            TimeStarted = ApiDate.Format(values.Moment(Start)),
                            TimeEnded = ApiDate.Format(values.Moment(End)),
                            Description = values.Text(Description),
                            Maintenance = false,
                        },
                        $"Instrument booking: {instruments.Single(row => row.ServerId == instrument).InstrumentName}",
                        running),
                    token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    private static ChoiceField InstrumentField(IEnumerable<(long Id, string Name)> instruments, long? selected) => new(
        Instrument,
        "Instrument",
        [.. instruments.Select(row => new FormOption(row.Id.ToString(CultureInfo.InvariantCulture), row.Name))],
        selected?.ToString(CultureInfo.InvariantCulture))
    {
        IsRequired = true, EmptyMessage = "No instruments take bookings.",
    };

    private static string? TimeProblem(FormValues values) =>
        !values.IsOn(HasEnd) || values.Moment(End) > values.Moment(Start) ? null : "The end time must be after the start time.";

    private static string? EndOf(FormValues values) => values.IsOn(HasEnd) ? ApiDate.Format(values.Moment(End)) : null;

    private static async Task BookForJobAsync(
        SyncConnection connection,
        SyncServices services,
        Guid jobClientId,
        CreateInstrumentUsageRequest request,
        string text,
        CancellationToken cancellationToken)
    {
        var job = await connection.ReadAsync(context => context.RequireServerIdAsync<CachedInstrumentJob>(jobClientId, cancellationToken))
            .ConfigureAwait(false);
        await services.Jobs.PatchAsync(job, new UpdateInstrumentJobInstrumentRequest { Instrument = request.Instrument }, cancellationToken)
            .ConfigureAwait(false);
        var usage = await connection.PostAsync<CreateInstrumentUsageRequest, InstrumentUsageDto>("instrument-usage/", request, cancellationToken)
            .ConfigureAwait(false);
        await connection.SaveAsync(context => services.Instruments.StoreUsageAsync(context, usage, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        var note = await connection.PostAsync<CreateInstrumentJobAnnotationRequest, InstrumentJobAnnotationDto>(
            "instrument-job-annotations/",
            new CreateInstrumentJobAnnotationRequest
            {
                InstrumentJob = job,
                AnnotationData = new AnnotationDataRequest { AnnotationType = NoteItems.Booking, Annotation = text },
            },
            cancellationToken).ConfigureAwait(false);
        await connection.PostAsync<CreateInstrumentUsageJobAnnotationRequest, InstrumentUsageJobAnnotationDto>(
            "instrument-usage-job-annotations/",
            new CreateInstrumentUsageJobAnnotationRequest { InstrumentJobAnnotation = note.Id, InstrumentUsage = usage.Id },
            cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            context =>
            {
                context.Add(new CachedInstrumentJobAnnotation
                {
                    ServerId = note.Id, InstrumentJobClientId = jobClientId, AnnotationText = text, AnnotationType = NoteItems.Booking,
                    Role = note.Role, Order = note.Order, InstrumentUsageServerId = usage.Id,
                });
                return Task.CompletedTask;
            },
            cancellationToken).ConfigureAwait(false);
    }

    private RowList<FormField> TimeFields()
    {
        var now = source.Clock.GetUtcNow();
        return
        [
            new MomentField(Start, "Start time", now),
            new SwitchField(HasEnd, "Set an end time", false),
            new MomentField(End, "End time", now.AddHours(1)) { ShownWhen = HasEnd },
            new TextField(Description, "Description") { IsRequired = true, IsMultiline = true },
        ];
    }

    private static async Task BookAsync(
        SyncConnection connection,
        SyncServices services,
        Guid sessionClientId,
        Guid stepClientId,
        CreateInstrumentUsageRequest request,
        string text,
        CancellationToken cancellationToken)
    {
        var (session, step) = await connection.ReadAsync(async context => (
            await context.RequireServerIdAsync<CachedSession>(sessionClientId, cancellationToken).ConfigureAwait(false),
            await context.RequireServerIdAsync<CachedProtocolStep>(stepClientId, cancellationToken).ConfigureAwait(false))).ConfigureAwait(false);
        var usage = await connection.PostAsync<CreateInstrumentUsageRequest, InstrumentUsageDto>("instrument-usage/", request, cancellationToken)
            .ConfigureAwait(false);
        await connection.SaveAsync(context => services.Instruments.StoreUsageAsync(context, usage, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        var note = await connection.PostAsync<CreateStepAnnotationRequest, StepAnnotationDto>(
            "step-annotations/",
            new CreateStepAnnotationRequest
            {
                Session = session,
                Step = step,
                AnnotationData = new AnnotationDataRequest { AnnotationType = NoteItems.Booking, Annotation = text },
            },
            cancellationToken).ConfigureAwait(false);
        await connection.PostAsync<CreateInstrumentUsageStepAnnotationRequest, InstrumentUsageStepAnnotationDto>(
            "instrument-usage-step-annotations/",
            new CreateInstrumentUsageStepAnnotationRequest { StepAnnotation = note.Id, InstrumentUsage = usage.Id },
            cancellationToken).ConfigureAwait(false);
        await connection.SaveAsync(
            async context =>
            {
                await services.StepNotes.StoreAsync(context, note, cancellationToken).ConfigureAwait(false);
                var row = context.StepAnnotations.Local.Single(row => row.ServerId == note.Id);
                row.InstrumentUsageServerId = usage.Id;
            },
            cancellationToken).ConfigureAwait(false);
    }
}
