using System.Text.Json;

namespace St.Authoring.Reading;

/// <summary>프로젝트가 제공하는 비주얼 프리셋의 목표값. 다른 템플릿의 기본값을 섞지 않는다.</summary>
public sealed record VisualPreset(float Blur, float InnerRim, float OuterRim)
{
    public static IReadOnlyDictionary<string, VisualPreset> Load(string? project)
    {
        Dictionary<string, VisualPreset> result = new(StringComparer.Ordinal);
        if (project == null) return result;
        string path = Path.Combine(project, "ExportedTuning", "presets", "visual-focus.json");
        if (!File.Exists(path)) return result;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;
            if (root.TryGetProperty("MonoBehaviour", out var db)) root = db;
            if (!root.TryGetProperty("entries", out var entries)) return result;
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.TryGetProperty("key", out var key) && key.GetString() is { Length: > 0 } name &&
                    entry.TryGetProperty("blur", out var blur) && blur.TryGetSingle(out float b) &&
                    entry.TryGetProperty("innerRim", out var inner) && inner.TryGetSingle(out float i) &&
                    entry.TryGetProperty("outerRim", out var outer) && outer.TryGetSingle(out float o) &&
                    b is >= 0 and <= 1 && i is >= 0 and <= 1 && o is >= 0 and <= 1)
                    result.TryAdd(name, new(b, i, o));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            result.Clear();
        }
        return result;
    }
}
