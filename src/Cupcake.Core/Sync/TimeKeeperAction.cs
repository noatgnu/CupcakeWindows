using System.Text.Json.Serialization;

namespace Cupcake.Core.Sync;

[JsonConverter(typeof(JsonStringEnumConverter<TimeKeeperAction>))]
public enum TimeKeeperAction
{
    [JsonStringEnumMemberName("start")]
    Start,

    [JsonStringEnumMemberName("stop")]
    Stop,

    [JsonStringEnumMemberName("reset")]
    Reset,
}
