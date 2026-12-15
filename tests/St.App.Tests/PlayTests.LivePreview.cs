using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using St.App.Views;

namespace St.App.Tests;

public partial class PlayTests
{
    // 실제 TCP를 쓰되 Player 응답 시점을 시험이 제어한다. 두 저장소가 같은 패킷 규약을 각각 검사한다.
    private sealed class Peer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly string _path;
        private readonly string _token = Guid.NewGuid().ToString("N");
        private TcpClient? _client;

        public Peer(string project)
        {
            _listener.Start();
            string path = Path.GetFullPath(project);
            string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(OperatingSystem.IsWindows() ? path.ToUpperInvariant() : path)));
            _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ked", "preview", key + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new { v = 1, port = ((IPEndPoint)_listener.LocalEndpoint).Port, token = _token }));
        }

        public void Connect()
        {
            using CancellationTokenSource limit = new(TimeSpan.FromSeconds(5));
            _client = _listener.AcceptTcpClientAsync(limit.Token).AsTask().GetAwaiter().GetResult();
            _client.ReceiveTimeout = 5000;
            JsonElement hello = Read();
            Assert.Equal("hello", hello.GetProperty("type").GetString());
            Assert.Equal(_token, hello.GetProperty("token").GetString());
            Write(new { type = "ready", v = 1, seek = true });
        }

        public JsonElement Read()
        {
            NetworkStream stream = _client!.GetStream();
            byte[] header = new byte[2];
            stream.ReadExactly(header);
            byte[] data = new byte[BinaryPrimitives.ReadUInt16BigEndian(header)];
            stream.ReadExactly(data);
            return JsonSerializer.Deserialize<JsonElement>(data);
        }

        private void Write(object message)
        {
            byte[] data = JsonSerializer.SerializeToUtf8Bytes(message);
            NetworkStream stream = _client!.GetStream();
            stream.WriteByte((byte)(data.Length >> 8));
            stream.WriteByte((byte)data.Length);
            stream.Write(data);
        }

        public void Apply(JsonElement request, bool partial = false, int offset = 0)
        {
            Write(new
            {
                type = request.GetProperty("type").GetString() == "cancel" ? "cancelled" : "applied",
                id = request.GetProperty("id").GetInt64() + offset, line = request.GetProperty("line"),
                revision = request.GetProperty("revision"), atUs = request.GetProperty("atUs"), partial,
            });
        }

        public void Dispose()
        {
            _client?.Dispose();
            _listener.Stop();
            File.Delete(_path);
        }
    }

    private static void WaitForUi(Func<bool> condition)
    {
        Assert.True(SpinWait.SpinUntil(() =>
        {
            Dispatcher.UIThread.RunJobs();
            return condition();
        }, 5000));
    }

    private static void ToggleLive(MainWindow window) => window.LivePreviewButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public void 앞_앵커부터_센_시각을_보내고_늦은_응답은_무시하며_놓은_눈금을_반영한다()
    {
        HeadlessUi.Run(() =>
        {
            string script = Head + "<<at in pause 1s>>\n[beat=in/]가람: 안녕하세요. #line:ln_a1\n===\n";
            MainWindow window = Open(out Story story, out FakeOutside outside, script: script);
            using Peer peer = new(story.Root);
            outside.Running = true;
            Assert.True(window.SelectLine("ln_a1"));
            Assert.True(window.LivePreviewButton.IsEnabled);
            Assert.True(window.ShownTimeline!.DialogueStart > 0);
            window.ShowPlayhead(0.125f);
            ToggleLive(window);
            peer.Connect();
            JsonElement first = peer.Read();
            Assert.Equal("line:ln_a1", first.GetProperty("line").GetString());
            Assert.Equal(125000, first.GetProperty("atUs").GetInt64());
            WaitForUi(() => window.LivePreviewButton.Content as string == "연결 해제");
            for (int i = 0; i < 1000; i++)
            {
                window.ShowPlayhead(i / 1000f);
            }

            window.UpdateLayout();
            TimelineLayout layout = ((TimelineView)window.TimelineCanvas).Layout!;
            Point OnRuler(float seconds) => window.TimelineCanvas.TranslatePoint(new Point(layout.X(seconds), TimelineLayout.RulerHeight - 6), window)!.Value;
            window.MouseDown(OnRuler(0.1f), MouseButton.Left);
            window.MouseUp(OnRuler(0.8f), MouseButton.Left);
            Assert.Equal(0.8f, window.TimelinePlayhead!.Value, 3);
            peer.Apply(first);
            JsonElement final = peer.Read();
            Assert.Equal(800000, final.GetProperty("atUs").GetInt64());
            Dispatcher.UIThread.RunJobs();
            Assert.DoesNotContain("Player 반영", window.StatusLine);
            peer.Apply(final, partial: true);
            WaitForUi(() => window.StatusLine.Contains("일부 반영"));
            Assert.Contains(window.ShownTimeline.DisplayTime(0.8f), window.StatusLine);
            RenderShots.Save(window, "live-preview");
            window.ShowPlayhead(null);
            JsonElement cancel = peer.Read();
            Assert.Equal("cancel", cancel.GetProperty("type").GetString());
            peer.Apply(cancel);
            Assert.False(File.Exists(story.RequestFile));
            Assert.Empty(outside.Started);
            Assert.True(window.PressKey(Key.F6, inText: false));
            Assert.Equal("실시간 연결", window.LivePreviewButton.Content);
            Assert.Equal("line:ln_a1", story.RequestedLine());
            window.Close();
        });
    }

    [Fact]
    public void 응답_번호가_틀리면_연결을_닫고_일반_재생을_시작하지_않는다()
    {
        HeadlessUi.Run(() =>
        {
            MainWindow window = Open(out Story story, out FakeOutside outside);
            using Peer peer = new(story.Root);
            outside.Running = true;
            Assert.True(window.SelectLine("ln_a1"));
            ToggleLive(window);
            peer.Connect();
            peer.Apply(peer.Read(), offset: 1);
            WaitForUi(() => window.StatusLine.Contains("Player 연결 종료"));
            Assert.Equal("실시간 연결", window.LivePreviewButton.Content);
            Assert.False(File.Exists(story.RequestFile));
            window.ShowPlayhead(0.2f);
            Assert.Equal(0.2f, window.TimelinePlayhead);
            window.Close();
        });
    }
}
