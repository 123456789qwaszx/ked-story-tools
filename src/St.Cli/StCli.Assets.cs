using System.Text.Json;
using Ked.Presentation.Core;
using St.Authoring.Reading;

namespace St.Cli;

public static partial class StCli
{
    // ── 재료의 목록 (docs/PLAN.md §2.14 — ked-scene-assets M1b) ──────────────

    private const string AssetsUsage = "st assets <프로젝트 루트>";

    // 플레이어가 트는 대본(game/script/*.yarn)이 부르는 재료 — Story Assets가 --json --utf8로 받아 폴더와 맞대 본다.
    // 출력의 꼴(ScriptAssets.Format)은 그 툴과의 약속이다 — 칸을 바꾸면 꼴의 수를 올린다.
    private static int Assets(Arguments parsed, StageCommandSpecTable specs, TextWriter stdout, TextWriter stderr)
    {
        parsed.Expect(1, AssetsUsage);
        string path = Path.GetFullPath(parsed.Positional[0]);

        AssetUses read;
        try { read = ScriptAssets.Read(path, specs); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            string why = ex.Message;

            if (parsed.Json)
            {
                stdout.WriteLine(JsonSerializer.Serialize(new { format = ScriptAssets.Format, ok = false, message = why }, Output));
            }

            stderr.WriteLine($"거절: {why}");
            return 1;
        }

        if (parsed.Json)
        {
            stdout.WriteLine(JsonSerializer.Serialize(
                new
                {
                    format = ScriptAssets.Format,
                    ok = true,
                    project = read.Project,
                    uses = read.Uses.Select(UseJson).ToList(),
                    problems = read.Problems.Select(p => new { file = p.File, why = p.Why }).ToList(),
                },
                Output));
            return 0;
        }

        WriteAssetsTable(stdout, read);
        return 0;
    }

    // 표정 · 포즈에만 붙는 칸(character · pose)은 알 때만 적는다 — 나머지 칸은 null이어도 적는다(line · scene).
    private static Dictionary<string, string?> UseJson(AssetUse use)
    {
        Dictionary<string, string?> json = new()
        {
            ["catalog"] = use.Catalog,
            ["name"] = use.Name,
            ["scene"] = use.Scene,
            ["file"] = use.File,
            ["line"] = use.Line,
            ["command"] = use.Command,
        };

        if (use.Character is not null)
        {
            json["character"] = use.Character;
        }

        if (use.Pose is not null)
        {
            json["pose"] = use.Pose;
        }

        return json;
    }

    private static void WriteAssetsTable(TextWriter stdout, AssetUses read)
    {
        stdout.WriteLine($"# {read.Project} — 대본 {read.Scripts}개 · 부르는 재료 {read.Uses.Count}곳");

        if (read.Uses.Count > 0)
        {
            List<string[]> rows = [["종류", "이름", "장면", "줄", "커맨드"]];

            foreach (AssetUse use in read.Uses)
            {
                string name = use.Character is null ? use.Name : $"{use.Name} ({use.Character}{(use.Pose is null ? string.Empty : " · " + use.Pose)})";
                rows.Add([use.Catalog, name, use.Scene ?? "-", use.Line ?? $"({use.File})", use.Command]);
            }

            int[] widths = Enumerable.Range(0, rows[0].Length).Select(c => rows.Max(r => r[c].Length)).ToArray();

            foreach (string[] row in rows)
            {
                stdout.WriteLine("  " + string.Join("  ", row.Select((cell, c) => cell.PadRight(widths[c]))).TrimEnd());
            }
        }

        foreach (AssetUseProblem problem in read.Problems)
        {
            stdout.WriteLine($"  읽지 못했다: {problem.File} — {problem.Why}");
        }
    }
}
