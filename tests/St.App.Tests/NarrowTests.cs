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

            Assert.Equal(new[] { "대본 폴더 열기…", "이야기 잇기…", "다시 읽기 (F5)", "카드 폴더…", "카탈로그 칸 (F2)", "설정 · 단축키 (F1)" }, window.MenuItems);
            Assert.True(window.CatalogMenuChecked);

            Assert.True(window.PressKey(Key.F2));
            Assert.False(window.CatalogOpen);
            Assert.False(window.CatalogMenuChecked);
            window.Close();
        });
    }
}
