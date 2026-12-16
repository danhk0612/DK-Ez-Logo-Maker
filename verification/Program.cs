using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DKEzLogoMaker;
using DKEzLogoMaker.Models;
using DKEzLogoMaker.Services;

internal static class Program
{
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
        Console.WriteLine("PASS " + label);
    }

    [STAThread]
    public static void Main(string[] args)
    {
        var app = new App();
        app.InitializeComponent();
        var editor = new MainWindow();
        Check(editor.FindName("PreviewCanvas") != null && editor.FindName("SecondLineBox") != null, "single editor window loads");
        var renderer = new LogoRenderer();
        var project = LogoProject.CreateDefault();
        var folder = Directory.CreateTempSubdirectory("dk-logo-verify-").FullName;
        try
        {
            var pixels = Enumerable.Repeat((byte)255, 7 * 7 * 4).ToArray();
            for (int y = 1; y <= 5; y++)
                for (int x = 1; x <= 5; x++)
                {
                    if (x != 1 && x != 5 && y != 1 && y != 5) continue;
                    int n = (y * 7 + x) * 4;
                    pixels[n] = pixels[n + 1] = pixels[n + 2] = 0;
                }
            var ring = LogoPixels.Png(BitmapSource.Create(7, 7, 96, 96, PixelFormats.Bgra32, null, pixels, 28));
            byte Alpha(BitmapSource image, int x, int y)
            {
                byte[] data = new byte[4]; image.CopyPixels(new Int32Rect(x, y, 1, 1), data, 4, 0); return data[3];
            }
            var connected = LogoPixels.Prepare(ring, "Connected", false);
            Check(Alpha(connected, 0, 0) == 0 && Alpha(connected, 3, 3) == 255, "connected background preserves O counter");
            var global = LogoPixels.Prepare(ring, "Global", true);
            Check(global.PixelWidth == 5 && Alpha(global, 2, 2) == 0, "global removal and margin trim");

            var fit = LogoProject.CreateDefault();
            fit.Canvas.Padding = 5;
            fit.Image.RuntimeBytes = ring;
            fit.Image.PreserveAspectRatio = false;
            fit.Image.ScaleYPercent = 20;
            Check(renderer.Fit(fit, FitTarget.Image) == null && fit.Image.PreserveAspectRatio
                && Math.Abs(renderer.GetImageBounds(fit).Height - 50) < 0.001
                && fit.Image.CenterX == 100 && fit.Image.CenterY == 30, "image fits padding and restores aspect");
            fit.Canvas.Padding = 2;
            Check(renderer.Fit(fit, FitTarget.Image) == null && renderer.GetImageBounds(fit).Height > 55.99, "grow after reducing padding");
            fit.Canvas.Padding = 5;
            fit.Text.Value = "DK";
            fit.Text.MaxWidth = 10;
            Check(renderer.Fit(fit, FitTarget.Text) == null && fit.Text.MaxWidth == null
                && renderer.GetTextBounds(fit).Height > 49.9 && fit.Text.Size > 18, "single line ink fills height");
            fit.Text.Value = "모아 센터";
            fit.Text.SecondLine = "Hello";
            fit.Text.Size = 18;
            fit.Text.SecondSize = 12;
            fit.Text.Spacing = 1;
            fit.LogoGap = 10;
            Check(renderer.Fit(fit, FitTarget.Pair) == null, "fit pair");
            var left = renderer.GetImageBounds(fit);
            var right = renderer.GetTextBounds(fit);
            Check(left.Left >= 4.999 && right.Right <= 195.001 && right.Top >= 4.999
                && Math.Abs(right.Left - left.Right - 10) < 0.001
                && Math.Abs(fit.Text.Size / fit.Text.SecondSize - 1.5) < 0.003
                && fit.Text.Spacing == 1 && fit.Text.LineGap == 2, "pair margins, gap and two-line ratio");
            var fitPath = Path.Combine(folder, "fit.logoproject");
            new ProjectService().Save(fitPath, fit);
            var restored = new ProjectService().Load(fitPath);
            Check(restored.Text.UseInkBounds && renderer.GetTextBounds(restored) == right, "fit survives save and load");
            fit.LogoGap = 200;
            Check(renderer.Fit(fit, FitTarget.Pair) != null, "reject impossible pair gap");

            project.Canvas.Width = 140;
            project.Image.RuntimeBytes = ring;
            project.Text.Value = "모아 문화센터"; project.Text.SecondLine = "방문 안내";
            var sample = Application.GetResourceStream(new Uri("/DK Ez Logo Maker;component/Assets/모아 안내판.logopreset.json", UriKind.Relative));
            using var stream = sample.Stream;
            var preset = JsonNode.Parse(stream)!.AsObject();
            var result = Presets.Apply(preset, project, renderer);
            Check(project.Canvas.Width == 140 && result.Canvas.Width == 200 && result.Image.RuntimeBytes != ring, "preview does not modify original");
            Check(result.Text.Value == project.Text.Value && result.Text.SecondLine == project.Text.SecondLine, "preset preserves live text");
            Check(Math.Abs(renderer.GetImageBounds(result).Left - 8) < 0.01 && renderer.GetImageBounds(result).Width == 42, "portable fixed logo and margin");
            result.Text.CenterY += 3;
            var saved = Presets.Capture("공유", result, renderer, false);
            var imported = Presets.Apply(saved, project, renderer);
            Check(imported.Image.RuntimeBytes == ring && imported.Text.CenterY == result.Text.CenterY, "settings-only preset keeps user logo and manual position");
            result.Text.Value = new string('한', 50);
            Check(renderer.OverflowMessage(result)?.Contains("첫째 줄") == true, "minimum-size overflow names the affected line");
            result.Text.Value = project.Text.Value;
            string path = Path.Combine(folder, "roundtrip.logoproject");
            new ProjectService().Save(path, result);
            var loaded = new ProjectService().Load(path);
            Check(result.Image.RuntimeBytes!.SequenceEqual(loaded.Image.RuntimeBytes!) && result.Text.CenterY == loaded.Text.CenterY, "portable project roundtrip");
            foreach (int width in new[] { 140, 200 })
            {
                loaded.Canvas.Width = width;
                var png = Path.Combine(folder, $"{width}.png");
                renderer.SavePng(png, loaded);
                var actual = LogoPixels.Decode(File.ReadAllBytes(png));
                Check(actual.PixelWidth == width && actual.PixelHeight == 60, "PNG " + width + "x60");
                Check(LogoPixels.Png(renderer.Render(loaded)).SequenceEqual(File.ReadAllBytes(png)), "preview and PNG share rendering");
            }
            Check(Alpha(renderer.Render(LogoProject.CreateDefault()), 0, 0) == 0, "empty canvas is transparent");
            VerifyUpdates(args.Length == 0 ? null : args[0]).GetAwaiter().GetResult();
        }
        finally { Directory.Delete(folder, true); }
    }

    private static async Task VerifyUpdates(string? releaseFolder)
    {
        using var handler = new ReleaseFixture(releaseFolder);
        using var http = new HttpClient(handler);
        var installed = new Version(1, 9, 8);
        handler.Tag = "v1.9.9";
        Check(await UpdateRelease.Find(http, installed, null, default) != null, "new release is available");
        Check(await UpdateRelease.Find(http, installed, handler.Tag, default) == null, "skip survives another check");
        var version = typeof(LogoProject).Assembly.GetName().Version!;
        var current = new Version(version.Major, version.Minor, version.Build);
        handler.Tag = $"v{current}";
        var next = await UpdateRelease.Find(http, installed, "v1.9.9", default);
        Check(next != null, "later version after skip");
        Check(await UpdateRelease.Find(http, current, null, default) == null, "current version is silent");
        if (releaseFolder == null) return;
        var msi = await next!.Download(http, default);
        Check(File.Exists(msi), "download and verify official signed MSI");
        File.Delete(msi);
        foreach (string name in new[] { "update.sig", UpdateRelease.InstallerName })
        {
            handler.Corrupt = name;
            try { await next.Download(http, default); throw new Exception("accepted corrupt " + name); }
            catch (InvalidDataException) { Console.WriteLine("PASS rejected corrupt " + name); }
        }
    }
    private sealed class ReleaseFixture(string? folder) : HttpMessageHandler
    {
        public string Tag = ""; public string? Corrupt;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/latest")) response.Content = new StringContent(new JsonObject
            {
                ["tag_name"] = Tag,
                ["draft"] = false,
                ["prerelease"] = false
            }.ToJsonString());
            else
            {
                string name = Path.GetFileName(path);
                if (name == Corrupt) response.Content = new ByteArrayContent([0, 1, 2]);
                else response.Content = new StreamContent(File.OpenRead(Path.Combine(folder!, name)));
            }
            return Task.FromResult(response);
        }
    }
}
