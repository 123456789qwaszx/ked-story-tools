using Avalonia.Input;
using Ked.Presentation.Core;

namespace St.App.Tests;

/// <summary>
/// 세우기와 접어 두기(K11 M4 · K12 N-2 — docs/PLAN.md §2.8 · §2.9) — 세우기는 접힌 채 서고, 커맨드마다 접어 두거나 꺼내며, 스텝마다 편다.
/// </summary>
public class SetupTests
{
    private const string Script =
        "title: A\n---\n" +
        "<<at start slot s1>>\n<<at start cast s1 nazuna>>\n<<at start fade_in s1>>\n" +                      // 3 ~ 5
        "<<at start left s1 3.27u 0fr>> // card:E04\n<<at start face s1 05>> // card:E04\n" +                  // 6 · 7
        "가: 하나 #line:t1\n\n" +                                                                             // 8
        "<<at start face s1 07>>\n" +
        "나: 둘 #line:t2\n===\n";

    private static (MainWindow Window, string Path) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-setup-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-setup-set-").FullName, "settings.json"));
        window.Show();
        window.OpenPath(dir);
        window.SelectLine("t1");
        return (window, path);
    }

    private static string[] Shown(MainWindow window) => [.. window.ShownOutline!.Steps.SelectMany(s => s.Commands).Select(c => c.Name)];

    private static int FoldedCount(MainWindow window) => window.ShownOutline!.Steps.Single(s => s.Anchor == "start").Folded.Count;

    [Fact]
    public void 세우기는_접혀_있고_스텝마다_편다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();

            Assert.Equal(new[] { "fade_in", "left", "face" }, Shown(window));
            Assert.Equal(2, FoldedCount(window));
            RenderShots.Save(window, "k12-folded");

            Assert.True(window.ToggleStepFold("start"));
            Assert.True(window.StepExpanded("start"));
            Assert.Equal(new[] { "slot", "cast", "fade_in", "left", "face" }, Shown(window));
            RenderShots.Save(window, "k12-expanded");

            // 다른 줄로 갔다가 돌아오면 그 스텝은 펴진 채다 — 펴는 것은 스텝마다다.
            window.SelectLine("t2");
            Assert.False(window.StepExpanded("start"));
            Assert.Equal(new[] { "face" }, Shown(window));
            window.SelectLine("t1");
            Assert.True(window.StepExpanded("start"));

            Assert.True(window.ToggleStepFold("start"));
            Assert.Equal(new[] { "fade_in", "left", "face" }, Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 편_세우기를_고르고_고친다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.ToggleStepFold("start");

            // slot의 자리를 덮는 화면으로 — 슬롯 칸은 새 이름을 짓는 칸이라 자리별로 묶지 않는다.
            Assert.True(window.SelectCommand("t1/start/setup/0"));
            Assert.Empty(window.FieldSlotGroups("슬롯"));
            Assert.True(window.EditField("무대", "win"));
            Assert.Contains("<<at start slot s1 win>>\n", File.ReadAllText(path));

            // 고친 뒤에도 펴진 채 그 커맨드를 쥐고 있다.
            Assert.True(window.StepExpanded("start"));
            Assert.Equal("t1/start/setup/0", window.PickedCommand?.ToString());

            // 접으면 고른 것을 놓는다 — 가려진 것을 쥐고 있지 않는다.
            window.ToggleStepFold("start");
            Assert.Null(window.PickedCommand);
            window.Close();
        });
    }

    [Fact]
    public void 꺼낸_세우기는_늘_보이고_대본에_open이_남는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.ToggleStepFold("start");

            Assert.True(window.SelectCommand("t1/start/setup/1"));
            Assert.True(window.FoldPicked()!.Changed);
            Assert.Contains("<<at start cast s1 nazuna>> // open\n", File.ReadAllText(path));

            // 꺼낸 것은 고른 채다. 스텝을 접어도 남는다.
            Assert.Equal("t1/start/setup/1", window.PickedCommand?.ToString());
            window.ToggleStepFold("start");
            Assert.Equal(new[] { "cast", "fade_in", "left", "face" }, Shown(window));
            Assert.Equal(1, FoldedCount(window));

            // 다시 접으면 표시가 걷힌다 — 세우기는 표시 없이 접힌다.
            Assert.True(window.SelectCommand("t1/start/setup/1"));
            Assert.True(window.PressKey(Key.H, KeyModifiers.Control));
            Assert.Contains("<<at start cast s1 nazuna>>\n", File.ReadAllText(path));
            Assert.Equal(new[] { "fade_in", "left", "face" }, Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 접어_두면_대본에_fold가_남고_스텝에서_사라진다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            Assert.True(window.SelectCommand("t1/start/placement/0"));
            Assert.True(window.FoldPicked()!.Changed);

            Assert.Contains("<<at start fade_in s1>> // fold\n", File.ReadAllText(path));
            Assert.Equal(new[] { "left", "face" }, Shown(window));
            Assert.Equal(3, FoldedCount(window));
            Assert.Null(window.PickedCommand);

            // 펴서 꺼낸다 — 표시가 걷혀 받은 대본으로 돌아온다.
            window.ToggleStepFold("start");
            Assert.True(window.SelectCommand("t1/start/placement/0"));
            Assert.True(window.FoldPicked()!.Changed);
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 카드를_고르면_카드째_접는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            Assert.True(window.PickCard("E04"));
            Assert.True(window.FoldPicked()!.Changed);

            string text = File.ReadAllText(path);
            Assert.Contains("<<at start left s1 3.27u 0fr>> // card:E04 fold\n", text);
            Assert.Contains("<<at start face s1 05>> // card:E04 fold\n", text);
            Assert.Equal(new[] { "fade_in" }, Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 더하기에서_세우기를_넣으면_그_스텝이_펴진다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.SelectLine("t2");

            // 종류의 맨 끝에 세우기가 있다 — slot · cast · bg_spawn · actor를 낱개로 넣는다.
            Assert.True(window.SelectStep("start"));
            window.ChooseAddKind(CommandKind.Setup);
            Assert.True(window.ChooseAdd("slot"));
            window.FillPending(0, 0, "s9");
            window.FillPending(0, 1, "win");
            Assert.True(window.InsertPending()!.Changed);

            Assert.Contains("<<at start slot s9 win>>\n", File.ReadAllText(path));

            // 세우기는 접힌 채 서지만, 넣은 것이 보이게 그 스텝을 펴 둔다.
            Assert.True(window.StepExpanded("start"));
            Assert.Contains("slot", Shown(window));
            RenderShots.Save(window, "k11-setup-add");
            window.Close();
        });
    }

    [Fact]
    public void 카탈로그에_세우기가_있고_세우기를_고르면_그리로_옮겨_간다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();

            window.ChooseCatalogKind(CommandKind.Setup);
            Assert.Equal(CommandKind.Setup, window.CatalogKind);
            Assert.Contains(window.CatalogShown, e => e.Id == "slot");
            Assert.Contains(window.CatalogShown, e => e.Id == "cast");
            Assert.Contains(window.CatalogShown, e => e.Id == "bg_spawn");
            Assert.Contains(window.CatalogShown, e => e.Id == "actor");

            // 편 세우기를 고르면 카탈로그가 세우기로 옮겨 간다(바꿀 후보는 대개 같은 종류다).
            window.ChooseCatalogKind(CommandKind.Acting);
            window.ToggleStepFold("start");
            Assert.True(window.SelectCommand("t1/start/setup/1"));
            Assert.Equal(CommandKind.Setup, window.CatalogKind);
            window.Close();
        });
    }
}
