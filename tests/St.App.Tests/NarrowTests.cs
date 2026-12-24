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

            Assert.Equal(new[] { "프로젝트 또는 대본 폴더 열기…", "이야기 잇기… (고급)", "다시 읽기 (F5)", "카드 폴더…", "카탈로그 · 명세 (F2)", "게임 yarn 덮어쓰기", "설정 · 단축키 (F1)" }, window.MenuItems);
            Assert.False(window.CatalogMenuChecked);
            Assert.True(window.PressKey(Key.F2));
            Assert.True(window.CatalogOpen);
            Assert.True(window.CatalogMenuChecked);
            Assert.True(window.PressKey(Key.F2));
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
    public void 창을_줄이면_명세_공간을_남기고_늘리면_카탈로그_폭을_복원한다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, string settings) = Open(1660, 860);
            window.SetCatalogWidth(480);
            Assert.True(window.PressKey(Key.F2));
            Resize(window, 420, 750);
            Assert.True(window.CatalogOpen);
            Assert.InRange(window.CatalogPaneWidth, 156, 178);
            Assert.Equal(420, window.EditorWidth, 0);
            Resize(window, 1660, 860);
            Assert.True(window.CatalogOpen);
            Assert.Equal(480, window.CatalogPaneWidth, 0);
            Assert.Equal(1660, window.EditorWidth, 0);
            window.Close();
            Assert.Equal(480, ToolSettings.Load(settings).Window!.Catalog);
        });
    }

    [Fact]
    public void 좁은_창의_F2는_명세와_함께_열고_Ctrl_F는_위쪽의_찾기_칸으로_간다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(494, 750);
            Assert.False(window.CatalogOpen);
            double center = window.EditorWidth;

            Assert.True(window.PressKey(Key.F2));
            Settle(window);
            Assert.True(window.CatalogOpen);
            Assert.Equal(center, window.EditorWidth, 0);
            RenderShots.Save(window, "w2-drawer-catalog");

            // Esc — 카탈로그와 명세가 닫힌다.
            Assert.True(window.PressKey(Key.Escape));
            Assert.False(window.CatalogOpen);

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
    public void 좁은_창에서_카탈로그의_항목을_누르면_목록과_명세가_함께_남는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(494, 750);

            Assert.True(window.PressKey(Key.F2));
            Assert.True(window.AddFromCatalog("pose"));
            Assert.True(window.CatalogOpen);
            Assert.NotNull(window.HighlightedCatalogRow);
            Assert.True(window.ConsoleOpen);
            Assert.Equal("pose", Assert.Single(window.Pending).Spec.Name);
            window.Close();
        });
    }

    [Fact]
    public void 기존_카탈로그_폭을_기억하고_닫힌_채로_시작한다()
    {
        HeadlessUi.Run(() =>
        {
            string settings = Path.Combine(Directory.CreateTempSubdirectory("st-narrow-start-").FullName, "settings.json");
            File.WriteAllText(settings, """{ "window": { "width": 494, "height": 750, "left": 380, "right": 340, "catalog": 280, "inspectorRight": true } }""");

            (MainWindow window, _, _) = Open(494, 750, settings);
            Assert.False(window.CatalogOpen);
            Assert.True(window.EditorWidth >= 320);
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.InlineOpen);
            Assert.Contains("표정", window.InspectorFields);
            window.Close();

            // 옛 설정의 왼쪽 칸(left) · 오른쪽 속성 칸(right · inspectorRight)은 읽고 버린다.
            WindowLayout layout = ToolSettings.Load(settings).Window!;
            Assert.Equal(280, layout.Catalog);
            Assert.True(layout.CatalogClosed);
        });
    }
    [Fact]
    public void 창은_폭_420까지_줄고_그때도_가운데가_창_안에_선다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, _) = Open(420, 700);
            Assert.Equal(420, window.Bounds.Width, 0);
            double center = window.EditorWidth;
            Assert.True(center >= 320);

            // 커맨드를 골라도 속성을 본문에 붙여도 대사 칸 · 타임라인이 저마다 최소를 지킨다.
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Settle(window);
            Assert.True(window.ConsoleOpen);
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
            Assert.Equal(new[] { "t0", "t1", "t2" }, window.ShownNeighbors.Select(n => n.Line.Id));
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
