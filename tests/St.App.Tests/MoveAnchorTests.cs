using Avalonia.Input;

namespace St.App.Tests;

/// <summary>앵커 옮기기(K12 N-3 — docs/PLAN.md §2.9 N5) — 오른쪽의 「앵커」 칸과 Alt+← · Alt+→.</summary>
public class MoveAnchorTests
{
    private const string Script =
        "title: A\n---\n" +
        "<<at start face s1 05>>\n" +
        "<<at start left s1 1u 0fr>> // card:E04 fold\n" +
        "<<at in motion s1 g01_hop>>\n" +
        "가: 하나 [beat=in/]둘 #line:t1\n===\n";

    private static (MainWindow Window, string Path) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-move-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-move-set-").FullName, "settings.json"));
        window.Show();
        window.OpenPath(dir);
        window.SelectLine("t1");
        return (window, path);
    }

    [Fact]
    public void 앵커_칸에서_고르면_그리로_옮기고_그_앵커를_고른다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            Assert.True(window.SelectCommand("t1/start/expression/0"));
            // 앵커는 낱말로 부른다(§2.24) — in은 「둘」 앞의 박자다.
            Assert.True(window.EditField("앵커", "둘"));

            Assert.Contains("<<at in motion s1 g01_hop>>\n<<at in face s1 05>>\n", File.ReadAllText(path));
            Assert.Equal("in", window.PickedAnchor);
            RenderShots.Save(window, "k12-move");

            // 되돌리기 한 칸.
            Assert.True(window.PressKey(Key.Z, KeyModifiers.Control));
            Assert.Equal(Script, File.ReadAllText(path));
            window.Close();
        });
    }

    [Fact]
    public void 단축키로_앞뒤_앵커로_옮긴다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            Assert.True(window.SelectCommand("t1/in/acting/0"));
            Assert.True(window.PressKey(Key.Left, KeyModifiers.Alt));
            Assert.Contains("<<at start motion s1 g01_hop>>\n", File.ReadAllText(path));

            // 맨 앞 앵커에서 더 앞으로는 가지 않는다.
            Assert.True(window.SelectCommand("t1/start/expression/0"));
            Assert.False(window.PressKey(Key.Left, KeyModifiers.Alt));
            window.Close();
        });
    }

    [Fact]
    public void 접힌_것을_옮기면_그_스텝을_펴_둔다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            window.ToggleStepFold("start");
            Assert.True(window.SelectCommand("t1/start/placement/0"));
            Assert.NotNull(window.MovePicked("in"));

            Assert.Contains("<<at in left s1 1u 0fr>> // card:E04 fold\n", File.ReadAllText(path));
            Assert.True(window.StepExpanded("in"));
            window.Close();
        });
    }
}
