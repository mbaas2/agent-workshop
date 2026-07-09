using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClickScheduler.Core;

// IReadOnlySet<T> has no built-in System.Text.Json support: the type is
// abstract and cannot be instantiated directly during deserialization.
internal sealed class ReadOnlySetJsonConverter<T> : JsonConverter<IReadOnlySet<T>>
{
    public override IReadOnlySet<T>? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        JsonSerializer.Deserialize<HashSet<T>>(ref reader, options);

    public override void Write(Utf8JsonWriter writer, IReadOnlySet<T> value, JsonSerializerOptions options) =>
        // Serialising through the IReadOnlySet<T> interface would re-select
        // this same converter and recurse; ToArray() serialises as a plain
        // sequence instead.
        JsonSerializer.Serialize(writer, value.ToArray(), options);
}
