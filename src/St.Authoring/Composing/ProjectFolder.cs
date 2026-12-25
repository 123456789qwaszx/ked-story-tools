using System.Text.Json;
using System.Text.RegularExpressions;

namespace St.Authoring.Composing;

public static class ProjectFolder
{
    public const string FileName = "ked-project.json";

    public static string? Find(string folder)
    {
        for (string? p = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)); p != null; p = Path.GetDirectoryName(p))
            if (File.Exists(Path.Combine(p, FileName))) return p;
        return null;
    }

    public static string Require(string root)
    {
        root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string manifest = Safe(root, FileName);
        var doc = ReadJson(manifest);
        Fields(doc, "format", "projectId", "template", "name");
        var template = doc.GetProperty("template");
        Fields(template, "id", "version", "fingerprint", "contentVersion", "saveVersion");
        if (Text(doc, "format") != "ked-project/2" ||
            !Regex.IsMatch(Text(doc, "projectId"), @"\A[a-f0-9]{32}\z") || Text(doc, "projectId") == new string('0', 32) ||
            string.IsNullOrWhiteSpace(Text(doc, "name")) ||
            !Regex.IsMatch(Text(template, "id"), @"\A[a-zA-Z0-9_-]+\z") ||
            !Regex.IsMatch(Text(template, "version"), @"\A[0-9]+\.[0-9]+\.[0-9]+\z") ||
            !IsHash(Text(template, "fingerprint")) ||
            !Positive(template.GetProperty("contentVersion")) || !Positive(template.GetProperty("saveVersion")))
            throw new InvalidDataException($"제작 프로젝트 명세 오류 — {manifest}");
        return root;

        static bool Positive(JsonElement e) => e.ValueKind == JsonValueKind.Number && e.TryGetInt32(out int n) && n > 0;
    }

    internal static bool IsHash(string value) => Regex.IsMatch(value, @"\A[a-f0-9]{64}\z");

    internal static JsonElement ReadJson(string path)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(File.ReadAllBytes(path),
                new JsonSerializerOptions { AllowDuplicateProperties = false });
        }
        catch (JsonException ex) { throw new InvalidDataException($"{path} — {ex.Message}", ex); }
    }

    internal static void Fields(JsonElement obj, params string[] names)
    {
        if (obj.ValueKind != JsonValueKind.Object || obj.EnumerateObject().Count() != names.Length ||
            names.Any(name => !obj.TryGetProperty(name, out _)))
            throw new InvalidDataException($"필드 오류 — {string.Join(", ", names)}");
    }

    internal static string Text(JsonElement obj, string name) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var e) && e.ValueKind == JsonValueKind.String
            ? e.GetString()! : throw new InvalidDataException($"문자열 오류 — {name}");

    internal static JsonElement.ArrayEnumerator ArrayOf(JsonElement e) =>
        e.ValueKind == JsonValueKind.Array ? e.EnumerateArray() : throw new InvalidDataException("배열이 필요합니다.");

    internal static string Safe(string root, params string[] parts)
    {
        string path = root;
        for (string? parent = path; parent != null; parent = Path.GetDirectoryName(parent)) CheckLink(parent);
        foreach (string part in parts)
        {
            if (string.IsNullOrWhiteSpace(part) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                part.Contains('\\') || part.Contains(':') || part.EndsWith('.') || part.EndsWith(' ') ||
                Regex.IsMatch(part, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(?:\.|$)", RegexOptions.IgnoreCase))
                throw new InvalidDataException($"잘못된 파일명 — {part}");
            path = Path.Combine(path, part);
            CheckLink(path);
        }
        return path;

        static void CheckLink(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException($"링크 경로 — {path}");
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
        }
    }

    internal static IEnumerable<string> Files(string folder, string suffix)
    {
        if (!Directory.Exists(folder)) yield break;
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        foreach (string file in Directory.EnumerateFiles(folder).Order(StringComparer.Ordinal))
        {
            string name = Path.GetFileName(file);
            if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            if (!names.Add(name) || !name.EndsWith(suffix, StringComparison.Ordinal))
                throw new InvalidDataException($"파일명 대소문자 오류 — {name}");
            yield return Safe(folder, name);
        }
    }

    public static IReadOnlyList<string> MotionFiles(string project)
    {
        string common = Safe(project, "game", "motions.json");
        List<string> files = [];
        if (File.Exists(common)) files.Add(common);
        files.AddRange(Files(Safe(project, "game", "script"), ".motions.json"));
        return files;
    }
}
