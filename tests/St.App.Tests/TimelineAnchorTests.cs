using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>
/// 타임라인에서 앵커와 커맨드를 고른다(docs/PLAN.md §2.19 — 세로형 연출 편집기 2단계) — 위에서부터 눈금 · 앵커 이름 · 대사 · 트랙,
/// 이름 딱지를 누르면 그 앵커, 막대를 누르면 그 커맨드, 둘이 대사 줄 왼쪽의 앵커 고르기와 맞는다.
/// </summary>
public class TimelineAnchorTests
{
    // 지어낸 대본 — t0에서 다인(dain)을 s1에 세운다. t1: start에 표정 04, 글자 앵커 a에 05, 빈 박자 b.
    private const string Script =
        "title: T\n---\n" +
        "<<at in cast s1 dain a 03>>\n다인: 수레는 곧 옵니다. #line:t0\n\n" +
        "<<at start face s1 04>>\n<<at start shot_zoom 1.2 0.4s>>\n<<at a face s1 05>>\n" +
        "다인: 그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 [beat=b/]곧 온다고만 하세요. #line:t1\n===\n";

    private static readonly CommandKind[] Tracks = MainWindow.DirectorKinds;

    private static (MainWindow Window, string Path) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-anchor-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-anchor-set-").FullName, "settings.json")) { Width = 1600, Height = 760 };
        window.Show();
        window.OpenPath(dir);
        Assert.True(window.SelectLine("t1"));
        Settle(window);
        return (window, path);
    }

    private static void Settle(MainWindow window)
    {
        window.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.UpdateLayout();
    }

    private static Point OnCanvas(MainWindow window, Point point) => window.TimelineCanvas.TranslatePoint(point, window)!.Value;

    private static void Press(MainWindow window, Point at, double dx = 0)
    {
        window.MouseDown(at, MouseButton.Left);

        if (dx != 0)
        {
            for (int i = 1; i <= 6; i++)
            {
                window.MouseMove(new Point(at.X + dx * i / 6, at.Y));
            }
        }

        window.MouseUp(new Point(at.X + dx, at.Y), MouseButton.Left);
        Settle(window);
    }

    // ── 자리 셈 ─────────────────────────────────────────────────────────────

    private static LineTimeline Timeline(float speed = 20f)
        => LineTimeline.Build(YarnLineReader.Read(Script, "t1"), Tracks.ToHashSet(), new TypewriterPacing { UnitsPerSecond = speed }, MotionLibrary.None);

    [Fact]
    public void 위에서부터_눈금_앵커_이름_대사_트랙의_차례다()
    {
        TimelineLayout layout = new(Timeline(), Tracks, 1000);

        Rect chip = layout.AnchorChip(0);
        Assert.True(chip.Top >= TimelineLayout.RulerHeight);
        Assert.True(chip.Top >= layout.RailTop && chip.Bottom <= layout.RailTop + layout.RailHeight);
        Assert.True(layout.RailTop + layout.RailHeight <= layout.TracksTop);
        Assert.Equal(layout.TracksTop, layout.Track(Tracks[0]).Top);
        Assert.Equal(layout.Track(Tracks[^1]).Top + layout.Track(Tracks[^1]).Height + 4, layout.Height, 3);
    }

    [Fact]
    public void 이름_딱지는_누르는_곳이고_세로줄은_잡히지_않는다()
    {
        LineTimeline timeline = Timeline();
        TimelineLayout layout = new(timeline, Tracks, 1000);
        int start = timeline.Anchors.ToList().FindIndex(a => a.Name == "start");
        int a = timeline.Anchors.ToList().FindIndex(a => a.Name == "a");
        int end = timeline.Anchors.Count - 1;

        // 딱지 — 첫 앵커(start)도 고를 수 있다.
        Assert.Equal(new TimelineHit(TimelineHitKind.AnchorName, start), layout.HitTest(layout.AnchorChip(start).Center));
        Assert.Equal(new TimelineHit(TimelineHitKind.AnchorName, a), layout.HitTest(layout.AnchorChip(a).Center));

        // 세로줄 · 노란 끝줄은 잡히지 않는다 — 간격은 타임라인에서 끌지 않는다(§2.22 R1).
        Assert.Equal(TimelineHit.None, layout.HitTest(new Point(layout.X(timeline.Anchors[a].Open), layout.TracksTop - 2)));
        Assert.Equal(TimelineHit.None, layout.HitTest(new Point(layout.X(timeline.Anchors[start].Open), layout.TracksTop - 2)));

        // end의 딱지는 노란 끝줄과 겹쳐도 end를 고른다. 딱지 밖의 끝줄은 아무것도 아니다.
        Rect endChip = layout.AnchorChip(end);
        double ready = layout.X(timeline.Ready);
        Assert.Equal(TimelineHitKind.AnchorName, layout.HitTest(new Point(Math.Clamp(ready, endChip.Left + 1, endChip.Right - 1), endChip.Center.Y)).Kind);
        Assert.Equal(TimelineHit.None, layout.HitTest(new Point(ready, layout.TracksTop - 2)));
    }

    [Fact]
    public void 가까운_앵커의_이름은_줄을_나눠_서로_겹치지_않는다()
    {
        // 폭이 좁고 글이 빨리 쳐져 시작 · a · 끝의 핀이 붙는다.
        TimelineLayout layout = new(Timeline(speed: 400f), Tracks, 200);
        List<Rect> chips = [.. Enumerable.Range(0, layout.Timeline.Anchors.Count).Select(layout.AnchorChip)];

        for (int i = 0; i < chips.Count; i++)
        {
            for (int j = i + 1; j < chips.Count; j++)
            {
                Assert.False(chips[i].Intersects(chips[j]), $"{layout.Timeline.Anchors[i].Name}와 {layout.Timeline.Anchors[j].Name}가 겹친다");
            }
        }

        Assert.True(layout.AnchorRows > 1);
        Assert.True(layout.TracksTop >= layout.RailTop + layout.AnchorRows * TimelineLayout.ChipHeight);
    }

    // ── 화면 ────────────────────────────────────────────────────────────────

    [Fact]
    public void start의_표정_04와_글자_앵커의_05가_같은_트랙에_서고_점_옆에_누구와_값이_보인다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            LineTimeline timeline = window.ShownTimeline!;

            TimelineBar first = timeline.Bars.Single(b => b.Name == "face" && b.Anchor == "start");
            TimelineBar second = timeline.Bars.Single(b => b.Name == "face" && b.Anchor == "a");
            Assert.Equal(CommandKind.Expression, first.Kind);
            Assert.Equal(first.Kind, second.Kind);
            Assert.True(second.Start > first.Start);

            Rect a = window.BarRectOf(first.Address.ToString())!.Value;
            Rect b = window.BarRectOf(second.Address.ToString())!.Value;
            Assert.Equal(a.Top, b.Top, 3);

            // 길이를 모르는 점 — 점의 폭 그대로이고, 옆에 「누구 값」.
            Assert.Equal(TimelineLayout.PointWidth, a.Width, 3);
            Assert.Equal("dain 04", window.TimelineLabelOf(first.Address.ToString()));
            Assert.Equal("dain 05", window.TimelineLabelOf(second.Address.ToString()));
            RenderShots.Save(window, "t2-same-track");
            window.Close();
        });
    }

    [Fact]
    public void 커맨드를_고르면_그_앵커가_칠해지고_고르기_칸에_서며_커맨드는_고른_채다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            Assert.Null(window.TimelineAnchorChoice);

            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.Equal("a", window.TimelineAnchorChoice);
            Assert.Equal("a", window.TimelineAnchorShown);
            Assert.Equal("t1/a/expression/0", window.PickedCommand!.Value.ToString());

            // 막대를 진짜 마우스로 누른다 — start의 04로.
            Settle(window);
            Rect bar = window.BarRectOf("t1/start/expression/0")!.Value;
            Press(window, OnCanvas(window, bar.Center));

            Assert.Equal("t1/start/expression/0", window.PickedCommand!.Value.ToString());
            Assert.Equal("start", window.TimelineAnchorChoice);
            Assert.Equal("start", window.TimelineAnchorShown);
            RenderShots.Save(window, "t2-picked-command");
            window.Close();
        });
    }

    [Fact]
    public void 이름_딱지를_누르면_그_앵커를_고르고_끌어도_파일은_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            Assert.True(window.SelectCommand("t1/start/camera/0"));
            Settle(window);
            string original = File.ReadAllText(path);
            int revision = window.EditRevision;

            Rect chip = window.AnchorChipOf("a")!.Value;
            Press(window, OnCanvas(window, chip.Center));

            Assert.Null(window.PickedCommand);
            Assert.Equal("a", window.PickedAnchor);
            Assert.Equal("a", window.TimelineAnchorChoice);
            Assert.Equal("a", window.TimelineAnchorShown);

            // 딱지를 끌어도 아무것도 바뀌지 않는다.
            chip = window.AnchorChipOf("a")!.Value;
            Press(window, OnCanvas(window, chip.Center), dx: 60);

            Assert.Equal(revision, window.EditRevision);
            Assert.Equal(original, File.ReadAllText(path));
            RenderShots.Save(window, "t2-picked-anchor");
            window.Close();
        });
    }

    [Fact]
    public void 빈_앵커는_시간축에_서지_않고_고르기_칸에서_비어_있음으로_고른다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);

            Assert.Equal(new[] { "start", "a", "b", "end" }, window.TimelineAnchorChoices.Select(c => c.Name));
            MainWindow.AnchorChoice empty = window.TimelineAnchorChoices.Single(c => c.Name == "b");
            Assert.True(empty.Empty);
            Assert.Equal("b · 「곧」 앞 · 비어 있음", empty.Label);
            Assert.Equal("a · 「손님이」 앞", window.TimelineAnchorChoices.Single(c => c.Name == "a").Label);

            // b는 커맨드도 간격도 없어 시간축에 딱지가 없다 — 지어낸 시각을 그리지 않는다.
            Assert.Null(window.AnchorChipOf("b"));

            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.ChooseTimelineAnchor("b"));

            Assert.Null(window.PickedCommand);
            Assert.Equal("b", window.PickedAnchor);
            Assert.Equal("b", window.TimelineAnchorChoice);
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 타자기_속도를_바꾸면_글자_앵커의_어림이_다시_셈해지고_소속은_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            float before = window.ShownTimeline!.Anchors.Single(a => a.Name == "a").Open;
            Assert.True(window.ShownTimeline.Anchors.Single(a => a.Name == "a").Estimated);

            window.SetTypewriterSpeed(10f);

            float after = window.ShownTimeline!.Anchors.Single(a => a.Name == "a").Open;
            Assert.True(after > before, $"{before} → {after}");
            Assert.Equal("a", window.ShownTimeline.Bars.Single(b => b.Name == "face" && b.Start > 0.01f).Anchor);
            Assert.Equal("t1/a/expression/0", window.PickedCommand!.Value.ToString());
            Assert.Equal("a", window.TimelineAnchorChoice);
            window.Close();
        });
    }
}
