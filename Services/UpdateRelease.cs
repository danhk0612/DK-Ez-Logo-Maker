using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace DKEzLogoMaker.Services;

internal sealed record UpdateRelease(string Tag, Version Version)
{
    internal const string Repository = "danhk0612/DK-Ez-Logo-Maker";
    internal const string InstallerName = "DK-Ez-Logo-Maker-win-x64.msi";
    private string Asset(string name) => $"https://github.com/{Repository}/releases/download/{Tag}/{name}";

    public static async Task<UpdateRelease?> Find(HttpClient http, Version installed, string? skipped, CancellationToken token)
    {
        using var response = await http.GetAsync($"https://api.github.com/repos/{Repository}/releases/latest", token);
        response.EnsureSuccessStatusCode();
        using var json = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync(token));
        var release = json.RootElement;
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) return null;
        var tag = release.GetProperty("tag_name").GetString();
        if (tag == null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var version)
            || tag != "v" + version || version.Build < 0 || version.Revision >= 0 || version <= installed || tag == skipped) return null;
        return new UpdateRelease(tag, version);
    }

    public async Task<string> Download(HttpClient http, CancellationToken token)
    {
        var manifest = await http.GetByteArrayAsync(Asset("update.json"), token);
        var signature = await http.GetByteArrayAsync(Asset("update.sig"), token);
        var assembly = typeof(UpdateRelease).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(n => n.EndsWith("release-public.pem")))!;
        using var reader = new StreamReader(stream);
        using var rsa = RSA.Create(); rsa.ImportFromPem(reader.ReadToEnd());
        if (!rsa.VerifyData(manifest, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss))
            throw new InvalidDataException("공식 배포 키로 서명을 확인할 수 없습니다.");
        using var json = JsonDocument.Parse(manifest);
        var data = json.RootElement;
        if (data.GetProperty("version").GetString() != Version.ToString() || data.GetProperty("file").GetString() != InstallerName)
            throw new InvalidDataException("설치 파일의 버전 또는 이름이 배포 정보와 다릅니다.");
        var folder = Path.Combine(Path.GetTempPath(), "DK-Ez-Logo-Maker", Tag);
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".msi");
        try
        {
            using var response = await http.GetAsync(Asset(InstallerName), HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 81920, true);
            await response.Content.CopyToAsync(file, token);
            file.Position = 0;
            var digest = await SHA256.HashDataAsync(file, token);
            if (!CryptographicOperations.FixedTimeEquals(digest, Convert.FromHexString(data.GetProperty("sha256").GetString()!)))
                throw new InvalidDataException("설치 파일이 서명된 배포 정보와 일치하지 않습니다.");
            return path;
        }
        catch { File.Delete(path); throw; }
    }
    internal static void Install(string msi)
    {
        var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "msiexec.exe")) { UseShellExecute = false };
        foreach (var arg in new[] { "/i", msi, "/passive", "/norestart", "DKRELAUNCH=1" }) info.ArgumentList.Add(arg);
        Process.Start(info)?.Dispose();
    }
}
