using Ked.Presentation.Core;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.Authoring.Tests;

public class EditSessionTests
{
    private static readonly CommandAddress FaceSwap = new("line:t1", "a", CommandKind.Expression, 0);

    private static (EditSession Session, string A, string B) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-session-").FullName;
        string a = Path.Combine(dir, "a.yarn");
        string b = Path.Combine(dir, "b.yarn");
        File.WriteAllText(a, Scripts.Sample);
        File.WriteAllText(b, "title: U\n---\n<<at start face s1 3>>\n마: 다른 파일의 줄 #line:u1\n===\n");
        return (EditSession.Open(dir), a, b);
    }

    private static LibraryLine Line(EditSession session, string id)
        => session.Library.Chapters.SelectMany(c => c.Scenes).SelectMany(s => s.Episodes).SelectMany(e => e.Lines).First(l => l.Id == id);

    [Fact]
    public void 조작마다_바로_파일에_쓰고_읽은_대본이_따라온다()
    {
        (EditSession session, string a, _) = Open();

        EditOutcome outcome = session.Apply(a, new SetValue(FaceSwap, "face", "07"));

        Assert.True(outcome.Changed);
        Assert.Contains("<<at a face_swap s2 07 13fr>>", File.ReadAllText(a));
        Assert.Equal("07", Line(session, "t1").Read.Step("a").Commands[0].Bound[1].Value);
        Assert.Equal(1, session.Revision);
    }

    [Fact]
    public void 연출을_옮기거나_빼서_비게_된_박자는_같은_덩이에서_걷히고_처음부터_빈_박자는_그대로다()
    {
        (EditSession session, string a, _) = Open();
        LibraryLine line = Line(session, "t1");

        // a의 face_swap을 start로 — a가 빈다. b는 처음부터 비어 있어 그대로다.
        IReadOnlyList<LineEdit> moved = session.RemovingEmptiedBeats(line, CommandClips.Move(line.File.Script.Text, line.Read, new HashSet<CommandAddress> { FaceSwap }, "start"));
        Assert.IsType<PlaceBeat>(moved[^1]);
        Assert.True(session.Apply(a, moved).Changed);
        Assert.Contains("가: [beat=in/]하나 둘 [beat=b/]셋 #line:t1\n", File.ReadAllText(a));
        Assert.Contains("<<at start face_swap s2 03 13fr>>", File.ReadAllText(a));

        // 되돌리기 한 칸에 둘 다 돌아온다.
        Assert.True(session.Undo());
        Assert.Equal(Scripts.Sample, File.ReadAllText(a));

        // 마지막 것을 빼도 걷힌다.
        line = Line(session, "t1");
        Assert.True(session.Apply(a, session.RemovingEmptiedBeats(line, CommandClips.Remove([FaceSwap]))).Changed);
        Assert.Contains("가: [beat=in/]하나 둘 [beat=b/]셋 #line:t1\n", File.ReadAllText(a));

        // 비지 않으면 덧붙이지 않는다.
        line = Line(session, "t1");
        IReadOnlyList<LineEdit> keep = [new SetValue(new CommandAddress("line:t1", "start", CommandKind.Expression, 0), "face", "07")];
        Assert.Same(keep, session.RemovingEmptiedBeats(line, keep));
    }

    [Fact]
    public void 되돌리기는_파일을_넘나드는_한_줄이고_파일에_쓴다()
    {
        (EditSession session, string a, string b) = Open();
        string originalB = File.ReadAllText(b);

        session.Apply(a, new SetValue(FaceSwap, "face", "07"));
        session.Apply(b, new SetGap("u1", "start", "1s"));
        session.Apply(a, new SetGap("t1", "a", "12fr"));

        Assert.True(session.Undo());
        Assert.DoesNotContain("<<gap a", File.ReadAllText(a));
        Assert.Contains("face_swap s2 07", File.ReadAllText(a));

        Assert.True(session.Undo());
        Assert.Equal(originalB, File.ReadAllText(b));

        Assert.True(session.Undo());
        Assert.Equal(Scripts.Sample, File.ReadAllText(a));
        Assert.False(session.Undo());

        Assert.True(session.Redo());
        Assert.True(session.Redo());
        Assert.Contains("<<gap start 1s>>", File.ReadAllText(b));
        Assert.True(session.CanRedo);
    }

    [Fact]
    public void 거절과_같은_값은_쓰지도_쌓지도_않는다()
    {
        (EditSession session, string a, _) = Open();

        Assert.False(session.Apply(a, new SetValue(FaceSwap, "duration", "빠르게")).Ok);
        Assert.False(session.Apply(a, new SetValue(FaceSwap, "face", "03")).Changed);

        Assert.Equal(Scripts.Sample, File.ReadAllText(a));
        Assert.False(session.CanUndo);
        Assert.Equal(0, session.Revision);
    }

    [Fact]
    public void 바깥에서_바뀐_파일은_덮어쓰지_않고_그_파일의_되돌리기를_비운다()
    {
        (EditSession session, string a, string b) = Open();
        session.Apply(a, new SetValue(FaceSwap, "face", "07"));
        session.Apply(b, new SetGap("u1", "start", "1s"));

        // 다른 도구가 a.yarn을 다시 냈다.
        string outside = Scripts.Sample.Replace("emoji s2 star", "emoji s2 heart");
        File.WriteAllText(a, outside);

        // 그 위에서 고친다 — 바깥의 고침이 남는다.
        Assert.True(session.Apply(a, new SetGap("t1", "a", "12fr")).Changed);
        string text = File.ReadAllText(a);
        Assert.Contains("emoji s2 heart", text);
        Assert.Contains("face_swap s2 03", text);

        // a의 옛 되돌리기는 사라졌고, 새 조작과 b의 것만 남는다.
        Assert.True(session.Undo());
        Assert.Equal(outside, File.ReadAllText(a));
        Assert.True(session.Undo());
        Assert.DoesNotContain("<<gap start", File.ReadAllText(b));
        Assert.False(session.Undo());
    }

    [Fact]
    public void 크기가_같은_바깥의_고침도_덮어쓰지_않는다()
    {
        (EditSession session, string a, _) = Open();
        session.Apply(a, new SetValue(FaceSwap, "face", "07"));

        // 같은 길이의 다른 글 — 때와 크기로는 가릴 수 없다.
        File.WriteAllText(a, File.ReadAllText(a).Replace("emoji s2 star", "emoji s2 moon"));

        Assert.True(session.Apply(a, new SetGap("t1", "a", "12fr")).Changed);
        Assert.Contains("emoji s2 moon", File.ReadAllText(a));
    }

    [Fact]
    public void 고친_파일만_갈아_끼우고_다른_파일의_줄은_그대로_쓴다()
    {
        (EditSession session, string a, _) = Open();
        LibraryLine other = Line(session, "u1");

        session.Apply(a, new SetValue(FaceSwap, "face", "07"));

        // 고치지 않은 파일은 다시 읽지 않는다 — 읽어 둔 줄이 그대로다.
        Assert.True(ReferenceEquals(other.Read, Line(session, "u1").Read));
        Assert.False(ReferenceEquals(Line(session, "t1").Read, other.Read));
    }

    [Fact]
    public void 다시_읽으면_바깥의_고침이_들어온다()
    {
        (EditSession session, string a, _) = Open();

        Assert.False(session.Refresh());

        File.WriteAllText(a, Scripts.Sample.Replace("emoji s2 star", "emoji s2 heart"));

        Assert.True(session.Refresh());
        Assert.Equal("heart", Line(session, "t1").Read.Step("end").Commands[0].Bound[1].Value);
        Assert.False(session.IsEdited(Line(session, "t1")));
    }

    [Fact]
    public void 고친_줄을_가려_낸다()
    {
        (EditSession session, string a, _) = Open();

        Assert.False(session.IsEdited(Line(session, "t1")));

        session.Apply(a, new SetValue(FaceSwap, "face", "07"));
        Assert.True(session.IsEdited(Line(session, "t1")));
        Assert.False(session.IsEdited(Line(session, "t3")));
        Assert.False(session.IsEdited(Line(session, "u1")));

        // 되돌리면 고친 줄이 아니다 — 처음 읽은 것과 같다.
        session.Undo();
        Assert.False(session.IsEdited(Line(session, "t1")));
    }
}
