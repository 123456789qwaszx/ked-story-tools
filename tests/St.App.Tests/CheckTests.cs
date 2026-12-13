namespace St.App.Tests;

/// <summary>점검(K11 M3 — docs/PLAN.md §2.8) — 줄 목록의 딱지와 단추, 고른 줄 아래의 글, 가운데의 경고 딱지.</summary>
public class CheckTests
{
    // 지어낸 대본. t2는 fade_in을 빼먹은 컷인, t3은 사라진 슬롯을 부른다. t1 · t4는 깨끗하다.
    private const string Script =
        "title: A\n---\n" +
        "<<at start slot s1>>\n<<at start cast s1 nazuna>>\n<<at start fade_in s1>>\n" +          // 3 ~ 5
        "가: 하나 #line:t1\n\n" +                                                                // 6
        "<<at start slot s3 win>>\n<<at start cast s3 leafia>>\n<<at start cutin_open win o_sparkle>>\n" + // 8 ~ 10
        "나: 둘 #line:t2\n\n" +                                                                  // 11
        "<<at start cutin_close win>>\n<<at start face s3 05>>\n" +                              // 13 · 14
        "다: 셋 #line:t3\n\n" +                                                                  // 15
        "<<at start face s1 07>>\n" +
        "라: 넷 #line:t4\n===\n";

    private static (MainWindow Window, string Path) Open()
    {
        string dir = Directory.CreateTempSubdirectory("st-check-").FullName;
        string path = Path.Combine(dir, "a.yarn");
        File.WriteAllText(path, Script);

        MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-check-set-").FullName, "settings.json"));
        window.Show();
        window.OpenPath(dir);
        return (window, path);
    }

    private static string[] ListedIds(MainWindow window) => [.. window.StepLines.Select(l => l.Id ?? string.Empty)];

    [Fact]
    public void 걸린_줄의_수가_단추에_서고_켜면_그_줄만_남는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();

            Assert.Equal(2, window.CheckedLineCount);
            Assert.Equal(new[] { "t1", "t2", "t3", "t4" }, ListedIds(window));

            window.SetCheckFilter(true);
            Assert.Equal(new[] { "t1", "t2", "t3" }, ListedIds(window));
            Assert.True(window.StepLine(1));
            Assert.Equal(new[] { "t2", "t3" }, ListedIds(window));
            RenderShots.Save(window, "k11-check-filter");

            window.SetCheckFilter(false);
            Assert.Equal(4, ListedIds(window).Length);
            window.Close();
        });
    }

    [Fact]
    public void 고른_줄_아래에_걸린_것이_서고_그_커맨드에_딱지가_붙는다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, _) = Open();

            window.SelectLine("t3");
            Assert.Equal(new[] { "사라진 슬롯을 부른다 — s3: 13행의 cutin_close win에서 함께 사라졌다" }, window.ShownChecks.ToArray());
            Assert.True(window.CommandChecked(14));
            Assert.False(window.CommandChecked(13));
            RenderShots.Save(window, "k11-check-line");

            window.SelectLine("t2");
            Assert.StartsWith("덮는 화면을 여는데 안의 것이 숨어 있다 — win: leafia(s3)", Assert.Single(window.ShownChecks));
            Assert.True(window.CommandChecked(10));

            window.SelectLine("t4");
            Assert.Empty(window.ShownChecks);
            window.Close();
        });
    }

    [Fact]
    public void 고치면_점검이_따라온다()
    {
        HeadlessUi.Run(() =>
        {
            (MainWindow window, string path) = Open();

            // t3의 face를 본 무대의 s1로 고친다 — 사라진 슬롯을 더는 부르지 않는다.
            window.SelectLine("t3");
            Assert.True(window.SelectCommand("t3/start/expression/0"));
            Assert.True(window.EditField("슬롯", "s1"));
            Assert.Contains("<<at start face s1 05>>", File.ReadAllText(path));

            Assert.Empty(window.ShownChecks);
            Assert.Equal(1, window.CheckedLineCount);
            window.Close();
        });
    }
}
