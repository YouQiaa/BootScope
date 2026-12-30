using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.ServiceProcess;
using BootScope.Core;
using Microsoft.Win32;

namespace BootScope;

/// <summary>Reads Windows' own boot-performance records. Read-only, no admin needed
/// in the normal case; failures are reported, never hidden behind fake data.</summary>
public static class BootLogReader
{
    public const string Channel = "Microsoft-Windows-Diagnostics-Performance/Operational";

    public static (List<BootRecord> Boots, List<CulpritEvent> Culprits, string? Error) Read(int maxEvents = 500)
    {
        var boots = new List<BootRecord>();
        var culprits = new List<CulpritEvent>();
        try
        {
            var query = new EventLogQuery(Channel, PathType.LogName,
                "*[System[(EventID>=100 and EventID<=110)]]")
            { ReverseDirection = true };
            using var reader = new EventLogReader(query);
            for (int i = 0; i < maxEvents; i++)
            {
                using var record = reader.ReadEvent();
                if (record == null) break;
                string xml;
                try { xml = record.ToXml(); } catch { continue; }
                var (boot, culprit) = BootEventParser.Parse(xml);
                if (boot != null) boots.Add(boot);
                if (culprit != null) culprits.Add(culprit);
            }
            boots = boots.OrderByDescending(b => b.BootStartUtc).ToList();
            culprits = culprits.OrderByDescending(c => c.EventTimeUtc).ToList();
            return (boots, culprits, null);
        }
        catch (UnauthorizedAccessException)
        {
            return (boots, culprits, "没有权限读取开机性能日志。可以右键以管理员身份运行 BootScope 再试。");
        }
        catch (EventLogNotFoundException)
        {
            return (boots, culprits, "这台机器上没有 Diagnostics-Performance 日志通道（可能被精简系统移除）。");
        }
        catch (Exception ex)
        {
            return (boots, culprits, $"读取开机日志失败：{ex.Message}");
        }
    }
}

public sealed class StartupItem
{
    public string Name { get; set; } = "";
    public string Source { get; set; } = "";
    public string Command { get; set; } = "";
    public string ExePath { get; set; } = "";
    public bool Exists { get; set; }
}

public sealed class ServiceItem
{
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string ImagePath { get; set; } = "";
    public bool DelayedStart { get; set; }
    public string Status { get; set; } = "";
}

/// <summary>Startup apps and auto-start services inventory. Read-only:
/// BootScope lists them and links to Windows Settings, it never disables anything.</summary>
public static class SystemInventory
{
    public static List<StartupItem> StartupApps()
    {
        var items = new List<StartupItem>();
        void FromRunKey(RegistryKey hive, string path, string source)
        {
            try
            {
                using var key = hive.OpenSubKey(path);
                if (key == null) return;
                foreach (var name in key.GetValueNames())
                {
                    string command = key.GetValue(name)?.ToString() ?? "";
                    if (string.IsNullOrWhiteSpace(command)) continue;
                    string exe = ExtractExePath(command);
                    items.Add(new StartupItem
                    {
                        Name = name, Source = source, Command = command,
                        ExePath = exe, Exists = exe.Length > 0 && File.Exists(exe),
                    });
                }
            }
            catch { /* one unreadable key must not sink the list */ }
        }

        FromRunKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", "当前用户 Run");
        FromRunKey(Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\RunOnce", "当前用户 RunOnce");
        FromRunKey(Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", "所有用户 Run");
        FromRunKey(Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", "所有用户 Run (32 位)");

        void FromFolder(Environment.SpecialFolder folder, string source)
        {
            try
            {
                string dir = Environment.GetFolderPath(folder);
                if (!Directory.Exists(dir)) return;
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    string name = Path.GetFileName(file);
                    if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    items.Add(new StartupItem
                    {
                        Name = Path.GetFileNameWithoutExtension(file), Source = source,
                        Command = file, ExePath = file, Exists = true,
                    });
                }
            }
            catch { }
        }
        FromFolder(Environment.SpecialFolder.Startup, "用户启动文件夹");
        FromFolder(Environment.SpecialFolder.CommonStartup, "公共启动文件夹");

        return items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public static string ExtractExePath(string command)
    {
        string s = Environment.ExpandEnvironmentVariables(command.Trim());
        if (s.StartsWith('"'))
        {
            int end = s.IndexOf('"', 1);
            return end > 1 ? s[1..end] : s.Trim('"');
        }
        int exeEnd = s.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        if (exeEnd >= 0) return s[..(exeEnd + 4)].Trim();
        int space = s.IndexOf(' ');
        return (space > 0 ? s[..space] : s).Trim('"');
    }

    public static List<ServiceItem> AutoServices()
    {
        var statusByName = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var sc in ServiceController.GetServices())
            {
                try { statusByName[sc.ServiceName] = sc.Status switch
                {
                    ServiceControllerStatus.Running => "运行中",
                    ServiceControllerStatus.Stopped => "已停止",
                    ServiceControllerStatus.StartPending => "启动中",
                    _ => sc.Status.ToString(),
                }; }
                catch { }
                sc.Dispose();
            }
        }
        catch { /* status is decoration; the registry list still stands */ }

        var items = new List<ServiceItem>();
        try
        {
            using var services = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services");
            if (services == null) return items;
            foreach (var name in services.GetSubKeyNames())
            {
                try
                {
                    using var key = services.OpenSubKey(name);
                    if (key == null) continue;
                    if (key.GetValue("Start") is not int start || start != 2) continue; // 2 = auto
                    int type = key.GetValue("Type") is int t ? t : 0;
                    if ((type & 0x30) == 0) continue; // Win32 services only, not drivers
                    string display = key.GetValue("DisplayName")?.ToString() ?? name;
                    if (display.StartsWith('@')) display = name; // resource string, unresolved
                    items.Add(new ServiceItem
                    {
                        Name = name,
                        DisplayName = display,
                        ImagePath = Environment.ExpandEnvironmentVariables(
                            key.GetValue("ImagePath")?.ToString() ?? ""),
                        DelayedStart = key.GetValue("DelayedAutostart") is int d && d == 1,
                        Status = statusByName.TryGetValue(name, out var st) ? st : "",
                    });
                }
                catch { }
            }
        }
        catch { }
        return items.OrderBy(i => i.DisplayName, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>Fast Startup (HiberbootEnabled). When on, "shutdown + power on" is a
    /// kernel-session restore, so boot times are not comparable with a true cold boot.</summary>
    public static bool? FastStartupEnabled()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Control\Session Manager\Power");
            return key?.GetValue("HiberbootEnabled") is int v ? v == 1 : null;
        }
        catch { return null; }
    }

    public static TimeSpan Uptime => TimeSpan.FromMilliseconds(Environment.TickCount64);
    public static DateTime LastBootLocal => DateTime.Now - Uptime;

    public static void OpenShell(string target)
    {
        try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
        catch { /* a dead settings link must not crash the app */ }
    }
}
