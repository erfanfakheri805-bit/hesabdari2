using System;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using AccountingERP.Shared.Performance;

namespace AccountingERP.Presentation.Wpf.Services;

public sealed class AppSettings
{
    public bool DisplayInToman { get; set; }

    /// <summary>Auto, Low, Normal or High.</summary>
    public string Performance { get; set; } = "Auto";
}

/// <summary>Per-user settings in a small JSON file next to the data. A broken file simply falls back to the defaults.</summary>
public sealed class SettingsStore
{
    private readonly string _path;

    public SettingsStore(string path)
    {
        _path = path;
    }

    public AppSettings Current { get; private set; } = new();

    public void Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new AppSettings();
            }
        }
        catch (Exception exception)
        {
            AppLog.Warning("settings", "The settings file could not be read; defaults are used. " + exception.GetType().Name);
            Current = new AppSettings();
        }
    }

    public void Save()
    {
        try
        {
            File.WriteAllText(_path, JsonSerializer.Serialize(Current));
        }
        catch (Exception exception)
        {
            AppLog.Error("settings", "The settings could not be saved.", exception);
        }
    }
}

/// <summary>What the application learned about this computer and how it tuned itself.</summary>
public sealed record PerformanceInfo(
    PerformanceProfile Profile,
    bool UsesSoftwareRendering,
    long TotalMemoryBytes,
    int ProcessorCount,
    bool IsAutomatic)
{
    public string Describe()
    {
        var tier = Profile.Tier switch
        {
            PerformanceTier.Low => "سبک",
            PerformanceTier.High => "قدرتمند",
            _ => "معمولی"
        };
        var mode = IsAutomatic ? "خودکار" : "دستی";
        var gibibytes = Math.Round(TotalMemoryBytes / 1073741824m, 1);
        return "حالت عملکرد: " + tier + " (" + mode + ") — " + UiText.Number(ProcessorCount) + " هسته، "
            + AccountingERP.Shared.Persian.PersianText.ToPersianDigits(gibibytes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture))
            + " گیگابایت حافظه";
    }
}

public static class SystemProbe
{
    /// <summary>
    /// Measures memory and processor count (and whether a graphics card or a remote session is in use)
    /// and picks the profile; a manual choice from the settings overrides the detected tier.
    /// </summary>
    public static PerformanceInfo Detect(string setting)
    {
        var memory = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
        var cores = Environment.ProcessorCount;
        var manual = ParseTier(setting);
        var tier = manual ?? PerformanceProfile.Detect(memory, cores);
        var software = SystemParameters.IsRemoteSession || (RenderCapability.Tier >> 16) == 0;
        return new PerformanceInfo(PerformanceProfile.For(tier), software, memory, cores, manual is null);
    }

    public static PerformanceTier? ParseTier(string? setting) => setting switch
    {
        "Low" => PerformanceTier.Low,
        "Normal" => PerformanceTier.Normal,
        "High" => PerformanceTier.High,
        _ => null
    };
}
