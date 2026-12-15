using System.Diagnostics;
using System.Threading.Channels;
using St.Authoring.Playing;

namespace LivePreviewCheck;

internal sealed record Sample(long Id, long AtUs, int Revision, double AckMs);
internal sealed record Latency(double MedianMs, double P95Ms)
{
    public static Latency Measure(IEnumerable<double> samples)
    {
        double[] sorted = samples.Order().ToArray();
        if (sorted.Length == 0 || sorted.Any(t => t < 0 || !double.IsFinite(t)))
        {
            throw new InvalidDataException("측정값이 없거나 잘못되었습니다.");
        }

        return new Latency((sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2,
            sorted[(int)Math.Ceiling(sorted.Length * 0.95) - 1]);
    }
}

internal static class SeekWorkload
{
    public const string DemoLine = "line:db01_074";
    public const int Measured = 100;
    public const int Burst = 1000;
    // 장면을 다시 연 세 장, 같은 줄을 앞뒤로 옮긴 네 장, 드래그를 끝낸 한 장.
    public static readonly long[] Positions = [0, 400000, 800000, 0, 800000, 400000, 400000];
    // 마지막 PNG를 저장하는 동안 들어갈 수 있는 요청과 그 직후의 예열은 지연 표본에서 뺀다.
    public static int BeforeMeasurement => Positions.Length + 5;
    public static int FinalId => BeforeMeasurement + Measured + Burst;
    public static int[] CaptureIds => [.. Enumerable.Range(1, Positions.Length), FinalId];

    // 첫 요청, 판 변경, 예열, 마지막 드래그 응답은 반복 측정에 섞지 않는다.
    public static Latency RepeatLatency(IReadOnlyList<Sample> samples)
    {
        if (samples.Count != BeforeMeasurement + Measured + 1 || samples[^1].Id != FinalId)
            throw new InvalidDataException("반복 측정 또는 마지막 응답이 빠졌습니다.");

        var repeated = samples.Skip(BeforeMeasurement).Take(Measured).ToArray();
        for (int i = 0; i < repeated.Length; i++)
        {
            if (repeated[i].Id != BeforeMeasurement + i + 1 || repeated[i].Revision != 3)
                throw new InvalidDataException("반복 측정 중 요청 순서나 판 번호가 달라졌습니다.");
        }
        return Latency.Measure(repeated.Select(sample => sample.AckMs));
    }

    public static async Task<List<Sample>> RunAsync(string project, string line, CancellationToken stop)
    {
        using LivePreviewClient client = new();
        TaskCompletionSource ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Channel<PreviewReply> replies = Channel.CreateUnbounded<PreviewReply>();
        client.Ready += () => ready.TrySetResult();
        client.Replied += reply => replies.Writer.TryWrite(reply);
        Task connection = Connect();
        List<Sample> results = [];

        async Task Connect()
        {
            try
            {
                await client.RunAsync(project, TimeSpan.FromSeconds(45));
                replies.Writer.TryComplete();
            }
            catch (Exception ex)
            {
                ready.TrySetException(ex);
                replies.Writer.TryComplete(ex);
            }
        }

        async Task<PreviewReply> WaitForReply()
        {
            while (true)
            {
                PreviewReply reply = await replies.Reader.ReadAsync(stop);
                if (reply.Id != client.Latest)
                {
                    continue;
                }
                if (reply.Error != null || reply.Partial)
                {
                    throw new InvalidDataException($"#{reply.Id} {reply.Error ?? "명령이 생략되었습니다."}");
                }
                return reply;
            }
        }

        async Task Seek(long atUs, int revision)
        {
            long sent = Stopwatch.GetTimestamp();
            client.Seek(line, atUs, revision);
            PreviewReply reply = await WaitForReply();
            results.Add(new Sample(reply.Id, reply.AtUs, reply.Revision, Stopwatch.GetElapsedTime(sent).TotalMilliseconds));
        }

        try
        {
            await ready.Task.WaitAsync(stop);
            // revision을 바꿔 첫 세 장은 이전 캐시를 버린다. 이후에는 같은 판을 유지한다.
            for (int i = 0; i < Positions.Length; i++)
            {
                await Seek(Positions[i], Math.Min(i + 1, 3));
            }
            for (int i = Positions.Length; i < BeforeMeasurement; i++)
            {
                await Seek(200000, 3);
            }
            for (int i = 0; i < Measured; i++)
            {
                int frame = Math.Abs((i % 48) - 24);
                await Seek((long)Math.Round(frame * 1_000_000d / 30), 3);
            }
            for (int i = 1; i < Burst; i++)
            {
                client.Seek(line, i * 800L, 3);
            }
            await Seek(400000, 3);
            if (results[^1].Id != FinalId || results[^1].AtUs != 400000)
            {
                throw new InvalidDataException("드래그 종료 위치가 다릅니다.");
            }

            client.Cancel(3);
            await WaitForReply();
            return results;
        }
        finally
        {
            client.Dispose();
            await connection;
        }
    }
}
