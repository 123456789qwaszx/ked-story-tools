using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Editing;
using St.Authoring.Reading;

namespace St.App;

public partial class MainWindow
{
    private (string Anchor, float Delay)? NeedleTarget()
    {
        if (PickedCommand != null || CurrentAnchor != null || _pickedWord != null ||
            TimelinePlayhead is not { } time || ShownTimeline == null) return null;
        var anchor = ShownTimeline.Anchors.LastOrDefault(a => a.Open <= time);
        return anchor == null ? null : (anchor.Name, time - anchor.Open);
    }

    private StageSnapshot ObjectSnapshot(LibraryLine line, out string description)
    {
        var episode = Episode!;
        if (_stageCache is not { } cache || !ReferenceEquals(cache.Episode, episode) || cache.Speed != TypewriterSpeed)
        {
            var path = Chapter!.Id == ScriptLibrary.LooseChapterId ? Scene!.Episodes.TakeWhile(e => e != episode).Append(episode).ToArray()
                : new SceneEntry(Chapter, Scene!).PathTo(episode);
            var lines = (path ?? [episode]).SelectMany(e => e.Lines).Select(l => l.Read);
            var clips = _motions.GetValueOrDefault(line.File.Script.Path);
            var history = new StageHistory(lines, new TypewriterPacing { UnitsPerSecond = TypewriterSpeed },
                clips == null ? null : clips.LengthOf, VisualPreset.Load(Gathered()?.Book.Project));
            _stageCache = cache = (episode, TypewriterSpeed, history, path == null);
        }

        var read = line.Read;
        var moments = cache.History.Moments(read);
        string prefix = cache.Ambiguous ? "경로에 따라 다름 · 현재 에피소드만 · " : "";
        description = prefix + $"줄 끝 추정 · 추가 {AddLinkTarget()}";
        StageMoment? last;
        if (PickedCommand is { } address)
        {
            last = moments.FirstOrDefault(m => CommandAddress.Of(read, m.Command) == address);
            description = prefix + $"{address.Anchor} · {last?.Command.Name} 적용 후 추정";
        }
        else if (_pickedWord is { } word && ShownTimeline?.RevealTimeOf(ShownWords[word].Position) is { } when)
        {
            last = moments.LastOrDefault(m => m.Start <= when);
            description = prefix + $"{AddLinkTarget()} · 추정";
        }
        else if (CurrentAnchor is { } anchor)
        {
            last = AtInsertionPoint(line.Read, moments, anchor, null);
            description = prefix + $"{AddLinkTarget()} · 앵커 끝 추정";
        }
        else if (TimelinePlayhead is { } time)
        {
            last = moments.LastOrDefault(m => m.Start <= time);
            description = prefix + (NeedleTarget() is { } point
                ? $"{point.Anchor} + {point.Delay:0.###}초 · 추정" : "바늘 위치에 추가 불가");
        }
        else return cache.History.At(read);
        return cache.History.Through(read, last);
    }

    // Pre 끝과 start가 같은 시각이어도 뒤 앵커의 명령까지 끌어오지 않는다.
    private StageMoment? AtInsertionPoint(LineRead line, IReadOnlyList<StageMoment> moments, string anchor, float? delay)
    {
        var prior = ShownOutline!.Steps.TakeWhile(s => s.Anchor != anchor).Select(s => s.Anchor).ToHashSet();
        float open = ShownTimeline?.Anchors.FirstOrDefault(a => a.Name == anchor)?.Open ?? 0;
        float end = open + (delay ?? line.Step(anchor)?.Commands.Sum(c => c.Hold) ?? 0);
        return moments.LastOrDefault(m => m.Start < end || (m.Start == end &&
            (m.Command.Anchor == anchor || prior.Contains(m.Command.Anchor))));
    }

    private void PrepareSceneSlots(LibraryLine line, Button button)
    {
        if (_session == null) return;
        var count = _settings.SceneSlotCount;
        var plan = _session.PlanSlots(line, count);
        if (plan.Decision != SlotDecision.ManualOnly)
        {
            _status.Text = plan.Reason;
            return;
        }
        MenuItem apply = new() { Header = plan.Reason };
        apply.Click += (_, _) =>
        {
            var result = _session.FillSlots(line, count);
            if (result.Changed)
            {
                _picked.Clear();
                DiscardDraft();
                ReloadKeepingSelection();
            }
            _status.Text = !result.Ok ? result.Error : _session.ComposeProblem ?? $"준비 완료 · {string.Join(", ", plan.Add)} · Ctrl+Z로 취소";
        };
        new MenuFlyout { ItemsSource = new[] { apply } }.ShowAt(button);
    }

    private static string ObjectLabel(string key) => key switch
    {
        "크기" => "구도 보정 배율",
        "포커스 위치" => "구도 보정 위치",
        "포커스 회전" => "구도 보정 회전",
        _ => key,
    };

    private bool EditObject(StageProperty field, Button? sender)
    {
        if (SelectedLine is not { } line || _session == null || !_session.IsCurrent(line))
        {
            _status.Text = "대본을 다시 읽고 대상을 선택하세요.";
            return false;
        }
        var row = ShownStage.FirstOrDefault(r => r.Properties.Contains(field));
        if (row == null) return false;
        if (row.Kind != StageTarget.Character) return PrepareStageAdd(field.Command, field.Arguments);
        if (_stageCache is not { } cache || row.Declaration == null) return false;
        var needle = NeedleTarget();
        var anchor = needle?.Anchor ?? AddTarget()?.Anchor;
        if (anchor == null) return false;
        var moments = cache.History.Moments(line.Read);
        var matches = moments.Where(m => _pickedWord == null && m.Command.Anchor == anchor &&
            (needle == null || Math.Abs(m.Command.Delay - needle.Value.Delay) < 0.0001f) &&
            m.Matches(row, field, PickedCommand, line.Read) && CommandAddress.Of(line.Read, m.Command) != null).ToArray();
        void Open(StageMoment moment)
        {
            if (SelectedLine?.Read != line.Read || !_session.IsCurrent(line)) return;
            var address = CommandAddress.Of(line.Read, moment.Command)!.Value;
            if (PickedCommand != address)
            {
                DiscardDraft();
                if (_kindButtons.TryGetValue(address.Kind, out var toggle)) toggle.IsChecked = true;
                PickCommand(address);
            }
            SetConsoleOpen(true, activate: true);
        }
        if (matches.Length == 1 || matches.Any(m => CommandAddress.Of(line.Read, m.Command) == PickedCommand))
        {
            Open(matches.FirstOrDefault(m => CommandAddress.Of(line.Read, m.Command) == PickedCommand) ?? matches[0]);
            return true;
        }
        if (matches.Length > 1)
        {
            if (sender == null) return false;
            var choices = matches.Select(m =>
            {
                MenuItem item = new() { Header = $"{m.Command.Line}행 · +{m.Command.Delay:0.###}초 · {m.Command.Name} {string.Join(" ", m.Command.Args)}" };
                item.Click += (_, _) => Open(m);
                return item;
            }).ToList();
            new MenuFlyout { ItemsSource = choices }.ShowAt(sender);
            return true;
        }

        return AddOnObject(row, field.Command, field.Arguments, field);
    }

    private bool AddOnObject(StageRow row, string command, string[] args, StageProperty? field = null)
    {
        if (SelectedLine is not { } line || _session == null || !_session.IsCurrent(line) || !ShownStage.Contains(row)) return false;
        if (row.Kind != StageTarget.Character) return PrepareStageAdd(command, args);
        if (_stageCache is not { } cache || row.Declaration == null) return false;
        var moments = cache.History.Moments(line.Read);
        var needle = NeedleTarget();
        var anchor = needle?.Anchor ?? AddTarget()?.Anchor;
        if (anchor == null) return false;
        var step = line.Read.Step(anchor);
        float floor = step?.Commands.Sum(c => c.Hold) ?? 0;
        var moment = _pickedWord is { } word
            ? moments.LastOrDefault(m => m.Start <= ShownTimeline?.RevealTimeOf(ShownWords[word].Position))
            : AtInsertionPoint(line.Read, moments, anchor, needle?.Delay);
        var current = cache.History.Through(line.Read, moment).After;
        var live = current.FirstOrDefault(r => r.Declaration == row.Declaration);
        if (live == null || !cache.History.CanAddress(line.Read, moment, row.Slot!) || (command != "cast" && live.Target != row.Target) || needle?.Delay < floor - 0.0001f ||
            (TimelinePlayhead != null && CurrentAnchor == null && _pickedWord == null && needle == null))
        {
            _status.Text = "이 시점에 추가할 수 없습니다. 슬롯 생성과 대기 시간을 확인하고 앵커를 선택하세요.";
            return false;
        }
        if (field != null && Pending.Count == 1 && Pending[0].Spec.Name == command && Pending[0].Values[0] == row.Slot &&
            Pending[0].Anchor == (FreshBeat ?? anchor) && Pending[0].AtNeedle == needle)
        {
            SetConsoleOpen(true, activate: true);
            return true;
        }
        if (field != null && live.Find(field.Label) is { } initial) args = initial.Arguments;
        if (!PrepareStageAdd(command, args, needle?.Anchor)) return false;
        Pending[0].AtNeedle = needle;
        RefreshConsoleTitle();
        return true;
    }
}
