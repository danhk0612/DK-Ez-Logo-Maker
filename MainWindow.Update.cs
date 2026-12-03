using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Windows;
using DKEzLogoMaker.Services;

namespace DKEzLogoMaker;

public partial class MainWindow
{
    private static readonly HttpClient Updates = new() { Timeout = TimeSpan.FromMinutes(3), DefaultRequestHeaders = { UserAgent = { new("DK-Ez-Logo-Maker", "2.0") } } };
    private readonly CancellationTokenSource _updateLifetime = new();
    private UpdateRelease? _available;
    private bool _updateClosing;

    private async void CheckForUpdate(object? sender, EventArgs e)
    {
        ContentRendered -= CheckForUpdate;
        Closed += (_, _) => _updateLifetime.Cancel();
        try
        {
            var current = typeof(MainWindow).Assembly.GetName().Version!;
            _available = await UpdateRelease.Find(Updates, new Version(current.Major, current.Minor, current.Build), _settings.SkippedVersion, _updateLifetime.Token);
            if (_available == null || _updateLifetime.IsCancellationRequested) return;
            UpdateLabel.Text = $"새 버전 {_available.Version}";
            UpdateBar.Visibility = Visibility.Visible;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or System.Text.Json.JsonException
            or InvalidOperationException or System.Collections.Generic.KeyNotFoundException)
        { }
    }

    private void SkipUpdate(object sender, RoutedEventArgs e)
    {
        _settings.SkippedVersion = _available?.Tag;
        SaveAppSettings();
        UpdateBar.Visibility = Visibility.Collapsed;
    }
    private async void RunUpdate(object sender, RoutedEventArgs e)
    {
        if (_available == null || !UpdateBar.IsEnabled) return;
        UpdateBar.IsEnabled = false;
        UpdateLabel.Text = "설치 파일 받는 중…";
        try
        {
            var path = await _available.Download(Updates, _updateLifetime.Token);
            if (_updateLifetime.IsCancellationRequested) return;
            if (_isDirty)
            {
                var result = MessageBox.Show(this, "편집한 내용을 저장하고 업데이트할까요? 나중에 설치하려면 취소를 선택하세요.", "업데이트", MessageBoxButton.OKCancel);
                if (result != MessageBoxResult.OK || !SaveProject(false)) { File.Delete(path); return; }
            }
            SaveAppSettings();
            UpdateRelease.Install(path);
            _updateClosing = true;
            Close();
        }
        catch (OperationCanceledException) when (_updateLifetime.IsCancellationRequested) { }
        catch (Exception ex) { ShowProblem("업데이트 설치", ex); }
        finally { UpdateLabel.Text = $"새 버전 {_available.Version}"; UpdateBar.IsEnabled = true; }
    }
}
