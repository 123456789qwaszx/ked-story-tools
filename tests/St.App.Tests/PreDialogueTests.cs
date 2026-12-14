using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Ked.Presentation.Core;
using St.App.Views;
using St.Authoring.Settings;

namespace St.App.Tests;

public class PreDialogueTests
{
    private const string Script = """
        title: Market
        ---
        <<at in cast s1 maru a 03>>
        <<at in shot_reset_all 0s>>
        <<at in size s1 front 0s>>
        <<at in place s1 3.8u 0u 0s>>
        <<at in place s2 -3u 0u 0s>>
        <<at in bg_fade_in bg_main 0s>>
        <<at in screen_bars 0s>>
        <<at start face s1 04>>
        [beat=in/]모래 언덕 너머, 해가 기울 무렵이면 천막이 하나둘 서는 시장이 있다. #line:t1
        <<at in bg_fade_in bg_main 0.8s>>
        <<at in pause 0.5s>>
        <<at in shot_track 1u 0u 0.8s>>
        <<gap in 1s>>
        <<at start face s1 05>>
        마루: [beat=in/]사람들은 그곳을 모래 시장이라고 부른다. #line:t2
        ===
        """;

    private static (MainWindow Window, string Path) Open(int width, bool dark)
    {
        string dir = Directory.CreateTempSubdirectory("st-before-").FullName;
        string file = Path.Combine(dir, "market.yarn");
        File.WriteAllText(file, Script);
        string settings = Path.Combine(dir, "settings.json");
        new ToolSettings { DarkMode = dark }.Save(settings);
        MainWindow window = new(settings) { Width = width, Height = 790 };
        window.Show();
        window.OpenPath(dir);
        window.SetCatalogOpen(false);
        window.SetTimelineHeight(306);
        NarrowTests.Settle(window);
        return (window, file);
    }

    [Theory]
    [InlineData(678, false)]
    [InlineData(420, true)]
    public void 즉시_연출은_글자와_함께_선택할_수_있고_시작_시각을_바꾸지_않는다(int width, bool dark)
    {
        HeadlessUi.Run(() =>
        {
            var (window, file) = Open(width, dark);
            try
            {
                var view = (TimelineView)window.TimelineCanvas;
                var layout = view.Layout!;
                var timeline = layout.Timeline;
                RenderShots.Save(window, $"instant-{width}");
                Assert.Equal(0, timeline.Anchors.Single(a => a.Kind == LineAnchorKind.Start).Open);
                var ids = Enumerable.Range(0, timeline.Bars.Count).Where(i => timeline.Bars[i].Anchor == "in").ToList();
                Assert.Equal(6, ids.Count);
                foreach (int i in ids)
                {
                    Assert.Equal(0f, timeline.Bars[i].Duration);
                    Rect dot = layout.BarRect(i);
                    Assert.Equal(TimelineLayout.PointWidth, dot.Width);
                    Assert.Equal(new TimelineHit(TimelineHitKind.Bar, i), layout.HitTest(dot.Center));
                    Rect label = layout.PointLabelRect(i);
                    Assert.True(label.Width > 0);
                    Assert.Equal(new TimelineHit(TimelineHitKind.Bar, i), layout.HitTest(label.Center));
                }
                int reset = ids[0];
                Rect marker = layout.BarRect(reset);
                Assert.Equal(TimelineHitKind.BarEnd, layout.HitTest(new Point(marker.Right - 1, marker.Center.Y)).Kind);
                Assert.Contains("열리기 전", view.TipOf(new TimelineHit(TimelineHitKind.Bar, reset)));
                var at = view.TranslatePoint(layout.PointLabelRect(reset).Center, window)!.Value;
                window.MouseDown(at, MouseButton.Left);
                window.MouseUp(at, MouseButton.Left);
                NarrowTests.Settle(window);
                Assert.Equal(timeline.Bars[reset].Address, window.PickedCommand);
                Assert.Equal(Script, File.ReadAllText(file));

                Assert.True(window.DragBar(timeline.Bars[reset].Address.ToString(), 0.5f, end: true)!.Changed);
                Assert.Equal(0.5f, window.ShownTimeline!.Bars.Single(b => b.Name == "shot_reset_all").Duration);
                Assert.Equal(0f, window.ShownTimeline.DialogueStart);
                Assert.True(window.Undo());
                Assert.Equal(Script, File.ReadAllText(file));
            }
            finally
            {
                window.Close();
                Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
            }
        });
    }

    [Theory]
    [InlineData(678, false)]
    [InlineData(420, true)]
    public void 대사_기준_음수_눈금과_바늘은_실제_시간표를_바꾸지_않는다(int width, bool dark)
    {
        HeadlessUi.Run(() =>
        {
            var (window, file) = Open(width, dark);
            try
            {
                Assert.True(window.SelectLine("t2"));
                NarrowTests.Settle(window);
                var view = (TimelineView)window.TimelineCanvas;
                var layout = view.Layout!;
                var timeline = layout.Timeline;
                Assert.Equal(1f, timeline.DialogueStart);
                Assert.Equal(0f, timeline.FromDialogueStart(timeline.DialogueStart));
                var bar = timeline.Bars.Single(b => b.Name == "shot_track");
                Assert.Equal(0.5f, bar.Start);
                Assert.Equal(0.8f, bar.Duration);
                int index = timeline.Bars.ToList().IndexOf(bar);
                Assert.Contains("-0.5s · -15fr", view.TipOf(new TimelineHit(TimelineHitKind.Bar, index)));
                Assert.Equal("-0.5s", view.TickLabel(-15));
                view.Unit = TimelineView.RulerUnit.Frames;
                Assert.Equal("-15", view.TickLabel(-15));
                view.Unit = TimelineView.RulerUnit.Both;
                Assert.Equal("-0.5s (-15f)", view.TickLabel(-15));
                view.Unit = TimelineView.RulerUnit.Seconds;

                Point needle = new(layout.X(bar.Start), 10);
                Assert.Contains("-15프레임 · -0.5초", view.RulerTipAt(needle));
                Point point = view.TranslatePoint(needle, window)!.Value;
                window.MouseDown(point, MouseButton.Left);
                window.MouseUp(point, MouseButton.Left);
                NarrowTests.Settle(window);
                Assert.Equal(0.5f, window.TimelinePlayhead!.Value, 3);
                Assert.Contains("-0.5s", window.TimelineCaption);
                Assert.Empty(window.BodyReveal.Lit);
                RenderShots.Save(window, $"negative-{width}");

                window.ZoomTimelineAt(2, needle.X);
                NarrowTests.Settle(window);
                Assert.Contains("-0.5초", view.RulerTipAt(needle));
                window.ShowPlayhead(timeline.DialogueStart);
                Assert.NotEmpty(window.BodyReveal.Lit);
                Assert.Contains("바늘 0s", window.TimelineCaption);
                Assert.Equal(Script, File.ReadAllText(file));
            }
            finally
            {
                window.Close();
                Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
            }
        });
    }
}
