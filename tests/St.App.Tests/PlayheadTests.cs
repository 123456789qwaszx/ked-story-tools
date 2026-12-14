using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>
/// 바늘(docs/PLAN.md §2.22 R3 · R4) — 눈금을 끌면 바늘이 따르고 대본의 고른 줄이 그 때까지만 밝다. 「▶」는 바늘을 줄의 끝까지 흘린다.
/// 파일은 바뀌지 않는다. 줄을 바꾸거나 Esc면 걷히고, 고쳐 다시 읽을 때는 남는다.
/// </summary>
public class PlayheadTests
{
    private const string Script =
        "title: T\n---\n" +
        "<<at in cast s1 dain a 03>>\n다인: 수레는 곧 옵니다. #line:t0\n\n" +
        "<<at start face s1 04>>\n<<at start shot_zoom 1.2 0.4s>>\n<<at a face s1 05>>\n" +
        "다인: 그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 곧 온다고만 하세요. #line:t1\n===\n";

    private static (MainWindow Window, string Path) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-needle-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-needle-set-").FullName, "settings.json")) { Width = 1200, Height = 760 };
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

    private static TimelineLayout LayoutOf(MainWindow window) => ((TimelineView)window.TimelineCanvas).Layout!;

    private static Point OnRuler(MainWindow window, float seconds)
        => window.TimelineCanvas.TranslatePoint(new Point(LayoutOf(window).X(seconds), TimelineLayout.RulerHeight - 6), window)!.Value;

    private static string Body(MainWindow window) => window.ShownTimeline!.Line.Body;

    [Fact]
    public void 진짜_마우스로_눈금을_끌면_바늘이_따르고_대사가_그_때까지만_밝으며_파일은_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);
            int revision = window.EditRevision;
            LineTimeline timeline = window.ShownTimeline!;
            Assert.Null(window.TimelinePlayhead);
            Assert.Equal((Body(window), string.Empty), window.BodyReveal);

            // 눈금을 누르고 a가 열리는 때까지 끈다.
            float open = timeline.Anchors.First(a => a.Name == "a").Open;
            window.MouseDown(OnRuler(window, 0.1f), MouseButton.Left);
            Settle(window);
            Assert.Equal(TimelineEdits.Snap(0.1f), window.TimelinePlayhead!.Value, 2);

            for (int i = 1; i <= 5; i++)
            {
                window.MouseMove(OnRuler(window, 0.1f + (open - 0.1f) * i / 5));
            }

            window.MouseUp(OnRuler(window, open), MouseButton.Left);
            Settle(window);

            float at = window.TimelinePlayhead!.Value;
            Assert.Equal(open, at, 1);
            int visible = timeline.VisibleAt(at);
            Assert.Equal((Body(window)[..visible], Body(window)[visible..]), window.BodyReveal);
            Assert.True(visible > 0 && visible < Body(window).Length);
            Assert.Contains("바늘", window.TimelineCaption);
            RenderShots.Save(window, "r3-needle");

            Assert.Equal(revision, window.EditRevision);
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Equal(0, window.TimelineEditCalls);
            window.Close();
        });
    }

    [Fact]
    public void 처음이면_첫_글자까지만_끝이면_다_밝다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();

            // 앞 앵커가 없으면 타자기는 0초에 첫 글자를 친다.
            window.ShowPlayhead(0f);
            Assert.Equal(0f, window.ShownTimeline!.TypingStart);
            Assert.Equal((Body(window)[..1], Body(window)[1..]), window.BodyReveal);

            window.ShowPlayhead(window.ShownTimeline!.End);
            Assert.Equal((Body(window), string.Empty), window.BodyReveal);
            window.Close();
        });
    }

    [Fact]
    public void 타이밍_재생은_바늘을_시계만큼_흘리고_줄의_끝에서_멈춘다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            TimeSpan now = TimeSpan.FromSeconds(100);
            window.PlaybackClock = () => now;
            float end = window.ShownTimeline!.End;

            window.TimelinePlayButton.RaiseEvent(new RoutedEventArgs(Avalonia.Controls.Button.ClickEvent));
            Assert.True(window.TimelinePlaying);
            Assert.Equal(0f, window.TimelinePlayhead);
            Assert.StartsWith("■", window.TimelinePlayButton.Content as string);

            now += TimeSpan.FromSeconds(0.5);
            window.TickPlayback();
            Assert.Equal(0.5f, window.TimelinePlayhead!.Value, 3);
            Assert.Equal(window.ShownTimeline.VisibleAt(0.5f), window.BodyReveal.Lit.Length);

            now += TimeSpan.FromSeconds(end);
            window.TickPlayback();
            Assert.False(window.TimelinePlaying);
            Assert.Equal(end, window.TimelinePlayhead!.Value, 3);
            Assert.StartsWith("▶", window.TimelinePlayButton.Content as string);

            // 끝에서 다시 누르면 처음부터, 중간에 두었으면 거기서부터.
            window.ToggleTimelinePlayback();
            Assert.Equal(0f, window.TimelinePlayhead);
            window.ToggleTimelinePlayback();
            window.ShowPlayhead(0.3f);
            window.ToggleTimelinePlayback();
            now += TimeSpan.FromSeconds(0.2);
            window.TickPlayback();
            Assert.Equal(0.5f, window.TimelinePlayhead!.Value, 3);

            // 재생 중에 눈금을 누르면 멈추고 그 자리로.
            window.MouseDown(OnRuler(window, 0.2f), MouseButton.Left);
            window.MouseUp(OnRuler(window, 0.2f), MouseButton.Left);
            Settle(window);
            Assert.False(window.TimelinePlaying);
            Assert.Equal(0.2f, window.TimelinePlayhead!.Value, 1);
            window.Close();
        });
    }

    [Fact]
    public void 고쳐도_바늘은_남고_줄을_바꾸거나_Esc면_걷힌다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            window.ShowPlayhead(0.6f);

            Assert.True(window.DragBar("t1/start/camera/0", 0.2f)!.Changed);
            Assert.Equal(0.6f, window.TimelinePlayhead!.Value, 3);
            Assert.Equal(window.ShownTimeline!.VisibleAt(0.6f), window.BodyReveal.Lit.Length);

            // Esc — 채우던 더하기가 있으면 그것이 먼저, 그다음 바늘. 고정하지 않은 속성 창은 함께 닫는다.
            window.OpenAdd();
            Assert.True(window.QuickAdd("face"));
            Settle(window);
            Assert.NotEmpty(window.Pending);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Settle(window);
            Assert.Empty(window.Pending);
            Assert.False(window.ConsoleOpen);
            Assert.NotNull(window.TimelinePlayhead);
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
            Settle(window);
            Assert.Null(window.TimelinePlayhead);
            Assert.Equal((Body(window), string.Empty), window.BodyReveal);

            // 다른 줄로 가면 재생이 멈추고 바늘이 걷힌다.
            window.ToggleTimelinePlayback();
            Assert.True(window.TimelinePlaying);
            Assert.True(window.SelectLine("t0"));
            Settle(window);
            Assert.False(window.TimelinePlaying);
            Assert.Null(window.TimelinePlayhead);
            window.Close();
        });
    }
}
