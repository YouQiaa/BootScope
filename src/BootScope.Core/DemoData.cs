namespace BootScope.Core;

/// <summary>Clearly-labelled sample data, used only when the real event log is
/// empty or unreadable, so the UI can still be understood. Never mixed with real data.</summary>
public static class DemoData
{
    public static (List<BootRecord> Boots, List<CulpritEvent> Culprits) Create()
    {
        var now = DateTime.UtcNow.Date.AddHours(1);
        var boots = new List<BootRecord>();
        // (daysAgo, mainPathSec, postBootSec, explorerSec, driverSec, startupApps, degraded)
        var rows = new[]
        {
            (0, 21.4, 18.2, 6.8, 3.1, 14, true),
            (1, 16.9, 11.4, 3.2, 2.8, 13, false),
            (2, 17.3, 12.0, 3.4, 2.9, 13, false),
            (3, 16.5, 10.8, 3.0, 2.7, 12, false),
            (5, 18.1, 13.5, 3.9, 3.0, 13, false),
            (7, 16.8, 11.1, 3.1, 2.8, 12, false),
            (9, 17.0, 11.9, 3.3, 2.9, 12, false),
            (12, 15.9, 10.2, 2.9, 2.6, 11, false),
            (15, 16.2, 10.6, 3.0, 2.7, 11, false),
            (20, 15.6, 9.8, 2.8, 2.5, 10, false),
        };
        foreach (var (days, main, post, explorer, driver, apps, degraded) in rows)
        {
            long mainMs = (long)(main * 1000), postMs = (long)(post * 1000);
            boots.Add(new BootRecord
            {
                BootStartUtc = now.AddDays(-days),
                EventTimeUtc = now.AddDays(-days).AddMinutes(3),
                MainPathBootTimeMs = mainMs,
                PostBootTimeMs = postMs,
                BootTimeMs = mainMs + postMs,
                OsLoaderMs = 2100,
                KernelInitMs = 60,
                DriverInitMs = (long)(driver * 1000),
                DevicesInitMs = 3400,
                SmssInitMs = 5200,
                CriticalServicesInitMs = 2100,
                MachineProfileMs = 900,
                UserProfileMs = 1800,
                ExplorerInitMs = (long)(explorer * 1000),
                NumStartupApps = apps,
                IsDegradation = degraded,
                DegradationDeltaMs = degraded ? 4500 : 0,
            });
        }

        var culprits = new List<CulpritEvent>
        {
            new() { EventId = 101, EventTimeUtc = now, Name = "CloudSync.exe", FriendlyName = "CloudSync 同步客户端（示例）",
                    Path = @"C:\Program Files\CloudSync\CloudSync.exe", TotalTimeMs = 9200, DegradationTimeMs = 6100 },
            new() { EventId = 101, EventTimeUtc = now.AddDays(-1), Name = "CloudSync.exe", FriendlyName = "CloudSync 同步客户端（示例）",
                    Path = @"C:\Program Files\CloudSync\CloudSync.exe", TotalTimeMs = 5400, DegradationTimeMs = 2300 },
            new() { EventId = 103, EventTimeUtc = now, Name = "ExampleUpdateService", FriendlyName = "Example 更新服务（示例）",
                    Path = @"C:\Windows\System32\ExampleUpdateService.exe", TotalTimeMs = 6800, DegradationTimeMs = 3400 },
            new() { EventId = 102, EventTimeUtc = now.AddDays(-5), Name = "exampleav.sys", FriendlyName = "Example 防病毒驱动（示例）",
                    Path = @"C:\Windows\System32\drivers\exampleav.sys", TotalTimeMs = 4100, DegradationTimeMs = 1800 },
        };
        return (boots, culprits);
    }
}
