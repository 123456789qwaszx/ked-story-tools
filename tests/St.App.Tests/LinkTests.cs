using St.Authoring.Composing;

namespace St.App.Tests;

public class LinkTests
{
    [Fact]
    public void ProjectAndWorkspaceShareStagingAndCancelCreatesNothing()
    {
        HeadlessUi.Run(() =>
        {
            string root = Directory.CreateTempSubdirectory("한글 작품 ").FullName;
            L08Project.Create(root);
            var paths = ComposeSettings.FromRoot(root);
            Directory.CreateDirectory(paths.Dialogue);
            File.WriteAllText(Path.Combine(paths.Dialogue, "room.yarn"), "title: ch01_s01_ep01\n---\n대사 #line:one\n===\n");
            var window = new MainWindow(Path.Combine(root, "settings.json"), root, workspace: true);
            window.Show();
            try
            {
                Assert.NotNull(window.StartDialog);
                window.StartDialog.Close();
                Assert.False(Directory.Exists(paths.Staging));
                window.OpenStartPath(paths.Staging);
                window.BeginStaging(paths, "one");
                Assert.StartsWith(paths.Staging, window.PathLine);
                Assert.False(File.Exists(Path.Combine(paths.Game, "room.yarn")));
                Assert.Equal("one", window.SelectedLine?.Id);
            }
            finally { window.Close(); }
        });
    }
}
