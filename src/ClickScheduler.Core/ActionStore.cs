using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClickScheduler.Core;

public static class ActionStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters =
        {
            new ReadOnlySetJsonConverter<DayOfWeek>(),
            new JsonStringEnumConverter(),
        },
    };

    public static IReadOnlyList<ScheduledAction> Load(string path)
    {
        var json = File.ReadAllText(path);
        return JsonSerializer.Deserialize<List<ScheduledAction>>(json, Options) ?? new List<ScheduledAction>();
    }

    public static void Save(string path, IReadOnlyList<ScheduledAction> actions)
    {
        var json = JsonSerializer.Serialize(actions, Options);
        var tempPath = path + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, path, overwrite: true);
    }
}
