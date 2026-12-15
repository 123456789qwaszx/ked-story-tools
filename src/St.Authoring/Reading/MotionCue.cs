using Ked.Presentation.Core;
using St.Authoring.Editing;

namespace St.Authoring.Reading;

// --preview= 로 전달하는 공개 필드. 실제 파일 경로는 Character Rig 쪽 프로젝트에서만 해석한다.
public sealed record MotionCue(int Version, string Motion, string Slot, string? Character, string? Pose,
    string? Face, float? Depth, bool? Left, bool Absolute, bool Flip, float Length, float Strength);

public sealed partial class StageHistory
{
    // 줄 끝까지 접으면 모션보다 뒤에 있는 표정과 배역이 섞인다. 선택한 명령 직전까지만 읽는다.
    public static MotionCue? CueAt(YarnFileRead file, CommandAddress address)
    {
        var fold = new Fold();
        foreach (var line in file.Lines)
        {
            foreach (var cmd in line.Immediate.Concat(line.Steps.SelectMany(s => s.Commands)))
            {
                if (cmd.Name == "motion" && CommandAddress.Of(line, cmd) == address)
                    return fold.Cue(cmd);
                fold.Apply(line, cmd);
            }
        }
        return null;
    }
}
