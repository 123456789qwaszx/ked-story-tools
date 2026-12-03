using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using St.App.Views;
using St.Authoring.Reading;

namespace St.App;

/// <summary>
/// 점검(K11 M3 — docs/PLAN.md §2.8) — 대본 파일을 훑어 걸린 것을 세 곳에 보인다: 줄 목록의 「점검」 딱지와 그것으로 거르는 단추,
/// 고른 줄 아래의 "점검 — …" 줄, 가운데에서 걸린 커맨드의 경고 딱지. 규칙은 도메인의 <see cref="StagingChecks"/>가 안다.
/// </summary>
public partial class MainWindow
{
    private readonly TextBlock _checkText = new() { Text = "점검", FontSize = 12 };
    private ToggleButton? _checkFilter;

    // 파일마다의 점검 — 대본이 바뀔 때만 다시 훑는다. 슬롯 칸이 쓰는 접은 차례(_slots)와 따로다 — 장면의 다른 파일도 셈해야 한다.
    private readonly Dictionary<string, (int Revision, StagingChecks Checks)> _checks = new(StringComparer.Ordinal);

    /// <summary>"점검" 단추가 켜져 있는가 — 켜면 걸린 것이 있는 줄만 목록에 선다.</summary>
    internal bool CheckFilterOn => _checkFilter?.IsChecked == true;

    /// <summary>고른 장면에서 점검에 걸린 줄의 수 — 단추에 적힌 수.</summary>
    internal int CheckedLineCount { get; private set; }

    /// <summary>가운데에 편 줄의 점검 — 걸린 것의 글.</summary>
    internal IReadOnlyList<string> ShownChecks { get; private set; } = [];

    internal void SetCheckFilter(bool on)
    {
        if (_checkFilter is not null)
        {
            _checkFilter.IsChecked = on;
        }
    }

    /// <summary>줄 목록 머리의 "점검" 단추.</summary>
    private ToggleButton BuildCheckFilter()
    {
        _checkFilter = new ToggleButton { Padding = new Thickness(8, 3), Content = _checkText, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
        ToolTip.SetTip(_checkFilter, "켜면 점검에 걸린 줄만 보인다 — 사라진 슬롯을 부른다 · 세우지 않은 슬롯 · 덮는 화면을 여는데 안의 것이 숨어 있다 · 열지 않은 화면을 닫는다 · 세웠는데 열지 않았다");
        _checkFilter.IsCheckedChanged += (_, _) => RefreshLibrary();
        return _checkFilter;
    }

    private StagingChecks ChecksOf(LibraryFile file)
    {
        int revision = _session?.Revision ?? 0;
        string path = file.Script.Path;

        if (!_checks.TryGetValue(path, out (int Revision, StagingChecks Checks) cached) || cached.Revision != revision)
        {
            _checks[path] = cached = (revision, StagingChecks.Run(file.Read));
        }

        return cached.Checks;
    }

    /// <summary>그 대사 줄에 걸린 것.</summary>
    private IReadOnlyList<CheckFinding> ChecksOf(LibraryLine line) => ChecksOf(line.File).ForDialogue(line.Read.Line);

    /// <summary>켜 두었으면 걸린 것이 있는 줄만 남긴다 — 고른 줄은 남긴다(할 일 필터와 같다).</summary>
    private IReadOnlyList<StoryEpisode> FilterChecks(IReadOnlyList<StoryEpisode> episodes, LibraryLine? keep)
    {
        if (!CheckFilterOn)
        {
            return episodes;
        }

        bool Kept(LibraryLine line) => keep?.Id is { } id && line.Id == id && line.File.Script.Path == keep.File.Script.Path;

        return episodes
            .Select(e => e with { Lines = e.Lines.Where(l => Kept(l) || ChecksOf(l).Count > 0).ToList() })
            .Where(e => e.Lines.Count > 0)
            .ToList();
    }

    /// <summary>단추의 수를 지금의 장면에 맞춘다.</summary>
    private void RefreshChecks(StoryScene? scene)
    {
        CheckedLineCount = scene?.Episodes.SelectMany(e => e.Lines).Count(l => ChecksOf(l).Count > 0) ?? 0;
        _checkText.Text = $"점검 {CheckedLineCount}";
        _checkText.Foreground = CheckedLineCount > 0 ? Palette.Warning : Palette.Faint;
    }

    /// <summary>줄 목록의 딱지.</summary>
    private void AddCheckBadge(StackPanel row, LibraryLine line)
    {
        IReadOnlyList<CheckFinding> found = ChecksOf(line);

        if (found.Count > 0)
        {
            TextBlock badge = new() { Text = $"점검 {found.Count}", FontSize = 11, Foreground = Palette.Warning };
            ToolTip.SetTip(badge, string.Join("\n", found.Select(f => f.Message)));
            row.Children.Add(badge);
        }
    }

    /// <summary>고른 줄 아래의 "점검 — …" 줄.</summary>
    private void AddShownChecks(LibraryLine line)
    {
        ShownChecks = [.. ChecksOf(line).Select(f => f.Message)];

        foreach (string message in ShownChecks)
        {
            _lineHost.Children.Add(new TextBlock { Text = $"점검 — {message}", Foreground = Palette.Warning, FontSize = 12, TextWrapping = TextWrapping.Wrap });
        }
    }

    /// <summary>가운데에서 걸린 커맨드의 끝에 붙는 경고 딱지. 걸린 것이 없으면 null.</summary>
    private Control? CheckChip(int source)
    {
        if (_lines.SelectedItem is not LibraryLine line || ChecksOf(line.File).At(source) is not { Count: > 0 } found)
        {
            return null;
        }

        Border chip = Palette.Chip("점검", Palette.Warning, Brushes.Transparent);
        chip.BorderBrush = Palette.Warning;
        chip.BorderThickness = new Thickness(1);
        ToolTip.SetTip(chip, string.Join("\n", found.Select(f => f.Message)));
        return chip;
    }

    /// <summary>가운데에서 그 커맨드에 점검 딱지가 붙었는가(테스트 손잡이).</summary>
    internal bool CommandChecked(int source) => CheckChip(source) is not null;
}
