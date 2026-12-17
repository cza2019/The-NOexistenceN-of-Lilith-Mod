using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;

namespace LilithMod;

internal interface ISettingsLauncher
{
    bool Open(out string error);
}

internal static class SettingsLauncher
{
    public static ISettingsLauncher Create()
    {
        return Environment.OSVersion.Platform == PlatformID.Win32NT
            ? new WindowsSettingsLauncher()
            : new UnsupportedSettingsLauncher();
    }

    private sealed class UnsupportedSettingsLauncher : ISettingsLauncher
    {
        public bool Open(out string error)
        {
            error = ModLocalization.T("settings.unavailable_platform");
            return false;
        }
    }
}

internal sealed class WindowsSettingsLauncher : ISettingsLauncher
{
    public bool Open(out string error)
    {
        string pluginRoot = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? string.Empty;
        string script = Path.Combine(pluginRoot, "companion", "configure.ps1");
        if (!File.Exists(script))
        {
            error = ModLocalization.T("settings.script_missing", script);
            return false;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "powershell.exe",
                WorkingDirectory = Path.GetDirectoryName(script) ?? pluginRoot,
                UseShellExecute = false,
                CreateNoWindow = true,
                Arguments = $"-NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass -File \"{script}\""
            });
            error = string.Empty;
            return true;
        }
        catch (Exception exception)
        {
            error = ModLocalization.T("settings.open_failed", exception.GetType().Name, exception.Message);
            return false;
        }
    }
}
