using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DKEzLogoMaker.Models;

namespace DKEzLogoMaker.Services;

internal enum FitTarget { Image, Text, Pair }

public sealed class LogoRenderer
{
    public BitmapSource Render(LogoProject project)
        => Render(project, 100.0, BitmapScalingMode.HighQuality);

    public BitmapSource Render(LogoProject project, double scalePercent, BitmapScalingMode scalingMode)
    {
        var width = Math.Clamp(project.Canvas.Width, 1, 8192);
        var height = Math.Clamp(project.Canvas.Height, 1, 8192);
        var scale = Math.Clamp(scalePercent / 100.0, 0.01, 8.0);
        var targetWidth = Math.Max(1, (int)Math.Round(width * scale));
        var targetHeight = Math.Max(1, (int)Math.Round(height * scale));

        if (targetWidth > 16384 || targetHeight > 16384 || (long)targetWidth * targetHeight > 100_000_000L)
            throw new InvalidOperationException("출력 이미지가 너무 큽니다. PNG 내보내기 배율을 낮춰주세요.");

        var visual = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(visual, scalingMode);
        using (var dc = visual.RenderOpen())
        {
            dc.PushTransform(new ScaleTransform(scale, scale));
            DrawBackground(dc, project.Background, width, height);
            DrawImage(dc, project.Image);
            DrawText(dc, project);
            dc.Pop();
        }

        var bitmap = new RenderTargetBitmap(targetWidth, targetHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        bitmap.Freeze();
        return bitmap;
    }

    public void SavePng(string path, LogoProject project)
        => SavePng(path, project, 100.0, BitmapScalingMode.HighQuality);

    public void SavePng(string path, LogoProject project, double scalePercent, BitmapScalingMode scalingMode)
    {
        var bitmap = Render(project, scalePercent, scalingMode);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    public Rect GetTextBounds(LogoProject project)
    {
        var layout = Layout(project);
        if (layout.Rows.Count == 0) return Rect.Empty;
        return new Rect(project.Text.CenterX - layout.Width / 2, project.Text.CenterY - layout.Height / 2, layout.Width, layout.Height);
    }

    public Rect GetImageBounds(LogoProject project)
    {
        var bitmap = ImageSource(project.Image);
        if (bitmap is null)
            return Rect.Empty;

        var scaleX = Math.Max(0.00001, project.Image.ScaleXPercent / 100.0);
        var scaleY = Math.Max(0.00001, project.Image.ScaleYPercent / 100.0);
        var width = bitmap.PixelWidth * scaleX;
        var height = bitmap.PixelHeight * scaleY;
        return new Rect(
            project.Image.CenterX - width / 2.0,
            project.Image.CenterY - height / 2.0,
            width,
            height);
    }

    private static void DrawBackground(DrawingContext dc, BackgroundSettings background, int width, int height)
    {
        var rect = new Rect(0, 0, width, height);
        if (background.Mode == BackgroundMode.Transparent)
            return;

        if (background.Mode == BackgroundMode.Solid)
        {
            dc.DrawRectangle(new SolidColorBrush(ParseColor(background.Color1, Colors.Transparent)), null, rect);
            return;
        }

        var start = ParseColor(background.Color1, Colors.Transparent);
        var end = ParseColor(background.Color2, Colors.Transparent);
        var (startPoint, endPoint) = background.Direction switch
        {
            GradientDirection.TopToBottom => (new Point(0.5, 0), new Point(0.5, 1)),
            GradientDirection.TopLeftToBottomRight => (new Point(0, 0), new Point(1, 1)),
            GradientDirection.BottomLeftToTopRight => (new Point(0, 1), new Point(1, 0)),
            _ => (new Point(0, 0.5), new Point(1, 0.5))
        };

        dc.DrawRectangle(new LinearGradientBrush(start, end, startPoint, endPoint), null, rect);
    }

    private void DrawImage(DrawingContext dc, ImageSettings imageSettings)
    {
        var bitmap = ImageSource(imageSettings);
        if (bitmap is null)
            return;

        var scaleX = Math.Max(0.00001, imageSettings.ScaleXPercent / 100.0);
        var scaleY = Math.Max(0.00001, imageSettings.ScaleYPercent / 100.0);
        var width = bitmap.PixelWidth * scaleX;
        var height = bitmap.PixelHeight * scaleY;
        var rect = new Rect(
            imageSettings.CenterX - width / 2.0,
            imageSettings.CenterY - height / 2.0,
            width,
            height);

        dc.DrawImage(bitmap, rect);
    }

    private (byte[]? Bytes, string Mode, bool Trim) _cachedKey;
    private BitmapSource? _cachedBitmap;

    public BitmapSource? ImageSource(ImageSettings settings)
    {
        var key = (settings.RuntimeBytes, settings.Removal, settings.Trim);
        if (key != _cachedKey)
        {
            _cachedBitmap = settings.RuntimeBytes is null ? null
                : LogoPixels.Prepare(settings.RuntimeBytes, settings.Removal, settings.Trim);
            _cachedKey = key;
        }
        return _cachedBitmap;
    }

    // The caller edits a detached project and commits it only on success.
    internal string? Fit(LogoProject project, FitTarget target)
    {
        var c = project.Canvas;
        var t = project.Text;
        var im = project.Image;
        double width = c.Width - 2 * c.Padding, height = c.Height - 2 * c.Padding;
        bool pair = target == FitTarget.Pair;
        double room = width - (pair ? project.LogoGap : 0);
        const string insufficient = "맞출 공간이 부족합니다. 여백, 간격 또는 최소 글자 크기를 줄여 주세요.";
        if (room <= 0 || height <= 0) return insufficient;
        var bitmap = target == FitTarget.Text ? null : ImageSource(im);
        if (target != FitTarget.Text && bitmap == null) return "이미지를 먼저 불러오세요.";

        double imageWidth = 0;
        if (bitmap != null)
        {
            double maxScale = Math.Min(50, height / bitmap.PixelHeight);
            imageWidth = Math.Min(room, bitmap.PixelWidth * maxScale);
        }
        if (target != FitTarget.Image)
        {
            bool first = t.Value.Length > 0, second = t.SecondLine.Length > 0;
            if (string.IsNullOrWhiteSpace(t.Value) && string.IsNullOrWhiteSpace(t.SecondLine))
                return "문구를 먼저 입력하세요.";
            t.UseInkBounds = true;
            t.MaxWidth = null;
            double a = t.Size, b = t.SecondSize;
            double low = 0, high = double.PositiveInfinity;
            void Limit(double size, double floor)
            {
                if (t.AutoShrink) floor = Math.Max(floor, Math.Min(t.MinimumSize, size));
                low = Math.Max(low, floor / size);
                high = Math.Min(high, 2048 / size);
            }
            if (first) Limit(a, 0.1);
            if (second) Limit(b, 1);
            TextBlockLayout Measure(double ratio)
            {
                if (first) t.Size = Math.Floor(a * ratio * 100 + 1e-7) / 100;
                if (second) t.SecondSize = Math.Floor(b * ratio * 100 + 1e-7) / 100;
                return Layout(project, allowShrink: false);
            }
            var minimum = Measure(low);
            // Reserve at least half for text when the logo is wide, or more for long labels.
            double budget = Math.Max(room - Math.Min(imageWidth, room / 2), minimum.Width);
            if (low > high || budget > room || minimum.Height > height) return insufficient;
            for (int i = 0; i < 24; i++)
            {
                double mid = (low + high) / 2;
                var measured = Measure(mid);
                if (measured.Width <= budget && measured.Height <= height) low = mid;
                else high = mid;
            }
            var fitted = Measure(low);
            if (fitted.Width <= 0 || fitted.Height <= 0) return insufficient;
            imageWidth = Math.Min(imageWidth, room - fitted.Width);
            t.CenterX = c.Width / 2.0;
            t.CenterY = c.Height / 2.0;
        }
        if (bitmap != null)
        {
            double percent = Math.Floor(100000000 * imageWidth / bitmap.PixelWidth + 1e-7) / 1000000;
            if (percent < 0.001) return insufficient;
            im.PreserveAspectRatio = true;
            im.ScaleXPercent = im.ScaleYPercent = percent;
            im.CenterY = c.Height / 2.0;
            im.CenterX = c.Width / 2.0;
            if (pair)
            {
                double actual = bitmap.PixelWidth * percent / 100;
                double textWidth = GetTextBounds(project).Width;
                im.CenterX = (c.Width - project.LogoGap - textWidth) / 2;
                t.CenterX = (c.Width + project.LogoGap + actual) / 2;
                t.MaxWidth = Math.Max(textWidth, room - actual);
            }
        }
        return null;
    }

    private static TextBlockLayout Layout(LogoProject project, bool allowShrink = true)
    {
        var text = project.Text;
        double availableWidth = Math.Max(1, Math.Min(project.Canvas.Width - 2 * project.Canvas.Padding,
            text.MaxWidth ?? project.Canvas.Width));
        double availableHeight = Math.Max(1, project.Canvas.Height - 2 * project.Canvas.Padding);
        var rows = new List<TextMetrics>();
        double factor = 1, width = 0, height = 0;
        Rect ink = Rect.Empty;
        for (int attempt = 0; attempt < 5; attempt++)
        {
            rows.Clear();
            void Add(string value, double size, string color, string weight)
            {
                if (string.IsNullOrEmpty(value)) return;
                double min = Math.Min(size, text.MinimumSize);
                rows.Add(BuildTextMetrics(text, value, Math.Max(min, size * factor), color, weight));
            }
            Add(text.Value, text.Size, text.Color, text.Weight);
            Add(text.SecondLine, text.SecondSize, text.SecondColor, text.SecondWeight);
            width = rows.Count == 0 ? 0 : rows.Max(r => r.TotalWidth);
            height = rows.Sum(r => r.Height) + Math.Max(0, rows.Count - 1) * text.LineGap;
            if (text.UseInkBounds)
            {
                ink = MeasureInk(rows, text.LineGap);
                if (!ink.IsEmpty) { width = ink.Width; height = ink.Height; }
            }
            if (!allowShrink || !text.AutoShrink || (width <= availableWidth && height <= availableHeight)) break;
            factor *= Math.Min(availableWidth / Math.Max(1, width), availableHeight / Math.Max(1, height)) * 0.995;
        }
        return new(rows, width, height, ink.IsEmpty ? new Point() : ink.TopLeft, width > availableWidth + 0.01 || height > availableHeight + 0.01);
    }

    private static Rect MeasureInk(List<TextMetrics> rows, double lineGap)
    {
        Rect bounds = Rect.Empty;
        double y = 0;
        foreach (var row in rows)
        {
            double x = 0;
            foreach (var glyph in row.Glyphs)
            {
                var outline = glyph.Text.BuildGeometry(new Point(x, y));
                bounds.Union(outline.Bounds);
                x += glyph.Width + row.Spacing;
            }
            y += row.Height + lineGap;
        }
        return bounds;
    }

    public string? OverflowMessage(LogoProject project)
    {
        var layout = Layout(project);
        if (!layout.Overflow) return null;
        var limit = Math.Min(project.Canvas.Width - 2 * project.Canvas.Padding, project.Text.MaxWidth ?? project.Canvas.Width);
        var lines = layout.Rows.Select((row, i) => row.TotalWidth > limit + 0.01
            ? (i == 0 && project.Text.Value.Length != 0 ? "첫째 줄" : "둘째 줄") : null).Where(s => s != null);
        var label = string.Join("·", lines);
        return label.Length > 0 ? $"{label}이 출력 폭을 넘습니다. 문구나 크기를 조정하세요." : "글자 블록이 출력 높이를 넘습니다.";
    }

    private static void DrawText(DrawingContext dc, LogoProject project)
    {
        var layout = Layout(project);
        var text = project.Text;
        double y = text.CenterY - layout.Height / 2 - layout.Origin.Y;
        foreach (var row in layout.Rows)
        {
            double x = text.CenterX - layout.Width / 2 - layout.Origin.X;
            foreach (var glyph in row.Glyphs)
            {
                dc.DrawText(glyph.Text, new Point(x, y));
                x += glyph.Width + row.Spacing;
            }
            y += row.Height + text.LineGap;
        }
    }

    private sealed record TextBlockLayout(List<TextMetrics> Rows, double Width, double Height, Point Origin, bool Overflow);

    private static TextMetrics BuildTextMetrics(TextSettings text, string value, double size, string color, string weight)
    {
        var fontFamily = new FontFamily(string.IsNullOrWhiteSpace(text.FontFamily) ? "Segoe UI" : text.FontFamily);
        var typeface = new Typeface(fontFamily, FontStyles.Normal, ParseWeight(weight), FontStretches.Normal);
        var brush = new SolidColorBrush(ParseColor(color, Colors.Black));
        brush.Freeze();
        var fontSize = Math.Clamp(size, 0.1, 2048);
        var spacing = Math.Clamp(text.Spacing, -200, 1000);

        var glyphs = new List<TextGlyph>();
        var totalWidth = 0.0;
        var maxHeight = 0.0;

        foreach (var rune in value.EnumerateRunes())
        {
            var formatted = new FormattedText(
                rune.ToString(),
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                typeface,
                fontSize,
                brush,
                1.0);

            var width = formatted.WidthIncludingTrailingWhitespace;
            glyphs.Add(new TextGlyph(formatted, width));
            totalWidth += width;
            maxHeight = Math.Max(maxHeight, formatted.Height);
        }

        if (glyphs.Count > 1)
            totalWidth += spacing * (glyphs.Count - 1);

        return new TextMetrics(glyphs, Math.Max(0, totalWidth), Math.Max(0, maxHeight), spacing);
    }

    private static FontWeight ParseWeight(string? value) => value?.ToLowerInvariant() switch
    {
        "medium" => FontWeights.Medium,
        "semibold" => FontWeights.SemiBold,
        "bold" => FontWeights.Bold,
        _ => FontWeights.Normal
    };

    private static System.Windows.Media.Color ParseColor(string? value, System.Windows.Media.Color fallback)
    {
        try
        {
            if (ColorConverter.ConvertFromString(value) is System.Windows.Media.Color color)
                return color;
        }
        catch
        {
        }

        return fallback;
    }

    private sealed record TextGlyph(FormattedText Text, double Width);
    private sealed record TextMetrics(IReadOnlyList<TextGlyph> Glyphs, double TotalWidth, double Height, double Spacing);
}
