using Ked.Presentation.Core;

namespace St.App.Tests;

/// <summary>세우기(K11 M4 — docs/PLAN.md §2.8) — 평소엔 접혀 있고, 펴면 다른 커맨드처럼 고르고 고친다.</summary>
public class SetupTests
{
    private const string Script =
        "title: A\n---\n" +
        "<<at start slot s1>>\n<<at start cast s1 nazuna>>\n<<at start fade_in s1>>\n" +   // 3 ~ 5
        "가: 하나 #line:t1\n\n" +                                                         // 6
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

    [Fact]
    public void 평소엔_접혀_있고_펴면_보인다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();

            Assert.False(window.SetupOpen);
            Assert.Equal(new[] { "fade_in" }, Shown(window));
            Assert.Equal(2, window.ShownOutline!.Steps.Single(s => s.Anchor == "start").Others[CommandKind.Setup]);
            RenderShots.Save(window, "k11-setup-folded");

            window.ToggleSetup();
            Assert.True(window.SetupOpen);
            Assert.Equal(new[] { "slot", "cast", "fade_in" }, Shown(window));
            RenderShots.Save(window, "k11-setup-open");

            // 다른 줄로 옮겨도 펴져 있다 — 그 줄에는 세우기가 없을 뿐이다.
            window.SelectLine("t2");
            Assert.True(window.SetupOpen);
            Assert.Equal(new[] { "face" }, Shown(window));

            window.SelectLine("t1");
            window.ToggleSetup();
            Assert.Equal(new[] { "fade_in" }, Shown(window));
            window.Close();
        });
    }

    [Fact]
    public void 편_세우기를_고르고_고친다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.ToggleSetup();

            // slot의 자리를 덮는 화면으로 — 슬롯 칸은 새 이름을 짓는 칸이라 자리별로 묶지 않는다.
            Assert.True(window.SelectCommand("t1/start/setup/0"));
            Assert.Empty(window.FieldSlotGroups("슬롯"));
            Assert.True(window.EditField("무대", "win"));
            Assert.Contains("<<at start slot s1 win>>\n", File.ReadAllText(path));

            // 고친 뒤에도 펴진 채 그 커맨드를 쥐고 있다.
            Assert.True(window.SetupOpen);
            Assert.Equal("t1/start/setup/0", window.PickedCommand?.ToString());

            // 접으면 고른 것을 놓는다 — 가려진 것을 쥐고 있지 않는다.
            window.ToggleSetup();
            Assert.Null(window.PickedCommand);
            window.Close();
        });
    }
    [Fact]
    public void 더하기에서_세우기를_넣으면_펴진다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();
            window.SelectLine("t2");
            Assert.False(window.SetupOpen);

            // 종류의 맨 끝에 세우기가 있다 — slot · cast · bg_spawn · actor를 낱개로 넣는다.
            Assert.True(window.SelectStep("start"));
            window.ChooseAddKind(CommandKind.Setup);
            Assert.True(window.ChooseAdd("slot"));
            window.FillPending(0, 0, "s9");
            window.FillPending(0, 1, "win");
            Assert.True(window.InsertPending()!.Changed);

            Assert.Contains("<<at start slot s9 win>>\n", File.ReadAllText(path));

            // 넣은 것이 접혀 사라지지 않게 펴 둔다.
            Assert.True(window.SetupOpen);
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

            // 펴진 세우기를 고르면 카탈로그가 세우기로 옮겨 간다(바꿀 후보는 대개 같은 종류다).
            window.ChooseCatalogKind(CommandKind.Acting);
            window.ToggleSetup();
            Assert.True(window.SelectCommand("t1/start/setup/1"));
            Assert.Equal(CommandKind.Setup, window.CatalogKind);
            window.Close();
        });
    }
}
