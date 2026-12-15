using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Playing;
using System.Diagnostics;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 고른 모션 커맨드가 트는 모션 — 누가 쓰고 어디서 왔는가(docs/PLAN.md §2.6 K9). 여기서는 보기만 한다:
/// 줄에서 고치는 것은 길이 배율 · 세기 배율 · 좌우 반대(위의 칸)이고, 곡선은 모션 툴(ked-motion-tool-characterRig)에서 고친다.
/// </summary>
public partial class MainWindow
{
    /// <summary>펴 보인 모션을 이 대본 파일에서 트는 커맨드의 수. 펴 보인 모션이 없으면 0.</summary>
    internal int ShownMotionUses
        => ShownMotion is { } motion && SelectedLine is { } line ? MotionLibrary.Uses(line.File.Read, motion.Clip.Name) : 0;

    // 고른 커맨드가 아는 모션을 틀 때 — 누가 쓰는지와 어디서 고치는지.
    private void BuildMotionSection()
    {
        if (ShownMotion is not { } motion)
        {
            return;
        }

        int uses = ShownMotionUses;
        int keys = motion.Curves.Sum(c => c.Keys.Length);

        _inspector.Children.Add(new Border
        {
            BorderBrush = Palette.Line,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Margin = new Thickness(0, 8, 0, 0),
            Padding = new Thickness(0, 10, 0, 0),
            Child = new TextBlock { Text = $"모션 {motion.Clip.Name}", FontWeight = FontWeight.SemiBold, FontSize = 13 },
        });

        _inspector.Children.Add(FormGrid.Hint(
            (uses > 1 ? $"이 대본에서 {uses}곳이 함께 쓴다." : "이 대본에서는 이 줄만 쓴다.")
            + $" {Path.GetFileName(motion.Path)}의 것이다 · 커브 {motion.Curves.Count}개 · 키 {keys}개."));

        _inspector.Children.Add(FormGrid.Hint(
            "이 줄에서는 길이 배율 · 세기 배율 · 좌우 반대만 고친다. 곡선은 모션 툴에서 고쳐 저장하면 이 모션을 부른 모든 줄이 함께 바뀐다.", Palette.Faint));

        var open = new Button { Content = "Character Rig에서 원본 열기", Margin = new Thickness(0, 6, 0, 4) };
        ToolTip.SetTip(open, "선택한 명령 직전의 인물, 포즈, 표정, 깊이와 모션 재생 조건을 함께 보냅니다. 대본 순서 기준입니다.");
        open.Click += (_, _) =>
        {
            try
            {
                MotionCue? cue = SelectedLine is { } line && _motionAddress is { } address
                    ? StageHistory.CueAt(line.File.Read, address) : null;
                var start = CharacterRigLink.Prepare(motion.Path, motion.Clip.Name, PlayerOutside.DefaultProgramsFolder(), cue);
                using var process = Process.Start(start);
                _status.Text = process == null ? "Character Rig를 시작하지 못했습니다." : $"Character Rig 열기 · {motion.Clip.Name}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException
                or System.ComponentModel.Win32Exception or ArgumentException or NotSupportedException)
            {
                _status.Text = $"모션 원본을 열지 못했습니다. {ex.Message}";
            }
        };
        _inspector.Children.Add(open);
    }
}
