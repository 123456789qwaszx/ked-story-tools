using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>
/// 대사의 글자에서 앵커를 고른다(docs/PLAN.md §2.22 R5 · R6) — 박자가 선 글자는 그 앵커, 첫 글자는 start, 그 밖의 글자는 새 박자와 더하기.
/// 딱지를 끌면 박자를 옮기고, 연출을 옮기거나 빼서 비게 된 박자는 같은 덩이에서 걷힌다. 타임라인은 레일 하나에 핀을 꽂는다.
/// </summary>
public class GlyphTests
{
    // 지어낸 대본 — t1: start에 표정 04 · 카메라, a(「손님이」 앞)에 표정 05, b(「곧」 앞)는 빈 박자.
    private const string Script =
        "title: T\n---\n" +
        "<<at in cast s1 dain a 03>>\n다인: 수레는 곧 옵니다. #line:t0\n\n" +
        "<<at start face s1 04>>\n<<at start shot_zoom 1.2 0.4s>>\n<<at a face s1 05>>\n" +
        "다인: 그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 [beat=b/]곧 온다고만 하세요. #line:t1\n===\n";

    private static (MainWindow Window, string Path) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-glyph-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-glyph-set-").FullName, "settings.json")) { Width = 1200, Height = 820 };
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

    private static Point CenterOf(MainWindow window, Control control)
        => control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;

    private static void Click(MainWindow window, Control control)
    {
        Point at = CenterOf(window, control);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Settle(window);
    }

    private static int At(MainWindow window, string word) => window.ShownBody.IndexOf(word, StringComparison.Ordinal);

    [Fact]
    public void 진짜_마우스로_박자가_선_글자를_누르면_그_앵커를_첫_글자는_start를_고르고_파일은_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);

            Click(window, window.GlyphAt(At(window, "손님이")));
            Assert.Equal("a", window.PickedAnchor);
            Assert.Equal("a", window.TimelineAnchorShown);
            RenderShots.Save(window, "r5-glyph-anchor");

            Click(window, window.GlyphAt(0));
            Assert.Equal("start", window.PickedAnchor);

            // 박자의 딱지를 눌러도(끌지 않고) 그 앵커다.
            Click(window, window.BeatBadgeOf("b")!);
            Assert.Equal("b", window.PickedAnchor);
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 진짜_마우스로_빈_글자를_누르면_새_박자와_더하기가_열리고_넣으면_남는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            int position = At(window, "물으면");

            Click(window, window.GlyphAt(position));
            Assert.Equal("c", window.FreshBeat);
            Assert.True(window.PaneOpen);
            Assert.Equal("c", window.PickedAnchor);
            Assert.Equal("「물으면」 앞 (c)", window.PaneTitle);
            Assert.Contains("[beat=c/]물으면", File.ReadAllText(path));
            RenderShots.Save(window, "r5-glyph-new");

            Assert.True(window.QuickAdd("face"));
            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "표정", "06"));
            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("<<at c face", File.ReadAllText(path));

            // 넣었으니 닫아도 남는다.
            Assert.True(window.PressKey(Key.Escape));
            Assert.Contains("[beat=c/]물으면", File.ReadAllText(path));
            Assert.Null(window.FreshBeat);
            window.Close();
        });
    }

    [Fact]
    public void 새_박자에_아무것도_넣지_않고_다른_글자나_다른_줄로_가면_되돌린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);

            Assert.True(window.ClickGlyph(At(window, "물으면")));
            Assert.Contains("[beat=c/]물으면", File.ReadAllText(path));

            // 다른 빈 글자 — 앞의 것은 되돌리고 거기에 새로.
            Assert.True(window.ClickGlyph(At(window, "온다고만")));
            Assert.DoesNotContain("[beat=c/]물으면", File.ReadAllText(path));
            Assert.Contains("[beat=c/]온다고만", File.ReadAllText(path));

            // 다른 줄로 — 되돌린다.
            Assert.True(window.SelectLine("t0"));
            Settle(window);
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 진짜_마우스로_딱지를_다른_글자로_끌면_박자를_옮긴다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            Point from = CenterOf(window, window.BeatBadgeOf("a")!);
            Point to = CenterOf(window, window.GlyphAt(At(window, "물으면")));

            window.MouseDown(from, MouseButton.Left);

            for (int i = 1; i <= 6; i++)
            {
                window.MouseMove(new Point(from.X + (to.X - from.X) * i / 6, from.Y + (to.Y - from.Y) * i / 6));
            }

            window.MouseUp(to, MouseButton.Left);
            Settle(window);

            Assert.Contains("손님이 [beat=a/]물으면 [beat=b/]곧", File.ReadAllText(path));
            Assert.Equal("a", window.PickedAnchor);
            Assert.True(window.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 연출을_옮기거나_빼서_비게_된_박자는_걷히고_빈_박자의_앵커는_Delete로_걷는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            // a의 표정을 start로 — a가 비어 걷힌다. 되돌리기 한 칸에 함께 돌아온다.
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.MovePicked("start")!.Changed);
            Assert.DoesNotContain("[beat=a/]", File.ReadAllText(path));
            Assert.Contains("[beat=b/]곧", File.ReadAllText(path));
            Assert.True(window.Undo());
            Assert.Equal(Script, File.ReadAllText(path));

            // 마지막 것을 Delete — 걷힌다.
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.PressKey(Key.Delete));
            Assert.DoesNotContain("[beat=a/]", File.ReadAllText(path));
            Assert.True(window.Undo());

            // 처음부터 빈 박자 b — 그 앵커를 고르고 Delete.
            Assert.True(window.ClickGlyph(At(window, "곧")));
            Assert.Equal("b", window.PickedAnchor);
            Assert.True(window.PressKey(Key.Delete));
            Assert.DoesNotContain("[beat=b/]", File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 타임라인은_레일_하나에_핀을_꽂고_레일에_마우스를_올리면_그_때의_대사_조각이_뜬다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            TimelineView view = (TimelineView)window.TimelineCanvas;
            TimelineLayout layout = view.Layout!;
            LineTimeline timeline = window.ShownTimeline!;

            Assert.Equal(new[] { "시작", "a", "끝" }, timeline.Anchors.Select(TimelineLayout.PinLabel));
            Assert.True(layout.RailTop + layout.RailHeight <= layout.TracksTop);

            // 핀을 누르면 그 앵커 — 진짜 마우스로.
            Rect pin = window.AnchorChipOf("a")!.Value;
            Point onCanvas = window.TimelineCanvas.TranslatePoint(pin.Center, window)!.Value;
            window.MouseDown(onCanvas, MouseButton.Left);
            window.MouseUp(onCanvas, MouseButton.Left);
            Settle(window);
            Assert.Equal("a", window.PickedAnchor);

            // a가 열린 뒤 — a 뒤의 글이 쳐진다. 타자기가 끝난 뒤에는 없다.
            TimelineAnchor a = timeline.Anchors.First(x => x.Name == "a");
            double y = layout.RailTop + layout.RailHeight - 2;
            Assert.Equal("「손님이 물으면 곧 온다고만 하세요.」 — a 뒤의 글이 쳐진다", view.RailTipAt(new Point(layout.X(a.Open + 0.2f), y)));
            Assert.StartsWith("「그때까지", view.RailTipAt(new Point(layout.X(timeline.TypingStart + 0.1f), y)));
            Assert.Null(view.RailTipAt(new Point(layout.X(timeline.TypingEnd + 0.05f), y)));
            RenderShots.Save(window, "r6-rail");
            window.Close();
        });
    }

    [Fact]
    public void 트랙은_켜진_종류_가운데_연출이_있는_것만_서고_다른_줄의_요약에는_누구가_붙는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            Assert.Equal(new[] { Ked.Presentation.Core.CommandKind.Camera, Ked.Presentation.Core.CommandKind.Expression }, window.TimelineTracks);

            // 표정을 끄면 카메라만.
            window.SetKinds(Ked.Presentation.Core.CommandKind.Camera);
            Settle(window);
            Assert.Equal(new[] { Ked.Presentation.Core.CommandKind.Camera }, window.TimelineTracks);

            // 연출가의 종류가 없는 줄(세우기뿐) — 트랙이 서지 않는다. 레일은 선다.
            window.SetKinds([.. MainWindow.DirectorKinds]);
            Assert.True(window.SelectLine("t0"));
            Settle(window);
            Assert.Empty(window.TimelineTracks);
            RenderShots.Save(window, "r7-no-tracks");

            // 연속 보기 — t0 다음의 t1 요약: 슬롯 s1에 선 dain.
            window.SetContinuousView(true);
            Settle(window);
            Assert.Equal(new[] { "dain 표정 04", "카메라 1.2", "dain 표정 05" }, MainWindow.SummaryOf(window.ShownNeighbors.First(n => n.Line.Id == "t1").Line).Select(s => s.Text));
            window.Close();
        });
    }
}
