using System.Diagnostics;
using System.Text.Json;
using St.Authoring.Composing;
using St.Authoring.Reading;

namespace St.Authoring.Playing;

/// <summary>게임 파일의 실제 경로와 모션 ID가 모두 맞는 저작본 하나만 연다.</summary>
public static class CharacterRigLink
{
    public static string Resolve(string gameFile, string motionName)
    {
        string output = Path.GetFullPath(gameFile);
        string directory = Path.GetDirectoryName(output)!;
        string? project = ProjectFolder.Find(directory);
        var folders = new List<string>();
        if (project == null)
            folders.Add(directory);
        else
        {
            if (string.Equals(output, ProjectFolder.Safe(project, "game", "motions.json"), StringComparison.OrdinalIgnoreCase))
                folders.Add(ProjectFolder.Safe(project, "motions"));
            else if (string.Equals(directory, ProjectFolder.Safe(project, "game", "script"), StringComparison.OrdinalIgnoreCase)
                && output.EndsWith(".motions.json", StringComparison.Ordinal))
                folders.Add(ProjectFolder.Safe(project, "story", "shots"));
        }

        var matches = new List<string>();
        foreach (string folder in folders.Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists))
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*.game.json"))
            {
                try
                {
                    using var link = JsonDocument.Parse(File.ReadAllText(file));
                    var fields = link.RootElement;
                    if (!fields.TryGetProperty("format", out var version) || version.GetString() != "ked-motion-game/1"
                        || !fields.TryGetProperty("motions", out var target) || target.GetString() is not { Length: > 0 } path
                        || !string.Equals(Path.GetFullPath(path, folder), output, StringComparison.OrdinalIgnoreCase)) continue;

                    string document = file[..^".game.json".Length] + ".motion-authoring.json";
                    if (!File.Exists(document)) continue;
                    using var source = JsonDocument.Parse(File.ReadAllText(document), new JsonDocumentOptions
                    {
                        AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip,
                    });
                    if (source.RootElement.TryGetProperty("motions", out var rows) && rows.EnumerateArray()
                        .Any(m => m.TryGetProperty("name", out var n) && n.GetString() == motionName))
                        matches.Add(document);
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException or ArgumentException)
                {
                    // 이 폴더에는 다른 도구의 설정도 함께 있을 수 있다.
                }
            }
        }
        return matches.Count switch
        {
            1 => matches[0],
            0 => throw new InvalidOperationException("연결된 저작본이 없습니다. Character Rig에서 게임 파일 자리를 확인하세요."),
            _ => throw new InvalidOperationException("같은 모션과 출력 경로를 사용하는 저작본이 여러 개입니다. 게임 파일 자리를 확인하세요."),
        };
    }

    public static ProcessStartInfo Prepare(string gameFile, string motionName, string programsFolder, MotionCue? cue = null)
    {
        string document = Resolve(gameFile, motionName);
        string location = Path.Combine(programsFolder, "rigger.txt");
        string exe = File.Exists(location) ? File.ReadAllText(location).Trim() : "";
        if (!Path.IsPathFullyQualified(exe) || !string.Equals(Path.GetFileName(exe), "Mt.App.exe", StringComparison.OrdinalIgnoreCase)
            || !File.Exists(exe)) throw new InvalidOperationException("런처에서 Character Rig 설치 및 선택 상태를 확인하세요.");
        var start = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe)!,
            ArgumentList = { document, "--motion=" + motionName },
        };
        if (cue != null && cue.Motion == motionName)
            start.ArgumentList.Add("--preview=" + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(cue)));
        return start;
    }
}
