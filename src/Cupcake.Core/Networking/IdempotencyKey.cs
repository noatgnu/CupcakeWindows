namespace Cupcake.Core.Networking;

public static class IdempotencyKey
{
    public const string HeaderName = "Idempotency-Key";

    private static readonly AsyncLocal<string?> CurrentKey = new();

    public static string? Current => CurrentKey.Value;

    public static IDisposable Use(string key)
    {
        var scope = new Scope(CurrentKey.Value);
        CurrentKey.Value = key;
        return scope;
    }

    private sealed class Scope(string? previous) : IDisposable
    {
        public void Dispose() => CurrentKey.Value = previous;
    }
}
