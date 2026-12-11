using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace St.App.Views;

/// <summary>
/// 도감의 작은 그림 — 이 툴이 그리는 그림은 재료 하나하나의 작은 그림뿐이다. 무대(인물이 배경 위에 어떻게 서는가)는 그리지 않는다 — 플레이어가 보인다.
///
/// 그림은 뒤에서 풀고 창을 막지 않는다 — 큰 초상(높이 2000px쯤)이 수십 장이어도. 푼 그림은 <b>메모리에만</b> 쥔다(디스크에 캐시를 두지 않는다) —
/// 파일의 고친 시각이 바뀌면 다시 푼다. 풀지 못한 그림은 빈 칸으로 남는다(까닭은 Story Assets의 점검이 말한다).
/// </summary>
internal static class Thumbs
{
    private static readonly Lock Gate = new();
    private static readonly Dictionary<(string File, int Width), (DateTime Written, Bitmap Bitmap)> Cache = [];
    private static Task _pending = Task.CompletedTask;

    /// <summary>뒤에서 풀고 있는 그림이 모두 끝나는 때 — 화면을 그림으로 뽑는 시험이 기다린다.</summary>
    public static Task Pending
    {
        get
        {
            lock (Gate)
            {
                return _pending;
            }
        }
    }

    /// <summary>쥐고 있는 그림의 수(테스트 손잡이).</summary>
    public static int Cached
    {
        get
        {
            lock (Gate)
            {
                return Cache.Count;
            }
        }
    }

    /// <summary>
    /// 그 파일을 그 너비로 푼 그림을 <paramref name="image"/>에 놓는다 — 쥐고 있으면 바로, 아니면 뒤에서 풀어 UI 스레드에서.
    /// <paramref name="crop"/>을 주면 푼 그림에서 그만큼(원래 그림의 화소로 잰 왼쪽 · 위 · 한 변)을 잘라 놓는다.
    /// </summary>
    public static void Load(Image image, string file, int width, (int X, int Y, int Side)? crop = null, int sourceWidth = 0)
    {
        DateTime written;

        try
        {
            written = File.GetLastWriteTimeUtc(file);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return;
        }

        lock (Gate)
        {
            if (Cache.TryGetValue((file, width), out (DateTime Written, Bitmap Bitmap) held) && held.Written == written)
            {
                image.Source = Shape(held.Bitmap, crop, sourceWidth);
                return;
            }
        }

        Task load = Task.Run(() =>
        {
            try
            {
                using FileStream stream = File.OpenRead(file);
                Bitmap bitmap = Bitmap.DecodeToWidth(stream, width);

                lock (Gate)
                {
                    Cache[(file, width)] = (written, bitmap);
                }

                Dispatcher.UIThread.Post(() => image.Source = Shape(bitmap, crop, sourceWidth));
            }
            catch (Exception)
            {
                // 그림으로 풀지 못했다 — 빈 칸으로 둔다.
            }
        });

        lock (Gate)
        {
            // 다 끝난 것은 잇지 않는다 — 창을 오래 써도 사슬이 길어지지 않게.
            _pending = _pending.IsCompleted ? load : Task.WhenAll(_pending, load);
        }
    }

    // 잘라 낼 쪽을 푼 그림의 화소로 옮겨 자른다.
    private static Avalonia.Media.IImage Shape(Bitmap bitmap, (int X, int Y, int Side)? crop, int sourceWidth)
    {
        if (crop is not { } c || sourceWidth <= 0)
        {
            return bitmap;
        }

        double scale = bitmap.PixelSize.Width / (double)sourceWidth;
        int side = Math.Max(1, (int)Math.Round(c.Side * scale));
        int x = Math.Clamp((int)Math.Round(c.X * scale), 0, Math.Max(0, bitmap.PixelSize.Width - 1));
        int y = Math.Clamp((int)Math.Round(c.Y * scale), 0, Math.Max(0, bitmap.PixelSize.Height - 1));
        side = Math.Min(side, Math.Min(bitmap.PixelSize.Width - x, bitmap.PixelSize.Height - y));
        return new CroppedBitmap(bitmap, new PixelRect(x, y, side, side));
    }
}
