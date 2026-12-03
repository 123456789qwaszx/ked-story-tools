using Ked.Presentation.Core;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.Authoring.Tests;

/// <summary>접어 두기(K12 N-1 — docs/PLAN.md §2.9) — 줄 끝의 표지 · 조작 SetFold · 펴 보일 꼴의 접힘.</summary>
public class FoldTests
{
    // 지어낸 대본 — 세우기 둘, 카드에서 온 것 둘, 사람의 주석이 있는 것 하나.
    private const string Script =
        "title: A\n---\n" +
        "<<at start slot s1>>\n" +                                       // 3 — setup/0
        "<<at start cast s1 nazuna>> // open\n" +                         // 4 — setup/1 (꺼내 둠)
        "<<at start left s1 3.27u 0fr>> // card:E04\n" +                  // 5 — placement/0
        "<<at start fade_in s1 0.6s>> // card:E04 fold\n" +               // 6 — placement/1 (카드 · 접어 둠)
        "<<at start face s1 05>> // 웃는 얼굴\n" +                         // 7 — expression/0
        "가: 하나 #line:t1\n===\n";

    private static readonly IReadOnlySet<CommandKind> Director = CommandKinds.All.Where(CommandKinds.IsDirectorKind).ToHashSet();

    private static CommandAddress At(CommandKind kind, int index) => new(YarnLineReader.NormalizeLineId("t1"), "start", kind, index);

    private static LineRead Read(string text) => YarnLineReader.ReadFile(text, "a.yarn", StageCommandSpecTable.Default).Lines[0];

    private static string Apply(string text, LineEdit edit)
    {
        EditOutcome outcome = LineEditor.Apply(text, edit);
        Assert.True(outcome.Ok, outcome.Error);
        return outcome.Text;
    }

    // ── 줄 끝의 표지 ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("<<at start slot s1>>", null, FoldMark.None)]
    [InlineData("<<at start slot s1>> // fold", null, FoldMark.Fold)]
    [InlineData("<<at start slot s1>> // open\r\n", null, FoldMark.Open)]
    [InlineData("<<at start slot s1>> // card:E04", "E04", FoldMark.None)]
    [InlineData("<<at start slot s1>> // card:F02#2 fold", "F02#2", FoldMark.Fold)]
    [InlineData("<<at start slot s1>> // fold card:F02#2", "F02#2", FoldMark.Fold)]
    [InlineData("<<at start slot s1>> // 볼 것 fold", null, FoldMark.None)]
    [InlineData("<<at start slot s1>> // 웃는 얼굴 // fold", null, FoldMark.Fold)]
    public void 표지만으로_된_주석을_읽는다(string raw, string? card, FoldMark mark)
    {
        Assert.Equal((card, mark), LineTags.Read(raw));
    }

    [Fact]
    public void 표지를_갈아_쓰면_출처가_먼저이고_사람의_글은_그대로다()
    {
        Assert.Equal("<<at start slot s1>> // fold\n", LineTags.With("<<at start slot s1>>\n", null, FoldMark.Fold));
        Assert.Equal("<<at start slot s1>> // card:E04 fold", LineTags.With("<<at start slot s1>> // card:E04", "E04", FoldMark.Fold));
        Assert.Equal("<<at start slot s1>> // card:E04", LineTags.With("<<at start slot s1>> // card:E04 fold", "E04", FoldMark.None));
        Assert.Equal("  <<at start slot s1>>\r\n", LineTags.With("  <<at start slot s1>> // open\r\n", null, FoldMark.None));
        Assert.Equal("<<at start face s1 05>> // 웃는 얼굴 // fold", LineTags.With("<<at start face s1 05>> // 웃는 얼굴", null, FoldMark.Fold));
    }

    // ── 조작 ────────────────────────────────────────────────────────────────

    [Fact]
    public void 접으면_그_줄_끝에만_표시가_붙는다()
    {
        string after = Apply(Script, new SetFold(At(CommandKind.Expression, 0), FoldMark.Fold));

        Assert.Equal(Script.Replace("<<at start face s1 05>> // 웃는 얼굴\n", "<<at start face s1 05>> // 웃는 얼굴 // fold\n"), after);

        // 꺼내면 걷힌다 — 받은 글로 돌아온다.
        Assert.Equal(Script, Apply(after, new SetFold(At(CommandKind.Expression, 0), FoldMark.None)));
    }

    [Fact]
    public void 카드의_출처와_함께_선다()
    {
        string folded = Apply(Script, new SetFold(At(CommandKind.Placement, 0), FoldMark.Fold));
        Assert.Contains("<<at start left s1 3.27u 0fr>> // card:E04 fold\n", folded);

        string opened = Apply(Script, new SetFold(At(CommandKind.Placement, 1), FoldMark.None));
        Assert.Contains("<<at start fade_in s1 0.6s>> // card:E04\n", opened);

        // 출처는 그대로 읽힌다 — 카드 묶음이 깨지지 않는다.
        Assert.Equal(new[] { "E04", "E04" }, LineEditor.CardTags(folded, Read(folded)).Values.ToArray());
        Assert.Equal("E04#2", LineEditor.NextCardTag(folded, Read(folded), "E04"));
    }

    [Fact]
    public void 같은_표시면_바뀌는_것이_없다()
    {
        EditOutcome outcome = LineEditor.Apply(Script, new SetFold(At(CommandKind.Placement, 1), FoldMark.Fold));

        Assert.True(outcome.Ok);
        Assert.False(outcome.Changed);
        Assert.Equal(Script, outcome.Text);
    }

    [Fact]
    public void 바꾸기는_카드의_출처만_걷고_접힘은_지킨다()
    {
        string after = Apply(Script, new ReplaceCommand(At(CommandKind.Placement, 1), "fade_out", ["s1"]));

        Assert.Contains("<<at start fade_out s1>> // fold\n", after);
    }

    [Fact]
    public void 표시를_읽는다()
    {
        Assert.Equal(
            new[] { (4, FoldMark.Open), (6, FoldMark.Fold) },
            LineEditor.FoldMarks(Script, Read(Script)).OrderBy(p => p.Key).Select(p => (p.Key, p.Value)).ToArray());
    }

    // ── 펴 보일 꼴 ──────────────────────────────────────────────────────────

    [Fact]
    public void 접힘을_켜면_세우기는_꺼낸_것만_보이고_접어_둔_것은_따로_든다()
    {
        OutlineStep start = LineOutline.Build(Script, Read(Script), Director, folding: true).Steps.Single(s => s.Anchor == "start");

        // 꺼내 둔 cast · 카드의 left · 사람의 주석이 있는 face가 보인다.
        Assert.Equal(new[] { "cast", "left", "face" }, start.Commands.Select(c => c.Name).ToArray());

        // 표시 없는 세우기(slot)와 접어 둔 fade_in은 접혀 있다. 세우기는 "보이지 않는 것"으로 세지 않는다.
        Assert.Equal(new[] { "slot", "fade_in" }, start.Folded.Select(c => c.Name).ToArray());
        Assert.DoesNotContain(CommandKind.Setup, start.Others.Keys);

        // 표시가 실린다 — 화면이 접기 · 꺼내기에 쓴다.
        Assert.Equal(FoldMark.Open, start.Commands[0].Mark);
        Assert.Equal(FoldMark.Fold, start.Folded[1].Mark);
    }

    [Fact]
    public void 종류_필터에서_끈_것은_접혀도_보이지_않는_것으로_센다()
    {
        HashSet<CommandKind> expression = [CommandKind.Expression];
        OutlineStep start = LineOutline.Build(Script, Read(Script), expression, folding: true).Steps.Single(s => s.Anchor == "start");

        Assert.Equal(new[] { "cast", "face" }, start.Commands.Select(c => c.Name).ToArray());
        Assert.Equal(new[] { "slot" }, start.Folded.Select(c => c.Name).ToArray());
        Assert.Equal(2, start.Others[CommandKind.Placement]);
    }

    [Fact]
    public void 접힘을_켜지_않으면_표시를_보지_않는다()
    {
        OutlineStep start = LineOutline.Build(Script, Read(Script), CommandKinds.All.ToHashSet()).Steps.Single(s => s.Anchor == "start");

        Assert.Equal(new[] { "slot", "cast", "left", "fade_in", "face" }, start.Commands.Select(c => c.Name).ToArray());
        Assert.Empty(start.Folded);
    }

    [Fact]
    public void 편_스텝은_접어_둔_것을_원문의_차례로_섞는다()
    {
        LineOutline outline = LineOutline.Build(Script, Read(Script), Director, folding: true);
        OutlineStep start = outline.Expand(anchor => anchor == "start").Steps.Single(s => s.Anchor == "start");

        Assert.Equal(new[] { "slot", "cast", "left", "fade_in", "face" }, start.Commands.Select(c => c.Name).ToArray());
        Assert.Equal(new[] { "slot", "fade_in" }, start.Folded.Select(c => c.Name).ToArray());

        // 펴지 않은 스텝은 그대로다.
        Assert.Equal(3, outline.Expand(_ => false).Steps.Single(s => s.Anchor == "start").Commands.Count);
    }

    [Theory]
    [InlineData(CommandKind.Setup, true, FoldMark.None)]
    [InlineData(CommandKind.Setup, false, FoldMark.Open)]
    [InlineData(CommandKind.Acting, true, FoldMark.Fold)]
    [InlineData(CommandKind.Acting, false, FoldMark.None)]
    public void 접거나_꺼낼_때_적을_표시(CommandKind kind, bool fold, FoldMark mark)
    {
        Assert.Equal(mark, LineOutline.FoldTo(kind, fold));
        Assert.Equal(fold, LineOutline.IsFolded(kind, mark));
    }
}
