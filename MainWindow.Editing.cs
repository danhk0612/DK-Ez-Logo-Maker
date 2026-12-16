using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DKEzLogoMaker.Models;
using DKEzLogoMaker.Services;
using Microsoft.Win32;

namespace DKEzLogoMaker;

public partial class MainWindow
{
    private void SetDocument(LogoProject document)
    {
        _project = document;
        ApplyProjectToUi(document);
        MarkInteractiveChange();
    }

    private void ChooseSize(object sender, RoutedEventArgs e)
    {
        var p = ReadProjectFromUi();
        p.Canvas.Width = int.Parse((string)((Button)sender).Tag); p.Canvas.Height = 60;
        SetDocument(p);
    }
    private void ArrangePair(object sender, RoutedEventArgs e)
    {
        var p = ReadProjectFromUi();
        Presets.Arrange(p, _renderer);
        SetDocument(p);
    }

    private void FitContent(object sender, RoutedEventArgs e)
    {
        var project = ReadProjectFromUi(false);
        var target = Enum.Parse<FitTarget>((string)((Button)sender).Tag);
        var error = _renderer.Fit(project, target);
        if (error != null)
        {
            MessageBox.Show(this, error, "여백에 맞춤", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _selectedElement = target == FitTarget.Image ? SelectedElement.Image : SelectedElement.Text;
        SetDocument(project);
    }

    private void SetImage(byte[] bytes, string name, string? path = null)
    {
        var project = ReadProjectFromUi();
        var area = _renderer.GetImageBounds(project);
        var image = project.Image;
        var source = LogoPixels.Prepare(bytes, image.Removal, image.Trim);
        var maxWidth = area.IsEmpty ? project.Canvas.Width - 2 * project.Canvas.Padding : area.Width;
        var maxHeight = area.IsEmpty ? project.Canvas.Height - 2 * project.Canvas.Padding : area.Height;
        image.ScaleXPercent = image.ScaleYPercent = 100 * Math.Min(maxWidth / source.PixelWidth, maxHeight / source.PixelHeight);
        image.RuntimeBytes = bytes; image.SourceFileName = name; image.RuntimeSourcePath = path;
        image.EmbeddedAssetName = null;
        if (area.IsEmpty) { image.CenterX = project.Canvas.Width / 2.0; image.CenterY = project.Canvas.Height / 2.0; }
        _selectedElement = SelectedElement.Image;
        SetDocument(project);
    }
    private void LoadImageFile(string path)
    {
        if (new FileInfo(path).Length > 256L * 1024 * 1024) throw new InvalidDataException("이미지 파일이 256MB를 초과합니다.");
        SetImage(File.ReadAllBytes(path), Path.GetFileName(path), path);
        _settings.LastImageDirectory = Path.GetDirectoryName(path);
    }
    private void ImageDropped(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
        try { LoadImageFile(files[0]); }
        catch (Exception ex) { ShowProblem("이미지 열기", ex); }
    }
    private void PasteImage(object? sender, RoutedEventArgs e)
    {
        try
        {
            var data = Clipboard.GetDataObject();
            if (data?.GetData("PNG") is Stream stream)
            {
                if (stream.CanSeek) stream.Position = 0;
                using var copy = new MemoryStream(); stream.CopyTo(copy);
                SetImage(copy.ToArray(), "클립보드.png");
            }
            else if (Clipboard.GetImage() is BitmapSource bitmap) SetImage(LogoPixels.Png(bitmap), "클립보드.png");
            else if (Clipboard.GetFileDropList() is { Count: > 0 } files) LoadImageFile(files[0]!);
            else StatusText.Text = "클립보드에 이미지가 없습니다.";
        }
        catch (Exception ex) { ShowProblem("붙여넣기", ex); }
    }
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && Keyboard.FocusedElement is not TextBox)
        {
            PasteImage(this, e); e.Handled = true;
        }
        base.OnPreviewKeyDown(e);
    }
    private void ShowProblem(string title, Exception error) =>
        MessageBox.Show(this, error.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);

    private string LibraryPath => Path.Combine(_settingsService.SettingsDirectory, "Presets");

    private void PresetMenu_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = (Button)sender, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        void Item(string label, Action action)
        {
            var item = new MenuItem { Header = label };
            item.Click += (_, _) => { try { action(); } catch (Exception ex) { ShowProblem("프리셋", ex); } };
            menu.Items.Add(item);
        }
        Item("모아 안내판 · 가로 2줄", () =>
        {
            var resource = Application.GetResourceStream(new Uri("/DK Ez Logo Maker;component/Assets/모아 안내판.logopreset.json", UriKind.Relative));
            using var stream = resource.Stream;
            PreviewPreset(JsonNode.Parse(stream)!.AsObject(), false);
        });
        if (Directory.Exists(LibraryPath))
        {
            foreach (var path in Directory.GetFiles(LibraryPath, "*.logopreset.json").Order())
            {
                try
                {
                    var saved = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
                    Item(saved["name"]!.GetValue<string>(), () => PreviewPreset(saved, false));
                }
                catch (Exception ex) when (ex is IOException or System.Text.Json.JsonException or InvalidOperationException or NullReferenceException) { }
            }
        }
        menu.Items.Add(new Separator());
        Item("파일에서 가져오기…", () =>
        {
            var dialog = new OpenFileDialog { Filter = "공유 프리셋|*.logopreset.json" };
            if (dialog.ShowDialog(this) == true) PreviewPreset(JsonNode.Parse(File.ReadAllText(dialog.FileName))!.AsObject(), true);
        });
        Item("현재 설정 내보내기…", ExportPreset);
        menu.IsOpen = true;
    }
    private void ExportPreset()
    {
        var dialog = new SaveFileDialog { Filter = "공유 프리셋|*.logopreset.json", DefaultExt = ".logopreset.json", FileName = "내 프리셋.logopreset.json" };
        if (dialog.ShowDialog(this) != true) return;
        bool include = false;
        if (_project.Image.RuntimeBytes != null)
        {
            var choice = MessageBox.Show(this, "현재 로고 이미지도 프리셋에 포함할까요?", "고정 로고", MessageBoxButton.YesNoCancel);
            if (choice == MessageBoxResult.Cancel) return;
            include = choice == MessageBoxResult.Yes;
        }
        var name = Path.GetFileName(dialog.FileName);
        if (name.EndsWith(".logopreset.json", StringComparison.OrdinalIgnoreCase)) name = name[..^".logopreset.json".Length];
        var preset = Presets.Capture(name, ReadProjectFromUi(), _renderer, include);
        WritePreset(dialog.FileName, preset);
        StorePreset(preset);
        StatusText.Text = "프리셋을 내보냈습니다.";
    }
    private static void WritePreset(string path, JsonObject preset)
    {
        var temp = Path.Combine(Path.GetDirectoryName(path)!, Path.GetRandomFileName());
        try { File.WriteAllText(temp, preset.ToJsonString(Presets.Json)); File.Move(temp, path, true); }
        finally { File.Delete(temp); }
    }
    private bool StorePreset(JsonObject preset)
    {
        Directory.CreateDirectory(LibraryPath);
        string PathFor(string label) => Path.Combine(LibraryPath, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(label))) + ".logopreset.json");
        string name = preset["name"]!.GetValue<string>(), path = PathFor(name);
        if (File.Exists(path))
        {
            var answer = MessageBox.Show(this, "같은 이름의 프리셋이 있습니다. 바꾸려면 예, 복사본으로 추가하려면 아니요를 선택하세요.", "프리셋 보관함", MessageBoxButton.YesNoCancel);
            if (answer == MessageBoxResult.Cancel) return false;
            if (answer == MessageBoxResult.No)
            {
                int i = 2; string copy;
                do { copy = $"{name} ({i++})"; path = PathFor(copy); } while (File.Exists(path));
                preset["name"] = copy;
            }
        }
        WritePreset(path, preset);
        return true;
    }
    private void PreviewPreset(JsonObject preset, bool import)
    {
        var p = Presets.Apply(preset, ReadProjectFromUi(), _renderer);
        ConstrainProjectToCanvas(p);
        string? fallback = null;
        if (!Fonts.SystemFontFamilies.Any(font => font.Source.Equals(p.Text.FontFamily, StringComparison.OrdinalIgnoreCase)
            || font.FamilyNames.Values.Any(n => n.Equals(p.Text.FontFamily, StringComparison.OrdinalIgnoreCase))))
        { fallback = $"{p.Text.FontFamily} → Segoe UI"; p.Text.FontFamily = "Segoe UI"; }
        var view = new StackPanel { Margin = new Thickness(20) };
        view.Children.Add(new TextBlock { Text = preset["name"]!.GetValue<string>(), FontSize = 18, FontWeight = FontWeights.SemiBold });
        var labels = new[] { ("canvas", "캔버스"), ("layout", "배치"), ("image", "이미지 처리"), ("text", "글자"), ("logo", "고정 로고"), ("output", "출력") };
        view.Children.Add(new TextBlock { Text = $"{p.Canvas.Width} × {p.Canvas.Height} px  ·  " + string.Join(" · ", labels.Where(x => preset.ContainsKey(x.Item1)).Select(x => x.Item2)), Margin = new Thickness(0, 8, 0, 8) });
        if (fallback != null) view.Children.Add(new TextBlock { Text = "대체 글꼴  " + fallback });
        view.Children.Add(new Image { Source = _renderer.Render(p), Stretch = Stretch.Uniform, Width = 320, Height = 110 });
        var window = new Window { Owner = this, Title = "프리셋 미리보기", Content = view, SizeToContent = SizeToContent.WidthAndHeight, WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.NoResize };
        var apply = new Button { Content = import ? "가져와서 현재 문서에 적용" : "현재 문서에 적용", IsDefault = true, Margin = new Thickness(0, 12, 0, 0) };
        apply.Click += (_, _) => window.DialogResult = true; view.Children.Add(apply);
        if (window.ShowDialog() != true) return;
        if (import && !StorePreset(preset)) return;
        SetDocument(p);
    }
}
