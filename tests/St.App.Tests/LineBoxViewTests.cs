namespace St.App.Tests;

/// <summary>꼬리표가 고른 글의 모양(docs/PLAN.md §2.11) — 줄 목록의 딱지와 고른 줄의 머리. 걷힌 #letterbox는 문제로 선다.</summary>
public class LineBoxViewTests
{
    // 지어낸 대본 — t1 자막 · t2 기본 · t3 판 없는 대사 · t4 걷힌 꼬리표.
    private const string Script =
        "title: A\n---\n" +
        "<<at start slot s1>>\n<<at start cast s1 nazuna>>\n<<at start fade_in s1>>\n" +
        "가: 하나 #caption #line:t1\n\n" +
        "나: 둘 #line:t2\n\n" +
        "<<at in screen_bars>>\n" +
        "다: [beat=in/]셋 #bare #line:t3\n\n" +
        "라: 넷 #letterbox #line:t4\n===\n";

    [Fact]
    public void 고른_줄의_머리에_글의_모양이_서고_걷힌_꼬리표는_문제다()
    {
        HeadlessUi.Run(() =>
        {
            string dir = Directory.CreateTempSubdirectory("st-box-").FullName;
            File.WriteAllText(Path.Combine(dir, "a.yarn"), Script);

            MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-box-set-").FullName, "settings.json"));
            window.Show();
            window.OpenPath(dir);

            window.SelectLine("t1");
            Assert.Equal("자막", window.ShownBox);
            RenderShots.Save(window, "line-box-caption");

            window.SelectLine("t2");
            Assert.Null(window.ShownBox);

            window.SelectLine("t3");
            Assert.Equal("판 없는 대사", window.ShownBox);

            window.SelectLine("t4");
            Assert.Null(window.ShownBox);
            Assert.Contains(window.ShownProblems, p => p.StartsWith("#letterbox — 줄 태그 #letterbox는 걷혔다", StringComparison.Ordinal));

            window.Close();
        });
    }
}
