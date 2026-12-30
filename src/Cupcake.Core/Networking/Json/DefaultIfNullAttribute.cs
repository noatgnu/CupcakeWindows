using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cupcake.Core.Networking.Json;

[AttributeUsage(AttributeTargets.Property)]
public sealed class DefaultIfNullAttribute(object? value = null) : JsonConverterAttribute
{
    public object? Value { get; } = value;

    public override JsonConverter CreateConverter(Type typeToConvert) =>
        (JsonConverter)Activator.CreateInstance(typeof(DefaultIfNullConverter<>).MakeGenericType(typeToConvert), Value)!;

    private sealed class DefaultIfNullConverter<T>(object? value) : JsonConverter<T>
    {
        public override bool HandleNull => true;

        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.Null)
            {
                return JsonSerializer.Deserialize<T>(ref reader, options)!;
            }

            return value is null ? Empty(options) : (T)value;
        }

        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value, options);

        private static T Empty(JsonSerializerOptions options)
        {
            if (typeof(T) == typeof(string))
            {
                return (T)(object)string.Empty;
            }

            if (typeof(T).IsValueType)
            {
                return default!;
            }

            var isDictionary = typeof(T).IsGenericType && typeof(T).GetGenericTypeDefinition() == typeof(IReadOnlyDictionary<,>);
            return JsonSerializer.Deserialize<T>(isDictionary ? "{}" : "[]", options)!;
        }
    }
}
