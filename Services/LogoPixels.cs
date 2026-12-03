using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DKEzLogoMaker.Models;

namespace DKEzLogoMaker.Services;

internal static class LogoPixels
{
    public static BitmapSource Decode(byte[] bytes)
    {
        using var stream = new MemoryStream(bytes, writable: false);
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.IgnoreImageCache, BitmapCacheOption.None);
        var frame = decoder.Frames[0];
        if ((long)frame.PixelWidth * frame.PixelHeight > 24_000_000)
            throw new InvalidDataException("이미지는 2,400만 픽셀까지 열 수 있습니다.");
        var result = new WriteableBitmap(new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0));
        result.Freeze();
        return result;
    }

    public static BitmapSource Prepare(byte[] bytes, string removal, bool trim)
    {
        var source = Decode(bytes);
        if (removal == "None" && !trim) return source;
        int w = source.PixelWidth, h = source.PixelHeight;
        var pixels = new byte[w * h * 4];
        source.CopyPixels(pixels, w * 4, 0);
        // 모서리의 다수 색을 이용해 바탕색을 추정한다. 투명한 바탕은 불투명한 검정과 구별한다.
        int[] corners = [0, w - 1, (h - 1) * w, w * h - 1];
        int reference = corners.OrderByDescending(a => corners.Count(b => Similar(a, b))).First();
        bool Similar(int a, int b)
        {
            a *= 4; b *= 4;
            if (pixels[a + 3] == 0 || pixels[b + 3] == 0) return pixels[a + 3] == pixels[b + 3];
            return Math.Abs(pixels[a] - pixels[b]) <= 28 && Math.Abs(pixels[a + 1] - pixels[b + 1]) <= 28
                && Math.Abs(pixels[a + 2] - pixels[b + 2]) <= 28 && Math.Abs(pixels[a + 3] - pixels[b + 3]) <= 28;
        }
        var background = new bool[w * h];
        if (removal == "Global")
        {
            for (int i = 0; i < background.Length; i++) background[i] = Similar(i, reference);
        }
        else
        {
            var queue = new Queue<int>();
            void Visit(int i)
            {
                if (background[i] || !Similar(i, reference)) return;
                background[i] = true;
                queue.Enqueue(i);
            }
            for (int x = 0; x < w; x++) { Visit(x); Visit((h - 1) * w + x); }
            for (int y = 0; y < h; y++) { Visit(y * w); Visit(y * w + w - 1); }
            while (queue.TryDequeue(out int i))
            {
                if (i % w > 0) Visit(i - 1);
                if (i % w < w - 1) Visit(i + 1);
                if (i >= w) Visit(i - w);
                if (i + w < w * h) Visit(i + w);
            }
        }
        int left = w, right = -1, top = h, bottom = -1;
        for (int i = 0; i < w * h; i++)
        {
            if (background[i] && removal != "None") pixels[i * 4 + 3] = 0;
            if (background[i] || pixels[i * 4 + 3] == 0) continue;
            int x = i % w, y = i / w;
            left = Math.Min(left, x); right = Math.Max(right, x); top = Math.Min(top, y); bottom = Math.Max(bottom, y);
        }
        BitmapSource image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, pixels, w * 4);
        if (trim && right >= left) image = new CroppedBitmap(image, new Int32Rect(left, top, right - left + 1, bottom - top + 1));
        image.Freeze();
        return image;
    }
    public static byte[] Png(BitmapSource source)
    {
        using var stream = new MemoryStream();
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(source)); encoder.Save(stream);
        return stream.ToArray();
    }
}
