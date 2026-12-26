using St.Authoring.Playing;

namespace St.Authoring.Tests;

public class CharacterRigLinkTests
{
    [Fact]
    public void ShotAuthoringIsOnlyResolvedInStoryShots()
    {
        using var temp = new TempRoot();
        L08Project.Create(temp.Path);
        string game = Path.Combine(temp.Path, "game", "script");
        string output = Path.Combine(game, "room.motions.json");
        string Add(string folder)
        {
            Directory.CreateDirectory(folder);
            string target = Path.GetRelativePath(folder, output).Replace('\\', '/');
            File.WriteAllText(Path.Combine(folder, "room.game.json"),
                System.Text.Json.JsonSerializer.Serialize(new { format = "ked-motion-game/1", motions = target }));
            string owner = Path.Combine(folder, "room.motion-authoring.json");
            File.WriteAllText(owner, """{"motions":[{"name":"turn"}]}""");
            return owner;
        }
        Add(game);
        Add(Path.Combine(temp.Path, "motions"));
        Assert.Throws<InvalidOperationException>(() => CharacterRigLink.Resolve(output, "turn"));
        string expected = Add(Path.Combine(temp.Path, "story", "shots"));
        Assert.Equal(expected, CharacterRigLink.Resolve(output, "turn"));
    }

    [Fact]
    public void MatchesOwnerAndPassesSeparateArguments()
    {
        using var temp = new TempRoot();
        string root = temp.Path;
        File.WriteAllText(Path.Combine(root, "ked-project.json"), "{}");
        string motions = Directory.CreateDirectory(Path.Combine(root, "motions")).FullName;
        string output = Path.Combine(root, "game", "motions.json");
        string exe = Path.Combine(root, "Mt.App.exe");
        File.WriteAllText(exe, "");
        File.WriteAllText(Path.Combine(root, "rigger.txt"), exe);
        string Add(string stem, string target)
        {
            File.WriteAllText(Path.Combine(motions, stem + ".game.json"), "{\"format\":\"ked-motion-game/1\",\"motions\":\"../game/" + target + "\"}");
            string file = Path.Combine(motions, stem + ".motion-authoring.json");
            File.WriteAllText(file, "{\"motions\":[{\"name\":\"nod\"}]}");
            return file;
        }
        Add("wrong", "other.json");
        Assert.Throws<InvalidOperationException>(() => CharacterRigLink.Resolve(output, "nod"));
        string owner = Add("모션 1", "motions.json");
        var command = CharacterRigLink.Prepare(output, "nod", root);
        Assert.False(command.UseShellExecute);
        Assert.Equal(new[] { owner, "--motion=nod" }, command.ArgumentList.ToArray());
        Assert.Throws<InvalidOperationException>(() => CharacterRigLink.Resolve(output, "wave"));
        Add("two", "motions.json");
        Assert.Throws<InvalidOperationException>(() => CharacterRigLink.Resolve(output, "nod"));
    }

    private sealed class TempRoot : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("ked motion ").FullName;
        public void Dispose() => Directory.Delete(Path, true);
    }
}
