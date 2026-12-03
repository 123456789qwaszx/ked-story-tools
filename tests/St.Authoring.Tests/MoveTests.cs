using Ked.Presentation.Core;
using St.Authoring.Editing;

namespace St.Authoring.Tests;

/// <summary>앵커 옮기기(K12 N-3 — docs/PLAN.md §2.9 N5) — 빼고 그 앵커의 맨 뒤에 더한다. 출처와 접힘이 따라간다.</summary>
public class MoveTests
{
    private const string Script =
        "title: A\n---\n" +
        "<<at start face s1 05>>\n" +                              // 3 — start/expression/0
        "<<at start left s1 1u 0fr>> // card:E04 fold\n" +          // 4 — start/placement/0
        "<<at in motion s1 g01_hop>>\n" +                           // 5 — in/acting/0
        "가: 하나 [beat=in/]둘 #line:t1\n===\n";

    private static CommandAddress At(string anchor, CommandKind kind, int index) => new(YarnLineReader.NormalizeLineId("t1"), anchor, kind, index);

    private static LineRead Read(string text) => YarnLineReader.ReadFile(text, "a.yarn", StageCommandSpecTable.Default).Lines[0];

    private static string Move(string text, string anchor, params CommandAddress[] picked)
    {
        IReadOnlyList<LineEdit> edits = CommandClips.Move(text, Read(text), picked.ToHashSet(), anchor);
        EditOutcome outcome = LineEditor.ApplyAll(text, edits);
        Assert.True(outcome.Ok, outcome.Error);
        return outcome.Text;
    }

    [Fact]
    public void 다른_앵커의_맨_뒤로_옮긴다()
    {
        string after = Move(Script, "in", At("start", CommandKind.Expression, 0));

        Assert.Equal(
            "title: A\n---\n<<at start left s1 1u 0fr>> // card:E04 fold\n<<at in motion s1 g01_hop>>\n<<at in face s1 05>>\n가: 하나 [beat=in/]둘 #line:t1\n===\n",
            after);
    }

    [Fact]
    public void 카드의_출처와_접힘이_따라간다()
    {
        string after = Move(Script, "in", At("start", CommandKind.Placement, 0));

        Assert.Contains("<<at in left s1 1u 0fr>> // card:E04 fold\n", after);
        Assert.DoesNotContain("<<at start left", after);
    }

    [Fact]
    public void 여럿을_줄에_쓴_차례로_옮긴다()
    {
        string after = Move(Script, "end", At("start", CommandKind.Placement, 0), At("in", CommandKind.Acting, 0), At("start", CommandKind.Expression, 0));

        Assert.Contains(
            "<<at end face s1 05>>\n<<at end left s1 1u 0fr>> // card:E04 fold\n<<at end motion s1 g01_hop>>\n",
            after);
    }

    [Fact]
    public void 이미_그_앵커에_있으면_옮길_것이_없다()
    {
        Assert.Empty(CommandClips.Move(Script, Read(Script), new HashSet<CommandAddress> { At("start", CommandKind.Expression, 0) }, "start"));
    }
}
