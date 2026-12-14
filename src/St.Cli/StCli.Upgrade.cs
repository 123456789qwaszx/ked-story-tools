using System.Text.Json;
using Ked.Presentation.Core;
using St.Authoring.Composing;
using St.Authoring.Editing;
using St.Authoring.Scripts;

namespace St.Cli;

public static partial class StCli
{
    private static int Upgrade(Arguments parsed, StageCommandSpecTable specs, TextWriter stdout, TextWriter stderr)
    {
        parsed.Expect(1, "st upgrade <폴더|파일> [--dry-run] [--json]");
        string root = Path.GetFullPath(parsed.Positional[0]);
        List<(ScriptFile File, string Text)> pending = [];
        List<(string Path, LegacyItem Item)> found = [];
        List<string> errors = [];
        List<string> written = [];
        bool composed = false;

        try
        {
            // 모두 검증한 뒤에야 첫 파일을 쓴다. EditSession.Open은 여는 순간 합치므로 미리 보기에서 호출하지 않는다.
            foreach (string path in ScriptSet.Open(root).Paths)
            {
                ScriptFile file = ScriptFile.Load(path);
                var items = LegacyNotation.Scan(YarnLineReader.ReadFile(file.Text, path, specs));
                found.AddRange(items.Select(i => (path, i)));
                LineEdit[] edits = LegacyNotation.Edits(items);
                if (edits.Length == 0) continue;
                EditOutcome result = LineEditor.ApplyAll(file.Text, edits, specs);
                if (result.Ok) pending.Add((file, result.Text));
                else errors.Add($"{path} — {result.Error}");
            }

            ComposeSettings? layers = Directory.Exists(root) ? ComposeSettings.Load(root) : null;
            // 잘못된 짝이나 게임 파일의 외부 수정을 쓰기 전에 알린다.
            if (errors.Count == 0 && pending.Count > 0 && layers is not null)
                CheckCompose(ComposeFolder.Run(root, layers, dryRun: true, specs: specs));

            if (errors.Count == 0 && !parsed.DryRun)
            {
                foreach (var (file, text) in pending)
                {
                    ScriptFile disk = ScriptFile.Load(file.Path);
                    if (disk.Text != file.Text || disk.HasBom != file.HasBom)
                        throw new IOException($"{file.Path} — 검사 중 파일이 바뀌어 멈췄다");
                    file.Save(text);
                    written.Add(file.Path);
                }

                if (written.Count > 0 && layers is not null)
                {
                    CheckCompose(ComposeFolder.Run(root, layers, specs: specs));
                    composed = errors.Count == 0;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            errors.Add(ex.Message);
        }

        if (parsed.Json)
        {
            stdout.WriteLine(JsonSerializer.Serialize(new
            {
                ok = errors.Count == 0, dryRun = parsed.DryRun, written, composed, errors,
                items = found.Select(pair => new
                {
                    path = pair.Path, line = pair.Item.LineId, anchor = pair.Item.Anchor, row = pair.Item.Row,
                    before = pair.Item.Before, after = pair.Item.After, review = pair.Item.Review,
                }),
            }, Output));
        }
        else
        {
            foreach (var (path, item) in found)
            {
                stdout.WriteLine($"{path} ({item.Row}행) {item.LineId}/{item.Anchor}  {item.Before} → {item.After ?? "유지"}");
                if (item.Review != null) stdout.WriteLine($"  손으로 볼 것 — {item.Review}");
            }
            stdout.WriteLine($"옛 표기 {found.Count}곳 · 손으로 볼 것 {found.Count(p => p.Item.Review != null)}곳 · 쓴 파일 {written.Count}개"
                + (parsed.DryRun ? " (dry-run)" : composed ? " · 합치기 완료" : ""));
            if (errors.Count > 0)
                foreach (string path in written) stdout.WriteLine($"이미 쓴 파일 — {path}");
        }
        foreach (string error in errors) stderr.WriteLine($"거절 — {error}");
        return errors.Count == 0 ? 0 : 1;

        void CheckCompose(ComposeOutcome outcome)
        {
            errors.AddRange(outcome.Result.Errors);
            errors.AddRange(outcome.Files.Where(f => f.Change == FileChange.Held).Select(f => $"{f.Name} — {f.Reason}"));
        }
    }
}
