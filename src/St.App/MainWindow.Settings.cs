using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using St.App.Views;

namespace St.App;

/// <summary>설정 창의 갈래 — 차례가 탭의 차례다.</summary>
internal enum SettingsTab
{
    /// <summary>단축키의 표(F1).</summary>
    Shortcuts,

    /// <summary>보이는 것을 켜고 끄는 것들.</summary>
    Other,
}

/// <summary>
/// 설정 창 — 위의 "설정" 단추. 탭 둘: 단축키(표는 <c>MainWindow.Keys</c>의 것을 그대로 보인다) · 기타(켜고 끄는 것).
/// 기타의 칸은 바꾸는 즉시 설정 파일에 남고 화면이 따라간다.
/// </summary>
public partial class MainWindow
{
    private Window? _settingsWindow;
    private TabControl? _settingsTabs;

    /// <summary>줄 목록에 화자의 이름을 보이는가.</summary>
    internal bool ShowSpeaker => _settings.ShowSpeaker;

    /// <summary>줄 목록에 화자의 이름을 보이거나 숨긴다 — 설정에 남는다. 설정 창의 칸을 누른 것과 같다.</summary>
    internal void SetShowSpeaker(bool show)
    {
        if (_settings.ShowSpeaker == show)
        {
            return;
        }

        _settings.ShowSpeaker = show;
        _settings.Save(_settingsPath);
        RefreshLibrary();
    }

    /// <summary>설정 창을 그 탭으로 연다 — 이미 열려 있으면 그 탭으로 바꿔 앞으로 낸다.</summary>
    internal Window ShowSettings(SettingsTab tab)
    {
        if (_settingsWindow is not null)
        {
            _settingsTabs!.SelectedIndex = (int)tab;
            _settingsWindow.Activate();
            return _settingsWindow;
        }

        _settingsTabs = new TabControl
        {
            ItemsSource = new[]
            {
                new TabItem { Header = "단축키", Content = ShortcutsPage() },
                new TabItem { Header = "기타", Content = OtherPage() },
            },
            SelectedIndex = (int)tab,
        };

        _settingsWindow = new Window
        {
            Title = "설정",
            Width = 600,
            Height = 640,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new DockPanel
            {
                Margin = new Thickness(12),
                Children =
                {
                    new TextBlock { Text = "Esc로 닫는다", FontSize = 11, Foreground = Palette.Faint, HorizontalAlignment = HorizontalAlignment.Right, [DockPanel.DockProperty] = Dock.Bottom },
                    _settingsTabs,
                },
            },
        };

        _settingsWindow.KeyDown += (_, e) =>
        {
            if (e.Key is Key.Escape or Key.F1)
            {
                _settingsWindow?.Close();
            }
        };
        _settingsWindow.Closed += (_, _) => (_settingsWindow, _settingsTabs) = (null, null);
        _settingsWindow.Show(this);
        return _settingsWindow;
    }

    /// <summary>열린 설정 창의 탭. 닫혀 있으면 null.</summary>
    internal SettingsTab? SettingsTabShown => _settingsTabs is null ? null : (SettingsTab)_settingsTabs.SelectedIndex;

    private static Control ShortcutsPage()
    {
        FormGrid keys = new();

        foreach (Shortcut shortcut in Shortcuts)
        {
            keys.Add(shortcut.Keys, FormGrid.Hint(shortcut.Does, Palette.Strong));
        }

        FormGrid gestures = new();

        foreach ((string name, string does) in Gestures)
        {
            gestures.Add(name, FormGrid.Hint(does, Palette.Strong));
        }

        return new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(6, 12),
                Spacing = 10,
                Children =
                {
                    new TextBlock { Text = "키", FontWeight = FontWeight.SemiBold, FontSize = 13 },
                    keys,
                    new TextBlock { Text = "손으로", FontWeight = FontWeight.SemiBold, FontSize = 13, Margin = new Thickness(0, 6, 0, 0) },
                    gestures,
                },
            },
        };
    }

    private Control OtherPage()
    {
        CheckBox dark = new() { Content = "다크 모드", IsChecked = _settings.DarkMode };
        dark.IsCheckedChanged += (_, _) =>
        {
            _settings.DarkMode = dark.IsChecked == true;
            Palette.ApplyTheme(_settings.DarkMode);
            _timeline.InvalidateVisual();
            _curves.InvalidateVisual();
            _settings.Save(_settingsPath);
        };

        CheckBox onTop = new() { Content = "속성 창을 늘 맨 위에 두기", IsChecked = _settings.ConsoleOnTop };
        onTop.IsCheckedChanged += (_, _) => SetConsoleOnTop(onTop.IsChecked == true);

        ComboBox locationStyle = new()
        {
            ItemsSource = new[] { "경로 하나로 표시", "챕터 / 장면 / 에피소드 각각 표시" },
            SelectedIndex = _settings.SeparateLocationPickers ? 1 : 0,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        locationStyle.SelectionChanged += (_, _) =>
        {
            if (locationStyle.SelectedIndex < 0) return;
            _settings.SeparateLocationPickers = locationStyle.SelectedIndex == 1;
            ApplyLocationStyle();
            _settings.Save(_settingsPath);
        };

        CheckBox speaker = new() { Content = "줄 목록(「n/m줄 ▾」 · 찾은 줄)에 화자 보이기", IsChecked = _settings.ShowSpeaker };
        speaker.IsCheckedChanged += (_, _) => SetShowSpeaker(speaker.IsChecked == true);

        // 카드의 위키 — 칸을 떠날 때 적는다(적는 글자마다 쓰지 않는다).
        TextBox wiki = new() { Text = _settings.CardWiki ?? string.Empty, PlaceholderText = "https://…/cards#{id}" };
        wiki.LostFocus += (_, _) => SetCardWiki(wiki.Text);

        var slots = new NumericUpDown
        {
            Minimum = 0, Maximum = 100, Increment = 1, Value = Math.Clamp(_settings.SceneSlotCount, 0, 100),
            Width = 120, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left,
        };
        slots.ValueChanged += (_, _) =>
        {
            if (slots.Value is not { } n || n != decimal.Truncate(n) || n is < 0 or > 100)
            {
                slots.Value = _settings.SceneSlotCount;
                return;
            }
            _settings.SceneSlotCount = (int)n;
            if (_session != null) _session.NewSceneSlots = (int)n;
            _settings.Save(_settingsPath);
        };

        StackPanel options = new()
        {
            Margin = new Thickness(6, 12),
            Spacing = 6,
            Children =
            {
                dark,
                FormGrid.Hint("끄면 밝은 ClearSky로 돌아갑니다. 다음 실행에도 선택한 테마를 사용합니다.", Palette.Faint),
                new Border { Height = 6 },
                onTop,
                FormGrid.Hint("켜 두면 유니티 · 디렉터를 눌러도 속성 창이 위에 남는다. 끄면 이 툴 창보다만 위에 선다.", Palette.Faint),
                new Border { Height = 6 },
                new TextBlock { Text = "상단 경로 표시 방식", FontWeight = FontWeight.SemiBold, FontSize = 13 },
                locationStyle,
                new TextBlock { Text = "새 장면 기본 캐릭터 슬롯 수", FontWeight = FontWeight.SemiBold, FontSize = 13 },
                slots,
                FormGrid.Hint("0은 자동 준비 끄기입니다. 편집 중 새로 내보낸 장면에 적용합니다. 기존 장면은 객체 탭에서 보충하세요.", Palette.Faint),
                new Border { Height = 6 },
                speaker,
                FormGrid.Hint("「n/m줄 ▾」과 찾은 줄의 줄마다 앞에 서는 화자의 이름. 끄면 대사 글만 보인다 — 가운데의 고른 줄에는 그대로 보인다.", Palette.Faint),
                new TextBlock { Text = "카드 위키 주소", FontWeight = FontWeight.SemiBold, FontSize = 13, Margin = new Thickness(0, 12, 0, 0) },
                wiki,
                FormGrid.Hint("카드의 뜻과 쓰임은 팀의 위키에 둔다 — 툴은 카드 ID · 이름과 거기로 가는 링크만 든다. {id} 자리에 카드 ID가 들어간다(없으면 끝에 #ID). http · https만. 비우면 링크가 서지 않는다.", Palette.Faint),
            },
        };
        return new ScrollViewer { Content = options };
    }
}
