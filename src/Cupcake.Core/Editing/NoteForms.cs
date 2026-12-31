using Cupcake.Core.Browsing;
using Cupcake.Core.Browsing.Text;
using Cupcake.Core.Networking;
using Cupcake.Core.Networking.Dtos;
using Cupcake.Core.Notebooks;
using Cupcake.Core.Notebooks.Entities;
using Cupcake.Core.Sync;
using Microsoft.EntityFrameworkCore;

namespace Cupcake.Core.Editing;

internal sealed class NoteForms(BrowseSource source)
{
    private const string Body = "body";

    public async Task<EditForm> AddAsync(RecordEdit.AddNote edit, CancellationToken cancellationToken)
    {
        if (edit.Input == NoteInput.Booking)
        {
            return await new BookingForms(source).ForStepAsync(
                edit.SessionClientId, edit.StepClientId ?? throw new ArgumentException("A booking belongs to a step.", nameof(edit)), cancellationToken)
                .ConfigureAwait(false);
        }

        var destination = await source.ReadAsync((context, _) => DestinationAsync(context, edit, cancellationToken), cancellationToken)
            .ConfigureAwait(false);
        return new EditForm
        {
            Title = $"Add {LabelOf(edit.Input)}",
            SubmitLabel = "Save",
            Destination = destination,
            Fields = [await FieldAsync(edit.Input, cancellationToken).ConfigureAwait(false)],
            Submit = async (values, token) =>
            {
                await SaveAsync(edit, values, token).ConfigureAwait(false);
                return new EditResult();
            },
        };
    }

    public EditForm CrossOut(RecordEdit.CrossOutNote edit) => new()
    {
        Title = edit.Scratched ? "Cross Out Note" : "Restore Note",
        SubmitLabel = edit.Scratched ? "Cross Out" : "Restore",
        RunsAtOnce = true,
        Submit = async (_, token) =>
        {
            if (await ServerIdAsync(edit.Kind, edit.ClientId, token).ConfigureAwait(false) is { } serverId)
            {
                await source.OnServerAsync(
                    (connection, _, running) => connection.Client.SendWithoutReplyAsync(
                        HttpMethod.Patch,
                        $"{PathOf(edit.Kind)}{serverId}/",
                        new UpdateAnnotationScratchedRequest { Scratched = edit.Scratched },
                        running),
                    token).ConfigureAwait(false);
            }

            await source.WriteAsync(
                async context => SetScratched(await RequireAsync(context, edit.Kind, edit.ClientId, token).ConfigureAwait(false), edit.Scratched),
                token).ConfigureAwait(false);
            return new EditResult();
        },
    };

    public EditForm Delete(RecordEdit.DeleteNote edit) => new()
    {
        Title = "Delete Note?",
        Message = "This can't be undone.",
        SubmitLabel = "Delete",
        IsDestructive = true,
        Submit = async (_, token) =>
        {
            if (await ServerIdAsync(edit.Kind, edit.ClientId, token).ConfigureAwait(false) is { } serverId)
            {
                await source.OnServerAsync(
                    (connection, _, running) => connection.DeleteAsync($"{PathOf(edit.Kind)}{serverId}/", running), token).ConfigureAwait(false);
            }

            IReadOnlyList<string> files = [];
            await source.WriteAsync(
                async context => files = await LocalRemoval.NotesAsync(
                    context, [await RequireAsync(context, edit.Kind, edit.ClientId, token).ConfigureAwait(false)], token).ConfigureAwait(false),
                token).ConfigureAwait(false);
            foreach (var file in files)
            {
                source.Attachments.Remove(file);
            }

            return new EditResult();
        },
    };

    internal static async Task<string> DestinationAsync(
        NotebookContext context, RecordEdit.AddNote edit, CancellationToken cancellationToken)
    {
        var session = await context.RequireAsync<CachedSession>(edit.SessionClientId, cancellationToken).ConfigureAwait(false);
        var name = string.IsNullOrWhiteSpace(session.Name) ? "Untitled Session" : session.Name;
        if (edit.StepClientId is not { } stepId)
        {
            return $"Session Notes · {name}";
        }

        var section = await context.ProtocolSteps
            .Where(row => row.ClientId == stepId)
            .Select(row => row.Section!.SectionDescription)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);
        var title = HtmlReader.SingleLine(section);
        return title.Length > 0 ? $"Step in {title} · {name}" : $"Protocol Step · {name}";
    }

    internal static string LabelOf(NoteInput input) => input switch
    {
        NoteInput.Text => "Note",
        NoteInput.MolarityCalculator => "Molarity Calculation",
        NoteInput.Calculator => "Calculation",
        _ => input.ToString(),
    };

    private static (string Type, OutboxOperationType Step, OutboxOperationType Session) KindOf(NoteInput input) => input switch
    {
        NoteInput.Text => ("text", OutboxOperationType.CreateTextAnnotation, OutboxOperationType.CreateSessionTextAnnotation),
        NoteInput.Calculator =>
            ("calculator", OutboxOperationType.CreateTextAnnotation, OutboxOperationType.CreateSessionTextAnnotation),
        NoteInput.MolarityCalculator =>
            ("mcalculator", OutboxOperationType.CreateTextAnnotation, OutboxOperationType.CreateSessionTextAnnotation),
        NoteInput.Photo =>
            ("image", OutboxOperationType.CreateStepImageAnnotation, OutboxOperationType.CreateSessionImageAnnotation),
        NoteInput.Video =>
            ("video", OutboxOperationType.CreateStepVideoAnnotation, OutboxOperationType.CreateSessionVideoAnnotation),
        NoteInput.Audio =>
            ("audio", OutboxOperationType.CreateStepAudioAnnotation, OutboxOperationType.CreateSessionAudioAnnotation),
        NoteInput.Sketch =>
            ("sketch", OutboxOperationType.CreateStepSketchAnnotation, OutboxOperationType.CreateSessionSketchAnnotation),
        _ => throw new ArgumentOutOfRangeException(nameof(input), input, null),
    };

    private static string PathOf(NoteKind kind) => kind switch
    {
        NoteKind.Step => "step-annotations/",
        NoteKind.Session => "session-annotations/",
        NoteKind.Job => "instrument-job-annotations/",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static async Task<IAnnotation> RequireAsync(
        NotebookContext context, NoteKind kind, Guid clientId, CancellationToken cancellationToken) => kind switch
    {
        NoteKind.Step => await context.RequireAsync<CachedStepAnnotation>(clientId, cancellationToken).ConfigureAwait(false),
        NoteKind.Job => await context.RequireAsync<CachedInstrumentJobNote>(clientId, cancellationToken).ConfigureAwait(false),
        _ => await context.RequireAsync<CachedSessionAnnotation>(clientId, cancellationToken).ConfigureAwait(false),
    };

    private static void SetScratched(IAnnotation note, bool scratched)
    {
        if (note is CachedStepAnnotation step)
        {
            step.Scratched = scratched;
        }
        else if (note is CachedSessionAnnotation session)
        {
            session.Scratched = scratched;
        }
        else if (note is CachedInstrumentJobNote job)
        {
            job.Scratched = scratched;
        }
    }

    private Task<long?> ServerIdAsync(NoteKind kind, Guid clientId, CancellationToken cancellationToken) => kind switch
    {
        NoteKind.Step => source.ServerIdAsync<CachedStepAnnotation>(clientId, cancellationToken),
        NoteKind.Job => source.ServerIdAsync<CachedInstrumentJobNote>(clientId, cancellationToken),
        _ => source.ServerIdAsync<CachedSessionAnnotation>(clientId, cancellationToken),
    };

    internal async Task<FormField> FieldAsync(NoteInput input, CancellationToken cancellationToken) => input switch
    {
        NoteInput.Text => new TextField(Body, "Note") { IsRequired = true, IsMultiline = true },
        NoteInput.Photo => new FileField(Body, "Photo", [".jpg", ".jpeg", ".png"]) { IsRequired = true },
        NoteInput.Video => new FileField(Body, "Video", [".mp4", ".mov", ".m4v"]) { IsRequired = true },
        NoteInput.Audio => new FileField(Body, "Recording", [".m4a", ".mp3", ".wav"]) { IsRequired = true },
        NoteInput.Sketch => new SketchField(Body, "Sketch") { IsRequired = true },
        NoteInput.Calculator => new CalculatorField(Body, "At least one calculation", IsMolarity: false) { IsRequired = true },
        NoteInput.MolarityCalculator => new CalculatorField(Body, "At least one calculation", IsMolarity: true)
        {
            IsRequired = true,
            Reagents = await source.ReadAsync((context, _) => WeightsAsync(context, cancellationToken), cancellationToken).ConfigureAwait(false),
        },
        _ => throw new ArgumentOutOfRangeException(nameof(input), input, null),
    };

    private static async Task<RowList<ReagentWeight>> WeightsAsync(NotebookContext context, CancellationToken cancellationToken)
    {
        var rows = await (
            from stored in context.StoredReagents
            where stored.MolecularWeight != null
            join reagent in context.Reagents on stored.ReagentClientId equals reagent.ClientId
            orderby reagent.Name
            select new { reagent.Name, stored.MolecularWeight }).Distinct().ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(row => new ReagentWeight(row.Name, row.MolecularWeight!.Value))];
    }

    internal async Task KeepAsync(
        NoteInput input, FormValues values, Func<NotebookContext, KeptNote, Task> add, CancellationToken cancellationToken)
    {
        var clientId = Guid.NewGuid();
        var pending = input switch
        {
            NoteInput.Photo or NoteInput.Video or NoteInput.Audio =>
                await source.Attachments.KeepCopyAsync(clientId, values.Text(Body), cancellationToken).ConfigureAwait(false),
            NoteInput.Sketch =>
                await source.Attachments.KeepTextAsync(clientId, ".json", values.Text(Body), cancellationToken).ConfigureAwait(false),
            _ => null,
        };
        var note = new KeptNote(clientId, KindOf(input).Type, pending is null ? values.Text(Body) : "", pending);
        try
        {
            await source.WriteAsync(context => add(context, note), cancellationToken).ConfigureAwait(false);
        }
        catch when (pending is not null)
        {
            source.Attachments.Remove(pending);
            throw;
        }
    }

    private Task SaveAsync(RecordEdit.AddNote edit, FormValues values, CancellationToken cancellationToken)
    {
        var (_, stepOperation, sessionOperation) = KindOf(edit.Input);
        var createdAt = ApiDate.Format(source.Clock.GetUtcNow());
        return KeepAsync(
            edit.Input,
            values,
            async (context, note) =>
            {
                var session = await context.RequireAsync<CachedSession>(edit.SessionClientId, cancellationToken).ConfigureAwait(false);
                if (edit.StepClientId is { } step)
                {
                    session.LastViewedStepClientId = step;
                    context.Add(new CachedStepAnnotation
                    {
                        ClientId = note.ClientId, SessionClientId = session.ClientId, StepClientId = step, AnnotationText = note.Text,
                        AnnotationType = note.Type, PendingFileName = note.PendingFileName, CreatedAt = createdAt,
                    });
                }
                else
                {
                    context.Add(new CachedSessionAnnotation
                    {
                        ClientId = note.ClientId, SessionClientId = session.ClientId, AnnotationText = note.Text,
                        AnnotationType = note.Type, PendingFileName = note.PendingFileName, CreatedAt = createdAt,
                    });
                }

                await source.SendLaterAsync(
                    context, edit.StepClientId is null ? sessionOperation : stepOperation, note.ClientId, cancellationToken).ConfigureAwait(false);
            },
            cancellationToken);
    }

    internal sealed record KeptNote(Guid ClientId, string Type, string Text, string? PendingFileName);
}
