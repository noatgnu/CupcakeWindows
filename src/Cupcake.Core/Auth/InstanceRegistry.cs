using System.Text.Json;

namespace Cupcake.Core.Auth;

public sealed class InstanceRegistry(string filePath)
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectNullableAnnotations = true,
    };

    public InstanceList Load()
    {
        if (!File.Exists(filePath))
        {
            return InstanceList.Empty;
        }

        try
        {
            return JsonSerializer.Deserialize<InstanceList>(File.ReadAllBytes(filePath), Options) ?? InstanceList.Empty;
        }
        catch (JsonException)
        {
            File.Move(filePath, $"{filePath}.{Guid.NewGuid():N}.unreadable");
            return InstanceList.Empty;
        }
    }

    public void Save(InstanceList list)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        var partial = $"{filePath}.{Guid.NewGuid():N}.partial";
        try
        {
            File.WriteAllBytes(partial, JsonSerializer.SerializeToUtf8Bytes(list, Options));
            File.Move(partial, filePath, overwrite: true);
        }
        finally
        {
            File.Delete(partial);
        }
    }
}

public sealed record InstanceList
{
    public static InstanceList Empty { get; } = new() { Instances = [] };

    public required IReadOnlyList<KnownInstance> Instances { get; init; }

    public Guid? ActiveInstanceId { get; init; }

    public long? ActiveUserId { get; init; }

    public bool WorksOffline { get; init; }

    [System.Text.Json.Serialization.JsonIgnore]
    public IEnumerable<KnownAccount> Accounts =>
        Instances.SelectMany(instance => instance.Users.Select(user => new KnownAccount(instance, user)));

    [System.Text.Json.Serialization.JsonIgnore]
    public KnownAccount? Active =>
        Accounts.FirstOrDefault(account => account.Instance.Id == ActiveInstanceId && account.User.Id == ActiveUserId);
}
