using System.Text;
using System.Text.Json;
using Cupcake.Core.Sync;

namespace Cupcake.Core.Metadata.Documents;

public sealed class SdrfDocuments(string directory, TimeProvider? clock = null)
{
    private const string DetailsSuffix = ".meta.json";
    private const string TextSuffix = ".sdrf.tsv";
    private static readonly UTF8Encoding StrictText = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
    private readonly TimeProvider clock = clock ?? TimeProvider.System;
    private readonly Lock changing = new();
    private Dictionary<Guid, SdrfDocument>? documents;

    public event Action? Changed;

    public IReadOnlyList<SdrfDocument> All
    {
        get
        {
            lock (changing)
            {
                return [.. Known.Values.OrderByDescending(document => document.UpdatedAt)];
            }
        }
    }

    private Dictionary<Guid, SdrfDocument> Known => documents ??= Load();

    public SdrfDocument? Find(Guid id)
    {
        lock (changing)
        {
            return Known.GetValueOrDefault(id);
        }
    }

    public SdrfDocument? WaitingFor(Guid jobClientId) =>
        All.FirstOrDefault(document => document.Attachment is SdrfAttachment.Waiting waiting && waiting.JobClientId == jobClientId);

    public SdrfDocument CreateBlank(string name, int sampleCount) => Add(SdrfDocument.Blank(name, sampleCount));

    public SdrfDocument Create(SdrfTemplate template, string name, int sampleCount) => Add(SdrfDocument.From(template, name, sampleCount));

    public async Task<SdrfDocument> OpenFileAsync(string path, CancellationToken cancellationToken = default)
    {
        try
        {
            var text = StrictText.GetString(await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false));
            return Add(SdrfText.Read(text, Path.GetFileNameWithoutExtension(path)) with { ExternalFile = Path.GetFullPath(path) });
        }
        catch (DecoderFallbackException exception)
        {
            throw new SyncException("The selected file is not valid UTF-8 text.", exception);
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            throw new SyncException("Cupcake couldn't open that file.", exception);
        }
    }

    public SdrfDocument Export(Guid id, string path, string? tool)
    {
        var document = Require(id);
        try
        {
            File.WriteAllText(path, SdrfText.Write(document, tool));
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            throw new SyncException("Cupcake couldn't save the file there.", exception);
        }

        return Change(id, current => current with
        {
            ExternalFile = Path.GetFullPath(path), IsExternalFileBehind = current.Version != document.Version,
        }) ?? document;
    }

    public SdrfDocument Edit(Guid id, Func<SdrfDocument, SdrfDocument> edit) => Change(
        id,
        current =>
        {
            var edited = edit(current);
            return ReferenceEquals(edited, current) ? current : SaveOutside(edited with { Version = current.Version + 1 });
        }) ?? throw NotFound();

    public SdrfDocument Require(Guid id) => Find(id) ?? throw NotFound();

    public void Attach(Guid id, SdrfAttachment? attachment) => Change(id, current => current with { Attachment = attachment });

    public void Remove(Guid id)
    {
        lock (changing)
        {
            try
            {
                File.Delete(FileOf(id, DetailsSuffix));
                File.Delete(FileOf(id, TextSuffix));
            }
            catch (Exception exception) when (IsFileProblem(exception))
            {
                throw new SyncException("Cupcake couldn't delete this document.", exception);
            }

            Known.Remove(id);
        }

        Changed?.Invoke();
    }

    internal bool TryAttach(Guid id, int version, SdrfAttachment attachment)
    {
        var isCurrent = false;
        var changed = Change(id, current =>
        {
            isCurrent = current.Version == version;
            return isCurrent ? current with { Attachment = attachment } : current;
        });
        return isCurrent || changed is null;
    }

    private static SyncException NotFound() => new("This SDRF document isn't on this computer anymore.");

    private static bool IsFileProblem(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException;

    private static SdrfDocument SaveOutside(SdrfDocument document)
    {
        if (document.ExternalFile is not { } path)
        {
            return document;
        }

        try
        {
            var isThere = File.Exists(path);
            if (isThere)
            {
                File.WriteAllText(path, SdrfText.Write(document));
            }

            return document with { IsExternalFileBehind = !isThere };
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            return document with { IsExternalFileBehind = true };
        }
    }

    private SdrfDocument Add(SdrfDocument document)
    {
        SdrfDocument saved;
        lock (changing)
        {
            saved = Save(document with { CreatedAt = clock.GetUtcNow() });
        }

        Changed?.Invoke();
        return saved;
    }

    private SdrfDocument? Change(Guid id, Func<SdrfDocument, SdrfDocument> change)
    {
        SdrfDocument saved;
        lock (changing)
        {
            if (Known.GetValueOrDefault(id) is not { } current)
            {
                return null;
            }

            var changed = change(current);
            if (ReferenceEquals(changed, current))
            {
                return current;
            }

            saved = Save(changed);
        }

        Changed?.Invoke();
        return saved;
    }

    private SdrfDocument Save(SdrfDocument document)
    {
        var saved = document with { UpdatedAt = clock.GetUtcNow() };
        try
        {
            Directory.CreateDirectory(directory);
            Replace(FileOf(saved.Id, TextSuffix), Encoding.UTF8.GetBytes(SdrfText.Write(saved)));
            Replace(FileOf(saved.Id, DetailsSuffix), JsonSerializer.SerializeToUtf8Bytes(saved, JsonSerializerOptions.Web));
        }
        catch (Exception exception) when (IsFileProblem(exception))
        {
            throw new SyncException("Cupcake couldn't save this document on this computer.", exception);
        }

        Known[saved.Id] = saved;
        return saved;
    }

    private static void Replace(string path, byte[] data)
    {
        var next = $"{path}.new";
        File.WriteAllBytes(next, data);
        File.Move(next, path, overwrite: true);
    }

    private Dictionary<Guid, SdrfDocument> Load() => Directory.Exists(directory)
        ? Directory.EnumerateFiles(directory, $"*{DetailsSuffix}").Select(Read).OfType<SdrfDocument>().ToDictionary(document => document.Id)
        : [];

    private static SdrfDocument? Read(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<SdrfDocument>(File.ReadAllBytes(path), JsonSerializerOptions.Web);
        }
        catch (Exception exception) when (exception is JsonException || IsFileProblem(exception))
        {
            return null;
        }
    }

    private string FileOf(Guid id, string suffix) => Path.Combine(directory, $"{id}{suffix}");
}
