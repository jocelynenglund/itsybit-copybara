using System.Runtime.Versioning;
using Microsoft.Win32;

namespace CopyBara;

/// <summary>"Start when I log in", the way each system does it.</summary>
public static class Autostart
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    static string Exe => Environment.ProcessPath!;
    static string FilePath => OperatingSystem.IsMacOS()
        ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Library/LaunchAgents/se.itsybit.copybara.plist")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "autostart/copybara.desktop");

    public static bool IsOn => OperatingSystem.IsWindows() ? InRegistry() : File.Exists(FilePath);

    public static void Set(bool on)
    {
        if (OperatingSystem.IsWindows()) { SetRegistry(on); return; }
        if (!on) { File.Delete(FilePath); return; }
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, OperatingSystem.IsMacOS() ? LaunchAgent(Exe) : $"[Desktop Entry]\nType=Application\nName=CopyBara\nExec=\"{Exe}\"\n");
    }

    /// <summary>What a Mac reads at login.</summary>
    public static string LaunchAgent(string exe) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
        <plist version="1.0"><dict>
          <key>Label</key><string>se.itsybit.copybara</string>
          <key>ProgramArguments</key><array><string>{System.Security.SecurityElement.Escape(exe)}</string></array>
          <key>RunAtLoad</key><true/>
        </dict></plist>
        """;

    [SupportedOSPlatform("windows")]
    static bool InRegistry() { using var key = Registry.CurrentUser.OpenSubKey(RunKey); return key?.GetValue("CopyBara") is not null; }

    [SupportedOSPlatform("windows")]
    static void SetRegistry(bool on)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) key.SetValue("CopyBara", $"\"{Exe}\""); else key.DeleteValue("CopyBara", false);
    }
}
