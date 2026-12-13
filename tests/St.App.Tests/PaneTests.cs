using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Ked.Presentation.Core;
using St.Authoring.Settings;

namespace St.App.Tests;

/// <summary>
/// 추가와 속성을 아래에서 연다(docs/PLAN.md §2.20 — 세로형 연출 편집기 3단계) — 오른쪽 칸 없이 고르고 · 더하고 · 고치고 · 빼고, 닫는다.
/// </summary>
public class PaneTests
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
        string dir = Directory.CreateTempSubdirectory("st-pane-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        string catalog = Directory.CreateTempSubdirectory("st-pane-catalog-").FullName;
        File.WriteAllText(Path.Combine(catalog, "kinds.json"), Kinds);
        File.WriteAllText(Path.Combine(catalog, "cards.json"), Cards);

        settings ??= Path.Combine(Directory.CreateTempSubdirectory("st-pane-set-").FullName, "settings.json");
        MainWindow window = new(settings) { Width = 1400, Height = 820 };
        window.Show();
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
    public void 처음_속성은_아래_칸이고_닫혀_있다가_커맨드를_고르면_열리며_고쳐도_열린_채다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();

            // 오른쪽 칸은 띠도 없이 숨고, 닫힌 아래 칸은 자리를 차지하지 않는다.
            Assert.True(window.InspectorAtBottom);
            Assert.False(window.PaneOpen);
            Assert.Equal(0, window.ActualWidths.Inspector);
            Assert.False(window.InspectorStripShown);

            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Settle(window);
            Assert.True(window.PaneOpen);
            Assert.Equal("표정 변경 · dain", window.PaneTitle);
            Assert.Contains("표정", window.InspectorFields);

            // 칸을 고치면 바로 파일에 쓰고 — 다시 읽는 동안에도 아래 칸은 열린 채다.
            Assert.True(window.EditField("표정", "06"));
            Assert.Contains("<<at a face s1 06>>", File.ReadAllText(path));
            Assert.True(window.PaneOpen);
            Assert.Equal("t1/a/expression/0", window.PickedCommand!.Value.ToString());
            RenderShots.Save(window, "t3-pane-command");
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
            Assert.False(window.PaneOpen);

            Assert.True(window.OpenAdd());
            Settle(window);
            Assert.True(window.PaneOpen);
            Assert.Equal("「손님이」 앞", window.PaneTitle);

            // 자주 쓴 것 — 이 파일에서 많이 쓴 face가 맨 앞이다.
            Assert.Equal("face", window.QuickEntries()[0].Id);
            RenderShots.Save(window, "t3-pane-quick");

            // 고르면 그 커맨드의 칸만 — 종류를 고르지 않았다.
            Assert.True(window.QuickAdd("face"));
            MainWindow.PendingCommand pending = Assert.Single(window.Pending);
            Assert.Equal("a", pending.Anchor);
            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "표정", "07"));
            RenderShots.Save(window, "t3-pane-pending");

            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("<<at a face s1 05>>\n<<at a face s1 07>>\n다인:", File.ReadAllText(path));
            Assert.Empty(window.Pending);
            Assert.True(window.PaneOpen);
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
    public void 여럿을_골라_아래_칸에서_보고_한꺼번에_뺀다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            string original = File.ReadAllText(path);

            Assert.True(window.SelectCommand("t1/start/expression/0"));
            Assert.True(window.SelectCommand("t1/a/expression/0", KeyModifiers.Control));
            Assert.True(window.PaneOpen);
            Assert.Equal("커맨드 2개", window.PaneTitle);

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
    public void Esc는_아래_칸을_닫고_채우던_것을_버리며_쓴_고침은_남아_되돌린다()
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
            Assert.False(window.PaneOpen);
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
    public void 다른_줄로_가면_채우던_것을_버리고_아래_칸을_닫는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _, _) = Open();
            Assert.True(window.OpenAdd("a"));
            Assert.True(window.QuickAdd("face"));
            Assert.True(window.TypePending(0, "슬롯", "s1"));

            Assert.True(window.PressKey(Key.R));
            Assert.Equal("line:t0", window.ShownOutline!.Line.LineId);
            Assert.False(window.PaneOpen);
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
    public void 낱말을_골라_연출_추가를_누르면_그_자리의_더하기가_열리고_넣지_않고_닫으면_되돌린다()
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

            Assert.True(window.PaneOpen);
            Assert.Equal(name, window.FreshBeat);
            Assert.Equal("「곧」 앞", window.PaneTitle);
            Assert.Equal(original, File.ReadAllText(path));

            // 더하지 않고 닫는다 — 새 박자는 되돌린다(§2.22 R5).
            Assert.True(window.PressKey(Key.Escape));
            Assert.False(window.PaneOpen);
            Assert.Null(window.PickedAnchor);
            Assert.Equal(original, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 속성을_오른쪽으로_옮기면_칸은_그_자리에만_서고_기억한다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _, string settings) = Open();
            Control bottom = window.InspectorHost!;
            Assert.True(window.SelectCommand("t1/a/expression/0"));

            window.SetInspectorAtBottom(false);
            Settle(window);
            Control right = window.InspectorHost!;
            Assert.NotSame(bottom, right);
            Assert.Null(((ScrollViewer)bottom).Content);
            Assert.False(window.PaneOpen);
            Assert.True(window.ActualWidths.Inspector >= 240);
            Assert.Contains("표정", window.InspectorFields);

            // 오른쪽이면 커맨드를 골라도 아래 칸은 열리지 않는다. F4는 오른쪽 칸을 접고 편다.
            Assert.True(window.SelectCommand("t1/start/expression/0"));
            Assert.False(window.PaneOpen);
            Assert.True(window.PressKey(Key.F4));
            Assert.False(window.InspectorOpen);
            window.Close();
            Assert.True(ToolSettings.Load(settings).Window!.InspectorRight);

            (MainWindow again, _, _, _) = Open(settings);
            Assert.False(again.InspectorAtBottom);
            again.SetInspectorAtBottom(true);
            Assert.True(again.SelectCommand("t1/a/expression/0"));
            Assert.True(again.PaneOpen);
            Assert.True(again.PressKey(Key.F4));
            Assert.False(again.PaneOpen);
            again.Close();
        });
    }

    [Fact]
    public void 한_시점_카드는_낱말에_간격까지_한번에_붙고_오른쪽_칸을_접으면_초안만_버린다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, string catalog, _) = Open();
            Assert.True(window.SetCatalog(catalog));
            window.SetInspectorAtBottom(false);
            Assert.True(window.ClickWord(window.ShownWords.First(w => w.Label == "물으면").Index));
            Assert.True(window.QuickAdd("E04"));
            window.ClickInspectorFold(false);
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
}
