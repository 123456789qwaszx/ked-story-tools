using Ked.Presentation.Core;
using St.Authoring.Composing;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.Authoring.Tests;

public sealed class SceneSlotTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("st-object-").FullName;
    public void Dispose() => Directory.Delete(_root, true);

    [Theory]
    [InlineData("안녕하세요.", 5)]
    [InlineData("서하: 안녕[beat=in/]하세요.", 3)]
    [InlineData("서하: [beat=pre/]안녕하세요.", 8)]
    public void PrepareAndUndo(string dialogue, int count)
    {
        string path = Path.Combine(_root, "test.yarn");
        string text = $"title: A\n---\n{dialogue} #line:a\n===\n";
        File.WriteAllText(path, text);
        var session = EditSession.Open(_root);
        LibraryLine First() => session.Library.StoryLines.First().Line;
        Assert.Equal(SlotDecision.NoChange, session.PlanSlots(First(), 0).Decision);
        var plan = session.PlanSlots(First(), count);
        Assert.Equal(SlotDecision.ManualOnly, plan.Decision);
        Assert.Equal(text, File.ReadAllText(path));
        Assert.False(session.CanUndo);
        var result = session.FillSlots(First(), count);
        Assert.True(result.Changed, result.Error);
        var step = First().Read.Steps.First();
        Assert.Equal(LineAnchorKind.Pre, step.Kind);
        Assert.Equal(plan.Add, step.Commands.Select(c => c.Args.Single()));
        Assert.Equal(SlotDecision.NoChange, session.PlanSlots(First(), count).Decision);
        Assert.True(session.Undo());
        Assert.Equal(text, File.ReadAllText(path));
        Assert.True(session.Redo());
        Assert.Equal(count, session.PlanSlots(First(), 1).Existing.Count);
    }

    [Fact]
    public void ReserveLaterKeysAndInsertBeforePause()
    {
        string path = Path.Combine(_root, "test.yarn");
        File.WriteAllText(path, """
            title: A
            ---
            <<at pre pause 1s>>
            <<at pre slot a>>
            <<at pre slot b>>
            A: [beat=pre/]안녕하세요. #line:a
            <<at start slot s1>>
            <<at start slot s2 card>>
            둘 #line:b
            ===
            """);
        var session = EditSession.Open(_root);
        var line = session.Library.StoryLines.Last().Line;
        var plan = session.PlanSlots(line, 5);
        Assert.Equal(["s3", "s4", "s5"], plan.Add);
        Assert.Equal(2, plan.Conflicts.Count);
        var edit = session.FillSlots(line, 5);
        Assert.True(edit.Changed, edit.Error);
        var updated = File.ReadAllText(path);
        Assert.True(updated.IndexOf("slot s5", StringComparison.Ordinal) < updated.IndexOf("pause", StringComparison.Ordinal));
    }

    [Fact]
    public void LiveExportSeedsOnlyNewSceneOnce()
    {
        var dialogue = Directory.CreateDirectory(Path.Combine(_root, "exported", "yarn")).FullName;
        var staging = Directory.CreateDirectory(Path.Combine(_root, "staging")).FullName;
        Directory.CreateDirectory(Path.Combine(_root, "game"));
        new ComposeSettings("../exported/yarn", "../game").Save(staging);
        File.WriteAllText(Path.Combine(dialogue, "a.yarn"), "title: A\n---\n기존 #line:a\n===\n");
        var session = EditSession.Open(staging);
        session.NewSceneSlots = 5;
        File.WriteAllText(Path.Combine(_root, "exported", "next.progression.json"),
            """{"ChapterId":"new","StartEpisodeId":"B","Nodes":[{"EpisodeId":"B","SceneId":"room","DialogueEntryId":"B","NextOptions":[]}]}""");
        File.WriteAllText(Path.Combine(dialogue, "b.yarn"), "title: B\n---\n신규 #line:b\n===\n");
        Assert.True(session.Refresh());
        string Read(string folder) => File.ReadAllText(Path.Combine(_root, folder, "b.yarn"));
        Assert.True(Read("staging").Contains("slot s5", StringComparison.Ordinal), session.SlotNotice ?? session.ComposeProblem ?? Read("staging"));
        Assert.Contains("slot s5", Read("game"));
        Assert.DoesNotContain("slot", File.ReadAllText(Path.Combine(staging, "a.yarn")));
        Assert.DoesNotContain("slot", Read(dialogue));
        Assert.True(session.Undo());
        Assert.DoesNotContain("slot", Read("game"));
        session.Refresh();
        Assert.DoesNotContain("slot", Read("staging"));
        Assert.True(session.Redo());
        Assert.Contains("slot s5", Read("game"));
    }

    [Fact]
    public void MultipleEntriesAndLoopsAreBlocked()
    {
        StoryEpisode a = new("a", "a", "a", []) { Next = ["b", "c"] };
        StoryEpisode b = new("b", "b", "b", []) { Next = ["c"] };
        StoryEpisode c = new("c", "c", "c", []);
        StoryScene scene = new("s", "s", [b, c]);
        StoryChapter chapter = new("ch", "ch", [new("a", "a", [a]), scene]) { StartEpisodeId = "a" };
        Assert.NotNull(new SceneEntry(chapter, scene).Problem);
        var loop = new StoryScene("s", "s", [b, c with { Next = ["b"] }]);
        Assert.NotNull(new SceneEntry(new("ch", "ch", [loop]) { StartEpisodeId = "b" }, loop).Problem);
        var graph = new SceneEntry(new("ch", "ch", [scene]) { StartEpisodeId = "b" }, scene);
        Assert.Equal([b, c], graph.PathTo(c));
    }

    [Fact]
    public void CastRestoresPlacementAndActingButKeepsCompositionAndSlotRotation()
    {
        var file = YarnLineReader.ReadFile("""
            title: T
            ---
            <<at start slot a>>
            <<at start cast a maru>>
            <<at start place a 2u 1u>>
            <<at start left a 1u>>
            <<at start focus_move a -3u 0u>>
            <<at start focus_scale a 1.1>>
            <<at start rotate_by a 12>>
            <<at start char_rotate_to a 15>>
            <<at start char_scale_to a 1.2>>
            <<at start char_move_to a 1u 2u>>
            <<at start char_move_to a 2u -1u>>
            첫 줄 #line:a
            <<at start cast a dain>>
            다음 #line:b
            <<at start focus_reset a>>
            끝 #line:c
            ===
            """);
        var history = new StageHistory(file);
        string Value(int line, string key) => history.After(file.Lines[line]).Single().Find(key)!.Value;
        Assert.Equal("X 3u  Y 2u", Value(0, "연기 이동"));
        Assert.Equal("15°", Value(0, "연기 회전"));
        Assert.Equal("120%", Value(0, "연기 배율"));
        Assert.Equal("X 0u  Y 0u", Value(1, "연기 이동"));
        Assert.Equal("X 0u  Y 0u", Value(1, "기본 위치"));
        Assert.Equal("X 0u  Y 0u", Value(1, "누적 이동"));
        Assert.Equal("0°", Value(1, "연기 회전"));
        Assert.Equal("100%", Value(1, "연기 배율"));
        Assert.Equal("12°", Value(1, "누적 회전"));
        Assert.Equal("110%", Value(1, "크기"));
        Assert.Equal("X -3u  Y 0u", Value(1, "포커스 위치"));
        Assert.Equal("100%", Value(2, "크기"));
        Assert.Equal("X 0u  Y 0u", Value(2, "포커스 위치"));
    }

    [Fact]
    public void PresetStrengthIsAppliedToEachChannel()
    {
        var presets = Directory.CreateDirectory(Path.Combine(_root, "ExportedTuning", "presets"));
        File.WriteAllText(Path.Combine(presets.FullName, "visual-focus.json"),
            """{"MonoBehaviour":{"entries":[{"key":"soft","blur":0.5,"innerRim":0.2,"outerRim":0}]}}""");
        var file = YarnLineReader.ReadFile("title: T\n---\n<<at start slot a>>\n<<at start char_visual a soft 0.5>>\n말 #line:a\n===");
        var history = new StageHistory(file.Lines, presets: VisualPreset.Load(_root));
        var row = history.After(file.Lines.Single()).Single();
        Assert.Equal("25%", row.Find("블러")!.Value);
        Assert.Equal("10%", row.Find("내부 림")!.Value);
        Assert.Equal("꺼짐", row.Find("외부 림")!.Value);
    }

    [Fact]
    public void VisualAndFocusFollowTheSlotInstance()
    {
        var file = YarnLineReader.ReadFile("""
            title: A
            ---
            <<at start slot x>>
            <<at start cast x maru a 01>>
            <<at start place x 1u 2u>>
            <<at start focus_move x 3u 4u>>
            <<at start char_visual_defocus x 0.5>>
            <<at start mirror x left>>
            <<at end slot x>>
            하나 #line:a
            ===
            """);
        var line = file.Lines.Single();
        var history = new StageHistory(file);
        var first = history.Through(line, history.Moments(line)[5]).After.Single();
        Assert.Equal("왼쪽", first.Find("방향")!.Value);
        Assert.Equal("defocus × 0.5", first.Find("비주얼")!.Value);
        Assert.Equal("프리셋 확인 필요", first.Find("블러")!.Value);
        Assert.Equal("X 1u  Y 2u", first.Find("기본 위치")!.Value);
        Assert.Equal("X 3u  Y 4u", first.Find("포커스 위치")!.Value);
        var last = history.After(line).Single();
        Assert.NotSame(first.Declaration, last.Declaration);
        Assert.Equal("없음", last.Find("비주얼")!.Value);
    }
}
