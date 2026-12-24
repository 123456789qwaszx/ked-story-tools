using Avalonia.VisualTree;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Ked.Presentation.Core;
using St.Authoring.Settings;

namespace St.App.Tests;

/// <summary>
/// 속성 창(docs/PLAN.md §2.28 — 처음 더하기 · 고치기는 §2.20) — 별도의 창에서 고르고 · 더하고 · 고치고 · 빼고, 사람만 띄우고 숨긴다.
/// </summary>
public class ConsoleTests
{
    // 지어낸 대본 — t0에서 다인(dain)을 세운다. t1: start에 표정 04 · 카메라, 글자 앵커 a(「손님이」 앞)에 05. t2는 읽기만(at 없는 명령).
    private const string Script =
        "title: T\n---\n" +
        "<<at in cast s1 dain a 03>>\n다인: 수레는 곧 옵니다. #line:t0\n\n" +
        "<<at start face s1 04>>\n<<at start shot_zoom 1.2 0.4s>>\n<<at a face s1 05>>\n" +
        "다인: 그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 곧 온다고만 하세요. #line:t1\n\n" +
        "<<fade_out s2 10fr>>\n나: 실행되지 않는 명령 #line:t2\n===\n";

    private const string Kinds = """
        { "format": "ked-catalog-kinds/1", "classes": { "등장 · 퇴장": "placement" }, "cards": {} }
        """;

    private const string Cards = """
        { "cards": [ { "id": "E04", "name": "옆에서 들어옴", "class": "등장 · 퇴장",
          "command": "// 줄 머리\n<<at start left s1 3.27u 0fr>>\n<<at start fade_in s1 0.6s>>\n<<gap start 0.5s>>\n화자: 대사 …" } ] }
        """;

    private static (MainWindow Window, string Path, string Catalog, string Settings) Open(string? settings = null)
    {
        string dir = Directory.CreateTempSubdirectory("st-console-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        string catalog = Directory.CreateTempSubdirectory("st-console-catalog-").FullName;
        File.WriteAllText(Path.Combine(catalog, "kinds.json"), Kinds);
        File.WriteAllText(Path.Combine(catalog, "cards.json"), Cards);

        settings ??= Path.Combine(Directory.CreateTempSubdirectory("st-console-set-").FullName, "settings.json");
        MainWindow window = new(settings) { Width = 1400, Height = 820 };
        window.Show();
        // 별도 속성 창의 동작을 검증한다.
        window.DockFields(false);
        window.SetConsoleOpen(false);
        window.OpenPath(dir);
        Assert.True(window.SelectLine("t1"));
        Settle(window);
        return (window, path, catalog, settings);
    }

    private static void Settle(MainWindow window)
    {
        window.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.UpdateLayout();
    }

    [Fact]
    public void 처음_속성_창은_숨겨져_있다가_커맨드를_고르면_그_칸이_서며_고쳐도_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();

            Assert.False(window.ConsoleOpen);
            Assert.True(window.ConsoleEmpty);
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.ConsoleOpen);
            Assert.Same(window, window.ConsoleWindow!.Owner);
            Settle(window);
            Assert.Equal("표정 변경 · dain", window.ConsoleTitle);
            Assert.Equal("표정 변경 · dain", window.ConsoleWindow.Title);
            Assert.Contains("표정", window.InspectorFields);

            // 고르기는 포커스를 빼앗지 않는다 — Space로 계속 넘긴다(§2.28 C7).
            Assert.True(window.IsActive);
            Assert.False(window.ConsoleWindow.IsActive);

            // 칸을 고치면 바로 파일에 쓰고 — 다시 읽는 동안에도 고른 것과 창은 그대로다.
            Assert.True(window.EditField("표정", "06"));
            Assert.Contains("<<at a face s1 06>>", File.ReadAllText(path));
            Assert.True(window.ConsoleOpen);
            Assert.Equal("t1/a/expression/0", window.PickedCommand!.Value.ToString());
            RenderShots.Save(window, "c-main-command");
            RenderShots.Save(window.ConsoleWindow, "c-console-command");
            window.Close();
        });
    }

    [Fact]
    public void 앵커를_고르면_추가_링크에_자리가_드러나고_빠른_추가로_표정을_넣는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            Assert.Equal("＋ 대사 시작에 연출 추가", window.AddLinkText);

            Assert.True(window.SelectStep("a"));
            Assert.Equal("＋ 「손님이」 앞에 연출 추가", window.AddLinkText);
            Assert.Equal("「손님이」 앞", window.ConsoleTitle);

            Assert.True(window.OpenAdd());
            Settle(window);
            Assert.True(window.ConsoleOpen);
            Assert.Equal("「손님이」 앞", window.ConsoleTitle);

            // 자주 쓴 것 — 이 파일에서 많이 쓴 face가 맨 앞이다.
            Assert.Equal("face", window.QuickEntries()[0].Id);
            RenderShots.Save(window.ConsoleWindow!, "c-console-quick");

            // 고르면 그 커맨드의 칸만 — 종류를 고르지 않았다.
            Assert.True(window.QuickAdd("face"));
            MainWindow.PendingCommand pending = Assert.Single(window.Pending);
            Assert.Equal("a", pending.Anchor);
            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "표정", "07"));
            RenderShots.Save(window.ConsoleWindow!, "c-console-pending");

            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("<<at a face s1 05>>\n<<at a face s1 07>>\n다인:", File.ReadAllText(path));
            Assert.Empty(window.Pending);
            Assert.True(window.ConsoleOpen);
            Assert.Equal("a", window.PickedAnchor);
            window.Close();
        });
    }

    [Fact]
    public void 찾기로_포즈와_모션을_넣고_꼭_적는_칸이_비면_넣지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            Assert.True(window.OpenAdd("start"));
            string original = File.ReadAllText(path);

            Assert.Contains(window.SearchAdd("포즈"), e => e.Id == "pose");
            Assert.True(window.QuickAdd("pose"));
            Assert.Equal(CommandKind.Acting, window.Pending[0].Spec.Kind);

            // 슬롯과 포즈가 비었다 — 넣지 않고 까닭을 보인다.
            Assert.False(window.InsertPending()?.Ok ?? false);
            Assert.Contains("꼭 적는다", window.EditMessage);
            Assert.Equal(original, File.ReadAllText(path));

            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "포즈", "b"));
            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("<<at start pose s1 b>>", File.ReadAllText(path));

            Assert.Contains(window.SearchAdd("motion"), e => e.Id == "motion");
            Assert.True(window.QuickAdd("motion"));
            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "모션", "nod"));
            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("<<at start motion s1 nod>>", File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 카드를_찾아_넣고_카탈로그의_찾는_말과_종류에_빠른_추가가_막히지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, string catalog, _) = Open();
            Assert.True(window.SetCatalog(catalog));

            // 카탈로그 칸은 카메라 · 엉뚱한 찾는 말 — 거기에는 face도 E04도 보이지 않는다.
            window.ChooseCatalogKind(CommandKind.Camera);
            window.FindInCatalog("zzz");
            Assert.False(window.AddFromCatalog("face"));

            Assert.True(window.OpenAdd("start"));
            Assert.Contains(window.SearchAdd("E04"), e => e.IsCard && e.Id == "E04");
            Assert.True(window.QuickAdd("E04"));
            Assert.Equal(new[] { "left", "fade_in" }, window.Pending.Select(p => p.Spec.Name));

            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("// card:E04", File.ReadAllText(path));

            Assert.True(window.QuickAdd("face"));
            Assert.Equal("face", Assert.Single(window.Pending).Spec.Name);
            window.Close();
        });
    }

    [Fact]
    public void 여럿을_골라_속성_창에서_보고_한꺼번에_뺀다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            string original = File.ReadAllText(path);

            Assert.True(window.SelectCommand("t1/start/expression/0"));
            Assert.True(window.SelectCommand("t1/a/expression/0", KeyModifiers.Control));
            Assert.Equal("커맨드 2개", window.ConsoleTitle);

            Assert.True(window.PressKey(Key.Delete));
            string text = File.ReadAllText(path);
            Assert.DoesNotContain("face s1 04", text);
            Assert.DoesNotContain("face s1 05", text);

            Assert.True(window.Undo());
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 읽기만인_줄은_추가와_끌기를_막고_까닭을_보인다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _, _) = Open();
            Assert.True(window.SelectLine("t2"));

            Assert.False(window.AddLinkEnabled);
            Assert.False(window.OpenAdd());
            Assert.Contains("읽기만", window.EditMessage);
            Assert.False(window.QuickAdd("face"));
            Assert.False(window.TimelineCanvas.IsHitTestVisible);
            window.Close();
        });
    }

    [Fact]
    public void Esc는_채우던_것을_버리고_창은_그대로이며_쓴_고침은_남아_되돌린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            string original = File.ReadAllText(path);
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.EditField("표정", "06"));

            Assert.True(window.OpenAdd("a"));
            Assert.True(window.QuickAdd("face"));
            Assert.True(window.TypePending(0, "슬롯", "s1"));

            Assert.True(window.PressKey(Key.Escape));
            Assert.False(window.ConsoleOpen);
            Assert.Empty(window.Pending);
            Assert.Contains("<<at a face s1 06>>", File.ReadAllText(path));

            // 다시 열면 처음부터 — 채우던 face는 남지 않는다.
            Assert.True(window.OpenAdd("a"));
            Assert.Empty(window.Pending);

            Assert.True(window.PressKey(Key.Escape));
            Assert.True(window.PressKey(Key.Z, KeyModifiers.Control));
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 다른_줄로_가면_채우던_것을_버리고_임시_창을_숨긴다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            Assert.True(window.OpenAdd("a"));
            Assert.True(window.QuickAdd("face"));
            Assert.True(window.TypePending(0, "슬롯", "s1"));

            Assert.True(window.PressKey(Key.R));
            Assert.Equal("line:t0", window.ShownOutline!.Line.LineId);
            Assert.False(window.ConsoleOpen);
            Assert.True(window.ConsoleEmpty);
            Assert.Empty(window.Pending);

            // 돌아와 더하기를 열어도 앞의 것이 남지 않는다 — 다음 줄에 넣히지 않는다.
            Assert.True(window.PressKey(Key.Space));
            Assert.True(window.OpenAdd("a"));
            Assert.Empty(window.Pending);
            Assert.DoesNotContain("face s1 \n", File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 낱말을_골라_연출_추가를_누르면_그_자리의_더하기가_서고_넣지_않고_Esc면_되돌린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            string original = File.ReadAllText(path);
            int word = window.ShownWords.First(w => w.Label == "곧").Index;

            string name = window.ShownNewBeat!;
            Assert.True(window.ClickWord(word));
            Assert.Equal("＋ 「곧」 앞에 연출 추가", window.AddLinkText);
            Assert.True(window.OpenAdd());

            Assert.True(window.ConsoleOpen);
            Assert.Equal(name, window.FreshBeat);
            Assert.Equal("「곧」 앞", window.ConsoleTitle);
            Assert.Equal(original, File.ReadAllText(path));

            // 더하지 않고 Esc — 새 박자는 되돌린다(§2.22 R5). 고정하지 않은 창도 닫는다.
            Assert.True(window.PressKey(Key.Escape));
            Assert.Null(window.FreshBeat);
            Assert.False(window.ConsoleOpen);
            Assert.Null(window.PickedAnchor);
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void F4와_창의_닫기는_창을_숨기고_커맨드와_연출_추가로_다시_뜬다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _, string settings) = Open();
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Window console = window.ConsoleWindow!;

            // F4 — 숨긴다. 고른 것은 그대로다.
            Assert.True(window.PressKey(Key.F4));
            Assert.False(window.ConsoleOpen);
            Assert.Equal("t1/a/expression/0", window.PickedCommand!.Value.ToString());

            // 커맨드 선택으로 열리고 줄을 넘기면 숨는다.
            Assert.True(window.SelectCommand("t1/start/expression/0"));
            Assert.True(window.ConsoleOpen);
            Assert.True(window.PressKey(Key.R));
            Assert.False(window.ConsoleOpen);

            // F4 — 다시 띄운다. 같은 창이다.
            Assert.True(window.PressKey(Key.Space));
            Assert.True(window.PressKey(Key.F4));
            Assert.True(window.ConsoleOpen);
            Assert.Same(console, window.ConsoleWindow);

            // 창의 닫기도 숨기기다.
            console.Close();
            Assert.False(window.ConsoleOpen);
            Assert.Same(console, window.ConsoleWindow);

            // 「…에 연출 추가」는 넣으려고 누른 것 — 닫힌 창을 연다.
            Assert.True(window.OpenAdd("a"));
            Assert.True(window.ConsoleOpen);
            window.Close();
        });
    }

    [Theory]
    [InlineData("hide")]
    [InlineData("close")]
    [InlineData("visible")]
    public void 본창을_닫으면_숨은_속성_창도_종료된다(string mode)
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _, _) = Open();
            window.SetConsoleOpen(true);
            Window console = window.ConsoleWindow!;
            int closed = 0;
            console.Closed += (_, _) => closed++;
            if (mode == "hide") window.SetConsoleOpen(false);
            if (mode == "close") console.Close();
            Assert.Equal(mode == "visible", console.IsVisible);
            Assert.Equal(0, closed);
            window.Close();
            Assert.Equal(1, closed);
        });
    }

    [Fact]
    public void 속성_창의_자리와_크기와_숨겨_둔_것을_기억한다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _, string settings) = Open();
            Assert.True(window.PressKey(Key.F4));
            Window console = window.ConsoleWindow!;
            console.Width = 480;
            console.Height = 600;
            console.Position = new Avalonia.PixelPoint(37, 41);
            Settle(window);
            Assert.True(window.PressKey(Key.F4));
            window.Close();

            WindowLayout layout = ToolSettings.Load(settings).Window!;
            Assert.True(layout.ConsoleClosed);
            Assert.Equal(480, layout.ConsoleWidth, 0);
            Assert.Equal(600, layout.ConsoleHeight, 0);
            Assert.Equal(37, layout.ConsoleX);
            Assert.Equal(41, layout.ConsoleY);

            // 다시 켜면 숨긴 채다 — F4로 띄우면 기억한 크기로 선다.
            (MainWindow again, _, _, _) = Open(settings);
            Assert.False(again.ConsoleOpen);
            Assert.True(again.PressKey(Key.F4));
            Assert.True(again.ConsoleOpen);
            Assert.Equal(480, again.ConsoleWindow!.Width, 0);
            Assert.Equal(600, again.ConsoleWindow.Height, 0);
            again.Close();
        });
    }

    [Fact]
    public void 속성_창은_늘_맨_위가_처음이고_설정에서_끄면_이_툴_창보다만_위다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _, string settings) = Open();
            window.SetConsoleOpen(true);
            Assert.True(window.ConsoleOnTop);
            Assert.True(window.ConsoleWindow!.Topmost);

            window.SetConsoleOnTop(false);
            Assert.False(window.ConsoleWindow.Topmost);
            Assert.Same(window, window.ConsoleWindow.Owner);
            window.Close();
            Assert.False(ToolSettings.Load(settings).ConsoleOnTop);

            (MainWindow again, _, _, _) = Open(settings);
            again.SetConsoleOpen(true);
            Assert.False(again.ConsoleWindow!.Topmost);
            again.Close();
        });
    }

    [Fact]
    public void 속성_창의_키는_본창과_같고_글_칸에_적는_동안은_글_칸이_받는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            string original = File.ReadAllText(path);

            // 속성 창의 칸을 고친 뒤 — 그 창에서 Ctrl+Z로 되돌리고 Space로 다음 줄로 간다.
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.EditField("표정", "06"));
            Window console = window.ConsoleWindow!;
            console.Activate();
            console.Focus();
            console.KeyPress(Key.Z, RawInputModifiers.Control, PhysicalKey.Z, "z");
            Settle(window);
            Assert.Equal(original, File.ReadAllText(path));

            console.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Settle(window);
            Assert.Equal("line:t2", window.ShownOutline!.Line.LineId);

            // 찾기 칸에 적는 동안의 Space는 글 칸이 받는다 — 줄을 넘기지 않는다.
            Assert.True(window.PressKey(Key.R));
            Assert.True(window.OpenAdd("a"));
            Settle(window);
            console.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
            Settle(window);
            Assert.Equal("line:t1", window.ShownOutline!.Line.LineId);
            window.Close();
        });
    }

    [Fact]
    public void 한_시점_카드는_낱말에_간격까지_한번에_붙고_Esc면_초안만_버린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, string catalog, _) = Open();
            Assert.True(window.SetCatalog(catalog));
            Assert.True(window.ClickWord(window.ShownWords.First(w => w.Label == "물으면").Index));
            Assert.True(window.QuickAdd("E04"));
            Assert.True(window.PressKey(Key.Escape));
            Assert.False(window.ConsoleOpen);
            Assert.Null(window.FreshBeat);
            Assert.Empty(window.Pending);
            Assert.Equal(Script, File.ReadAllText(path));
            Assert.True(window.QuickAdd("E04"));
            Assert.All(window.Pending, p => Assert.Equal("b", p.Anchor));
            Assert.Equal("b", Assert.Single(window.PendingGaps).Anchor);
            Assert.True(window.InsertPending()!.Changed);
            string added = File.ReadAllText(path);
            Assert.Contains("[beat=b/]물으면", added);
            Assert.Contains("<<at b left", added);
            Assert.Contains("<<gap b 0.5s>>", added);
            Assert.True(window.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 바깥을_눌러_숨겨도_초안이_남고_고정은_줄을_넘기거나_다시_켜도_유지된다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, string settings) = Open();
            string original = File.ReadAllText(path);
            Assert.False(window.ConsoleOpen);
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Settle(window);

            void Outside()
            {
                var point = new Avalonia.Point(3, 3);
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                Settle(window);
            }

            Outside();
            Assert.False(window.ConsoleOpen);
            Assert.Equal("t1/a/expression/0", window.PickedCommand!.Value.ToString());
            Assert.True(window.OpenAdd());
            Assert.True(window.QuickAdd("face"));
            Assert.True(window.TypePending(0, "표정", "07"));
            Settle(window);
            Outside();
            Assert.False(window.ConsoleOpen);
            Assert.True(window.OpenAdd());
            Settle(window);
            Assert.Contains("07", Assert.Single(window.Pending).Values);
            Assert.Equal(original, File.ReadAllText(path));
            var pin = window.ConsoleWindow!.GetVisualDescendants().OfType<CheckBox>().Single(b => Equals(b.Content, "고정"));
            pin.IsChecked = true;
            Outside();
            Assert.True(window.ConsoleOpen);
            Assert.True(window.StepLine(1));
            Assert.True(window.ConsoleOpen);
            Assert.Empty(window.Pending);
            window.Close();

            MainWindow again = new(settings);
            again.Show();
            Settle(again);
            Assert.True(again.ConsoleOpen);
            var restored = again.ConsoleWindow!.GetVisualDescendants().OfType<CheckBox>().Single(b => Equals(b.Content, "고정"));
            Assert.True(restored.IsChecked);
            restored.IsChecked = false;
            again.Close();

            MainWindow last = new(settings);
            last.Show();
            Settle(last);
            Assert.False(last.ConsoleOpen);
            last.Close();
        });
    }
}
