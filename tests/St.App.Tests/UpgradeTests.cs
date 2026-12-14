namespace St.App.Tests;

public class UpgradeTests
{
    [Fact]
    public void 옛_표기는_누를_때_파일_하나를_옮기고_한_번에_되돌린다()
    {
        HeadlessUi.Run(() =>
        {
            const string old = """
                title: T
                ---
                <<at start slot s1 stage00 mid>>
                <<at start size s1 front keep_y 10fr>>
                가람: 여기가 맞는 것 같은데. #line:t1
                <<at start stage_dim far 0.5>>
                가람: 저쪽을 한번 볼까? #line:t2
                ===
                """;
            string dir = Directory.CreateTempSubdirectory("st-upgrade-").FullName;
            string path = Path.Combine(dir, "a.yarn");
            File.WriteAllText(path, old);
            MainWindow window = new(Path.Combine(dir, "settings.json")) { Width = 420, Height = 790 };
            window.Show();
            try
            {
                window.OpenPath(dir);
                window.SetCatalogOpen(false);
                NarrowTests.Settle(window);
                Assert.Equal(3, window.OldNotation.Count);
                Assert.Equal(old, File.ReadAllText(path));
                RenderShots.Save(window, "upgrade-420");
                Assert.True(window.UpgradeCurrentFile());
                Assert.Null(Assert.Single(window.OldNotation).After);
                Assert.False(window.UpgradeCurrentFile());
                Assert.Equal(old.Replace("stage00 mid", "stage00 14").Replace("size s1 front keep_y", "depth s1 16"), File.ReadAllText(path));
                Assert.True(window.Undo());
                Assert.Equal(old, File.ReadAllText(path));
                Assert.Equal(3, window.OldNotation.Count);
                Assert.False(window.Undo());
                Assert.True(window.Redo());
                Assert.Single(window.OldNotation);
            }
            finally
            {
                window.Close();
            }
        });
    }
}
