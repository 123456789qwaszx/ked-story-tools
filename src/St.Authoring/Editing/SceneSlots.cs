using Ked.Presentation.Core;
using St.Authoring.Composing;
using St.Authoring.Reading;

namespace St.Authoring.Editing;

public enum SlotDecision { AutoEligible, ManualOnly, NoChange, Blocked }

public sealed record SlotPlan(SlotDecision Decision, string Reason, LibraryLine? Entry = null,
    string? Anchor = null, PlaceBeat? Marker = null)
{
    public IReadOnlyList<string> Existing { get; init; } = [];
    public IReadOnlyList<string> Add { get; init; } = [];
    public IReadOnlyDictionary<string, string> Conflicts { get; init; } = new Dictionary<string, string>();
    public int? BeforeLine => Entry?.Read.Step(Anchor)?.Commands.FirstOrDefault()?.Line;
}

public sealed partial class EditSession
{
    // 열기와 복원은 제외하고, 편집 중 내보내기 전후를 비교할 수 있을 때만 자동 준비한다.
    public int NewSceneSlots { get; set; }
    public string? SlotNotice { get; private set; }

    private void PrepareNewScenes(ScriptLibrary previous, HashSet<string?> newFiles)
    {
        var written = Composed!.Files.Where(f => f.Layer == ComposeFolder.StagingLayer && f.Change == FileChange.Written)
            .Select(f => f.Name).ToHashSet();
        var old = previous.Chapters.SelectMany(c => c.Scenes.Select(s => (c.Id, s.Id))).ToHashSet();
        foreach (var chapter in Library.Chapters.Where(c => c.Id != ScriptLibrary.LooseChapterId))
        foreach (var scene in chapter.Scenes.Where(s => !old.Contains((chapter.Id, s.Id))))
        {
            var lines = scene.Episodes.SelectMany(e => e.Lines).ToArray();
            if (lines.Length == 0 || lines.Any(l => !newFiles.Contains(Path.GetFileName(l.File.Script.Path))
                || !written.Contains(Path.GetFileName(l.File.Script.Path)) || l.Read.Immediate.Count > 0
                || l.Read.Steps.Any(s => s.Commands.Count > 0)
                || previous.StoryLines.Any(p => p.Line.Id == l.Id || p.Line.Read.NodeName == l.Read.NodeName))) continue;
            var plan = PlanSlots(lines[0], NewSceneSlots, newlyCreated: true);
            if (plan.Decision == SlotDecision.AutoEligible)
            {
                var result = WriteSlots(plan);
                SlotNotice = result.Ok ? $"{scene.Name} · {plan.Add.Count}자리 준비 완료 · Ctrl+Z로 취소" : result.Error;
            }
            else if (plan.Decision == SlotDecision.Blocked) SlotNotice = plan.Reason;
        }
    }

    public SlotPlan PlanSlots(LibraryLine selected, int count) => PlanSlots(selected, count, false);

    private SlotPlan PlanSlots(LibraryLine selected, int count, bool newlyCreated)
    {
        if (count == 0) return new(SlotDecision.NoChange, "설정에서 기본 슬롯 수를 지정하세요.");
        if (count is < 0 or > 100) return new(SlotDecision.Blocked, "슬롯 수는 0~100 사이의 정수입니다.");
        var place = Library.StoryLines.FirstOrDefault(p => p.Line.Read == selected.Read);
        if (place == null || Library.Problems.Count != 0 || ComposeProblem != null)
            return new(SlotDecision.Blocked, ComposeProblem ?? Library.Problems.FirstOrDefault() ?? "장면을 다시 선택하세요.");
        var scene = place.Scene;
        bool loose = place.Chapter.Id == ScriptLibrary.LooseChapterId;
        var graph = new SceneEntry(place.Chapter, scene);
        if (loose ? scene.Episodes.Count != 1 : graph.Problem != null)
            return new(SlotDecision.Blocked, loose ? "진행 정보가 없어 진입점을 구분할 수 없습니다." : graph.Problem!);
        var entry = (loose ? scene.Episodes : graph.Entries)[0].Lines.FirstOrDefault();
        if (entry == null || entry.Id == null || !entry.Editable || entry.Read.Unanchored.Count != 0
            || Library.StoryLines.Count(p => p.Line.Id == entry.Id) != 1 || StateOf(entry)?.Review != null
            || !File.Exists(entry.File.Script.Path) || new FileInfo(entry.File.Script.Path).IsReadOnly)
            return new(SlotDecision.Blocked, "첫 대사의 ID, 편집 권한과 대사 변경을 확인하세요.", entry);

        var text = LineText.Parse(RawLine(entry.File.Script.Text, entry.Read));
        var anchor = text.HeadBeats.Select(b => b.Name).FirstOrDefault(LineBeatSchedule.IsValidBeatName);
        PlaceBeat? marker = null;
        if (anchor == null)
        {
            anchor = "in";
            for (int i = 2; text.Beats.Any(b => b.Name == anchor) || BeatPlacement.IsReferenced(Lead(entry), anchor); i++)
                anchor = $"in{i}";
            if (text.WithNewBeat(anchor, 0, allowHead: true) is not { } marked)
                return new(SlotDecision.Blocked, "첫 대사에 앞 표지를 놓을 수 없습니다.", entry);
            marker = new PlaceBeat(entry.Read.LineId, marked);
        }

        var slots = entry.Read.Steps.Where(s => s.Kind == LineAnchorKind.Pre).SelectMany(s => s.Commands)
            .Where(c => c.Name == "slot" && c.Args.Count > 0 &&
                (c.Args.Count == 1 || c.Args[1] == StageRoles.MainStageKey)).Select(c => c.Args[0]).Distinct().ToArray();
        Dictionary<string, string> used = new(StringComparer.Ordinal);
        foreach (var line in scene.Episodes.SelectMany(e => e.Lines).Select(l => l.Read))
        {
            foreach (var command in line.Immediate.Concat(line.Steps.SelectMany(s => s.Commands)).Concat(line.Unanchored))
                foreach (var token in command.Args) used.TryAdd(token, $"{line.LineId} · {command.Name}");
        }
        List<string> add = [];
        Dictionary<string, string> conflicts = [];
        for (int i = 1; add.Count + slots.Length < count; i++)
        {
            var key = $"s{i}";
            if (used.TryGetValue(key, out var reason)) conflicts[key] = reason;
            else add.Add(key);
        }
        var decision = add.Count == 0 ? SlotDecision.NoChange
            : newlyCreated && !loose && Layers != null ? SlotDecision.AutoEligible : SlotDecision.ManualOnly;
        return new SlotPlan(decision, add.Count == 0 ? "준비된 자리가 충분합니다." : $"첫 대사 {entry.Id} · {anchor} 앞에 {add.Count}자리 추가",
            entry, anchor, marker) { Existing = slots, Add = add, Conflicts = conflicts };
    }

    public EditOutcome FillSlots(LibraryLine selected, int count)
    {
        var plan = PlanSlots(selected, count);
        return plan.Decision switch
        {
            SlotDecision.ManualOnly => WriteSlots(plan),
            SlotDecision.NoChange => EditOutcome.Unchanged(selected.File.Script.Text, selected.Read, null),
            _ => EditOutcome.Refused(selected.File.Script.Text, plan.Reason),
        };
    }

    private EditOutcome WriteSlots(SlotPlan plan)
    {
        var entry = plan.Entry!;
        if (!IsCurrent(entry)) return EditOutcome.Refused(entry.File.Script.Text, "대본이 바뀌었습니다. 다시 선택하세요.");
        List<LineEdit> edits = [];
        if (plan.Marker != null) edits.Add(plan.Marker);
        foreach (var key in plan.Add.Reverse())
            edits.Add(new AddCommand(entry.Read.LineId, plan.Anchor!, "slot", [key]) { AtHead = true });
        return Apply(entry.File.Script.Path, edits);
    }

    public bool IsCurrent(LibraryLine line)
    {
        try
        {
            return !Stale() && !DialogueStale() && Library.Files.Contains(line.File)
                && File.ReadAllText(line.File.Script.Path) == line.File.Script.Text;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }
}
