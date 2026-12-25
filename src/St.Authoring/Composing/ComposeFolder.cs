using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Ked.Presentation.Core;

namespace St.Authoring.Composing;

/// <summary>합치기가 파일 하나에 한 일.</summary>
public enum FileChange
{
    Written,
    Removed,

    /// <summary>쓰지 않고 멈췄다 — 손으로 고친 게임 yarn(C6).</summary>
    Held,
}

/// <param name="Layer">어느 묶음인가 — <c>게임</c> · <c>연출 층</c> · <c>보관소</c>.</param>
public sealed record ComposeFileNote(string Layer, string Name, FileChange Change, string? Reason = null);

/// <summary>폴더에서 돌린 합치기의 결과.</summary>
/// <param name="Result">합친 글과 줄마다의 알림. 거절이면 <see cref="ComposeResult.Errors"/>에 까닭이 있고 아무것도 쓰지 않았다.</param>
/// <param name="Files">쓰고 · 걷고 · 멈춘 파일. 바이트가 같아 그대로 둔 것은 들지 않는다.</param>
/// <param name="Scenes">대사 층의 장면(파일) 수.</param>
/// <param name="Lines">대사 층의 줄(줄 ID) 수.</param>
/// <param name="Unchanged">바이트가 같아 그대로 둔 파일 수.</param>
/// <param name="DryRun">쓰지 않고 셈만 했다.</param>
public sealed record ComposeOutcome(
    ComposeResult Result, IReadOnlyList<ComposeFileNote> Files, int Scenes, int Lines, int Unchanged, bool DryRun)
{
    /// <summary>대사 층의 줄 — 줄 ID(<c>line:abc</c>) → 그 물리 줄. 화면이 연출 층의 줄과 견주어 딱지를 단다(C7).</summary>
    public IReadOnlyDictionary<string, string> DialogueLines { get; init; } = new Dictionary<string, string>();

    /// <summary>멈춘 파일이 있다 — 그 장면은 게임에 들어가지 않았다.</summary>
    public bool Held => Files.Any(f => f.Change == FileChange.Held);
}

public static class ComposeFolder
{
    public const string RecordFileName = ".composed.json";
    public const string GameLayer = "게임";
    public const string StagingLayer = "연출 층";

    public static ComposeOutcome Run(string stagingFolder, ComposeSettings settings, bool dryRun = false, StageCommandSpecTable? specs = null)
    {
        if (ComposeSettings.Load(stagingFolder) != settings)
            throw new InvalidDataException("합성 대상 프로젝트가 다릅니다.");
        string game = settings.Game;
        string recordPath = ProjectFolder.Safe(settings.Staging, RecordFileName);
        string delivery = ProjectFolder.Safe(settings.Project, "story", "exported", ".delivered.json");
        var before = Snapshot();
        var known = ReadRecord(recordPath);
        var staging = Playback.ReadLayer(settings.Staging);
        var dialogue = Playback.ReadLayer(settings.Dialogue);
        var lines = Playback.Lines(dialogue);
        var staged = Playback.Lines(staging);
        if (staged.Keys.FirstOrDefault(id => !lines.ContainsKey(id)) is { } missing)
            return Reject($"대사 층에 없는 줄 — {missing}");

        var titles = dialogue.Values.SelectMany(text => LayerScript.Parse(text).Nodes).Select(n => n.Title).ToHashSet();
        foreach (var node in staging.Values.SelectMany(text => LayerScript.Parse(text).Nodes))
            if (!titles.Contains(node.Title)) return Reject($"대사 층에 없는 노드 — {node.Title}");

        var delivered = ReadDelivery(delivery, game);
        if (delivered.Keys.Intersect(known.Keys, StringComparer.OrdinalIgnoreCase).Any())
            return Reject("Director와 Tools의 출력 기록이 겹칩니다.");
        List<ComposeFileNote> files = [];
        foreach (var (name, hash) in known.Concat(delivered))
        {
            string path = ProjectFolder.Safe(game, name);
            if (!before.TryGetValue(path, out var actual) || actual != hash)
                files.Add(new(GameLayer, name, FileChange.Held, "기록과 다른 파일 또는 누락"));
        }

        if (files.Count > 0 || staging.Count == 0)
        {
            if (files.Count == 0 && known.Count > 0)
                return Reject("연출 삭제를 Director에서 확인한 뒤 저장하세요.");
            var empty = new ComposeResult(new Dictionary<string, string?>(), new Dictionary<string, string?>(),
                new Dictionary<string, string?>(), [], []);
            return new(empty, files, staging.Count == 0 ? 0 : dialogue.Count, lines.Count, 0, dryRun) { DialogueLines = lines };
        }
        if (delivered.Keys.Any(n => n.EndsWith(".yarn", StringComparison.Ordinal)))
            return Reject("Director에서 저장하여 최종 Yarn 소유권을 넘겨주세요.");
        if (dialogue.Count == 0) return Reject("대사 층에 yarn이 없습니다.");

        foreach (string path in ProjectFolder.Files(game, ".yarn"))
            if (!known.ContainsKey(Path.GetFileName(path)) && !dialogue.ContainsKey(Path.GetFileName(path)))
                return Reject($"소유 기록이 없는 재생 파일 — {path}");

        var result = LayerComposer.Compose(dialogue, staging, new Dictionary<string, string>(), specs);
        if (!result.Ok) return new(result, [], dialogue.Count, lines.Count, 0, dryRun);
        var output = result.Game.Where(p => p.Value != null).ToDictionary(p => p.Key, p => p.Value!);
        Playback.Validate(settings.Project, output);
        Dictionary<string, byte[]?> changes = new(StringComparer.Ordinal);
        SortedDictionary<string, string> hashes = new(StringComparer.Ordinal);
        int unchanged = 0;
        foreach (var (name, text) in output)
        {
            string path = ProjectFolder.Safe(game, name);
            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
            hashes[name] = Hash(bytes);
            if (before.ContainsKey(path) && !known.ContainsKey(name) && before[path] != hashes[name])
                files.Add(new(GameLayer, name, FileChange.Held, "합성 기록이 없는 파일"));
            else Plan(GameLayer, game, name, bytes);
        }
        foreach (string name in known.Keys.Except(output.Keys))
            Plan(GameLayer, game, name, null);

        // 연출 없는 장면에는 원본을 만들지 않는다. 이동한 줄은 새 장면에서 계속 편집한다.
        foreach (var (name, text) in result.Staging)
            if (staging.ContainsKey(name) || text != dialogue.GetValueOrDefault(name))
                Plan(StagingLayer, settings.Staging, name, text == null ? null : System.Text.Encoding.UTF8.GetBytes(text));

        if (files.Any(file => file.Change == FileChange.Held))
            return new(result, files.Where(file => file.Change == FileChange.Held).ToArray(), dialogue.Count, lines.Count, unchanged, dryRun) { DialogueLines = lines };

        if (!known.OrderBy(p => p.Key, StringComparer.Ordinal).SequenceEqual(hashes))
        {
            var json = JsonSerializer.Serialize(new { files = hashes }, new JsonSerializerOptions
                { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
            changes.Add(recordPath, System.Text.Encoding.UTF8.GetBytes(json + "\n"));
        }

        var outcome = new ComposeOutcome(result, files, dialogue.Count, lines.Count, unchanged, dryRun) { DialogueLines = lines };
        if (!dryRun && !outcome.Held && changes.Count > 0)
        {
            if (!before.SequenceEqual(Snapshot())) return Reject("합성 중 파일이 바뀌었습니다.");
            Commit(settings.Project, changes, before);
        }
        return outcome;

        ComposeOutcome Reject(string error) => new(ComposeResult.Rejected([error]), [], dialogue.Count, lines.Count, 0, dryRun);

        void Plan(string layer, string folder, string name, byte[]? bytes)
        {
            string path = ProjectFolder.Safe(folder, name);
            if (before.GetValueOrDefault(path) == (bytes == null ? null : Hash(bytes))) { unchanged++; return; }
            changes.Add(path, bytes);
            files.Add(new(layer, name, bytes == null ? FileChange.Removed : FileChange.Written));
        }

        SortedDictionary<string, string> Snapshot()
        {
            SortedDictionary<string, string> snapshot = new(StringComparer.Ordinal);
            foreach (string file in ProjectFolder.Files(settings.Staging, ".yarn")
                .Concat(ProjectFolder.Files(settings.Dialogue, ".yarn"))
                .Concat(ProjectFolder.Files(settings.Game, ".yarn"))
                .Concat(ProjectFolder.Files(settings.Game, ".progression.json"))
                .Concat([recordPath, delivery, ProjectFolder.Safe(game, "index.json"),
                    ProjectFolder.Safe(settings.Project, "game", "cycle", "schedule.json"),
                    ProjectFolder.Safe(settings.Project, ProjectFolder.FileName)]))
                if (File.Exists(file)) snapshot.Add(file, Hash(File.ReadAllBytes(file)));
            return snapshot;
        }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static Dictionary<string, string> ReadRecord(string path)
    {
        Dictionary<string, string> record = new(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return record;
        var doc = ProjectFolder.ReadJson(path);
        ProjectFolder.Fields(doc, "files");
        var entries = doc.GetProperty("files");
        if (entries.ValueKind != JsonValueKind.Object) throw new InvalidDataException(path);
        foreach (var property in entries.EnumerateObject())
        {
            string hash = ProjectFolder.Text(entries, property.Name);
            if (!property.Name.EndsWith(".yarn", StringComparison.Ordinal) || !ProjectFolder.IsHash(hash) ||
                !record.TryAdd(property.Name, hash)) throw new InvalidDataException(path);
        }
        return record;
    }

    private static Dictionary<string, string> ReadDelivery(string path, string game)
    {
        Dictionary<string, string> record = new(StringComparer.OrdinalIgnoreCase);
        if (!File.Exists(path)) return record;
        var doc = ProjectFolder.ReadJson(path);
        ProjectFolder.Fields(doc, "files");
        foreach (var entry in ProjectFolder.ArrayOf(doc.GetProperty("files")))
        {
            ProjectFolder.Fields(entry, "format", "folder", "name", "sha256");
            string name = ProjectFolder.Text(entry, "name");
            string hash = ProjectFolder.Text(entry, "sha256");
            ProjectFolder.Safe(game, name);
            bool valid = ProjectFolder.Text(entry, "format") switch
            {
                "DialogueYarn" => name.EndsWith(".yarn", StringComparison.Ordinal),
                "Progression" => name.EndsWith(".progression.json", StringComparison.Ordinal),
                "ScriptIndex" => name == "index.json",
                _ => false
            };
            if (!valid || ProjectFolder.Text(entry, "folder") != "../../game/script" ||
                !ProjectFolder.IsHash(hash) || !record.TryAdd(name, hash)) throw new InvalidDataException(path);
        }
        return record;
    }

    private static void Commit(string root, Dictionary<string, byte[]?> changes, SortedDictionary<string, string> before)
    {
        string local = ProjectFolder.Safe(root, ".ked");
        Directory.CreateDirectory(local);
        string folder = ProjectFolder.Safe(local, "tools-compose");
        if (Directory.Exists(folder)) throw new IOException($"합성 진행 또는 복구 필요 — {folder}");
        using var lease = new FileStream(ProjectFolder.Safe(local, "tools-compose.lock"), FileMode.CreateNew,
            FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        Directory.CreateDirectory(folder);
        Stack<(string Path, string Backup)> applied = [];
        bool cleanup = true;
        try
        {
            foreach (var (path, bytes) in changes)
            {
                string backup = Path.Combine(folder, applied.Count.ToString());
                string? actual = File.Exists(path) ? Hash(File.ReadAllBytes(path)) : null;
                if (actual != before.GetValueOrDefault(path)) throw new IOException($"외부 변경 — {path}");
                File.WriteAllText(backup + ".path", Path.GetRelativePath(root, path));
                if (bytes == null) File.Move(path, backup);
                else
                {
                    File.WriteAllBytes(backup + ".new", bytes);
                    if (actual == null) File.Move(backup + ".new", path);
                    else File.Replace(backup + ".new", path, backup);
                }
                applied.Push((path, backup));
            }
        }
        catch
        {
            cleanup = false;
            foreach (var (path, backup) in applied)
            {
                if (File.Exists(backup)) File.Move(backup, path, true);
                else File.Delete(path);
            }
            cleanup = true;
            throw;
        }
        finally
        {
            if (cleanup) Directory.Delete(folder, true);
        }
    }
}
