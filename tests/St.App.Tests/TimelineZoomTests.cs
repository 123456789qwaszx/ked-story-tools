using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>
/// 타임라인의 넓히기와 간격 끌기 걷기(docs/PLAN.md §2.22 R1 · R2) — 영상 편집 툴처럼 −/＋ · 맞춤 · Ctrl+휠(마우스 자리를 기준으로) ·
/// Shift+휠과 아래 막대로 가로로, 넓힐수록 눈금이 촘촘하고 이름 칸은 제자리. 세로줄 · 노란 끝줄은 끌어도 파일이 그대로다.
/// </summary>
public class TimelineZoomTests
{
    // 지어낸 대본 — t1: start에 표정과 카메라, 글자 앵커 a에 표정.
    private const string Script =
        "title: T\n---\n" +
        "<<at in cast s1 dain a 03>>\n다인: 수레는 곧 옵니다. #line:t0\n\n" +
        "<<at start face s1 04>>\n<<at start shot_zoom 1.2 0.4s>>\n<<at a face s1 05>>\n" +
        "다인: 그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 곧 온다고만 하세요. #line:t1\n===\n";

    private static readonly CommandKind[] Tracks = MainWindow.DirectorKinds;

    private static (MainWindow Window, string Path) Open(double width = 1200)
    {
        string dir = Directory.CreateTempSubdirectory("st-zoom-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-zoom-set-").FullName, "settings.json")) { Width = width, Height = 760 };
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

    private static TimelineLayout LayoutOf(MainWindow window) => ((TimelineView)window.TimelineCanvas).Layout!;

    private static void Drag(MainWindow window, Point at, double dx)
    {
        window.MouseDown(at, MouseButton.Left);

        for (int i = 1; i <= 6; i++)
        {
            window.MouseMove(new Point(at.X + dx * i / 6, at.Y));
        }

        window.MouseUp(new Point(at.X + dx, at.Y), MouseButton.Left);
        Settle(window);
    }

    private static LineTimeline Timeline()
        => LineTimeline.Build(YarnLineReader.Read(Script, "t1"), Tracks.ToHashSet(), new TypewriterPacing { UnitsPerSecond = 20f }, MotionLibrary.None);

    // ── 자리 셈 ─────────────────────────────────────────────────────────────

    [Fact]
    public void 넓히면_배수만큼_촘촘하고_왼쪽_끝부터_보이며_자리와_시각이_서로_되돌아간다()
    {
        LineTimeline timeline = Timeline();
        TimelineLayout fit = new(timeline, Tracks, 1000);
        TimelineLayout zoomed = new(timeline, Tracks, 1000, zoom: 4, viewStart: 0.5f);

        Assert.Equal(fit.PixelsPerSecond * 4, zoomed.PixelsPerSecond, 3);
        Assert.Equal(fit.Span / 4, zoomed.VisibleSeconds, 3);

        // 이름 칸의 오른쪽 끝이 보이는 왼쪽 끝이다 — 이름 칸은 시간이 아니다.
        Assert.Equal(TimelineLayout.LabelWidth, zoomed.X(0.5f), 3);
        Assert.Equal(0.8f, zoomed.Seconds(zoomed.X(0.8f)), 3);

        // 왼쪽 끝은 보이는 자리 안으로 맞춘다 — 0보다 앞도, 끝을 넘어 비는 자리도 없다.
        Assert.Equal(0f, new TimelineLayout(timeline, Tracks, 1000, 4, -3f).ViewStart);
        TimelineLayout far = new(timeline, Tracks, 1000, 4, 99f);
        Assert.Equal(far.MaxViewStart, far.ViewStart, 3);
        Assert.Equal(far.Span, far.ViewStart + far.VisibleSeconds, 3);

        // 배수는 1 ~ 가장 큰 배수.
        Assert.Equal(1, new TimelineLayout(timeline, Tracks, 1000, 0.2).Zoom);
        Assert.Equal(TimelineLayout.MaxZoom, new TimelineLayout(timeline, Tracks, 1000, 1000).Zoom);
    }

    [Fact]
    public void Ctrl_휠의_넓히기는_마우스_아래의_시각을_제자리에_남긴다()
    {
        LineTimeline timeline = Timeline();
        TimelineLayout layout = new(timeline, Tracks, 1000, zoom: 2, viewStart: 0.3f);
        double x = 600;
        float under = layout.Seconds(x);

        (double zoom, float start) = layout.ZoomAt(5, x);
        TimelineLayout after = new(timeline, Tracks, 1000, zoom, start);

        Assert.Equal(5, zoom);
        Assert.Equal(under, after.Seconds(x), 3);

        // 줄의 처음 근처에서 좁히면 0보다 앞으로 가지 않는다.
        (double back, float origin) = after.ZoomAt(1, x);
        Assert.Equal(1, back);
        Assert.Equal(0f, origin);
    }

    [Fact]
    public void 넓힐수록_눈금의_숫자가_촘촘해져_끝내_프레임마다_선다()
    {
        Assert.Equal(300, TimelineView.RulerStep(0.1));
        Assert.Equal(15, TimelineView.RulerStep(3));
        Assert.Equal(1, TimelineView.RulerStep(50));
    }

    [Fact]
    public void 넓혀_굴리면_보이는_자리_밖의_딱지와_이름_칸_밑의_막대는_잡히지_않는다()
    {
        LineTimeline timeline = Timeline();
        int start = timeline.Anchors.ToList().FindIndex(a => a.Name == "start");
        TimelineLayout layout = new(timeline, Tracks, 1000, zoom: 8, viewStart: timeline.End * 0.8f);

        Assert.Equal(0, layout.AnchorChip(start).Width);

        // start의 막대는 이름 칸 밑(왼쪽 밖)에 숨었다 — 이름 칸을 눌러도 잡히지 않는다.
        int zoom = timeline.Bars.ToList().FindIndex(b => b.Name == "shot_zoom");
        Assert.True(layout.BarRect(zoom).Left < TimelineLayout.LabelWidth);
        Assert.Equal(TimelineHit.None, layout.HitTest(new Point(TimelineLayout.LabelWidth - 10, layout.BarRect(zoom).Center.Y)));
    }

    // ── 화면 ────────────────────────────────────────────────────────────────

    [Fact]
    public void 진짜_Ctrl_휠로_마우스_자리를_기준으로_넓히고_Shift_휠로_가로로_굴린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            Assert.Equal(1, window.TimelineZoom);
            Assert.False(window.TimelinePanShown);

            TimelineLayout before = LayoutOf(window);
            Point onCanvas = new(before.X(before.Span * 0.7f), TimelineLayout.RulerHeight + 4);
            float under = before.Seconds(onCanvas.X);

            for (int i = 0; i < 4; i++)
            {
                window.MouseWheel(OnCanvas(window, onCanvas), new Vector(0, 1), RawInputModifiers.Control);
            }

            Settle(window);
            Assert.True(window.TimelineZoom > 2);
            Assert.Equal(under, LayoutOf(window).Seconds(onCanvas.X), 2);
            Assert.True(window.TimelinePanShown);
            RenderShots.Save(window, "r2-zoom-wheel");

            // 이름 칸은 제자리 — 보이는 왼쪽 끝이 이름 칸의 오른쪽에 붙는다.
            Assert.True(window.TimelineViewStart > 0f);
            Assert.Equal(TimelineLayout.LabelWidth, LayoutOf(window).X(window.TimelineViewStart), 2);

            // Shift+휠은 가로로 — 위로 굴리면 앞(왼쪽)으로.
            float viewStart = window.TimelineViewStart;
            window.MouseWheel(OnCanvas(window, onCanvas), new Vector(0, 1), RawInputModifiers.Shift);
            Settle(window);
            Assert.True(window.TimelineViewStart < viewStart);
            Assert.Equal(viewStart, window.TimelineViewStart + 0.1f * LayoutOf(window).VisibleSeconds, 3);
            window.Close();
        });
    }

    [Fact]
    public void 단추로_넓히고_좁히고_맞춘다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            Assert.False(window.ZoomOutButton.IsEnabled);
            Assert.False(window.ZoomFitButton.IsEnabled);

            window.ZoomInButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            window.ZoomInButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Settle(window);
            Assert.Equal(2.25, window.TimelineZoom, 3);
            Assert.True(window.ZoomOutButton.IsEnabled);
            Assert.True(window.TimelinePanShown);

            // 가운데를 기준으로 넓혔다 — 줄의 가운데가 여전히 시간 칸의 가운데다.
            TimelineLayout layout = LayoutOf(window);
            Assert.Equal(layout.Span / 2, layout.ViewStart + layout.VisibleSeconds / 2, 2);

            window.ZoomOutButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Settle(window);
            Assert.Equal(1.5, window.TimelineZoom, 3);

            window.ZoomFitButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Settle(window);
            Assert.Equal(1, window.TimelineZoom);
            Assert.Equal(0f, window.TimelineViewStart);
            Assert.False(window.TimelinePanShown);
            window.Close();
        });
    }

    [Fact]
    public void 넓혀_굴려도_막대를_끄는_양은_초로_같고_줄을_바꾸면_처음부터_보인다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            // a가 보이게 — a가 열리기 조금 앞부터.
            float open = window.ShownTimeline!.Anchors.First(a => a.Name == "a").Open;
            window.ZoomTimelineAt(6, 0);
            window.PanTimelineTo(open - 0.05f);
            Settle(window);
            float viewStart = window.TimelineViewStart;
            Assert.Equal(open - 0.05f, viewStart, 3);

            // a의 표정 점 — 진짜 마우스로 0.2초만큼 끈다.
            TimelineLayout layout = LayoutOf(window);
            Rect face = window.BarRectOf("t1/a/expression/0")!.Value;
            Assert.True(face.Left >= TimelineLayout.LabelWidth && face.Right <= layout.Width);
            float delay = window.ShownTimeline!.Bars.First(b => b.Address.ToString() == "t1/a/expression/0").Delay;
            Drag(window, OnCanvas(window, new Point(face.Left + 3, face.Center.Y)), 0.2 * layout.PixelsPerSecond);

            Assert.Equal(delay + 0.2f, window.ShownTimeline!.Bars.First(b => b.Address.ToString() == "t1/a/expression/0").Delay, 2);
            Assert.Contains("pause", File.ReadAllText(path));

            // 고쳐 다시 읽어도 보는 자리는 그대로, 다른 줄로 가면 넓힘은 남고 처음부터.
            Assert.Equal(viewStart, window.TimelineViewStart, 3);
            Assert.True(window.SelectLine("t0"));
            Settle(window);
            Assert.Equal(6, window.TimelineZoom, 3);
            Assert.Equal(0f, window.TimelineViewStart);
            window.Close();
        });
    }

    [Fact]
    public void 진짜_마우스로_세로줄과_노란_끝줄을_끌어도_파일은_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);
            int revision = window.EditRevision;
            TimelineLayout layout = LayoutOf(window);
            LineTimeline timeline = window.ShownTimeline!;
            // a의 세로줄과 노란 끝줄 — 핀 밖(카메라 트랙 — 그 자리에 막대가 없다)에서 옆으로 끈다.
            double y = layout.Track(Ked.Presentation.Core.CommandKind.Camera).Top + 4;

            Drag(window, OnCanvas(window, new Point(layout.X(timeline.Anchors.First(a => a.Name == "a").Open), y)), 80);
            Drag(window, OnCanvas(window, new Point(layout.X(timeline.Ready), y)), 80);

            Assert.Equal(revision, window.EditRevision);
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Equal(0, window.TimelineEditCalls);
            RenderShots.Save(window, "r1-no-gap-drag");
            window.Close();
        });
    }
}
