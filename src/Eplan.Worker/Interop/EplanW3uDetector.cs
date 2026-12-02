using System;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using Eplan.Contracts;

namespace Eplan.Worker.Interop;

/// <summary>
/// Discovers installed EPLAN Platform / Electric P8 (2022 - 2026+) W3u.exe CLI executable
/// without requiring EADN-signed API DLLs.
/// </summary>
public sealed class EplanW3uDetector
{
    public bool IsAvailable { get; private set; }
    public string? DetectedVersion { get; private set; }
    public string? W3uExecutablePath { get; private set; }
    public bool SupportsDotNet8Scripting { get; private set; }

    public void Initialize(string? w3uOverride = null)
    {
        var envW3u = Environment.GetEnvironmentVariable("EPLAN_W3U_PATH");
        if (!string.IsNullOrWhiteSpace(envW3u)) w3uOverride = envW3u;

        if (!string.IsNullOrWhiteSpace(w3uOverride) && File.Exists(w3uOverride))
        {
            W3uExecutablePath = Path.GetFullPath(w3uOverride);
            DetectedVersion = GuessVersionFromPath(W3uExecutablePath);
            IsAvailable = true;
            SupportsDotNet8Scripting = DetectedVersion.StartsWith("2026", StringComparison.Ordinal);
            return;
        }

        string[] programRoots =
        {
            @"C:\Program Files\EPLAN\Platform",
            @"C:\Program Files\EPLAN\Electric P8",
            @"D:\Program Files\EPLAN\Platform",
            @"D:\Program Files\EPLAN\Electric P8"
        };

        foreach (var root in programRoots)
        {
            if (!Directory.Exists(root)) continue;
            var versionDirs = Directory.GetDirectories(root)
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase);
            foreach (var vDir in versionDirs)
            {
                var candidate = Path.Combine(vDir, "Bin", "W3u.exe");
                if (File.Exists(candidate))
                {
                    W3uExecutablePath = candidate;
                    DetectedVersion = Path.GetFileName(vDir);
                    IsAvailable = true;
                    SupportsDotNet8Scripting = DetectedVersion.StartsWith("2026", StringComparison.Ordinal);
                    return;
                }
            }
        }

        // Fallback: Registry HKLM\SOFTWARE\EPLAN\EPLAN W3
        try
        {
            using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                .OpenSubKey(@"SOFTWARE\EPLAN\EPLAN W3");
            if (key != null)
            {
                foreach (var subName in key.GetSubKeyNames().OrderByDescending(x => x))
                {
                    using var sub = key.OpenSubKey(subName);
                    var binPath = sub?.GetValue("BinPath")?.ToString();
                    if (!string.IsNullOrWhiteSpace(binPath))
                    {
                        var candidate = Path.Combine(binPath!, "W3u.exe");
                        if (File.Exists(candidate))
                        {
                            W3uExecutablePath = candidate;
                            DetectedVersion = subName;
                            IsAvailable = true;
                            SupportsDotNet8Scripting = subName.StartsWith("2026", StringComparison.Ordinal);
                            return;
                        }
                    }
                }
            }
        }
        catch
        {
        }

        IsAvailable = false;
    }

    public EplanHealthStatus BuildHealthStatus(string macroDir)
    {
        int macroCount = Directory.Exists(macroDir)
            ? Directory.GetFiles(macroDir, "*.*", SearchOption.AllDirectories)
                .Count(f => f.EndsWith(".ema", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".emp", StringComparison.OrdinalIgnoreCase))
            : 0;

        return new EplanHealthStatus
        {
            W3uCliAvailable = IsAvailable,
            DetectedEplanVersion = DetectedVersion,
            W3uExecutablePath = W3uExecutablePath,
            SupportsDotNet8Scripting = SupportsDotNet8Scripting,
            MacroLibraryDirectory = Path.GetFullPath(macroDir),
            InstalledMacroCount = macroCount,
            ServerTimeUtc = DateTime.UtcNow.ToString("O"),
            ModeDescription = IsAvailable
                ? $"EPLAN Platform {DetectedVersion} Headless W3u Ready ({(SupportsDotNet8Scripting ? ".NET 8 C# 13 Scripting" : ".NET 4.8 Scripting")}, Zero EADN Signing Required)"
                : "Offline IEC Load Calculator, C# Script Generator & TIA V21.1 AutomationML Bridge Mode (W3u.exe not detected on this host)"
        };
    }

    private static string GuessVersionFromPath(string path)
    {
        var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var match = parts.FirstOrDefault(p => p.StartsWith("202", StringComparison.Ordinal));
        return match ?? "Custom";
    }
}
