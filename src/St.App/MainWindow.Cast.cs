using Ked.Presentation.Core;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 슬롯에 누가 서 있는가 — 슬롯 칸(오른쪽)과 슬롯 딱지(가운데)에 마우스를 올리면 뜬다.
/// 셈은 도메인의 <see cref="SlotCast"/>가 한다 — 고른 줄이 든 대본 파일의 앞 커맨드를 차례로 본다.
/// </summary>
public partial class MainWindow
{
    // 같은 파일 · 같은 판 · 같은 자리면 다시 셈하지 않는다 — 한 줄을 그리며 슬롯 딱지마다 묻는다.
    private (string Path, int Revision, int Line, IReadOnlyDictionary<string, CastInfo> Cast)? _cast;

    /// <summary>원문의 그 줄(1부터) 앞에서 슬롯마다 선 캐릭터. 줄을 고르지 않았으면 빈 것.</summary>
    private IReadOnlyDictionary<string, CastInfo> CastBefore(int line)
    {
        if (_session is null || SelectedLine is not { } shown)
        {
            return new Dictionary<string, CastInfo>();
        }

        string path = shown.File.Script.Path;

        if (_cast is not { } cached || cached.Path != path || cached.Revision != _session.Revision || cached.Line != line)
        {
            _cast = cached = (path, _session.Revision, line, SlotCast.Before(shown.File.Read, line));
        }

        return cached.Cast;
    }

    // 자리별로 살아 있는 슬롯 — 파일이 바뀔 때만 다시 접는다(코어의 폴드 — docs/PLAN.md §2.7).
    private (string Path, int Revision, SlotTimeline Timeline)? _slots;

    /// <summary>원문의 그 줄(1부터) 앞에서 자리별로 살아 있는 슬롯. 줄을 고르지 않았으면 빈 것.</summary>
    private StageSlots SlotsBefore(int line)
    {
        if (_session is null || SelectedLine is not { } shown)
        {
            return StageSlots.Empty;
        }

        string path = shown.File.Script.Path;

        if (_slots is not { } cached || cached.Path != path || cached.Revision != _session.Revision)
        {
            _slots = cached = (path, _session.Revision, SlotTimeline.Build(shown.File.Read));
        }

        return cached.Timeline.Before(line);
    }

    /// <summary>
    /// 슬롯 칸의 후보를 자리별로 — 원문의 그 줄 앞에서 살아 있는 것은 선 자리 아래에, 없는 것은 따로.
    /// 슬롯 칸이 아니거나 새 이름을 짓는 칸(<c>slot</c> · <c>bg_spawn</c>의 슬롯, <c>actor</c>의 별칭)이면 null — 그 칸은 대본에 쓰인 값을 그대로 늘어놓는다.
    /// </summary>
    private SlotChoices? SlotChoicesFor(string command, CommandArgSpec spec, int line)
    {
        if (spec.Kind != ArgKind.Slot || command is "slot" or "bg_spawn" || (command == "actor" && spec.Name == "alias"))
        {
            return null;
        }

        return SlotChoices.For(SlotsBefore(line), Candidates(spec));
    }

    /// <summary>가운데의 슬롯 딱지(§2.8 M2) — 원문의 그 줄 앞에서 그 슬롯이 어떤가. 슬롯 칸이 아니거나 폴드가 그 슬롯을 모르면 null.</summary>
    private SlotBadge? SlotBadgeOf(CommandArgSpec spec, int line, string value)
        => spec.Kind == ArgKind.Slot ? SlotBadge.For(SlotsBefore(line), value) : null;

    /// <summary>가운데에 보이는 그 커맨드의 슬롯 딱지(테스트 손잡이) — 칸의 차례. 커맨드가 보이지 않으면 빈 목록.</summary>
    internal IReadOnlyList<SlotBadge> SlotBadgesOf(string address)
    {
        if (!CommandAddress.TryParse(address, out CommandAddress parsed, out _)
            || ShownOutline?.Steps.SelectMany(s => s.Commands).FirstOrDefault(c => c.Address == parsed) is not { } command)
        {
            return [];
        }

        return [.. command.Args.Where(a => a.Value.Length > 0).Select(a => SlotBadgeOf(a.Spec, command.Source, a.Value)).OfType<SlotBadge>()];
    }

    /// <summary>
    /// 고른 줄의 그 앵커에 커맨드를 넣으면 서는 자리(원문의 줄, 1부터) — 그 앵커까지의 마지막 커맨드 바로 뒤다.
    /// 방금 적은 <c>slot</c> 다음에 넣는 <c>cast</c>의 칸에서 그 슬롯이 보여야 한다. 앞에 커맨드가 없으면 이 줄의 묶음 앞이다.
    /// </summary>
    private int LineAfterAnchor(string anchor)
    {
        if (ShownOutline?.Line is not { } line)
        {
            return 0;
        }

        int last = 0;

        // 새 낱말은 아직 대본에 없다. 그 뒤의 앵커에서 바뀌는 슬롯은 후보에 넣지 않는다.
        int? position = FreshBeat == anchor && _pickedWord is { } word ? ShownWords[word].Position : null;
        foreach (LineReadStep step in line.Steps)
        {
            if (position is { } at && (step.Name == "end" ||
                ShownBeats?.Beats.Any(b => b.Name == step.Name && b.Position > at) == true))
            {
                break;
            }

            foreach (LineReadCommand command in step.Commands)
            {
                last = Math.Max(last, command.Line);
            }

            if (step.Name == anchor)
            {
                break;
            }
        }

        return last > 0 ? last + 1 : line.Block.IsEmpty ? line.Line : line.Block.FirstLine;
    }

    /// <summary>그 칸이 슬롯이면, 원문의 그 줄 앞에서 누가 서 있는지 풀어 주는 함수. 슬롯 칸이 아니면 null.</summary>
    private Func<string, string?>? SlotExplainer(CommandArgSpec spec, int line)
        => spec.Kind == ArgKind.Slot ? slot => SlotCast.Describe(CastBefore(line), SlotsBefore(line), slot) : null;

    /// <summary>슬롯 딱지 · 칸에 뜨는 글(테스트 손잡이) — 고른 줄에서 그 원문 줄 앞의 그 슬롯.</summary>
    internal string? SlotTip(string slot, int line) => SlotCast.Describe(CastBefore(line), SlotsBefore(line), slot);
}
