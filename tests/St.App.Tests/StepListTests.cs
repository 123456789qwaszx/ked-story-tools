using Avalonia.Headless;
using Avalonia.Input;
using St.Authoring.Settings;

namespace St.App.Tests;

/// <summary>
/// 앵커별 상세 목록을 접는다(docs/PLAN.md §2.22 ⑤ — 구현안 5단계). 처음은 접혀 있고, 펴고 접은 것은 설정에 남는다.
/// 접혀 있어도 앞 앵커 · 간격만 있는 앵커 · 빈 박자 · 문제 · 고르기 · 옮기기 · 복사가 대사의 글자 · 타임라인 · 아래 칸으로 된다.
/// </summary>
public class StepListTests
{
    // t1: 앞 앵커 in(간격만), start에 표정 · 접은 카메라, a에 표정, 빈 박자 b, 읽지 못하는 커맨드.
    private const string Script =
        "title: T\n---\n" +
        "<<at in cast s1 dain a 03>>\n다인: 수레는 곧 옵니다. #line:t0\n\n" +
        "<<gap in 12fr>>\n<<at start face s1 04>>\n<<at start shot_zoom 1.2 0.4s>> // fold\n<<at a face s1 05>>\n<<at a no_such_command 1>>\n" +
        "다인: [beat=in/]그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 [beat=b/]곧 온다고만 하세요. #line:t1\n===\n";

    private static (MainWindow Window, string Path, string Settings) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-steps-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);
        string settings = Path.Combine(Directory.CreateTempSubdirectory("st-steps-set-").FullName, "settings.json");

        MainWindow window = new(settings) { Width = 1200, Height = 820 };
        window.Show();
        window.OpenPath(dir);
        Assert.True(window.SelectLine("t1"));
        Settle(window);
        return (window, path, settings);
    }

    private static void Settle(MainWindow window)
    {
        window.UpdateLayout();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        window.UpdateLayout();
    }

    [Fact]
    public void 처음은_접혀_있고_펴고_접은_것은_설정에_남는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _, string settings) = Open();
            Assert.False(window.StepListOpen);
            Assert.Equal(0, window.ShownStepRows);
            Assert.Equal("앵커 5 · 커맨드 3 · 접어 둔 것 1", window.StepListLabel);
            RenderShots.Save(window, "r9-steps-closed");

            window.SetStepListOpen(true);
            Assert.Equal(window.ShownOutline!.Steps.Count, window.ShownStepRows);
            Assert.Equal(MainWindow.BottomTab.Commands, window.ActiveTab);
            window.Close();

            Assert.True(ToolSettings.Load(settings).StepListOpen);
        });
    }

    [Fact]
    public void 접혀_있어도_앞_앵커와_빈_박자와_문제와_고르기_옮기기_복사가_된다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _) = Open();
            Assert.Equal(0, window.ShownStepRows);

            // 앞 앵커 in(간격만) — 타임라인의 핀과 고르기 칸에 선다. 고르면 아래 칸의 간격이 보인다.
            Assert.NotNull(window.AnchorPinOf("in"));
            Assert.True(window.ChooseTimelineAnchor("in"));
            Assert.Equal("in", window.PickedAnchor);

            // 빈 박자 b — 대사의 흐린 밑줄(「곧」). 문제(읽지 못하는 커맨드)는 접어도 가운데에 선다.
            Assert.Equal("곧", window.AnchorWord("b"));
            Assert.Contains("b", window.ShownEmptyBeats);
            Assert.NotEmpty(window.ShownProblems);

            // 여럿 고르기 · 복사 · 옮기기 — 타임라인의 막대와 단축키로.
            Assert.True(window.SelectCommand("t1/start/expression/0"));
            Assert.True(window.SelectCommand("t1/a/expression/0", KeyModifiers.Control));
            Assert.Equal(2, window.PickedCommands.Count);
            Assert.Equal(2, window.CopyPicked());
            Assert.True(window.SelectCommand("t1/a/expression/0"));
            Assert.True(window.MovePickedBy(-1)!.Changed);
            Assert.Contains("<<at start face s1 05>>", File.ReadAllText(path));
            Assert.True(window.Undo());
            window.Close();
        });
    }

    [Fact]
    public void 타임라인에서_접힌_막대를_누르면_파일을_바꾸지_않고_속성을_연다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path, _) = Open();
            var bar = window.ShownTimeline!.Bars.Single(b => b.Name == "shot_zoom");
            window.PickCommand(bar.Address);
            Settle(window);
            Assert.True(window.StepExpanded("start"));
            Assert.Equal(bar.Address, window.PickedCommand);
            Assert.False(window.ConsoleEmpty);
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }
}
