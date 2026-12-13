using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using St.App.Views;
using St.Authoring.Settings;

namespace St.App.Tests;

/// <summary>
/// 가운데 아래에 고정된 타임라인(docs/PLAN.md §2.18 — 세로형 연출 편집기 1단계) — 대사를 굴려도 시간축이 남고,
/// 컨트롤과 입력의 이음은 창마다 한 번이며, 높이와 접힘을 기억한다.
/// </summary>
public class TimelineDockTests
{
    // 지어낸 대본 — t1은 커맨드가 많아 대사 칸이 길고, motion이 있다. t2는 다른 줄.
    private const string Script =
        "title: T\n---\n" +
        "<<at in fade_out s1 15fr>>\n<<at in pause 15fr>>\n<<at in face s2 05>>\n<<gap in 1s>>\n" +
        "<<at start right s1 1u 30fr>>\n<<at start fade_in s1 15fr>>\n<<at start shot_zoom 1.2 0.4s>>\n" +
        "<<at a face_swap s2 03>>\n<<at a motion s2 hop>>\n<<at a emoji s2 star>>\n<<at b face s1 04>>\n<<at b emoji s1 sweat>>\n" +
        "가: [beat=in/]하나 둘 셋 넷 [beat=a/]다섯 여섯 [beat=b/]일곱 여덟 아홉 열 열하나 열둘 #line:t1\n\n" +
        "<<at start face s1 3>>\n나: 다른 줄 #line:t2\n===\n";

    private const string Motions = """
        { "schema": "motions/2", "motions": [ { "name": "hop", "rig": "character", "duration": 0.5, "end": "restore", "channels": [
          { "node": "CharacterPortrait_Track_Move", "kind": "position",
            "x": [ { "t": 0, "v": 0, "inTangent": 0, "outTangent": 40 }, { "t": 0.5, "v": 12, "inTangent": 0, "outTangent": 0 } ],
            "y": [ { "t": 0, "v": 0, "inTangent": 0, "outTangent": 0 }, { "t": 0.25, "v": 60, "inTangent": 0, "outTangent": 0 }, { "t": 0.5, "v": 0, "inTangent": 0, "outTangent": 0 } ] } ] } ] }
        """;

    private static (MainWindow Window, string Path, string Settings) Open(string? settings = null)
    {
        string dir = Directory.CreateTempSubdirectory("st-dock-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);
        File.WriteAllText(Path.Combine(dir, "motions.json"), Motions);

        settings ??= Path.Combine(Directory.CreateTempSubdirectory("st-dock-set-").FullName, "settings.json");
        MainWindow window = new(settings) { Width = 1600, Height = 700 };
        window.Show();
        window.OpenPath(dir);
        window.SelectLine("t1");
        Settle(window);
        return (window, path, settings);
    }

    // 자리를 잡고 한 장을 그린다 — 헤드리스는 그려야 누른 자리를 찾는다.
    private static void Settle(MainWindow window)
    {
        window.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.UpdateLayout();
    }

    private static Point InWindow(MainWindow window, Visual visual, Point point) => visual.TranslatePoint(point, window)!.Value;

    private static void Drag(MainWindow window, Point from, Point to)
    {
        window.MouseDown(from, MouseButton.Left);

        for (int i = 1; i <= 8; i++)
        {
            window.MouseMove(new Point(from.X + (to.X - from.X) * i / 8, from.Y + (to.Y - from.Y) * i / 8));
        }

        window.MouseUp(to, MouseButton.Left);
        Settle(window);
    }

    [Fact]
    public void 대사_칸을_끝까지_굴려도_타임라인은_제자리에_있다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open();
            ScrollViewer scroll = window.LineScroll;

            // 대사 칸이 굴릴 만큼 길어야 이 시험이 뜻이 있다 — 상세 목록을 편다(§2.22 ⑤ — 처음은 접혀 있다).
            window.SetStepListOpen(true);
            Settle(window);
            Assert.True(scroll.Extent.Height > scroll.Viewport.Height + 20, $"대사 칸이 짧다 — {scroll.Extent.Height} / {scroll.Viewport.Height}");
            Point before = InWindow(window, window.TimelineHost, default);

            scroll.Offset = new Vector(0, scroll.Extent.Height);
            Settle(window);

            Assert.True(scroll.Offset.Y > 0);
            Assert.Equal(before, InWindow(window, window.TimelineHost, default));
            Assert.Equal(MainWindow.DefaultTimelineHeight, window.TimelineShownHeight, 0);
            RenderShots.Save(window, "t1-dock-scrolled");
            window.Close();
        });
    }

    [Fact]
    public void 고르기를_스무_번_바꿔도_막대를_한_번_끌면_파일에_한_번_쓰고_되돌리기도_한_번이다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _) = Open();
            Control host = window.TimelineHost;
            Control parent = (Control)host.Parent!;

            for (int i = 0; i < 20; i++)
            {
                Assert.True(window.SelectLine(i % 2 == 0 ? "t2" : "t1"));
                window.SelectCommand(i % 3 == 0 ? "t1/start/camera/0" : "t1/a/expression/0");
            }

            // 줄을 바꾸고 커맨드를 골라도 타임라인은 다른 부모로 옮겨 붙지 않는다.
            Assert.Same(parent, host.Parent);
            Assert.Equal("line:t1", window.ShownOutline!.Line.LineId);
            Settle(window);

            string original = File.ReadAllText(path);
            int revision = window.EditRevision;
            int calls = window.TimelineEditCalls;
            Rect bar = window.BarRectOf("t1/start/camera/0")!.Value;
            Point from = InWindow(window, window.TimelineCanvas, bar.Center);

            Drag(window, from, from + new Point(60, 0));

            Assert.Equal(calls + 1, window.TimelineEditCalls);
            Assert.Equal(revision + 1, window.EditRevision);
            Assert.NotEqual(original, File.ReadAllText(path));

            Assert.True(window.PressKey(Key.Z, KeyModifiers.Control));
            Assert.Equal(original, File.ReadAllText(path));
            Assert.False(window.PressKey(Key.Z, KeyModifiers.Control));
            window.Close();
        });
    }

    [Fact]
    public void 고른_줄이_없어지면_막대와_커브와_모션이_함께_비워진다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _) = Open();
            Assert.True(window.SelectCommand("t1/a/acting/0"));
            Assert.Equal("hop", window.ShownMotion!.Clip.Name);
            Assert.Contains("hop", window.MotionCaptionText);

            // 빈 에피소드를 열면 이전 줄의 커브가 남지 않는다.
            File.WriteAllText(path, "title: empty\n---\n===\n");
            window.OpenPath(Path.GetDirectoryName(path)!);

            Assert.Null(window.ShownOutline);
            Assert.Null(window.ShownTimeline);
            Assert.Null(window.ShownMotion);
            Assert.Null(window.MotionCaptionText);
            Assert.Null(window.BarRectOf("t1/start/camera/0"));
            Assert.Null(window.DragBar("t1/start/camera/0", 0.5f));
            Assert.False(window.TimelineCanvas.IsHitTestVisible);
            RenderShots.Save(window, "t1-dock-empty");

            File.WriteAllText(path, Script);
            window.OpenPath(Path.GetDirectoryName(path)!);
            Assert.Equal("t1", window.SelectedLine!.Id);
            Assert.NotNull(window.ShownTimeline);
            window.Close();
        });
    }

    [Fact]
    public void 높이와_접힘을_기억하고_접은_채로_닫아도_펼친_높이를_잃지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, string settings) = Open();
            Assert.Equal(MainWindow.DefaultTimelineHeight, window.TimelineHeight);

            window.SetTimelineHeight(300);
            Settle(window);
            Assert.Equal(300, window.TimelineShownHeight, 0);

            // 접으면 머리만 남고 가름대가 숨는다.
            window.SetTimelineCollapsed(true);
            Settle(window);
            Assert.True(window.TimelineShownHeight < 60, $"접은 높이 {window.TimelineShownHeight}");
            Assert.False(window.TimelineSplitter.IsVisible);
            Assert.False(window.TimelineHost.IsVisible);
            RenderShots.Save(window, "t1-dock-collapsed");
            window.Close();

            WindowLayout layout = ToolSettings.Load(settings).Window!;
            Assert.True(layout.TimelineCollapsed);
            Assert.Equal(300, layout.TimelineHeight);

            (MainWindow again, _, _) = Open(settings);
            Assert.True(again.TimelineCollapsed);
            again.SetTimelineCollapsed(false);
            Settle(again);
            Assert.True(again.TimelineSplitter.IsVisible);
            Assert.Equal(300, again.TimelineShownHeight, 0);
            again.Close();
        });
    }

    [Fact]
    public void 옛_설정에는_높이가_없어도_열리고_창이_낮으면_대사_칸의_최소를_남긴다()
    {
        HeadlessUi.Run(() =>
        {
            // 높이 · 접힘의 키가 없는 옛 설정.
            string settings = Path.Combine(Directory.CreateTempSubdirectory("st-dock-old-").FullName, "settings.json");
            File.WriteAllText(settings, """{ "window": { "width": 1600, "height": 700, "left": 380, "right": 340, "catalog": 280 } }""");

            (MainWindow window, _, _) = Open(settings);
            Assert.False(window.TimelineCollapsed);
            Assert.Equal(MainWindow.DefaultTimelineHeight, window.TimelineHeight);

            // 아주 높게 정해도 위의 대사 칸이 최소 높이를 지킨다 — 기억한 높이는 그대로다.
            window.SetTimelineHeight(5000);
            Settle(window);
            Assert.Equal(5000, window.TimelineHeight);
            Assert.True(window.LineScroll.Bounds.Height >= MainWindow.ScriptMin - 0.5, $"대사 칸 {window.LineScroll.Bounds.Height}");
            window.Close();
        });
    }

    [Fact]
    public void 가름대를_끌면_높이가_바뀌고_놓은_높이를_기억한다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open();
            GridSplitter splitter = window.TimelineSplitter;
            Point from = InWindow(window, splitter, new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2));

            // 위로 80 끌면 타임라인이 80 높아진다.
            Drag(window, from, from - new Point(0, 80));
            Assert.Equal(MainWindow.DefaultTimelineHeight + 80, window.TimelineHeight, 0);
            Assert.Equal(MainWindow.DefaultTimelineHeight + 80, window.TimelineShownHeight, 0);

            // 아래로 끝까지 끌어도 최소 높이에서 멈춘다.
            from = InWindow(window, splitter, new Point(splitter.Bounds.Width / 2, splitter.Bounds.Height / 2));
            Drag(window, from, from + new Point(0, 2000));
            Assert.Equal(MainWindow.TimelineMin, window.TimelineShownHeight, 0);
            window.Close();
        });
    }

    [Fact]
    public void 고르기_전에도_시작이_보이고_커맨드가_있는_앵커의_글자색은_비지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open();
            window.Width = 420;
            Settle(window);
            ComboBox picker = window.GetVisualDescendants().OfType<ComboBox>()
                .Single(c => c.ItemsSource is IReadOnlyList<MainWindow.AnchorChoice>);
            Assert.Null(window.PickedAnchor);
            Assert.Equal("시작", picker.PlaceholderText);
            Assert.Equal("열리기 전", window.TimelineAnchorChoices.First().Label);
            Assert.Equal("끝", window.TimelineAnchorChoices.Last().Label);
            RenderShots.Save(window, "focus-anchor");
            foreach (var choice in window.TimelineAnchorChoices)
            {
                var label = Assert.IsType<TextBlock>(picker.ItemTemplate!.Build(choice));
                Assert.Equal(choice.Label, label.Text);
                Assert.Same(choice.Empty ? Palette.Faint : Palette.Strong, label.Foreground);
            }
            Assert.True(window.ChooseTimelineAnchor("시작"));
            Assert.Equal("start", window.PickedAnchor);
            window.Close();
        });
    }
}
