namespace DKEzLogoMaker.Models;

public sealed class AppSettings
{
    public string? SkippedVersion { get; set; }
    public double WindowLeft { get; set; } = double.NaN;
    public double WindowTop { get; set; } = double.NaN;
    public double WindowWidth { get; set; } = 1180;
    public double WindowHeight { get; set; } = 760;
    public double PreviewZoom { get; set; } = 2.0;
    public string? LastProjectDirectory { get; set; }
    public string? LastExportDirectory { get; set; }
    public string? LastImageDirectory { get; set; }
    public string LastExportScalingMode { get; set; } = "HighQuality";
}
