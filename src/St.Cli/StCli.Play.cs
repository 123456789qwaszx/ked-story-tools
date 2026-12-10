using System.Text.Json;
using St.Authoring.Composing;
using St.Authoring.Playing;

namespace St.Cli;

public static partial class StCli
{
    // ── 재생 (docs/PLAN.md §2.12 P-3) ───────────────────────────────────────

    private const string PlayUsage = "st play <경로> [--line <LineId>]";

    // 화면의 「재생」과 같은 차례다(PlayerLink) — 켜져 있으면 요청 파일을 쓰고, 꺼져 있으면 켠다.
    private static int Play(Arguments parsed, TextWriter stdout, TextWriter stderr, IPlayerOutside outside)
    {
        parsed.Expect(1, PlayUsage);
        string path = Path.GetFullPath(parsed.Positional[0]);
        PlayerLink player = new(outside);
        PlayResult result;

        if (parsed.Line is { } line)
        {
            // 줄 ID는 대본의 #line: 값 그대로 보낸다 — 짧게 적은 것(ln_abc)은 line:을 붙인다.
            result = player.PlayLine(path, line.StartsWith("line:", StringComparison.Ordinal) ? line : "line:" + line);
        }
        else if (ProjectFolder.StoryOf(path) is { } story)
        {
            result = player.PlayStory(path, story.Story);
        }
        else
        {
            throw new UsageException(
                "--line <LineId>를 준다 — 이야기의 처음부터 틀려면 프로젝트 안의 연출 층 폴더(<프로젝트>/stories/<이야기>/staging)를 준다");
        }

        if (parsed.Json)
        {
            stdout.WriteLine(JsonSerializer.Serialize(
                new { ok = result.Ok, outcome = OutcomeKey(result.Outcome), message = result.Message, project = ProjectFolder.Find(path) },
                Output));
        }
        else if (result.Ok)
        {
            stdout.WriteLine(result.Message);
        }

        if (!result.Ok)
        {
            stderr.WriteLine($"거절: {result.Message}");
        }

        return result.Ok ? 0 : 1;
    }

    private static string OutcomeKey(PlayOutcome outcome) => outcome switch
    {
        PlayOutcome.Requested => "requested",
        PlayOutcome.Started => "started",
        PlayOutcome.Starting => "starting",
        PlayOutcome.NoPlayer => "noPlayer",
        PlayOutcome.NotInProject => "notInProject",
        PlayOutcome.NoTarget => "noTarget",
        _ => "failed",
    };
}
