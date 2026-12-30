using System.Text.Json.Serialization;

namespace Cupcake.Core.Networking.Dtos;

public enum BackupCrossAccountReplayPolicy
{
    Blocked,
    AdminApproval,
}

public enum BackupReplayRequestStatus
{
    Pending,
    Approved,
    Denied,
    Expired,
    Used,
}

[JsonConverter(typeof(JsonStringEnumConverter<ColumnValueUpdateType>))]
public enum ColumnValueUpdateType
{
    [JsonStringEnumMemberName("default")]
    Default,

    [JsonStringEnumMemberName("sample_specific")]
    SampleSpecific,

    [JsonStringEnumMemberName("replace_all")]
    ReplaceAll,
}

[JsonConverter(typeof(JsonStringEnumConverter<AutofillFillStrategy>))]
public enum AutofillFillStrategy
{
    [JsonStringEnumMemberName("cartesian_product")]
    CartesianProduct,

    [JsonStringEnumMemberName("sequential")]
    Sequential,

    [JsonStringEnumMemberName("interleaved")]
    Interleaved,
}

[JsonConverter(typeof(JsonStringEnumConverter<AsyncMetadataImportScope>))]
public enum AsyncMetadataImportScope
{
    [JsonStringEnumMemberName("user_metadata")]
    UserMetadata,

    [JsonStringEnumMemberName("staff_metadata")]
    StaffMetadata,

    [JsonStringEnumMemberName("both")]
    Both,
}

[JsonConverter(typeof(JsonStringEnumConverter<ColumnOverrideAlgorithm>))]
public enum ColumnOverrideAlgorithm
{
    [JsonStringEnumMemberName("name")]
    Name,

    [JsonStringEnumMemberName("position")]
    Position,

    [JsonStringEnumMemberName("none")]
    None,
}

public static class ApiEnumLabels
{
    public static string DisplayName(this AutofillFillStrategy strategy) => strategy switch
    {
        AutofillFillStrategy.CartesianProduct => "Cartesian Product",
        AutofillFillStrategy.Sequential => "Sequential",
        AutofillFillStrategy.Interleaved => "Interleaved",
        _ => throw new ArgumentOutOfRangeException(nameof(strategy), strategy, null),
    };

    public static string DisplayName(this AsyncMetadataImportScope scope) => scope switch
    {
        AsyncMetadataImportScope.UserMetadata => "User Columns Only",
        AsyncMetadataImportScope.StaffMetadata => "Staff Columns Only",
        AsyncMetadataImportScope.Both => "All Columns",
        _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null),
    };

    public static string DisplayName(this ColumnOverrideAlgorithm algorithm) => algorithm switch
    {
        ColumnOverrideAlgorithm.Name => "Match by column name",
        ColumnOverrideAlgorithm.Position => "Match by position",
        ColumnOverrideAlgorithm.None => "Map nothing (choose each column)",
        _ => throw new ArgumentOutOfRangeException(nameof(algorithm), algorithm, null),
    };
}
