using System.Text.Json;
using Avalonia.Input;
using St.Authoring.Composing;
using St.Authoring.Playing;

namespace St.App.Tests;

/// <summary>
/// 4단계가 끝난 것을 아는 법(docs/PLAN.md §2.21 — 구현안) — 494×750 · 420×700 · 960×600 · 1660×860에서 대사 고르기 · 연출 더하기 · 고치기 · 닫기 · 재생.
/// 프로젝트는 지어낸 폴더, 플레이어는 가짜다(재생 시험과 같다). 대본은 지어낸 것이다.
/// </summary>
public class SizeTests
{
    private const string Scene = "ch01_s01.yarn";

    private const string Dialogue =
        "// 장면: 작업실 (s01)\n\n// 에피소드: 첫 출근\ntitle: ch01_s01_ep01\n---\n" +
        "가람: 오늘부터 여기서 일하게 됐어요. #line:ln_a1\n" +
        "가람: 잘 부탁드립니다. #line:ln_a2\n" +
        "===\n";

    private sealed class FakeOutside : IPlayerOutside
    {
        public bool Running { get; set; }

        public bool IsRunning(string project) => Running;

        public string? FindPlayer(out string why)
        {
            why = string.Empty;
            return Path.Combine("C:", "지어낸 자리", "KedPlayer.exe");
        }

        public IStartedPlayer Start(string executable, IReadOnlyList<string> arguments) => new FakeProcess();
    }

    private sealed class FakeProcess : IStartedPlayer
    {
        public bool HasExited => false;
    }

    [Theory]
    [InlineData(494, 750)]
    [InlineData(420, 700)]
    [InlineData(960, 600)]
    [InlineData(1660, 860)]
    public void 그_크기에서_고르고_더하고_고치고_닫고_튼다(int width, int height)
    {
        HeadlessUi.Run(() =>
        {
            string root = Directory.CreateTempSubdirectory("st-size-").FullName;
            string dialogue = Path.Combine(root, "stories", "eunseol", "exported", "yarn");
            string staging = Path.Combine(root, "stories", "eunseol", "staging");
            Directory.CreateDirectory(dialogue);
            Directory.CreateDirectory(staging);
            File.WriteAllText(Path.Combine(dialogue, Scene), Dialogue);
            File.WriteAllText(Path.Combine(staging, Scene), Dialogue);
            File.WriteAllText(Path.Combine(root, ProjectFolder.FileName), "{ \"format\": \"ked-project/1\", \"name\": \"지어낸 작품\" }\n");

            FakeOutside outside = new();
            MainWindow window = new(Path.Combine(Directory.CreateTempSubdirectory("st-size-set-").FullName, "settings.json")) { Width = width, Height = height };
            window.UsePlayer(outside);
            window.Show();
            window.OpenPath(staging);
            NarrowTests.Settle(window);

            // 가운데가 창 안에 서고 최소 폭을 지킨다.
            (double library, double center, double inspector, double catalog) = window.ActualWidths;
            Assert.True(center >= 320, $"가운데 {center}");
            Assert.True(library + center + inspector + catalog <= width + 0.5 + 12, $"{library} + {center} + {inspector} + {catalog} > {width}");

            // 고르기 — Space로 첫 줄.
            Assert.True(window.PressKey(Key.Space));
            Assert.Equal("line:ln_a1", window.ShownOutline!.Line.LineId);

            // 더하기 — 「대사 시작에 연출 추가」 → 빠른 추가 → 넣기.
            Assert.True(window.AddLinkEnabled);
            Assert.True(window.OpenAdd());
            Assert.True(window.PaneOpen || !window.InspectorAtBottom);
            Assert.True(window.QuickAdd("face"));
            Assert.True(window.TypePending(0, "슬롯", "s1"));
            Assert.True(window.TypePending(0, "표정", "05"));
            Assert.True(window.InsertPending()!.Changed);
            Assert.Contains("<<at start face s1 05>>", File.ReadAllText(Path.Combine(staging, Scene)));

            // 고치기 — 넣은 것을 골라 표정을 바꾼다.
            Assert.True(window.SelectCommand("ln_a1/start/expression/0"));
            Assert.True(window.EditField("표정", "06"));
            Assert.Contains("<<at start face s1 06>>", File.ReadAllText(Path.Combine(staging, Scene)));
            NarrowTests.Settle(window);
            RenderShots.Save(window, $"w-size-{width}x{height}");

            // 닫기 — Esc.
            Assert.True(window.PressKey(Key.Escape));
            Assert.False(window.PaneOpen);

            // 재생 — 켜진 플레이어에 고른 줄을 보낸다.
            outside.Running = true;
            Assert.True(window.PressKey(Key.F6));
            using JsonDocument request = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, PlayerLink.RequestFileName)));
            Assert.Equal("line:ln_a1", request.RootElement.GetProperty("line").GetString());
            window.Close();
        });
    }
}
