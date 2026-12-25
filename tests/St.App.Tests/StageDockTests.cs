using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using St.TestSupport;

namespace St.App.Tests;

public class StageDockTests
{
    private const string Script = """
        title: T
        ---
        <<at in slot s1>>
        <<at in cast s1 dain a 03>>
        <<at in fade_in s1>>
        <<at in bg_spawn bg road>>
        다인: [beat=in/]첫 줄입니다. #line:a
        <<at start face s1 04>>
        <<at start shot_dolly 2>>
        다인: 두 번째 줄입니다. #line:b
        다인: 세 번째 줄입니다. #line:c
        ===
        """;

    [Fact]
    public void 현재_표정은_수정하고_이전_값은_추가하며_초안을_보존한다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            var face = w.ShownStage.Single(r => r.Slot == "s1").Find("표정")!;
            Assert.True(w.AddStageProperty(face));
            Assert.Equal(face.Address, w.PickedCommand);
            Assert.Empty(w.Pending);
            Assert.Equal(Script, File.ReadAllText(path));
            w.SelectLine("c");
            var inherited = w.ShownStage.Single(r => r.Slot == "s1").Find("표정")!;
            Assert.True(w.AddStageProperty(inherited));
            w.FillPending(0, 1, "08");
            Assert.True(w.AddStageProperty(inherited));
            Assert.Equal("08", w.Pending[0].Values[1]);
            Assert.True(w.AddFromCatalog("face"));
            Assert.Equal("08", w.Pending[0].Values[1]);
            var changed = Script.Replace("face s1 04", "face s1 07", StringComparison.Ordinal);
            File.WriteAllText(path, changed);
            Assert.Null(w.InsertPending());
            Assert.Equal(changed, File.ReadAllText(path));
            Assert.True(w.RefreshFromDisk());
            Assert.Empty(w.Pending);
        });
    }

    [Theory]
    [InlineData(400, 750)]
    [InlineData(420, 560)]
    [InlineData(420, 750)]
    [InlineData(960, 600)]
    [InlineData(1440, 900)]
    public void 객체_표에서_슬롯과_속성을_볼_수_있다(int width, int height)
    {
        Run((w, _) =>
        {
            w.Width = width;
            w.Height = height;
            w.SetTimelineHeight(235);
            w.SetStageOpen(true);
            NarrowTests.Settle(w);
            var table = w.GetVisualDescendants().OfType<StackPanel>().Single(s => s.Name == "ObjectTable");
            Assert.Equal(width, w.Bounds.Width);
            Assert.InRange(table.Bounds.Width, 340, 400);
            Assert.Empty(table.GetVisualDescendants().OfType<ScrollViewer>());
            Assert.Empty(table.GetVisualDescendants().OfType<Image>());
            var effects = table.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "SlotEffects");
            Assert.True(effects.TranslatePoint(new Point(effects.Bounds.Width, 0), w)!.Value.X <= width);
            RenderShots.Save(w, $"objects-{width}-{height}");
        });
    }

    [Fact]
    public void 바늘_시점에_빈_자리의_배역을_지정한다()
    {
        Run((w, path) =>
        {
            File.WriteAllText(path, Script.Replace("<<at in slot s1>>", "<<at in slot empty>>\n<<at in slot s1>>", StringComparison.Ordinal));
            w.RefreshFromDisk();
            w.ShowPlayhead(0.1f);
            w.SetStageOpen(true);
            var empty = w.ShownStage.Single(r => r.Slot == "empty");
            Assert.True(w.AddStageProperty(empty.Find("배역")!));
            var pending = Assert.Single(w.Pending);
            Assert.Equal("cast", pending.Spec.Name);
            Assert.Equal("empty", pending.Values[0]);
            w.FillPending(0, 1, "dain");
            Assert.True(w.InsertPending()!.Changed);
            Assert.Contains("pause 0.1s", File.ReadAllText(path));
            Assert.True(w.Undo());
        });
    }

    [Fact]
    public void 빈_자리_다섯_개와_같은_시각의_표정을_구분한다()
    {
        Run((w, path) =>
        {
            var script = Script.Replace("<<at in slot s1>>",
                string.Join("\n", Enumerable.Range(1, 6).Select(i => $"<<at in slot s{i}>>")), StringComparison.Ordinal)
                .Replace("<<at start face s1 04>>", "<<at start face s1 04>>\n<<at start face s1 05>>", StringComparison.Ordinal);
            File.WriteAllText(path, script);
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            NarrowTests.Settle(w);
            Assert.Equal(5, w.ShownStage.Count(r => r.Target == "빈 슬롯"));
            RenderShots.Save(w, "objects-five");
            var face = w.ShownStage.Single(r => r.Slot == "s1").Find("표정")!;
            Assert.False(w.AddStageProperty(face));
            Assert.Empty(w.Pending);
            w.PickCommand(face.Address!.Value);
            Assert.True(w.AddStageProperty(face));
            Assert.Equal(face.Address, w.PickedCommand);
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 객체_선택은_편집과_줄_이동을_따라가고_다른_종류에는_입력하지_않는다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "s1"));
            NarrowTests.Settle(w);
            RenderShots.Save(w, "selected");
            w.SetStageOpen(false);
            Assert.Equal("s1", w.SelectedSlot);
            var full = w.ShownTimeline!;
            Assert.Equal("face", full.Bars.Single(b => full.ObjectBars!.Contains(b.Address)).Name);
            NarrowTests.Settle(w);
            RenderShots.Save(w, "highlight");
            w.SetObjectMode(MainWindow.ObjectView.Only);
            Assert.Equal("face", Assert.Single(w.ShownTimeline!.Bars).Name);
            Assert.Equal(full.End, w.ShownTimeline.End);
            w.SetObjectMode(MainWindow.ObjectView.All);
            Assert.Equal(full.Bars.Count, w.ShownTimeline!.Bars.Count);
            Assert.Equal(Script, File.ReadAllText(path));
            w.SelectLine("c");
            foreach (var name in new[] { "slot", "bg_spawn", "bg_sprite", "actor", "portrait", "shot_focus", "stage_dim" })
            {
                Assert.True(w.QuickAdd(name), name);
                Assert.DoesNotContain("s1", Assert.Single(w.Pending).Values);
            }
            Assert.True(w.QuickAdd("face"));
            Assert.Equal("s1", Assert.Single(w.Pending).Values[0]);
            w.FillPending(0, 1, "08");
            Assert.True(w.InsertPending()!.Changed);
            Assert.Contains("face s1 08", File.ReadAllText(path));
            Assert.True(w.QuickAdd("motion"));
            Assert.Equal("s1", Assert.Single(w.Pending).Values[0]);
            w.SelectObject(null);
            Assert.True(w.QuickAdd("pose"));
            Assert.Empty(Assert.Single(w.Pending).Values[0]);
        });
    }

    [Fact]
    public void 같은_배우의_다른_자리와_재선언을_구별한다()
    {
        Run((w, path) =>
        {
            var script = Script.Replace("<<at in slot s1>>",
                "<<at in slot s2>>\n<<at in cast s2 dain>>\n<<at in actor hero s2>>\n<<at in slot s1>>", StringComparison.Ordinal)
                .Replace("<<at start shot_dolly 2>>", "<<at start face hero 06>>\n<<at start shot_dolly 2>>", StringComparison.Ordinal)
                .Replace("다인: 세 번째", "<<at start slot s2>>\n다인: 세 번째", StringComparison.Ordinal);
            File.WriteAllText(path, script);
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            var second = w.ShownStage.Single(r => r.Slot == "s2");
            w.SelectObject(second);
            w.SetObjectMode(MainWindow.ObjectView.Only);
            Assert.Equal(second.Find("표정")!.Address, Assert.Single(w.ShownTimeline!.Bars).Address);
            Assert.True(w.QuickAdd("emoji"));
            Assert.Equal("s2", Assert.Single(w.Pending).Values[0]);
            w.SelectLine("c");
            Assert.Null(w.SelectedSlot);
            Assert.True(w.QuickAdd("cast"));
            Assert.Empty(Assert.Single(w.Pending).Values[0]);
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 미래의_슬롯을_앞선_앵커에_주입하지_않는다()
    {
        Run((w, path) =>
        {
            File.WriteAllText(path, Script.Replace("<<at start face", "<<at end slot later>>\n<<at start face", StringComparison.Ordinal));
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "later"));
            Assert.True(w.QuickAdd("cast"));
            Assert.Empty(Assert.Single(w.Pending).Values[0]);
        });
    }

    [Fact]
    public void 선택한_객체의_새_명령에_바늘_위치를_전달한다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "s1"));
            w.SetStageOpen(false);
            w.ShowPlayhead(0.1f);
            Assert.True(w.QuickAdd("pose"));
            var pending = Assert.Single(w.Pending);
            Assert.Equal("s1", pending.Values[0]);
            Assert.Equal(0.1f, pending.AtNeedle!.Value.Delay, 3);
            w.FillPending(0, 1, "b");
            Assert.True(w.InsertPending()!.Changed);
            Assert.Contains("pause 0.1s", File.ReadAllText(path));
            Assert.True(w.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 대상_전환은_자동_슬롯만_바꾸며_카메라_인자를_슬롯으로_해석하지_않는다()
    {
        Run((w, path) =>
        {
            var script = Script.Replace("<<at in slot s1>>",
                "<<at in slot 2>>\n<<at in slot s1>>", StringComparison.Ordinal);
            File.WriteAllText(path, script);
            w.RefreshFromDisk();
            w.SelectLine("b");
            w.SetStageOpen(true);
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "2"));
            Assert.Empty(w.ShownTimeline!.ObjectBars!);
            Assert.True(w.QuickAdd("motion"));
            w.FillPending(0, 1, "nod");
            w.SelectObject(w.ShownStage.Single(r => r.Slot == "s1"));
            Assert.Equal(["s1", "nod"], w.Pending[0].Values.Take(2));
            w.SelectObject(null);
            Assert.Equal(["", "nod"], w.Pending[0].Values.Take(2));
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 슬롯_위치와_임시_이동을_나누고_효과를_펼친다()
    {
        Run((w, path) =>
        {
            File.WriteAllText(path, Script.Replace("<<at in bg_spawn bg road>>", """
                <<at in place s1 3u 0.55u>>
                <<at in right s1 0.8u>>
                <<at in depth s1 14>>
                <<at in focus_move s1 -0.3u 0.2u>>
                <<at in slot s2>>
                <<at in cast s2 maru b 02>>
                <<at in place s2 9.5u 0.7u>>
                <<at in depth s2 14>>
                <<at in slot s3>>
                <<at in cast s3 dain a 01>>
                <<at in place s3 -11.52u 1.092u>>
                <<at in depth s3 12>>
                <<at in slot s4>>
                <<at in slot s5>>
                """, StringComparison.Ordinal));
            w.RefreshFromDisk();
            w.Width = 400;
            w.Height = 750;
            w.SetTimelineHeight(320);
            w.SetStageOpen(true);
            NarrowTests.Settle(w);
            StackPanel Table() => w.GetVisualDescendants().OfType<StackPanel>().Single(s => s.Name == "ObjectTable");
            string?[] Values() => Table().GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
            Assert.Contains("3.8", Values());
            Assert.Contains("-0.3", Values());
            Assert.Contains("+0.2", Values());
            Assert.DoesNotContain("블러", Values());
            RenderShots.Save(w, "slots-400");
            var expand = Table().GetVisualDescendants().OfType<Button>().First(b => b.Name == "SlotEffects");
            var center = expand.TranslatePoint(new Point(12, 12), w)!.Value;
            w.MouseDown(center, MouseButton.Left);
            w.MouseUp(center, MouseButton.Left);
            NarrowTests.Settle(w);
            Assert.Contains("블러", Values());
            RenderShots.Save(w, "slots-expanded");
            w.MouseDown(center, MouseButton.Left);
            w.MouseUp(center, MouseButton.Left);
            NarrowTests.Settle(w);
            Assert.DoesNotContain("블러", Values());
            var position = Table().GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "3.8");
            var point = position.TranslatePoint(new Point(4, 5), w)!.Value;
            w.MouseDown(point, MouseButton.Left);
            w.MouseUp(point, MouseButton.Left);
            var draft = Assert.Single(w.Pending);
            Assert.Equal("place", draft.Spec.Name);
            Assert.Equal(new[] { "s1", "3u", "0.55u" }, draft.Values.Take(3));
        });
    }

    [Fact]
    public void 객체_선택과_해제는_스크롤과_행을_움직이지_않고_넓혀도_표의_폭은_같다()
    {
        Run((w, path) =>
        {
            var script = Script.Replace("<<at in bg_spawn bg road>>", """
                <<at in slot s2>>
                <<at in cast s2 maru a 02>>
                <<at in slot s3>>
                <<at in cast s3 maru b 08>>
                <<at in bg_spawn bg_main dune_day>>
                """, StringComparison.Ordinal);
            File.WriteAllText(path, script);
            w.RefreshFromDisk();
            w.Width = 400;
            w.SetTimelineHeight(230);
            w.SetStageOpen(true);
            NarrowTests.Settle(w);
            var scroll = w.GetVisualDescendants().OfType<ScrollViewer>().Single(s => s.Name == "ObjectScroll");
            var tables = scroll.GetVisualDescendants().OfType<StackPanel>()
                .Where(s => s.Name is "ObjectTable" or "BackgroundTable" or "CameraTable").ToArray();
            Assert.Equal(3, tables.Length);
            var widths = tables.Select(s => s.Bounds.Width).ToArray();
            scroll.Offset = new Vector(0, 60);
            NarrowTests.Settle(w);
            var offset = scroll.Offset;
            Assert.True(offset.Y > 0);
            var slots = scroll.GetVisualDescendants().OfType<Button>().Where(b => b.Name == "SelectSlot").ToArray();
            foreach (var (i, expected) in new[] { (1, "s2"), (2, "s3"), (2, (string?)null) })
            {
                var row = slots[i].FindAncestorOfType<Grid>()!;
                var at = row.TranslatePoint(new Point(15, 9), w)!.Value;
                w.MouseDown(at, MouseButton.Left);
                w.MouseUp(at, MouseButton.Left);
                NarrowTests.Settle(w);
                Assert.Equal(offset, scroll.Offset);
                Assert.Equal(at, row.TranslatePoint(new Point(15, 9), w)!.Value);
                Assert.Equal(expected, w.SelectedSlot);
            }
            Assert.Null(w.SelectedSlot);
            scroll.Offset = default;
            w.SetTimelineHeight(460);
            NarrowTests.Settle(w);
            RenderShots.Save(w, "stage-400");
            w.Width = 910;
            NarrowTests.Settle(w);
            Assert.Equal(widths, tables.Select(s => s.Bounds.Width).ToArray());
            RenderShots.Save(w, "stage-910");
            Assert.Equal(script, File.ReadAllText(path));
        });
    }

    private static void Run(Action<MainWindow, string> check)
    {
        HeadlessUi.Run(() =>
        {
            string root = FakeAssets.Project("st-stage-ui-");
            string path = FakeAssets.Text(root, "story/staging/a.yarn", Script);
            L08Project.Script(root, "T");
            FakeAssets.Text(root, "story/exported/yarn/a.yarn", Script);
            FakeAssets.Png(root, "assets/portraits/dain/a/04.png", 166, 184, FakeAssets.Person(25, 200, 4));
            FakeAssets.Png(root, "assets/backgrounds/road.png", 192, 108, FakeAssets.Landscape(80));
            MainWindow window = new(Path.Combine(root, "settings.json")) { Width = 420, Height = 880 };
            try
            {
                window.Show();
                window.OpenPath(Path.GetDirectoryName(path)!);
                window.SetTimelineHeight(460);
                window.SelectLine("b");
                NarrowTests.Settle(window);
                check(window, path);
            }
            finally
            {
                window.Close();
                Directory.Delete(root, true);
            }
        });
    }

    [Fact]
    public void 하단_탭은_클릭으로_전환하고_F7은_처리하지_않는다()
    {
        Run((w, _) =>
        {
            var bounds = w.LineScroll.Bounds;
            w.SetStepListOpen(true);
            Assert.True(w.ShownStepRows > 0);
            Assert.False(w.PressKey(Key.F7, KeyModifiers.None));
            Assert.True(w.StepListOpen);
            w.ChooseBottomTab(MainWindow.BottomTab.Stage);
            NarrowTests.Settle(w);
            Assert.Equal(bounds, w.LineScroll.Bounds);
            Assert.Equal(MainWindow.StageView.All, w.StageMode);
            w.SetStageMode(MainWindow.StageView.Changes);
            Assert.Equal(MainWindow.StageView.Changes, w.StageMode);
            Assert.Equal(new[] { "dain", "카메라" }, w.ShownStage.Select(r => r.Target));
            w.ChooseBottomTab(MainWindow.BottomTab.Commands);
            Assert.True(w.StepListOpen);
            w.SetTimelineCollapsed(true);
            w.ChooseBottomTab(MainWindow.BottomTab.Stage);
            Assert.False(w.TimelineCollapsed);
            w.SelectLine("c");
            Assert.Empty(w.ShownStage);
            w.SetStageMode(MainWindow.StageView.Visible);
            Assert.Equal("s1", Assert.Single(w.ShownStage).Slot);
            w.SetStageMode(MainWindow.StageView.All);
            Assert.Equal(3, w.ShownStage.Count);
            NarrowTests.Settle(w);
            Assert.DoesNotContain(w.GetVisualDescendants().OfType<Image>(), i => i.FindAncestorOfType<Button>() != null);
        });
    }

    [Fact]
    public void 이어받은_표정_그림은_현재_줄에만_새로_넣고_취소할_수_있다()
    {
        Run((w, path) =>
        {
            w.SelectLine("c");
            w.SetStageOpen(true);
            w.SetStageMode(MainWindow.StageView.Visible);
            NarrowTests.Settle(w);
            var face = w.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "Editface");
            var center = face.TranslatePoint(new Point(face.Bounds.Width / 2, face.Bounds.Height / 2), w)!.Value;
            w.MouseDown(center, MouseButton.Left);
            w.MouseUp(center, MouseButton.Left);
            NarrowTests.Settle(w);
            var draft = Assert.Single(w.Pending);
            Assert.Equal("face", draft.Spec.Name);
            Assert.Equal("start", draft.Anchor);
            Assert.Equal(new[] { "s1", "04" }, draft.Values.Take(2));
            Assert.Equal(Script, File.ReadAllText(path));
            w.FillPending(0, 1, "05");
            Assert.True(w.InsertPending()!.Changed);
            string updated = File.ReadAllText(path);
            Assert.Contains("<<at start face s1 04>>", updated);
            Assert.True(updated.IndexOf("<<at start face s1 05>>", StringComparison.Ordinal) > updated.IndexOf("#line:b", StringComparison.Ordinal));
            Assert.True(w.Undo());
            Assert.Equal(Script, File.ReadAllText(path));
        });
    }

    [Fact]
    public void 낱말을_고르면_새_앵커와_슬롯을_함께_준비한다()
    {
        Run((w, path) =>
        {
            w.SetStageOpen(true);
            Assert.True(w.ClickWord(1));
            var size = w.ShownStage.Single(r => r.Slot == "s1").Find("크기")!;
            Assert.True(w.AddStageProperty(size));
            var draft = Assert.Single(w.Pending);
            Assert.Equal("focus_scale", draft.Spec.Name);
            Assert.Equal("s1", draft.Values[0]);
            Assert.NotNull(w.FreshBeat);
            Assert.Equal(w.FreshBeat, draft.Anchor);
            Assert.Equal(Script, File.ReadAllText(path));
        });
    }
}
