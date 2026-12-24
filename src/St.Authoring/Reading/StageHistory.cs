using System.Globalization;
using Ked.Presentation.Core;
using St.Authoring.Editing;

namespace St.Authoring.Reading;

/// <summary>속성의 표시값, 이 값을 만든 원본, 현재 줄에 새로 넣을 커맨드와 초기 인자.</summary>
public sealed record StageProperty(string Label, string Value, LineRead Source, LineReadCommand Change,
    string Command, params string[] Arguments)
{
    // 첫 카메라 지시에서 건드리지 않은 축은 기본값이다.
    public bool HasSource => !Command.StartsWith("shot_", StringComparison.Ordinal) ||
        Command == Change.Name || Change.Name == "shot_reset_all" ||
        (Change.Name == "shot_reset" && Command is "shot_zoom" or "shot_pan" or "shot_focus");
    public CommandAddress? Address => HasSource ? CommandAddress.Of(Source, Change) : null;
}

public enum StageTarget { Character, Background, Camera }

public sealed record StageRow(string Target, string? Slot, StageTarget Kind, IReadOnlyList<StageProperty> Properties)
{
    public string Stage { get; init; } = "";
    public Vec2 SlotPosition { get; init; }
    public Vec2 FocusOffset { get; init; }
    public SlotOrigin? Origin { get; init; }
    public LineReadCommand? Declaration { get; init; }
    public StageProperty? Find(string label) => Properties.FirstOrDefault(p => p.Label == label);
    public bool Visible => Find("불투명도")?.Value != "0%";
}

public sealed record StageSnapshot(IReadOnlyList<StageRow> Before, IReadOnlyList<StageRow> After,
    IReadOnlyList<StageRow> Removed)
{
    public static readonly StageSnapshot Empty = new([], [], []);

    public StageRow? Previous(StageRow row) => Before.FirstOrDefault(r => r.Slot == row.Slot && r.Kind == row.Kind);

    public bool Changed(StageRow row, StageProperty property)
        => property.HasSource && (Previous(row) is not { } old || old.Target != row.Target
            || old.Find(property.Label)?.Value != property.Value);
}

/// <summary>선행 경로의 줄을 실행 시각 순서로 접는다. 같은 시각에는 앵커와 명령 순서를 유지한다.</summary>
public sealed partial class StageHistory
{
    private readonly Dictionary<LineRead, StageSnapshot> _lines = [];
    public StageSnapshot At(LineRead line) => _lines.GetValueOrDefault(line) ?? StageSnapshot.Empty;
    public IReadOnlyList<StageRow> After(LineRead line) => At(line).After;

    private readonly Dictionary<LineRead, List<StageMoment>> _moments = [];

    public IReadOnlyList<StageMoment> Moments(LineRead line) => _moments[line];

    private readonly Dictionary<LineRead, IReadOnlySet<string>> _beforeShadowed = [];
    private readonly Dictionary<LineReadCommand, IReadOnlySet<string>> _shadowed = [];

    // 별칭 또는 배우 키가 같은 이름의 슬롯보다 먼저 해석될 수 있다.
    public bool CanAddress(LineRead line, StageMoment? point, string key)
        => !(point == null ? _beforeShadowed[line] : _shadowed[point.Command]).Contains(key);

    public StageSnapshot Through(LineRead line, StageMoment? moment)
    {
        var full = At(line);
        if (moment == null) return new(full.Before, full.Before, []);
        var rows = moment.Rows;
        if (full.Removed.Count == 0) return new(full.Before, rows, []);
        var applied = _moments[line].TakeWhile(m => m != moment).Append(moment).Select(m => m.Command).ToHashSet();
        return new(full.Before, rows, full.Removed.Where(r => applied.Contains(r.Properties[0].Change)
            && !rows.Any(a => a.Slot == r.Slot)).ToArray());
    }

    public StageHistory(YarnFileRead file) : this(file.Lines) { }

    public StageHistory(IEnumerable<LineRead> lines, TypewriterPacing? pacing = null, Func<LineReadCommand, float?>? length = null,
        IReadOnlyDictionary<string, VisualPreset>? presets = null)
    {
        var fold = new Fold(presets);
        IReadOnlyList<StageRow> before = [];
        IReadOnlySet<string> shadowed = new HashSet<string>();
        foreach (var line in lines)
        {
            _beforeShadowed[line] = shadowed;
            fold.Removed.Clear();
            var table = LineTimetable.Build(line, pacing, length);
            var moments = _moments[line] = [];
            var events = line.Immediate.Select(c => (Command: c, Start: float.NegativeInfinity))
                .Concat(table.Commands.OrderBy(t => t.Start).Select(t => (t.Command, t.Start)));
            foreach (var (cmd, start) in events)
            {
                var target = fold.Target(cmd);
                fold.Apply(line, cmd);
                if (cmd.Name is "slot" or "bg_spawn") target = fold.Rows.GetValueOrDefault(cmd.Args.FirstOrDefault() ?? "");
                if (cmd.Name is "actor" or "cast" or "slot" or "bg_spawn" || fold.Removed.Count > 0)
                    shadowed = fold.Shadowed();
                _shadowed[cmd] = shadowed;
                var rows = fold.Rows.Values.OrderBy(r => r.Kind).ToArray();
                moments.Add(new(cmd, start, rows, target?.Declaration));
            }
            var after = moments.LastOrDefault()?.Rows ?? before;
            // 같은 줄에서 걷었다 다시 세운 대상은 최종값으로 한 번만 비교한다.
            var removed = fold.Removed.Where(r => before.Any(b => b.Slot == r.Slot)
                && !after.Any(a => a.Slot == r.Slot)).DistinctBy(r => r.Slot).ToArray();
            _lines[line] = new StageSnapshot(before, after, removed);
            before = after;
        }
    }

    private static string N(float value) => value.ToString("0.###", CultureInfo.InvariantCulture);
    private static string U(float value) => UnitToken.FormatUnits(value, BuiltinTuning.Reducer.ReferenceStageWidth) + "u";
    private static string XY(Vec2 point) => $"X {U(point.X)}  Y {U(point.Y)}";

    private sealed class Fold(IReadOnlyDictionary<string, VisualPreset>? presets = null)
    {
        private StageState _state = StageReducer.CreateInitialState(BuiltinTuning.Reducer);
        // Unity CastRegistry는 같은 인물의 여러 바인딩을 유지한다. 코어의 인물 역조회는 가장 최근 슬롯만 가리킨다.
        private readonly Dictionary<string, string> _cast = [];
        private readonly Dictionary<string, string> _faces = [];
        private readonly Dictionary<string, string> _backgrounds = [];
        private readonly Dictionary<string, float> _depth = [];
        public Dictionary<string, StageRow> Rows { get; } = [];
        public List<StageRow> Removed { get; } = [];

        private readonly Dictionary<string, bool> _left = [];
        private readonly Dictionary<string, Vec2> _actingMoves = [];
        private readonly Dictionary<string, LineReadCommand> _declarations = [];
        private readonly Dictionary<string, (string Preset, string Strength)> _styles = [];

        private readonly Dictionary<string, SlotOrigin> _origins = [];

        public IReadOnlySet<string> Shadowed() => Rows.Keys.Where(key => key.Length > 0 &&
            (!_state.TryResolveSlot(key, out var resolved) || key != resolved)).ToHashSet();

        public StageRow? Target(LineReadCommand cmd)
        {
            int index = cmd.Name == "actor" ? 1 : 0;
            if (cmd.Name != "actor" && !CharacterCommands.TakesSlot(cmd.Name)) return null;
            return cmd.Args.Count > index && _state.TryResolveSlot(cmd.Args[index], out var slot)
                ? Rows.GetValueOrDefault(slot) : null;
        }

        public MotionCue? Cue(LineReadCommand c)
        {
            if (c.Args.Count < 2 || !MotionPlayToken.TryParse(c.Args, 2, out var play, out _, out _)) return null;
            var slot = _state.TryResolveSlot(c.Args[0], out string id) ? id : c.Args[0];
            string? character = _cast.GetValueOrDefault(slot);
            return new MotionCue(1, c.Args[1], slot, character, character == null ? null : _state.GetVariant(slot),
                _faces.GetValueOrDefault(slot), _depth.TryGetValue(slot, out float depth) ? depth : null,
                _left.TryGetValue(slot, out bool left) ? left : null, play.Mode == MotionChannelMode.Absolute,
                play.Flip, play.Length, play.Strength);
        }

        public void Apply(LineRead line, LineReadCommand c)
        {
            string name = c.Name;
            if (name == "mirror")
            {
                if (c.Args.Count > 0 && _state.TryResolveSlot(c.Args[0], out var slot) && _depth.ContainsKey(slot))
                {
                    _left[slot] = c.Args.ElementAtOrDefault(1) switch
                    {
                        "left" => true, "right" => false, _ => !_left.GetValueOrDefault(slot)
                    };
                    Slot(line, c, slot);
                }
                return;
            }
            bool camera = name is "shot_zoom" or "shot_pan" or "shot_focus" or "shot_track" or "shot_dolly"
                or "shot_roll" or "shot_reset" or "shot_reset_all";
            bool overlay = name is "cutin_open" or "cutin_close" or "popup" or "popup_close" or "insert_close"
                or "bigcard_open" or "bigcard_close";
            bool visual = name.StartsWith("char_visual", StringComparison.Ordinal);
            if (!camera && !overlay && !visual && name is not ("slot" or "actor" or "cast" or "pose" or "face" or "face_swap"
                or "fade" or "fade_in" or "fade_out" or "bg_spawn" or "bg_sprite" or "bg_fade_in" or "bg_fade_out"
                or "place" or "left" or "right" or "up" or "down" or "move_reset" or "depth"
                or "focus_scale" or "focus_move" or "focus_reset" or "focus_rotate" or "char_scale_to" or "char_rotate_to" or "char_move_to" or "rotate_by" or "rotate_reset"
                or "bg_move" or "bg_scale"))
            {
                return;
            }

            StageCommand cmd = new(name, c.Args);
            string key = cmd.Arg(0);
            if (!camera && !overlay && name is not ("slot" or "bg_spawn" or "actor")
                && !_state.TryResolveSlot(key, out key))
            {
                return;
            }

            // 깊이는 숫자 자체가 저작값이다. 그림 치수나 프로젝트의 깊이 곡선 없이도 읽을 수 있다.
            int errors = _state.Unhandled.Count;
            if (visual)
            {
                if (name == "char_visual_clear") _styles.Remove(key);
                else _styles[key] = name == "char_visual" ? (cmd.Arg(1), cmd.Arg(2, "1")) : (name[12..], cmd.Arg(1, "1"));
            }
            else if (name == "char_move_to")
            {
                // Unity EnqueueMoveByUnitCharSpec은 부호 없는 YarnUnitParser.Parse와 상대 MoveBy를 쓴다.
                if (!UnitToken.TryParsePixels(cmd.Arg(1), BuiltinTuning.Reducer.ReferenceStageWidth, out float x)
                    || !UnitToken.TryParsePixels(cmd.Arg(2), BuiltinTuning.Reducer.ReferenceStageWidth, out float y)) return;
                _actingMoves[key] = _actingMoves.GetValueOrDefault(key) + new Vec2(x, y);
            }
            else if (name == "depth")
            {
                if (!NumberToken.TryParseFloat(cmd.Arg(1), out float level)) return;
                _depth[key] = level;
            }
            else
            {
                _state = StageReducer.Apply(_state, cmd, BuiltinTuning.Reducer);
            }
            if (camera)
            {
                if (_state.Unhandled.Count == errors) Camera(line, c);
                return;
            }
            if (overlay)
            {
                foreach (string gone in _depth.Keys.Where(k => !_state.HasSlot(k)).ToArray())
                {
                    _depth.Remove(gone);
                    _declarations.Remove(gone);
                    _origins.Remove(gone);
                    _actingMoves.Remove(gone);
                    _styles.Remove(gone);
                    _cast.Remove(gone);
                    _left.Remove(gone);
                    _faces.Remove(gone);
                    _backgrounds.Remove(gone);
                    Remove(gone, line, c);
                }
                return;
            }
            if (name == "actor" || !_state.HasSlot(key)) return;

            switch (name)
            {
                case "slot":
                case "bg_spawn":
                    _left.Remove(key);
                    _actingMoves.Remove(key);
                    _styles.Remove(key);
                    _declarations[key] = c;
                    int occurrence = line.Step(c.Anchor)?.Commands.TakeWhile(other => other != c)
                        .Count(other => other.Name == c.Name && other.Args.FirstOrDefault() == key) ?? 0;
                    _origins[key] = new(line.NodeName, line.LineId ?? $"@{line.Line}", c.Anchor, key, occurrence);
                    Rows.Remove(key);
                    bool bg = name == "bg_spawn";
                    _depth[key] = NumberToken.TryParseFloat(cmd.Arg(bg ? 3 : 2), out float start)
                        ? start : bg ? DepthLevelLabels.Far : DepthLevelLabels.Mid;
                    if (bg)
                    {
                        _cast.Remove(key);
                        _faces.Remove(key);
                        _backgrounds[key] = cmd.Arg(1, "미지정");
                    }
                    else _backgrounds.Remove(key);
                    break;
                case "cast" when !string.IsNullOrEmpty(cmd.Arg(1)):
                    _backgrounds.Remove(key);
                    _actingMoves.Remove(key);
                    _cast[key] = cmd.Arg(1);
                    _faces[key] = cmd.Arg(3, "1");
                    break;
                case "face" or "face_swap" when !string.IsNullOrEmpty(cmd.Arg(1)):
                    _faces[key] = cmd.Arg(1);
                    break;
                case "bg_sprite" when _backgrounds.ContainsKey(key):
                    _backgrounds[key] = cmd.Arg(1, "미지정");
                    break;
            }
            Slot(line, c, key);
        }

        private void Remove(string key, LineRead line, LineReadCommand c)
        {
            if (Rows.Remove(key, out var previous))
            {
                Removed.Add(previous with { Properties = [new("등장", "퇴장", line, c, "")] });
            }
        }

        private void Slot(LineRead line, LineReadCommand c, string key)
        {
            StageProperty Prop(string label, string text, string command, params string[] args)
                => new(label, text, line, c, command, [key, .. args]);
            RectNodeState Node(string id) => _state.Nodes.GetState(StageState.NodeKeyOf(key, id));
            string Percentage(float scale) => N(scale * 100f) + "%";

            var fields = new List<StageProperty>();
            var track = Node(NodeTargets.SlotTrackNodeId).AnchoredPosition;
            var move = Node(NodeTargets.SlotMoveXNodeId).AnchoredPosition + Node(NodeTargets.SlotMoveYNodeId).AnchoredPosition;
            var focus = Node(NodeTargets.FocusTrackNodeId);
            float scale = Node(NodeTargets.FocusScaleNodeId).LocalScale.X;
            float acting = Node("CharacterPortrait_ActingScale").LocalScale.X;
            float alpha = _state.GetAlpha(StageState.NodeKeyOf(key, NodeTargets.PortraitParentNodeId));
            bool background = _backgrounds.TryGetValue(key, out string? image);
            string target = _cast.GetValueOrDefault(key) ?? (background ? "배경" : "빈 슬롯");
            if (background)
            {
                fields.Add(Prop("배경", image!, "bg_sprite", image!));
                fields.Add(Prop("위치", XY(track), "bg_move", "0u", "0u"));
                fields.Add(Prop("크기", Percentage(acting), "bg_scale", N(acting)));
            }
            else
            {
                fields.Add(Prop("배역", _cast.GetValueOrDefault(key) ?? "배역 지정", "cast",
                    _cast.ContainsKey(key) ? [target, _state.GetVariant(key), _faces[key]] : []));
                if (_cast.ContainsKey(key))
                {
                    string pose = _state.GetVariant(key);
                    string face = _faces[key];
                    fields.Add(Prop("표정", face, "face", face));
                    fields.Add(Prop("포즈", pose, "pose", pose));
                }
                fields.Add(Prop("위치", XY(track + move), "place", U(track.X), U(track.Y)));
                fields.Add(Prop("기본 위치", XY(track), "place", U(track.X), U(track.Y)));
                fields.Add(Prop("누적 이동", XY(move), "move_reset"));
                fields.Add(Prop("크기", Percentage(scale), "focus_scale", N(scale)));
                float slotAngle = Node("CharSlot_SwayPivot").LocalEulerAngles.Z;
                float actingAngle = Node("CharacterPortrait_SwayPivot").LocalEulerAngles.Z;
                fields.Add(Prop("누적 회전", N(slotAngle) + "°", "rotate_by"));
                fields.Add(Prop("연기 이동", XY(_actingMoves.GetValueOrDefault(key)), "char_move_to"));
                fields.Add(Prop("연기 회전", N(actingAngle) + "°", "char_rotate_to", N(actingAngle)));
                fields.Add(Prop("연기 배율", Percentage(acting), "char_scale_to", N(acting)));
                fields.Add(Prop("포커스 위치", XY(focus.AnchoredPosition), "focus_move",
                    U(focus.AnchoredPosition.X), U(focus.AnchoredPosition.Y)));
                float angle = Node(NodeTargets.FocusRotationNodeId).LocalEulerAngles.Z;
                fields.Add(Prop("포커스 회전", N(angle) + "°", "focus_rotate", N(angle)));
                fields.Add(Prop("방향", _left.GetValueOrDefault(key) ? "왼쪽" : "오른쪽", "mirror", _left.GetValueOrDefault(key) ? "left" : "right"));
                bool active = _styles.TryGetValue(key, out var style);
                fields.Add(Prop("비주얼", active ? $"{style.Preset} × {style.Strength}" : "없음", "char_visual",
                    active ? [style.Preset, style.Strength] : []));
                var preset = active ? presets?.GetValueOrDefault(style.Preset) : null;
                void Effect(string label, float? amount)
                {
                    string value = "꺼짐";
                    if (active)
                    {
                        bool known = NumberToken.TryParseFloat(style.Strength, out float strength);
                        value = !known || (strength > 0 && amount == null) ? "프리셋 확인 필요"
                            : amount * strength > 0 ? Percentage(amount.GetValueOrDefault() * strength) : "꺼짐";
                    }
                    fields.Add(Prop(label, value, "char_visual", active ? [style.Preset, style.Strength] : []));
                }
                Effect("블러", preset?.Blur);
                Effect("내부 림", preset?.InnerRim);
                Effect("외부 림", preset?.OuterRim);
            }
            string depth = N(_depth[key]);
            fields.Add(Prop("깊이", depth, "depth", depth));
            fields.Add(Prop("불투명도", Percentage(alpha), background ? alpha > 0 ? "bg_fade_out" : "bg_fade_in" : "fade",
                background ? [] : [N(alpha)]));
            Save(new StageRow(target, key, background ? StageTarget.Background : StageTarget.Character, fields)
            {
                SlotPosition = track + move, FocusOffset = focus.AnchoredPosition,
                Origin = _origins.GetValueOrDefault(key),
                Stage = _state.GetAttachment(key).StageKey, Declaration = _declarations.GetValueOrDefault(key),
            });
        }

        private void Camera(LineRead line, LineReadCommand c)
        {
            var shot = _state.Shot;
            StageProperty Pair(string label, Vec2 point, string command)
                => new(label, XY(point), line, c, command, U(point.X), U(point.Y));
            StageProperty Number(string label, float value, string command)
                => new(label, N(value), line, c, command, N(value));
            Save(new StageRow("카메라", null, StageTarget.Camera,
            [
                Number("달리", shot.Dolly, "shot_dolly"),
                Pair("트랙", shot.Track, "shot_track"),
                Number("줌", shot.Zoom, "shot_zoom"),
                Pair("팬", shot.PanInRigSpace, "shot_pan"),
                Pair("초점", shot.FocusPointInRigSpace, "shot_focus"),
                Number("롤", shot.Roll, "shot_roll"),
            ]));
        }

        private void Save(StageRow row)
        {
            string key = row.Slot ?? "";
            if (Rows.TryGetValue(key, out var previous) && previous.Kind == row.Kind)
            {
                var fields = row.Properties.Select(field =>
                {
                    var old = previous.Find(field.Label);
                    if (field.Command == "cast" && field.Change.Name != "cast" && old != null)
                        return field with { Source = old.Source, Change = old.Change };
                    if ((field.Command, field.Change.Name) is ("face" or "pose" or "cast", "cast")
                        || field.Command == "char_visual" && field.Change.Name.StartsWith("char_visual", StringComparison.Ordinal)
                        || field.Command.StartsWith("focus_", StringComparison.Ordinal) && field.Change.Name == "focus_reset")
                        return field;
                    bool recast = field.Label is "포즈" or "표정" && previous.Target != row.Target;
                    if (old == null || recast || (!old.HasSource && field.HasSource)) return field;
                    return old.Value == field.Value && old.Arguments.SequenceEqual(field.Arguments) ? old : field;
                }).ToArray();
                row = row with { Properties = fields };
            }
            Rows[key] = row;
        }
    }
}
