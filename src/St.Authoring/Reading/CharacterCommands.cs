using Ked.Presentation.Core;

namespace St.Authoring.Reading;

/// <summary>기존 캐릭터 리그 하나를 직접 지정하는 명령만 허용한다. 생성·별칭·배경과 카드는 별도 편집한다.</summary>
public static class CharacterCommands
{
    public static bool TakesSlot(string name) => name is
        "cast" or "pose" or "face" or "face_swap" or "mirror" or "motion" or "emoji" or "emoji_off"
        or "place" or "left" or "right" or "up" or "down" or "move_reset" or "rotate_by" or "rotate_reset"
        or "focus_move" or "focus_rotate" or "focus_scale" or "focus_reset" or "depth"
        or "fade_in" or "fade_out" or "fade" or "char_move_to" or "char_rotate_to" or "char_scale_to"
        or "char_visual" or "char_visual_focus" or "char_visual_defocus" or "char_visual_dim"
        or "char_visual_silhouette" or "char_visual_inner_rim" or "char_visual_outer_rim" or "char_visual_clear"
        or "dim";

    public static bool CanPrefill(StageCommandSpec spec) =>
        TakesSlot(spec.Name) && spec.Args.FirstOrDefault()?.Kind == ArgKind.Slot;
}

/// <summary>같은 키의 재선언을 구분한다. 파일의 물리 행 번호는 앞줄 편집으로 바뀔 수 있다.</summary>
public sealed record SlotOrigin(string Node, string LineId, string Anchor, string Slot, int Occurrence);
