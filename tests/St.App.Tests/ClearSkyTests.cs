using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using St.App.Views;
using St.Authoring.Settings;

namespace St.App.Tests;

public class ClearSkyTests
{
    private const string Script = """
        // 장면: 모래 시장의 거리 (s01)

        // 에피소드: 아무것도 하지 않기
        title: ch01_s01_ep01
        ---
        <<at in cast dain dain a 03>>
        다인: 수레는 서리 대장이 끌고 옵니다. #line:t0
        <<at start face dain 02>>
        다인: 곧 지름길로 오실 거예요. #line:t1
        <<at start shot_dolly 2 0.8s>>
        <<at start shot_track -0.75u 0u 0.8s>>
        <<at start left dain 2.7u 0.8s>>
        <<at start face dain 04>>
        <<at a face dain 05>>
        다인: 그때까지 자리만 지키면 됩니다. [beat=a/]손님이 물으면 곧 온다고만 하세요. #line:t2
        마루: 가만히 기다리기만 하라고요? #line:t3
        <<at start face dain 03>>
        다인: 네. 오늘은 정말 아무것도 하지 않는 게 돕는 겁니다. #line:t4
        ===
        """;

    [Fact]
    public void 좁은_본창과_별도_속성_창에_같은_테마와_동작별_단추가_선다()
    {
        HeadlessUi.Run(() =>
        {
            DirectoryInfo root = Directory.CreateTempSubdirectory("st-sky-");
            string staging = root.CreateSubdirectory("stories/dune_bazaar/staging").FullName;
            string dialogue = root.CreateSubdirectory("stories/dune_bazaar/exported/yarn").FullName;
            File.WriteAllText(Path.Combine(root.FullName, "ked-project.json"), """{ "format": "ked-project/1", "name": "모래 시장" }""");
            File.WriteAllText(Path.Combine(staging, "ch01_s01.yarn"), Script);
            File.WriteAllLines(Path.Combine(dialogue, "ch01_s01.yarn"),
                Script.Split('\n').Where(s => !s.StartsWith("<<")).Select(s => s.Replace("[beat=a/]", "")));

            MainWindow window = new(Path.Combine(root.FullName, "settings.json")) { Width = 420, Height = 800 };
            try
            {
                window.Show();
                window.OpenPath(staging);
                window.SetContinuousView(true);
                Assert.True(window.SelectLine("t2"));
                Assert.True(window.SelectCommand("t2/a/expression/0"));
                NarrowTests.Settle(window);
                Assert.True(window.InlineOpen);
                window.DockFields(false);
                NarrowTests.Settle(window);
                Window inspector = Assert.IsType<Window>(window.ConsoleWindow);
                Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
                Assert.Equal(window.ActualThemeVariant, inspector.ActualThemeVariant);
                Assert.Equal(Palette.UiFont, window.FontFamily);
                Assert.Equal(window.FontFamily, inspector.FontFamily);
                var buttons = window.GetVisualDescendants().OfType<Button>().ToList();
                Assert.Contains(buttons, b => b.Classes.Contains("primary") && b.IsEnabled);
                Assert.Contains(buttons, b => b.Classes.Contains("link") && b.IsEffectivelyVisible);
                Assert.Contains(inspector.GetVisualDescendants().OfType<Button>(), b => b.Classes.Contains("danger"));
                Assert.Equal(3, buttons.Count(b => b.Classes.Contains("tool") && !string.IsNullOrEmpty(AutomationProperties.GetName(b))));
                Assert.Equal("타이밍 재생", AutomationProperties.GetName(window.TimelinePlayButton));
                if (RenderShots.Enabled)
                {
                    Assert.Equal("Pretendard", new Typeface(window.FontFamily).GlyphTypeface.FamilyName);
                }
                RenderShots.Save(window, "ked-clear-sky");
                var display = buttons.Single(b => b.Content is string label && label.StartsWith("표시 "));
                var menu = Assert.IsType<Flyout>(display.Flyout);
                menu.ShowAt(display);
                NarrowTests.Settle(window);
                var options = Assert.IsType<StackPanel>(menu.Content).GetVisualDescendants().OfType<CheckBox>().ToList();
                var summary = options.Single(c => Equals(c.Content, "연출 요약"));
                var add = options.Single(c => Equals(c.Content, "연출 추가 링크"));
                summary.IsChecked = add.IsChecked = false;
                menu.Hide();
                NarrowTests.Settle(window);
                RenderShots.Save(window, "focus-read");
                summary.IsChecked = add.IsChecked = true;
                Assert.True(window.SelectCommand("t2/a/expression/0"));
                NarrowTests.Settle(window);
                RenderShots.Save(inspector, "ked-inspector");
                var command = window.PickedCommand;
                Window settings = window.ShowSettings(SettingsTab.Other);
                CheckBox dark = DarkOption(settings);
                Assert.False(dark.IsChecked);
                dark.IsChecked = true;
                NarrowTests.Settle(window);
                Assert.Equal(ThemeVariant.Dark, settings.ActualThemeVariant);
                Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
                Assert.Equal(ThemeVariant.Dark, inspector.ActualThemeVariant);
                Assert.Equal(Color.Parse("#1E1F22"), Assert.IsAssignableFrom<ISolidColorBrush>(inspector.Background).Color);
                Assert.Equal(command, window.PickedCommand);
                Assert.Same(inspector, window.ConsoleWindow);
                RenderShots.Save(window, "ked-dark");
                RenderShots.Save(inspector, "ked-dark-inspector");
                RenderShots.Save(settings, "ked-dark-settings");
                window.Width = 1120;
                NarrowTests.Settle(window);
                RenderShots.Save(window, "ked-dark-wide");
                dark.IsChecked = false;
                Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
                Assert.Equal(ThemeVariant.Light, inspector.ActualThemeVariant);
                Assert.Equal(Color.Parse("#FFFEFA"), Assert.IsAssignableFrom<ISolidColorBrush>(inspector.Background).Color);
                settings.Close();
                NarrowTests.Settle(window);
                RenderShots.Save(window, "ked-wide");
            }
            finally
            {
                window.Close();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Palette.ApplyTheme(false);
                root.Delete(true);
            }
        });
    }

    private static CheckBox DarkOption(Window settings)
    {
        settings.UpdateLayout();
        return settings.GetVisualDescendants().OfType<CheckBox>().Single(box => Equals(box.Content, "다크 모드"));
    }

    [Fact]
    public void 테마는_다시_열어도_남고_바꿔도_넣기_전의_입력과_대본이_그대로다()
    {
        HeadlessUi.Run(() =>
        {
            DirectoryInfo root = Directory.CreateTempSubdirectory("st-dark-");
            string path = Path.Combine(root.FullName, "settings.json");
            string yarn = Path.Combine(root.FullName, "sample.yarn");
            File.WriteAllText(yarn, Script);
            MainWindow window = new(path);
            try
            {
                window.Show();
                window.OpenPath(root.FullName);
                NarrowTests.Settle(window);
                Assert.True(window.SelectLine("t2"));
                Assert.True(window.SelectStep("a"));
                Assert.True(window.OpenAdd());
                Assert.True(window.QuickAdd("face"));
                Assert.True(window.TypePending(0, "표정", "07"));
                var pending = Assert.Single(window.Pending);
                Window settings = window.ShowSettings(SettingsTab.Other);
                DarkOption(settings).IsChecked = true;
                NarrowTests.Settle(window);
                Assert.True(ToolSettings.Load(path).DarkMode);
                Assert.Same(pending, Assert.Single(window.Pending));
                Assert.Contains("07", pending.Values);
                Assert.Equal(Script, File.ReadAllText(yarn));
                settings.Close();
                window.Close();

                window = new MainWindow(path);
                window.Show();
                NarrowTests.Settle(window);
                Assert.Equal(ThemeVariant.Dark, window.ActualThemeVariant);
                settings = window.ShowSettings(SettingsTab.Other);
                CheckBox dark = DarkOption(settings);
                Assert.True(dark.IsChecked);
                dark.IsChecked = false;
                Assert.False(ToolSettings.Load(path).DarkMode);
                Assert.Equal(ThemeVariant.Light, window.ActualThemeVariant);
            }
            finally
            {
                window.Close();
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                Palette.ApplyTheme(false);
                root.Delete(true);
            }
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void 여섯_종류의_막대와_고른_앵커의_글은_바탕과_대비가_충분하다(bool dark)
    {
        HeadlessUi.Run(() =>
        {
            try
            {
                Palette.ApplyTheme(dark);
                foreach (var kind in MainWindow.DirectorKinds)
                {
                    Assert.True(Contrast(Palette.Of(kind), Palette.Fill(kind)) >= 4.5, kind.ToString());
                }
                Assert.True(Contrast(Palette.OnAccent, Palette.PickedEdge) >= 4.5);
                Assert.True(Contrast(Palette.Faint, Palette.Panel) >= 4.5);
            }
            finally
            {
                Palette.ApplyTheme(false);
            }
        });
    }

    private static double Contrast(IBrush a, IBrush b)
    {
        static double Linear(double x) => x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4);
        static double Luminance(IBrush brush)
        {
            Color color = Assert.IsAssignableFrom<ISolidColorBrush>(brush).Color;
            return 0.2126 * Linear(color.R / 255d) + 0.7152 * Linear(color.G / 255d) + 0.0722 * Linear(color.B / 255d);
        }
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }
}
