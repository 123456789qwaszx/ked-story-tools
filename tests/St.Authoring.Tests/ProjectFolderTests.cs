using St.Authoring.Composing;
using St.Cli;

namespace St.Authoring.Tests;

public class ProjectFolderTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"format\":\"ked-project/1\"}")]
    [InlineData("{\"format\":\"ked-project/2\",\"format\":\"ked-project/2\"}")]
    public void BadManifestCannotCreateStaging(string text)
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(root, ProjectFolder.FileName), text);
        Assert.Throws<InvalidDataException>(() => ComposeSettings.FromRoot(root));
        Assert.Empty(Directory.GetDirectories(root));
    }

    [Fact]
    public void FixedPathsOnly()
    {
        string root = Directory.CreateTempSubdirectory().FullName;
        L08Project.Create(root);
        var paths = ComposeSettings.FromRoot(root);
        Assert.Equal(paths, ComposeSettings.Load(paths.Staging));
        Assert.Throws<InvalidDataException>(() => ComposeSettings.Load(Path.Combine(root, "stories", "a", "staging")));
        Assert.Throws<InvalidDataException>(() => ComposeSettings.Load(paths.Game));
        Assert.Equal(2, StCli.Run(["compose", paths.Staging, "--out", root], TextWriter.Null, TextWriter.Null));
        Directory.CreateDirectory(paths.Staging);
        File.WriteAllText(Path.Combine(paths.Staging, "compose.json"), """{"out":"../.."}""");
        Assert.Equal(Path.Combine(root, "game", "script"), ComposeSettings.Load(paths.Staging)!.Game);
    }
}
