using System.Text.Json;

internal static class L08Project
{
    public static void Create(string root, params string[] titles)
    {
        File.WriteAllText(Path.Combine(root, "ked-project.json"), JsonSerializer.Serialize(new
        {
            format = "ked-project/2", projectId = Guid.NewGuid().ToString("N"), name = "한글 시험",
            template = new { id = "ked-template-classic", version = "1.0.0", fingerprint = new string('a', 64), contentVersion = 1, saveVersion = 1 }
        }));
        Script(root, titles);
    }

    public static void Script(string root, params string[] titles)
    {
        if (titles.Length == 0) titles = ["ch01_s01_ep01"];
        string folder = Directory.CreateDirectory(Path.Combine(root, "game", "script")).FullName;
        File.WriteAllText(Path.Combine(folder, "index.json"),
            """{"format":"ked-script/1","chapters":["ch01.progression.json"],"startChapterId":"ch01"}""");
        File.WriteAllText(Path.Combine(folder, "ch01.progression.json"), JsonSerializer.Serialize(new
        {
            ChapterId = "ch01", StartEpisodeId = titles[0],
            Nodes = titles.Select(t => new { EpisodeId = t, DialogueEntryId = t, NextOptions = Array.Empty<object>() })
        }));
    }
}
