using System.Text.Json;

namespace LivePreviewCheck;

internal sealed record Frame(long Id, string Line, long AtUs, int Revision, int FrameNumber, double FrameMs,
    bool Reused, bool Partial, bool Audio, int Glyphs, int Width, int Height, int Different, int ChangedFromStart);

internal sealed record PlayerReport(string Unity, string Platform, string Graphics, Frame[] Frames,
    bool PreviewActive, bool TweensActive, int Problems);

internal static class CheckReport
{
    // 누락된 측정값을 0으로 읽어서 성공시키지 않는다.
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
    };

    public static List<string> Inspect(PlayerReport report, IReadOnlyList<Sample> samples)
    {
        List<string> errors = [];
        if (report.Platform != "WindowsPlayer" || string.IsNullOrWhiteSpace(report.Graphics))
        {
            errors.Add("Windows Player의 그래픽 장치를 확인할 수 없습니다.");
        }
        if (report.Problems != 0)
        {
            errors.Add($"Player 오류가 {report.Problems}건 있습니다. player.log를 확인하세요.");
        }
        if (report.PreviewActive || report.TweensActive)
        {
            errors.Add("취소 후 시각 미리 보기 또는 트윈이 남았습니다.");
        }

        if (samples.Count != SeekWorkload.BeforeMeasurement + SeekWorkload.Measured + 1)
        {
            errors.Add("기대하는 응답 수와 다릅니다.");
        }

        Frame[] frames = report.Frames;
        if (frames.Length == 0 || frames[^1].Id != SeekWorkload.FinalId || frames[^1].AtUs != 400000)
        {
            errors.Add("마지막 렌더링이 드래그 종료 위치와 다릅니다.");
        }
        Dictionary<long, Frame> byId = [];
        int previousFrame = -1;
        long previousId = 0;
        foreach (Frame frame in frames)
        {
            if (frame.Id <= previousId || frame.FrameNumber <= previousFrame ||
                frame.Line != SeekWorkload.DemoLine || frame.Partial || frame.Audio ||
                frame.FrameMs < 0 || !double.IsFinite(frame.FrameMs) ||
                frame.Width <= 0 || frame.Height <= 0 ||
                frame.Width != frames[0].Width || frame.Height != frames[0].Height)
            {
                errors.Add($"#{frame.Id} 프레임 순서, 줄, 일부 반영, 오디오, 해상도 또는 시각을 확인하세요.");
            }
            byId[frame.Id] = frame;
            previousId = frame.Id;
            previousFrame = frame.FrameNumber;
        }

        foreach (Sample sample in samples)
        {
            if (!byId.TryGetValue(sample.Id, out Frame? actual) || actual.AtUs != sample.AtUs || actual.Revision != sample.Revision)
            {
                errors.Add($"#{sample.Id} 응답과 화면 기록이 일치하지 않습니다.");
            }
            else if (actual.Reused != (sample.Id > 3))
            {
                errors.Add($"#{sample.Id} 예상한 캐시 사용 여부와 다릅니다.");
            }
        }

        Dictionary<long, Frame> baseline = [];
        foreach (int id in SeekWorkload.CaptureIds)
        {
            if (!byId.TryGetValue(id, out Frame? actual) || actual.Glyphs < 0 || actual.ChangedFromStart < 0)
            {
                errors.Add($"#{id} 화면 또는 대사 표시 기록이 없습니다.");
                continue;
            }

            if (id <= 3)
            {
                baseline[actual.AtUs] = actual;
                if (id > 1 && actual.ChangedFromStart == 0)
                {
                    errors.Add($"#{id} 무대 윗부분이 시작 화면과 동일합니다.");
                }
                continue;
            }

            // 채널 차이가 2를 넘는 픽셀이 전체의 0.1%보다 많으면 원본 PNG를 대조한다.
            if (!baseline.TryGetValue(actual.AtUs, out Frame? reference) || actual.Glyphs != reference.Glyphs ||
                actual.Different < 0 || actual.Different > actual.Width * (long)actual.Height * 0.001)
            {
                errors.Add($"#{id} {actual.AtUs}us 캐시와 장면 재구성의 화면 또는 글자 수가 다릅니다.");
            }
        }
        return errors;
    }
}
