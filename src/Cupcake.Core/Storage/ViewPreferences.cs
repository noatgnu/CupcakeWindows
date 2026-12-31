using System.Text.Json;

namespace Cupcake.Core.Storage;

public sealed class ViewPreferences(string filePath)
{
    private readonly Lock fileLock = new();
    private Saved? saved;

    public bool GroupsMetadataByColumn
    {
        get => Read().GroupsMetadataByColumn;
        set
        {
            lock (fileLock)
            {
                if (Read().GroupsMetadataByColumn == value)
                {
                    return;
                }

                saved = new Saved(value);
                Write(saved);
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
            return JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(filePath), JsonSerializerOptions.Web) ?? new Saved(false);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return new Saved(false);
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

    private sealed record Saved(bool GroupsMetadataByColumn);
}
