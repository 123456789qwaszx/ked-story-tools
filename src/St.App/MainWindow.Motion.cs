using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 고른 모션 커맨드가 트는 모션 — 누가 쓰고 어디서 왔는가(docs/PLAN.md §2.6 K9). 원본은 읽기 전용이다.
/// 줄에서 고치는 것은 길이 배율 · 세기 배율 · 좌우 반대(위의 칸)이다.
/// </summary>
public partial class MainWindow
{
    /// <summary>펴 보인 모션을 이 대본 파일에서 트는 커맨드의 수. 펴 보인 모션이 없으면 0.</summary>
    internal int ShownMotionUses
        => ShownMotion is { } motion && SelectedLine is { } line ? MotionLibrary.Uses(line.File.Read, motion.Clip.Name) : 0;

    // 고른 커맨드가 아는 모션을 틀 때 — 함께 쓰는 곳과 파일 정보.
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
            "이 줄의 길이 배율, 세기 배율과 좌우 반전을 조절할 수 있습니다. 다른 줄과 공유하는 모션 원본은 그대로 유지됩니다.", Palette.Faint));
    }
}
