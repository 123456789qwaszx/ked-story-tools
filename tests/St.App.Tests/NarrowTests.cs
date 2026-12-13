using Ked.Presentation.Core;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using St.Authoring.Settings;

namespace St.App.Tests;

/// <summary>
/// 좁은 창에서 실제로 작업한다(docs/PLAN.md §2.21 — 세로형 연출 편집기 4단계) — 큰 플레이어 · 디렉터 곁에 작게 띄우는 보조 툴.
/// </summary>
public class NarrowTests
{
    // 지어낸 대본 — t0에서 다인(dain)을 세운다. t1: start에 표정 04 · 카메라, 글자 앵커 a(「손님이」 앞)에 05. t2 · t3은 다음 줄.
    private const string Script =
        "title: T\n---\n" +
        "<<at in cast s1 dain a 03>>\n다인: 수레는 곧 옵니다. #line:t0\n\n" +
        "<<at start face s1 04>>\n<<at start shot_zoom 1.2 0.4s>>\n<<at a face s1 05>>\n" +
        "다인: 그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 곧 온다고만 하세요. #line:t1\n\n" +
        "마루: 가만히 기다리기만 하라고… #line:t2\n\n" +
        "<<at start face s1 05>>\n다인: 네. 아무것도 하지 않는 게 돕는 겁니다. #line:t3\n===\n";

    internal static (MainWindow Window, string Path, string Settings) Open(double width, double height, string? settings = null)
    {
        string dir = Directory.CreateTempSubdirectory("st-narrow-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        settings ??= Path.Combine(Directory.CreateTempSubdirectory("st-narrow-set-").FullName, "settings.json");
        MainWindow window = new(settings) { Width = width, Height = height };
        window.Show();
        window.OpenPath(dir);
        Assert.True(window.SelectLine("t1"));
        Settle(window);
        return (window, path, settings);
    }

    internal static void Settle(MainWindow window)
    {
        window.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.UpdateLayout();
    }

    [Fact]
    public void 도구_모음은_재생과_되돌리기만_단추로_두고_나머지는_메뉴에_있다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(1660, 860);

            Assert.Equal(new[] { "대본 폴더 열기…", "이야기 잇기…", "다시 읽기 (F5)", "카드 폴더…", "카탈로그 칸 (F2)", "게임 yarn 덮어쓰기", "설정 · 단축키 (F1)" }, window.MenuItems);
            Assert.True(window.CatalogMenuChecked);

            Assert.True(window.PressKey(Key.F2));
            Assert.False(window.CatalogOpen);
            Assert.False(window.CatalogMenuChecked);
            window.Close();
        });
    }
    private static void Resize(MainWindow window, double width, double height)
    {
        window.Width = width;
        window.Height = height;
        Settle(window);
    }

    [Fact]
    public void 폭이_모자라면_카탈로그_오른쪽_속성의_차례로_임시로_줄이고_넓히면_돌아온다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, string settings) = Open(1660, 860);
            window.SetInspectorAtBottom(false);
            window.SetInspectorWidth(340);
            window.SetCatalogWidth(280);
            Settle(window);
            Assert.Equal((false, false), window.Compacted);

            // 900 — 카탈로그만 숨는다(펴 두기로 한 것은 그대로).
            Resize(window, 900, 860);
            Assert.Equal((true, false), window.Compacted);
            Assert.Equal(0, window.ActualWidths.Catalog);
            Assert.True(window.CatalogOpen);

            // 600 — 오른쪽에 두었던 속성이 아래로 온다. 가운데는 최소 폭을 지킨다.
            Resize(window, 600, 750);
            Assert.Equal((true, true), window.Compacted);
            Assert.True(window.InspectorAtBottom);
            Assert.True(window.InspectorPrefersRight);
            Assert.True(window.ActualWidths.Center >= 320);
            RenderShots.Save(window, "w2-narrow-494");

            // 넓히면 사람이 정한 대로 돌아온다.
            Resize(window, 1660, 860);
            Assert.Equal((false, false), window.Compacted);
            Assert.Equal(280, window.ActualWidths.Catalog, 0);
            Assert.False(window.InspectorAtBottom);

            // 좁은 채로 닫아도 넓은 창의 설정을 덮지 않는다.
            Resize(window, 494, 750);
            window.Close();
            WindowLayout layout = ToolSettings.Load(settings).Window!;
            Assert.False(layout.CatalogClosed);
            Assert.Equal(280, layout.Catalog);
            Assert.True(layout.InspectorRight);
            Assert.Equal(340, layout.Right);
        });
    }

    [Fact]
    public void 좁은_창의_F2는_겹친_칸으로_열고_Ctrl_F는_위쪽의_찾기_칸으로_간다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(494, 750);
            Assert.Equal((true, false), window.Compacted);
            double center = window.ActualWidths.Center;

            Assert.True(window.PressKey(Key.F2));
            Settle(window);
            Assert.Equal(MainWindow.DrawerKind.Catalog, window.Drawer);
            Assert.Equal(center, window.ActualWidths.Center, 0);
            RenderShots.Save(window, "w2-drawer-catalog");

            // Esc — 겹친 칸이 먼저 닫힌다.
            Assert.True(window.PressKey(Key.Escape));
            Assert.Equal(MainWindow.DrawerKind.None, window.Drawer);

            // Ctrl+F — 위쪽의 찾기 칸으로. 찾은 줄을 고르면 창이 닫히고 그 줄로 간다.
            Assert.True(window.PressKey(Key.F, KeyModifiers.Control));
            Settle(window);
            Assert.True(window.SearchBox.IsFocused);
            window.SearchFor("가만히");
            Assert.True(window.PickSearchResult("t2"));
            Assert.Equal("line:t2", window.ShownOutline!.Line.LineId);

            // F3은 걷었다.
            Assert.False(window.PressKey(Key.F3));
            window.Close();
        });
    }

    [Fact]
    public void 좁은_창에서_카탈로그의_항목을_누르면_겹친_칸을_닫고_아래_칸에_선다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(494, 750);

            Assert.True(window.PressKey(Key.F2));
            Assert.True(window.AddFromCatalog("pose"));
            Assert.Equal(MainWindow.DrawerKind.None, window.Drawer);
            Assert.True(window.PaneOpen);
            Assert.Equal("pose", Assert.Single(window.Pending).Spec.Name);
            window.Close();
        });
    }

    [Fact]
    public void 옆_칸을_편_설정으로_좁게_시작해도_가운데가_서고_설정은_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            string settings = Path.Combine(Directory.CreateTempSubdirectory("st-narrow-start-").FullName, "settings.json");
            File.WriteAllText(settings, """{ "window": { "width": 494, "height": 750, "left": 380, "right": 340, "catalog": 280, "inspectorRight": true } }""");

            (MainWindow window, _, _) = Open(494, 750, settings);
            Assert.Equal((true, true), window.Compacted);
            Assert.True(window.ActualWidths.Center >= 320);
            Assert.True(window.InspectorAtBottom);
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.PaneOpen);
            window.Close();

            // 옛 설정의 왼쪽 칸(left)은 읽고 버린다.
            WindowLayout layout = ToolSettings.Load(settings).Window!;
            Assert.True(layout.InspectorRight);
            Assert.Equal(340, layout.Right);
            Assert.False(layout.CatalogClosed);
        });
    }
    [Fact]
    public void 창은_폭_420까지_줄고_그때도_가운데가_창_안에_선다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(420, 700);
            Assert.Equal(420, window.Bounds.Width, 0);
            (double center, double inspector, double catalog) = window.ActualWidths;
            Assert.True(center + inspector + catalog <= 420 + 0.5, $"{center} + {inspector} + {catalog}");
            Assert.True(center >= 320);

            // 아래 칸이 열려도 대사 칸 · 타임라인 · 아래 칸이 저마다 굴린다.
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Settle(window);
            Assert.True(window.PaneOpen);
            Assert.True(window.LineScroll.Bounds.Height >= MainWindow.ScriptMin - 0.5);
            Assert.True(window.TimelineShownHeight >= MainWindow.TimelineMin - 0.5);
            window.Close();
        });
    }
    [Fact]
    public void 처음은_한_줄_보기이고_연속_보기는_앞뒤_대사를_요약으로_세우며_누르면_그_줄로_간다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, string settings) = Open(494, 750);
            Assert.False(window.ContinuousView);
            Assert.Empty(window.ShownNeighbors);

            window.SetContinuousView(true);

            // t1의 앞은 t0 하나(처음 줄), 뒤는 t2 · t3 — 이야기 차례.
            Assert.Equal(new[] { "t0", "t2", "t3" }, window.ShownNeighbors.Select(n => n.Line.Id));
            Assert.Equal(new[] { true, false, false }, window.ShownNeighbors.Select(n => n.Before));
            Assert.Equal(new[] { "dain 표정 05" }, MainWindow.SummaryOf(window.ShownNeighbors[2].Line).Select(s => s.Text));
            Assert.Empty(MainWindow.SummaryOf(window.ShownNeighbors[1].Line));
            RenderShots.Save(window, "w4-continuous");

            // 누르면 그 줄로 — 고치는 대상은 목록의 고른 줄이다.
            Assert.True(window.GoToNeighbor("t3"));
            Assert.Equal("line:t3", window.ShownOutline!.Line.LineId);
            Assert.Equal(new[] { "t1", "t2" }, window.ShownNeighbors.Select(n => n.Line.Id));
            window.Close();

            Assert.True(ToolSettings.Load(settings).ContinuousView);
        });
    }

    [Fact]
    public void 거르기를_켠_연속_보기는_걸린_줄의_차례이고_건너뛴_대사를_센다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(494, 750);
            window.SetContinuousView(true);

            // 표정이 있는 줄만 — t1 · t3, 그 사이에 t2 하나를 건너뛴다. t0(세우기만)은 빠진다.
            window.SetKinds(CommandKind.Expression);
            window.SetOnlyWithKind(true);
            Assert.True(window.SelectLine("t1"));
            Assert.Equal(new[] { "t3" }, window.ShownNeighbors.Select(n => n.Line.Id));
            Assert.Equal(new[] { 1 }, window.ShownNeighbors.Select(n => n.Skipped));
            RenderShots.Save(window, "w4-continuous-skipped");

            Assert.True(window.GoToNeighbor("t3"));
            Assert.Equal("line:t3", window.ShownOutline!.Line.LineId);
            window.Close();
        });
    }
}
