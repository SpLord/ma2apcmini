using System.Runtime.InteropServices;
using System.Security;

namespace Ma2ApcMini.App.Services;

/// <summary>Start with the system: Run key on Windows, LaunchAgent on macOS.</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static bool IsSupported => OperatingSystem.IsWindows() || OperatingSystem.IsMacOS();

    public static void Apply(bool enabled)
    {
        try
        {
            if (OperatingSystem.IsWindows()) ApplyWindows(enabled);
            else if (OperatingSystem.IsMacOS()) ApplyMac(enabled);
        }
        catch (Exception e)
        {
            FileLog.Write("Autostart konnte nicht gesetzt werden: " + e.Message);
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void ApplyWindows(bool enabled)
    {
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKey, writable: true)
            ?? Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.SetValue(AppInfo.Name, $"\"{Environment.ProcessPath}\" --minimized");
        else key.DeleteValue(AppInfo.Name, throwOnMissingValue: false);
    }

    private static void ApplyMac(bool enabled)
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library", "LaunchAgents");
        var plist = Path.Combine(dir, AppInfo.BundleId + ".plist");
        if (!enabled)
        {
            if (File.Exists(plist)) File.Delete(plist);
            return;
        }
        Directory.CreateDirectory(dir);
        var exe = SecurityElement.Escape(Environment.ProcessPath ?? "");
        File.WriteAllText(plist, $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <key>Label</key><string>{AppInfo.BundleId}</string>
              <key>ProgramArguments</key><array><string>{exe}</string><string>--minimized</string></array>
              <key>RunAtLoad</key><true/>
            </dict>
            </plist>
            """);
    }
}
