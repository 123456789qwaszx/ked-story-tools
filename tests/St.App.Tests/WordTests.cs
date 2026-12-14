using Avalonia.VisualTree;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App.Tests;

/// <summary>
/// 대사의 낱말에서 앵커를 고른다(docs/PLAN.md §2.24 · §2.22 R6) — 연출이 걸린 낱말은 그 앵커, 첫 낱말은 start, 그 밖의 낱말은 고르기만 하고
/// 「넣기」에서 첫 연출과 함께 박자를 놓는다. 박자의 이름(a · b)은 보이지 않는다. 앵커의 「자리」로 박자를 옮기고, 연출을 옮기거나 빼서 비게 된 박자는
/// 같은 덩이에서 걷힌다. 타임라인은 레일 하나에 낱말의 핀을 꽂고, 앵커 고르기는 낱말을 늘어놓는다.
/// </summary>
public class WordTests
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

    private static int Word(MainWindow window, string label) => window.ShownWords.First(w => w.Label == label).Index;

    [Fact]
    public void 진짜_마우스로_연출이_걸린_낱말을_누르면_그_앵커를_첫_낱말은_start를_고르고_파일은_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);

            Click(window, window.WordAt(Word(window, "손님이")));
            Assert.Equal("a", window.PickedAnchor);
            Assert.Equal("a", window.TimelineAnchorShown);
            Assert.Equal("손님이", window.TimelineAnchorChoice);
            Assert.Equal("「손님이」 앞", window.ConsoleTitle);
            RenderShots.Save(window, "r5-glyph-anchor");

            Click(window, window.WordAt(0));
            Assert.Equal("start", window.PickedAnchor);
            Assert.Equal("시작", window.TimelineAnchorChoice);

            // 연출이 없는 박자 b(「곧」)도 그 앵커다.
            Click(window, window.WordAt(Word(window, "곧")));
            Assert.Equal("b", window.PickedAnchor);
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 진짜_마우스로_연출이_없는_낱말을_누르면_넣기에서만_박자와_연출을_함께_쓴다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);

            Click(window, window.WordAt(Word(window, "물으면")));
            Assert.Equal("물으면", window.PickedWord);
            Assert.Null(window.PickedAnchor);
            Assert.Equal("물으면", window.TimelineAnchorChoice);
            Assert.Equal("＋ 「물으면」 앞에 연출 추가", window.AddLinkText);
            Assert.Equal("＋ 「물으면」 앞에 연출 추가", window.BodyAddLinkText);
            Assert.Equal(original, File.ReadAllText(path));

            Assert.True(window.OpenAdd());
            Assert.Equal("c", window.FreshBeat);
            Assert.True(window.ConsoleOpen);
            Assert.Null(window.PickedAnchor);
            Assert.Equal("「물으면」 앞", window.ConsoleTitle);
            Assert.Equal(original, File.ReadAllText(path));
            RenderShots.Save(window, "r5-glyph-new");

            Assert.True(window.QuickAdd("face"));
            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "표정", "06"));
            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("<<at c face", File.ReadAllText(path));

            // 넣었으니 닫아도 남는다.
            Assert.True(window.PressKey(Key.Escape));
            Assert.Null(window.FreshBeat);
            Assert.Contains("[beat=c/]물으면", File.ReadAllText(path));
            Assert.True(window.Undo());
            Assert.Equal(original, File.ReadAllText(path));
            Assert.True(window.Redo());
            Assert.Contains("<<at c face s1 06>>", File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 낱말을_고르면_타임라인의_레일에_그_낱말이_드러나는_자리가_핀으로_선다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);
            Assert.Null(window.TimelineWordPin);

            int word = Word(window, "온다고만");
            Click(window, window.WordAt(word));

            // 그 낱말의 첫 글자가 드러나는 때 — 글의 속도로 셈한 어림. 파일은 그대로다.
            (float seconds, string label) = window.TimelineWordPin!.Value;
            Assert.Equal("온다고만", label);
            Assert.Equal(window.ShownTimeline!.RevealTimeOf(window.ShownWords[word].Position)!.Value, seconds, 3);
            Assert.True(seconds > window.ShownTimeline.Anchors.First(a => a.Name == "a").Open);

            TimelineLayout layout = ((TimelineView)window.TimelineCanvas).Layout!;
            Assert.True(layout.WordPinRect.Width > 0);
            Assert.Equal(layout.X(seconds), layout.WordPinRect.Center.X, 0);
            Assert.False(layout.WordPinRect.Intersects(window.AnchorPinOf("a")!.Value));
            Assert.Contains("「온다고만」", ((TimelineView)window.TimelineCanvas).WordPinTipAt(layout.WordPinRect.Center));
            Assert.Equal(original, File.ReadAllText(path));
            RenderShots.Save(window, "r10-word-pin");

            // 다른 낱말이면 핀이 따라가고, 앵커를 고르면 사라진다(앵커의 핀이 칠해진다).
            Click(window, window.WordAt(Word(window, "물으면")));
            Assert.Equal("물으면", window.TimelineWordPin!.Value.Label);
            Click(window, window.WordAt(Word(window, "손님이")));
            Assert.Null(window.TimelineWordPin);
            window.Close();
        });
    }

    [Fact]
    public void 새_박자에_아무것도_넣지_않고_다른_낱말이나_다른_줄로_가면_되돌린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            string original = File.ReadAllText(path);

            Assert.True(window.ClickWord(Word(window, "물으면")));
            Assert.True(window.OpenAdd());
            Assert.Equal(original, File.ReadAllText(path));

            // 다른 낱말 — 앞의 것은 되돌린다. 고르기만 해서 아직 쓰지 않았다.
            Assert.True(window.ClickWord(Word(window, "온다고만")));
            Assert.Equal(original, File.ReadAllText(path));
            Assert.True(window.OpenAdd());
            Assert.Equal(original, File.ReadAllText(path));

            // 다른 줄로 — 되돌린다.
            Assert.True(window.SelectLine("t0"));
            Settle(window);
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 앵커의_자리에서_낱말을_고르면_박자를_옮기고_다른_앵커가_선_낱말과_첫_낱말로는_옮기지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            Assert.True(window.ClickWord(Word(window, "손님이")));
            Assert.True(window.MoveBeatToWord("a", Word(window, "물으면")));
            Assert.Contains("손님이 [beat=a/]물으면 [beat=b/]곧", File.ReadAllText(path));
            Assert.Equal("a", window.PickedAnchor);
            Assert.Equal("물으면", window.AnchorWord("a"));

            Assert.False(window.MoveBeatToWord("a", Word(window, "곧")));
            Assert.False(window.MoveBeatToWord("a", 0));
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

            // 처음부터 빈 박자 b — 그 낱말을 고르고 Delete.
            Assert.True(window.ClickWord(Word(window, "곧")));
            Assert.Equal("b", window.PickedAnchor);
            Assert.True(window.PressKey(Key.Delete));
            Assert.DoesNotContain("[beat=b/]", File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 타임라인은_레일_하나에_낱말의_핀을_꽂고_앵커_고르기는_낱말을_늘어놓는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();
            TimelineView view = (TimelineView)window.TimelineCanvas;
            TimelineLayout layout = view.Layout!;
            LineTimeline timeline = window.ShownTimeline!;

            Assert.Equal(new[] { "시작", "손님이", "끝" }, timeline.Anchors.Select(TimelineLayout.PinLabel));
            Assert.True(layout.RailTop + layout.RailHeight <= layout.TracksTop);

            // 앵커 고르기 — 시작 · 둘째 낱말부터 낱말마다 · 끝. 연출이 없는 낱말(빈 박자 b 「곧」도)은 흐리다.
            Assert.Equal(new[] { "시작", "자리만", "지키면", "됩니다", "손님이", "물으면", "곧", "온다고만", "하세요", "끝" }, window.TimelineAnchorChoices.Select(c => c.Label));
            Assert.Equal(new[] { "start", null, null, null, "a", null, "b", null, null, "end" }, window.TimelineAnchorChoices.Select(c => c.Name));
            Assert.False(window.TimelineAnchorChoices.First(c => c.Label == "손님이").Empty);
            Assert.True(window.TimelineAnchorChoices.First(c => c.Label == "곧").Empty);

            // 연출이 없는 낱말을 고르면 그 낱말을 고른 것 — 쓰지 않는다.
            Assert.True(window.ChooseTimelineAnchor("물으면"));
            Assert.Equal("물으면", window.PickedWord);

            // 핀을 누르면 그 앵커 — 진짜 마우스로.
            Rect pin = window.AnchorPinOf("a")!.Value;
            Point onCanvas = window.TimelineCanvas.TranslatePoint(pin.Center, window)!.Value;
            window.MouseDown(onCanvas, MouseButton.Left);
            window.MouseUp(onCanvas, MouseButton.Left);
            Settle(window);
            Assert.Equal("a", window.PickedAnchor);

            // a가 열린 뒤 — a 뒤의 글이 쳐진다. 타자기가 끝난 뒤에는 없다.
            TimelineAnchor a = timeline.Anchors.First(x => x.Name == "a");
            double y = layout.RailTop + layout.RailHeight - 2;
            Assert.Equal("「손님이 물으면 곧 온다고만 하세요.」 — 손님이 뒤의 글이 쳐진다", view.RailTipAt(new Point(layout.X(a.Open + 0.2f), y)));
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

    [Fact]
    public void 카탈로그도_낱말을_따르고_취소는_기존_다시_하기를_보존한다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            Assert.True(window.MoveBeatToWord("a", Word(window, "자리만")));
            string moved = File.ReadAllText(path);
            Assert.True(window.Undo());
            Assert.True(window.ClickWord(Word(window, "물으면")));
            Assert.True(window.OpenAdd());

            // 속성 창을 숨겨도(F4) 채우던 것은 그대로 — 버리는 것은 Esc다(§2.28 C4 · C8).
            Assert.True(window.PressKey(Key.F4));
            Assert.NotNull(window.FreshBeat);
            Assert.True(window.PressKey(Key.Escape));
            Assert.Null(window.FreshBeat);
            Assert.True(window.OpenAdd());
            Assert.True(window.ConsoleOpen);
            Assert.True(window.PressKey(Key.Escape));
            Assert.Equal(Script, File.ReadAllText(path));
            Assert.True(window.Redo());
            Assert.Equal(moved, File.ReadAllText(path));

            Assert.True(window.ClickWord(Word(window, "물으면")));
            Assert.True(window.PressKey(Key.F2));
            window.ChooseCatalogKind(Ked.Presentation.Core.CommandKind.Expression);
            Assert.True(window.AddFromCatalog("face"));
            Assert.Equal("c", Assert.Single(window.Pending).Anchor);
            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "표정", "06"));
            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("[beat=c/]물으면", File.ReadAllText(path));
            Assert.Contains("<<at c face s1 06>>", File.ReadAllText(path));
            Assert.True(window.Undo());
            Assert.Equal(moved, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 확대해서_보는_범위_밖의_낱말을_고르면_배율은_그대로_핀까지_굴린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.SetTimelineZoom(8);
            window.PanTimelineTo(0);
            Assert.True(window.ClickWord(Word(window, "하세요")));
            Settle(window);
            Assert.Equal(8, window.TimelineZoom);
            Assert.True(window.TimelineViewStart > 0);
            Assert.True(((TimelineView)window.TimelineCanvas).Layout!.WordPinRect.Width > 0);
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }

    [Theory]
    [InlineData(420, 560)]
    [InlineData(420, 700)]
    [InlineData(494, 860)]
    public void 연속_보기에서_표정_속성을_열어도_고른_낱말이_보인다(int width, int height)
    {
        HeadlessUi.Run(() =>
        {
            string dir = Directory.CreateTempSubdirectory("st-compact-").FullName;
            string path = Path.Combine(dir, "a.yarn");
            string lines = "다인: 오늘도 이 시장의 물건값은 눈짓 한 번에 오르내린다. #line:t2\n" +
                "마루: 잠시만 기다려 보십시오. #line:t3\n";
            File.WriteAllText(path, Script.Replace("<<at start face", lines + "<<at start face")
                .Replace("===", "마루: 가만히 기다리기만 하라고요? #line:t4\n==="));
            MainWindow window = new(Path.Combine(dir, "settings.json")) { Width = width, Height = height };
            window.Show();
            window.OpenPath(dir);
            window.SetContinuousView(true);
            Assert.True(window.SelectLine("t1"));
            Settle(window);
            Assert.True(window.CompactNavigation);
            var canvas = (TimelineView)window.TimelineCanvas;
            var bars = window.ShownTimeline!.Bars.ToList();
            int index = bars.FindIndex(b => b.Address.ToString() == "t1/a/expression/0");
            Point at = canvas.TranslatePoint(canvas.Layout!.PointLabelRect(index).Center, window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Settle(window);
            Assert.Equal(bars[index].Address, window.PickedCommand);
            Assert.True(window.ConsoleOpen);
            Control target = window.WordAt(Word(window, "손님이"));
            double top = target.TranslatePoint(default, window.LineScroll)!.Value.Y;
            RenderShots.Save(window, $"compact-{width}-{height}");
            Assert.InRange(top, -0.5, window.LineScroll.Viewport.Height - target.Bounds.Height + 0.5);
            Assert.True(window.PressKey(Key.Escape));
            window.Width = 1050;
            Settle(window);
            Assert.False(window.CompactNavigation);
            Assert.True(window.KindButton(Ked.Presentation.Core.CommandKind.Camera).IsEffectivelyVisible);
            window.Close();
        });
    }
    [Fact]
    public void Workflow_붙여넣기는_선택한_낱말에_앵커까지_만들고_Shift면_원래_위치에_둔다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.SelectCommand("t1/start/expression/0");
            Assert.Equal(1, window.CopyPicked());
            window.ClickWord(Word(window, "물으면"));
            Assert.True(window.PressKey(Key.V, KeyModifiers.Control));
            Assert.Null(window.EditMessage);
            Assert.Contains("[beat=c/]물으면", File.ReadAllText(path));
            Assert.Contains("<<at c face s1 04>>", File.ReadAllText(path));
            Assert.True(window.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
            window.ClickWord(Word(window, "손님이"));
            Assert.True(window.PressKey(Key.V, KeyModifiers.Control | KeyModifiers.Shift));
            Assert.Equal(2, window.ShownTimeline!.Bars.Count(b => b.Name == "face" && b.Anchor == "start"));
            Assert.True(window.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void Workflow_복제와_프레임_이동은_원본과_클립보드를_지킨다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.SelectCommand("t1/a/expression/0");
            Assert.True(window.PressKey(Key.D, KeyModifiers.Control));
            Assert.Equal(0, window.ClipboardCount);
            Assert.Equal("t1/a/expression/1", window.PickedCommand?.ToString());
            window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
            Settle(window);
            Assert.Equal(1f / 30, window.ShownTimeline!.Bars.Last(b => b.Anchor == "a").Delay, 3);
            Assert.False(window.PressKey(Key.Left, inText: true));
            Assert.True(window.PressKey(Key.Left));
            Assert.True(window.Undo());
            Assert.True(window.Undo());
            Assert.True(window.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void Workflow_연속_보기에서_보이는_줄은_굴리지_않고_다른_줄_요약으로_편집한다()
    {
        HeadlessUi.Run(() =>
        {
            string dir = Directory.CreateTempSubdirectory("st-flow-").FullName;
            string lines = string.Concat(Enumerable.Range(2, 26).Select(i => $"다인: 대사 {i} #line:t{i}\n"));
            File.WriteAllText(Path.Combine(dir, "a.yarn"), Script.Replace("===", lines + "==="));
            MainWindow window = new(Path.Combine(dir, "settings.json")) { Width = 420, Height = 870 };
            window.Show();
            window.OpenPath(dir);
            window.SetContinuousView(true);
            Settle(window);
            Assert.Equal(27, window.ShownNeighbors.Count);
            var chip = window.LineScroll.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "dain 표정 05");
            Click(window, chip);
            Assert.Equal("t1/a/expression/0", window.PickedCommand?.ToString());
            Assert.True(window.ConsoleOpen);
            Assert.Equal(0, window.LineScroll.Offset.Y);
            window.PressKey(Key.Space);
            Settle(window);
            Assert.Equal("t2", window.SelectedLine?.Id);
            Assert.Equal(0, window.LineScroll.Offset.Y);
            window.GoToNeighbor("t24");
            Settle(window);
            Assert.True(window.LineScroll.Offset.Y > 0);
            RenderShots.Save(window, "flow-scroll");
            window.Close();
        });
    }
    [Fact]
    public void Workflow_더보기를_펼치고_뒤쪽_커맨드를_선택하면_타임라인도_따라온다()
    {
        HeadlessUi.Run(() =>
        {
            string dir = Directory.CreateTempSubdirectory("st-summary-").FullName;
            string content = Script.Replace("<<at a face", "<<at start face s1 06>>\n<<at start face s1 07>>\n<<at a face");
            File.WriteAllText(Path.Combine(dir, "a.yarn"), content);
            MainWindow window = new(Path.Combine(dir, "settings.json")) { Width = 420, Height = 850 };
            window.Show();
            window.OpenPath(dir);
            window.SetContinuousView(true);
            window.SelectLine("t1");
            Settle(window);
            TextBlock Chip(string text) => window.LineScroll.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text);
            Click(window, Chip("+1"));
            window.ZoomTimelineAt(10, TimelineLayout.LabelWidth);
            Click(window, Chip("dain 표정 05"));
            Assert.Equal("t1/a/expression/0", window.PickedCommand?.ToString());
            Assert.Equal("a", window.TimelineAnchorShown);
            Assert.True(window.TimelineViewStart > 0);
            Assert.Equal(content, File.ReadAllText(Path.Combine(dir, "a.yarn")));
            window.Close();
        });
    }
}
