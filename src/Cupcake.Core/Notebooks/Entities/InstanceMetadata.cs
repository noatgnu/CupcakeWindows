namespace Cupcake.Core.Notebooks.Entities;

public sealed class InstanceMetadata
{
    public string SingletonKey { get; set; } = "singleton";

    public long? CurrentUserId { get; set; }

    public bool IsStaff { get; set; }

    public string? BaseUrlString { get; set; }

    public string? Username { get; set; }

    public string? Email { get; set; }

    public string? FirstName { get; set; }

    public string? LastName { get; set; }

    public bool IsForceOffline { get; set; }

    public string? AppearanceOverrideRawValue { get; set; }

    public string? TranscriptionEngineOverrideRawValue { get; set; }

    public string? DefaultSdrfSchemaOverride { get; set; }
}
