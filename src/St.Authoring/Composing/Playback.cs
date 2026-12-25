using System.Text.Json;
using System.Text.RegularExpressions;
using St.Authoring.Scripts;
using static St.Authoring.Composing.ProjectFolder;

namespace St.Authoring.Composing;

internal static class Playback
{
    internal static Dictionary<string, string> ReadLayer(string folder) =>
        Files(folder, ".yarn").Where(f => !LayerComposer.IsRetiredName(Path.GetFileName(f)))
            .ToDictionary(f => Path.GetFileName(f), f => ScriptFile.Load(f).Text, StringComparer.Ordinal);

    internal static Dictionary<string, string> Lines(Dictionary<string, string> scripts)
    {
        Dictionary<string, string> lines = new(StringComparer.Ordinal);
        HashSet<string> titles = new(StringComparer.Ordinal);
        foreach (var (file, text) in scripts)
        {
            var script = LayerScript.Parse(text);
            if (script.Nodes.Count == 0 || script.Trailer.Split('\n').Any(s => s.Trim().Length > 0 && !s.TrimStart().StartsWith("//", StringComparison.Ordinal)))
                throw new InvalidDataException($"잘못된 Yarn — {file}");
            foreach (var node in script.Nodes)
            {
                if (node.End.Length == 0 || node.Title.Length == 0 || !titles.Add(node.Title))
                    throw new InvalidDataException($"Yarn 노드 오류 — {file} / {node.Title}");
                foreach (var item in node.Items)
                {
                    if (item.LineId == null && !item.Key.StartsWith("<<", StringComparison.Ordinal) &&
                        !item.Key.StartsWith("->", StringComparison.Ordinal))
                        throw new InvalidDataException($"줄 ID 누락 — {file} / {node.Title}");
                    if (item.LineId is { } id && !lines.TryAdd(id, item.Raw))
                        throw new InvalidDataException($"중복 줄 ID — {file} / {id}");
                }
            }
        }
        return lines;
    }

    internal static void Validate(string root, Dictionary<string, string> scripts)
    {
        string game = Safe(root, "game", "script");
        var index = ReadJson(Safe(game, "index.json"));
        Fields(index, "format", "chapters", "startChapterId");
        if (Text(index, "format") != "ked-script/1") throw new InvalidDataException("index.json 형식 오류");
        HashSet<string> chapters = new(StringComparer.Ordinal);
        HashSet<string> entries = new(StringComparer.Ordinal);
        foreach (var item in ArrayOf(index.GetProperty("chapters")))
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { } name ||
                !Regex.IsMatch(name, @"\A[a-zA-Z0-9_-]+\.progression\.json\z"))
                throw new InvalidDataException("index.json 챕터 경로 오류");
            var graph = ReadJson(Safe(game, name));
            string chapter = Text(graph, "ChapterId");
            if (chapter + ".progression.json" != name || !chapters.Add(chapter))
                throw new InvalidDataException($"ChapterId 오류 — {name}");
            HashSet<string> episodes = new(StringComparer.Ordinal);
            List<string> targets = [Text(graph, "StartEpisodeId")];
            if (!graph.TryGetProperty("Nodes", out var nodes)) throw new InvalidDataException($"Nodes 누락 — {name}");
            foreach (var node in ArrayOf(nodes))
            {
                string episode = Text(node, "EpisodeId");
                string entry = Text(node, "DialogueEntryId");
                if (episode.Length == 0 || !episodes.Add(episode) || entry.Length == 0 || !entries.Add(entry))
                    throw new InvalidDataException($"에피소드 오류 — {name} / {episode}");
                if (node.TryGetProperty("NextOptions", out var options))
                    targets.AddRange(ArrayOf(options).Select(o => Text(o, "TargetEpisodeId")));
            }
            if (targets.FirstOrDefault(t => !episodes.Contains(t)) is { } missing)
                throw new InvalidDataException($"에피소드 누락 — {name} / {missing}");
        }
        if (!chapters.Contains(Text(index, "startChapterId")) || Files(game, ".progression.json").Count() != chapters.Count)
            throw new InvalidDataException("index.json 시작점 또는 진행 파일 목록 오류");
        string schedule = Safe(root, "game", "cycle", "schedule.json");
        if (!File.Exists(schedule) && Text(ReadJson(Safe(root, FileName)).GetProperty("template"), "id") == "ked-template-cycle")
            throw new InvalidDataException("Cycle 일정이 없습니다.");
        if (File.Exists(schedule))
            foreach (var row in ArrayOf(ReadJson(schedule)))
                if (!chapters.Contains(Text(row, "ChapterId"))) throw new InvalidDataException("schedule.json ChapterId 오류");

        Lines(scripts);
        var titles = scripts.Values.SelectMany(text => LayerScript.Parse(text).Nodes).Select(n => n.Title);
        if (!entries.SetEquals(titles)) throw new InvalidDataException("DialogueEntryId와 Yarn 노드 불일치");
    }
}
