using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using DKEzLogoMaker.Models;

namespace DKEzLogoMaker.Services;

internal static class Presets
{
    internal static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static double Number(this JsonNode? node, string key, double fallback, double min, double max)
        => Math.Clamp(node?[key]?.GetValue<double>() ?? fallback, min, max);
    private static string Str(this JsonNode? node, string key, string fallback)
        => node?[key]?.GetValue<string>() ?? fallback;

    public static LogoProject Apply(JsonObject preset, LogoProject current, LogoRenderer renderer)
    {
        if (preset["schemaVersion"]?.GetValue<int>() != 1 || string.IsNullOrWhiteSpace(preset["name"]?.GetValue<string>()))
            throw new InvalidDataException("프리셋 이름 또는 버전을 확인하세요.");
        var result = JsonSerializer.Deserialize<LogoProject>(JsonSerializer.Serialize(current))!;
        result.Image.RuntimeBytes = current.Image.RuntimeBytes;
        result.Image.RuntimeSourcePath = current.Image.RuntimeSourcePath;
        var c = result.Canvas; var t = result.Text; var im = result.Image;
        if (preset["canvas"] is JsonObject canvas)
        {
            c.Width = (int)canvas.Number("width", c.Width, 1, 8192);
            c.Height = (int)canvas.Number("height", c.Height, 1, 8192);
            if (canvas["background"] is JsonValue color)
            {
                result.Background.Color1 = color.GetValue<string>();
                result.Background.Mode = BackgroundMode.Solid;
            }
            if (canvas["backgroundSettings"] is JsonObject bg) result.Background = bg.Deserialize<BackgroundSettings>()!;
        }
        if (preset["logo"] is JsonObject logo)
        {
            if (logo.Str("mediaType", "") != "image/png") throw new InvalidDataException("고정 로고는 PNG 형식이어야 합니다.");
            var bytes = Convert.FromBase64String(logo.Str("base64", ""));
            LogoPixels.Decode(bytes);
            im.RuntimeBytes = bytes; im.RuntimeSourcePath = null; im.SourceFileName = "프리셋 로고.png";
        }
        if (preset["image"] is JsonObject image)
        {
            im.Removal = image.Str("removal", im.Removal);
            im.Trim = image["trim"]?.GetValue<bool>() ?? im.Trim;
            im.PreserveAspectRatio = image["preserveAspectRatio"]?.GetValue<bool>() ?? im.PreserveAspectRatio;
        }
        if (preset["text"] is JsonObject text)
        {
            t.FontFamily = text.Str("fontFamily", t.FontFamily);
            t.LineGap = text.Number("lineGap", t.LineGap, 0, 512);
            t.MinimumSize = text.Number("minimumFontSize", t.MinimumSize, 1, 2048);
            t.UseInkBounds = text["useInkBounds"]?.GetValue<bool>() ?? false;
            t.AutoShrink = text["autoShrink"]?.GetValue<bool>() ?? t.AutoShrink;
            t.Spacing = text.Number("spacing", t.Spacing, -200, 1000);
            if (text.ContainsKey("maxWidth")) t.MaxWidth = text["maxWidth"]?.GetValue<double>();
            var first = text["firstLine"]; var second = text["secondLine"];
            t.Size = first.Number("fontSize", t.Size, 0.1, 2048); t.Color = first.Str("color", t.Color);
            t.SecondSize = second.Number("fontSize", t.SecondSize, 1, 2048); t.SecondColor = second.Str("color", t.SecondColor);
            t.Weight = ReadWeight(first, t.Weight); t.SecondWeight = ReadWeight(second, t.SecondWeight);
        }
        if (preset["layout"] is JsonObject layout)
        {
            c.Padding = (int)layout.Number("padding", c.Padding, 0, (Math.Min(c.Width, c.Height) - 1) / 2);
            result.LogoGap = layout.Number("gap", result.LogoGap, 0, 8192);
            var bitmap = renderer.ImageSource(im);
            if (bitmap != null && layout["logoSize"] != null)
            {
                double edge = layout.Number("logoSize", 42, 1, 8192);
                im.ScaleXPercent = im.ScaleYPercent = 100 * edge / Math.Max(bitmap.PixelWidth, bitmap.PixelHeight);
            }
            if (layout.Str("logoPosition", "") == "left") Arrange(result, renderer);
            im.CenterX = layout.Number("imageX", im.CenterX, 0, c.Width); im.CenterY = layout.Number("imageY", im.CenterY, 0, c.Height);
            if (bitmap != null && layout["imageWidth"] != null)
            {
                im.ScaleXPercent = 100 * layout.Number("imageWidth", 1, 1, 8192) / bitmap.PixelWidth;
                im.ScaleYPercent = 100 * layout.Number("imageHeight", 1, 1, 8192) / bitmap.PixelHeight;
                if (im.PreserveAspectRatio) im.ScaleXPercent = im.ScaleYPercent = Math.Min(im.ScaleXPercent, im.ScaleYPercent);
            }
            t.CenterX = layout.Number("textX", t.CenterX, 0, c.Width); t.CenterY = layout.Number("textY", t.CenterY, 0, c.Height);
        }
        c.Padding = Math.Clamp(c.Padding, 0, (Math.Min(c.Width, c.Height) - 1) / 2);
        result.ExportScale = preset["output"].Number("scalePercent", result.ExportScale, 1, 800);
        return result;
    }
    private static string ReadWeight(JsonNode? row, string current)
    {
        if (row?["fontWeight"] is not JsonValue value) return current;
        return value.GetValue<int>() switch { >= 700 => "Bold", >= 600 => "SemiBold", >= 500 => "Medium", _ => "Normal" };
    }
    public static void Arrange(LogoProject p, LogoRenderer renderer)
    {
        var bounds = renderer.GetImageBounds(p);
        var width = bounds.IsEmpty ? 0 : bounds.Width;
        p.Image.CenterX = p.Canvas.Padding + width / 2; p.Image.CenterY = p.Canvas.Height / 2.0;
        var start = p.Canvas.Padding + width + (width > 0 ? p.LogoGap : 0);
        p.Text.MaxWidth = Math.Max(1, p.Canvas.Width - p.Canvas.Padding - start);
        var text = renderer.GetTextBounds(p);
        p.Text.CenterX = start + (text.IsEmpty ? p.Text.MaxWidth.Value : text.Width) / 2;
        p.Text.CenterY = p.Canvas.Height / 2.0;
    }
    public static JsonObject Capture(string name, LogoProject p, LogoRenderer renderer, bool includeLogo)
    {
        var t = p.Text; var im = p.Image; var bounds = renderer.GetImageBounds(p);
        int Weight(string w) => w switch { "Bold" => 700, "SemiBold" => 600, "Medium" => 500, _ => 400 };
        var preset = JsonSerializer.SerializeToNode(new
        {
            schemaVersion = 1,
            name,
            canvas = new { width = p.Canvas.Width, height = p.Canvas.Height, backgroundSettings = p.Background },
            layout = new
            {
                padding = p.Canvas.Padding,
                gap = p.LogoGap,
                imageX = im.CenterX,
                imageY = im.CenterY,
                imageWidth = bounds.IsEmpty ? (double?)null : bounds.Width,
                imageHeight = bounds.IsEmpty ? (double?)null : bounds.Height,
                textX = t.CenterX,
                textY = t.CenterY
            },
            image = new { removal = im.Removal, trim = im.Trim, preserveAspectRatio = im.PreserveAspectRatio },
            text = new
            {
                fontFamily = t.FontFamily,
                spacing = t.Spacing,
                maxWidth = t.MaxWidth,
                useInkBounds = t.UseInkBounds,
                autoShrink = t.AutoShrink,
                minimumFontSize = t.MinimumSize,
                lineGap = t.LineGap,
                firstLine = new { fontSize = t.Size, color = t.Color, fontWeight = Weight(t.Weight) },
                secondLine = new { fontSize = t.SecondSize, color = t.SecondColor, fontWeight = Weight(t.SecondWeight) }
            },
            output = new { format = "png", scalePercent = p.ExportScale }
        })!.AsObject();
        if (includeLogo && im.RuntimeBytes != null) preset["logo"] = new JsonObject
        {
            ["mediaType"] = "image/png",
            ["base64"] = Convert.ToBase64String(LogoPixels.Png(LogoPixels.Decode(im.RuntimeBytes)))
        };
        return preset;
    }
}
