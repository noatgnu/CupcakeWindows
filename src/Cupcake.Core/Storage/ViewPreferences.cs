using System.Text.Json;

namespace Cupcake.Core.Storage;

public sealed class ViewPreferences(string filePath)
{
    private readonly Lock fileLock = new();
    private Saved? saved;

    public bool GroupsMetadataByColumn
    {
        get => Read().GroupsMetadataByColumn;
        set => Change(current => current with { GroupsMetadataByColumn = value });
    }

    public bool NamesCupcakeInSdrf
    {
        get => Read().NamesCupcakeInSdrf;
        set => Change(current => current with { NamesCupcakeInSdrf = value });
    }

    public IReadOnlyList<string>? OfflineOntologies
    {
        get => ListOf(Read().OfflineOntologies);
        set => Change(current => current with { OfflineOntologies = TextOf(value) });
    }

    public IReadOnlyList<string>? OnlineOntologies
    {
        get => ListOf(Read().OnlineOntologies);
        set => Change(current => current with { OnlineOntologies = TextOf(value) });
    }

    public bool HasOfferedReferenceData
    {
        get => Read().HasOfferedReferenceData;
        set => Change(current => current with { HasOfferedReferenceData = value });
    }

    private static string[]? ListOf(string? text) => text?.Split(',', StringSplitOptions.RemoveEmptyEntries);

    private static string? TextOf(IReadOnlyList<string>? values) => values is null ? null : string.Join(',', values);

    private void Change(Func<Saved, Saved> change)
    {
        lock (fileLock)
        {
            var current = Read();
            var changed = change(current);
            if (changed != current)
            {
                saved = changed;
                Write(changed);
            }
        }
    }

    private Saved Read()
    {
        lock (fileLock)
        {
            return saved ??= Load();
        }
    }

    private Saved Load()
    {
        try
        {
            return JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(filePath), JsonSerializerOptions.Web) ?? new Saved();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Saved();
        }
    }

    private void Write(Saved preferences)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllBytes(filePath, JsonSerializer.SerializeToUtf8Bytes(preferences, JsonSerializerOptions.Web));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }

    private sealed record Saved(
        bool GroupsMetadataByColumn = false, bool NamesCupcakeInSdrf = false, string? OfflineOntologies = null, string? OnlineOntologies = null,
        bool HasOfferedReferenceData = false);
}
