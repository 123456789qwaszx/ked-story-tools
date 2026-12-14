using System.Globalization;
using Ked.Presentation.Core;
using St.Authoring.Editing;

namespace St.Authoring.Reading;

/// <summary>대본에서 읽은 끝값과 그 값을 마지막으로 바꾼 커맨드. 슬롯 키는 같은 인물의 여러 리그를 구분한다.</summary>
public sealed record StageRow(string Target, string? Slot, string Value, LineRead Source, LineReadCommand Change)
{
    public CommandAddress? Address => CommandAddress.Of(Source, Change);
}

/// <summary>
/// 같은 장면 파일을 위에서부터 읽고 각 대사의 마지막 앵커까지 적용한 결과.
/// 분기나 보간 중인 값을 추측하지 않는다. 슬롯 수명, 별칭, 포즈, 가시성, 카메라 축은 런타임 코어에 맡긴다.
/// 표정과 배경 이미지 이름은 코어가 사이징에만 쓰고 보관하지 않으므로 별도로 기억한다.
/// </summary>
public sealed class StageHistory
{
    private readonly Dictionary<LineRead, IReadOnlyList<StageRow>> _after = [];

    public IReadOnlyList<StageRow> After(LineRead line) => _after.GetValueOrDefault(line) ?? [];

    public StageHistory(YarnFileRead file)
    {
        var tuning = BuiltinTuning.Reducer;
        var state = StageReducer.CreateInitialState(tuning);
        Dictionary<string, StageRow> rows = new(StringComparer.Ordinal);
        // Unity CastRegistry는 같은 인물을 여러 슬롯에 남겨 둔다. 코어의 역조회는 가장 최근 슬롯만 가리킨다.
        Dictionary<string, string> characters = new(StringComparer.Ordinal);
        Dictionary<string, string> faces = new(StringComparer.Ordinal);
        Dictionary<string, string> backgrounds = new(StringComparer.Ordinal);
        StageRow? camera = null;
        IReadOnlyList<StageRow> snapshot = [];

        foreach (var line in file.Lines)
        {
            bool changed = false;
            // 앵커 자체의 순서를 따른다. 원문에서 start가 in보다 먼저 적혀 있을 수도 있다.
            foreach (var command in line.Immediate.Concat(line.Steps.SelectMany(step => step.Commands)))
            {
                string name = command.Name;
                bool shot = name is "shot_zoom" or "shot_pan" or "shot_track" or "shot_focus" or "shot_roll"
                    or "shot_dolly" or "shot_reset" or "shot_reset_all";
                bool overlay = name is "cutin_open" or "cutin_close" or "popup" or "popup_close"
                    or "insert_close" or "bigcard_open" or "bigcard_close";
                if (!shot && !overlay && name is not ("slot" or "actor" or "cast" or "pose" or "face" or "face_swap"
                    or "fade" or "fade_in" or "fade_out" or "bg_spawn" or "bg_sprite" or "bg_fade_in" or "bg_fade_out"))
                {
                    continue;
                }

                StageCommand cmd = new(name, command.Args);
                int errors = state.Unhandled.Count;
                // cast 자체가 캐릭터 → 슬롯 대응을 바꿀 수 있어 먼저 대상을 푼다.
                string key = cmd.Arg(0);
                if (!shot && !overlay && name is not ("slot" or "bg_spawn" or "actor"))
                {
                    state.TryResolveSlot(key, out key);
                }
                state = StageReducer.Apply(state, cmd, tuning);
                if (shot)
                {
                    string value = CameraText(state.Shot);
                    if (errors == state.Unhandled.Count && camera?.Value != value)
                    {
                        camera = new StageRow("카메라", null, value, line, command);
                        changed = true;
                    }
                    continue;
                }

                if (overlay)
                {
                    foreach (string gone in rows.Keys.Where(k => !state.HasSlot(k)).ToArray())
                    {
                        rows.Remove(gone);
                        characters.Remove(gone);
                        faces.Remove(gone);
                        backgrounds.Remove(gone);
                        changed = true;
                    }
                    continue;
                }

                if (name == "actor" || !state.HasSlot(key))
                {
                    continue;
                }

                switch (name)
                {
                    case "cast" when !string.IsNullOrEmpty(cmd.Arg(1)):
                        backgrounds.Remove(key);
                        characters[key] = cmd.Arg(1);
                        faces[key] = cmd.Arg(3, "1");
                        break;
                    case "face" or "face_swap" when !string.IsNullOrEmpty(cmd.Arg(1)):
                        faces[key] = cmd.Arg(1);
                        break;
                    case "bg_spawn":
                        characters.Remove(key);
                        faces.Remove(key);
                        backgrounds[key] = cmd.Arg(1, "미지정");
                        break;
                    case "bg_sprite" when backgrounds.ContainsKey(key):
                        backgrounds[key] = cmd.Arg(1, "미지정");
                        break;
                    case "slot":
                        backgrounds.Remove(key);
                        break;
                }

                string target, description;
                if (characters.TryGetValue(key, out string? character))
                {
                    target = character;
                    description = $"포즈 {state.GetVariant(key)} · 표정 {faces.GetValueOrDefault(key, "—")}";
                }
                else if (backgrounds.TryGetValue(key, out string? sprite))
                {
                    target = "배경";
                    description = sprite;
                }
                else
                {
                    changed |= rows.Remove(key);
                    continue;
                }

                float alpha = state.GetAlpha(StageState.NodeKeyOf(key, NodeTargets.PortraitParentNodeId));
                description += alpha <= 0 ? " · 숨김" : alpha < 1 ? $" · {alpha:P0}" : "";
                if (!rows.TryGetValue(key, out var old) || old.Target != target || old.Value != description)
                {
                    rows[key] = new StageRow(target, key, description, line, command);
                    changed = true;
                }
            }

            if (changed)
            {
                List<StageRow> next = [.. rows.Values.OrderBy(row => row.Target == "배경")];
                if (camera is not null)
                {
                    next.Add(camera);
                }
                snapshot = next;
            }
            _after[line] = snapshot;
        }
    }

    private static string CameraText(ShotIntentState shot)
    {
        List<string> parts = [];
        static string Number(float n) => n.ToString("0.###", CultureInfo.InvariantCulture);
        static string U(float n) => UnitToken.FormatUnits(n, BuiltinTuning.Reducer.ReferenceStageWidth) + "u";
        void Pair(string label, Vec2 v)
        {
            if (v != Vec2.Zero)
            {
                parts.Add($"{label} X {U(v.X)} Y {U(v.Y)}");
            }
        }
        if (shot.Dolly != 0) parts.Add($"달리 {Number(shot.Dolly)}");
        Pair("트랙", shot.Track);
        if (shot.Zoom != 0) parts.Add($"줌 {Number(shot.Zoom)}");
        Pair("팬", shot.PanInRigSpace);
        Pair("초점", shot.FocusPointInRigSpace);
        if (shot.Roll != 0) parts.Add($"롤 {Number(shot.Roll)}°");
        return parts.Count == 0 ? "기본 구도" : string.Join(" · ", parts);
    }
}
