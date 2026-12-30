namespace BootScope.Core;

/// <summary>One boot, as recorded by Windows itself (Diagnostics-Performance event 100).
/// All durations are milliseconds. Windows writes this event a few minutes after
/// each boot; BootScope only reads it, never modifies anything.</summary>
public sealed class BootRecord
{
    public DateTime BootStartUtc { get; set; }
    public DateTime EventTimeUtc { get; set; }
    public long BootTimeMs { get; set; }              // total, incl. post-boot settling
    public long MainPathBootTimeMs { get; set; }      // power-on to usable desktop
    public long PostBootTimeMs { get; set; }          // desktop to settled / idle
    public long KernelInitMs { get; set; }
    public long DriverInitMs { get; set; }
    public long DevicesInitMs { get; set; }
    public long PrefetchInitMs { get; set; }
    public long AutoChkMs { get; set; }
    public long SmssInitMs { get; set; }
    public long CriticalServicesInitMs { get; set; }
    public long UserProfileMs { get; set; }
    public long MachineProfileMs { get; set; }
    public long ExplorerInitMs { get; set; }
    public long OsLoaderMs { get; set; }
    public long UserLogonWaitMs { get; set; }
    public int NumStartupApps { get; set; }
    public bool IsDegradation { get; set; }
    public bool IsRebootAfterInstall { get; set; }
    public long DegradationDeltaMs { get; set; }
    public long ImprovementDeltaMs { get; set; }

    public DateTime BootStartLocal => BootStartUtc.ToLocalTime();
    public double MainPathSeconds => MainPathBootTimeMs / 1000.0;
    public double TotalSeconds => BootTimeMs / 1000.0;
}

/// <summary>Something Windows blamed for slowing a boot down
/// (events 101 app / 102 driver / 103 service / 104-110 other).</summary>
public sealed class CulpritEvent
{
    public int EventId { get; set; }
    public DateTime EventTimeUtc { get; set; }
    public string Name { get; set; } = "";
    public string FriendlyName { get; set; } = "";
    public string Version { get; set; } = "";
    public string Path { get; set; } = "";
    public long TotalTimeMs { get; set; }
    public long DegradationTimeMs { get; set; }

    public string Kind => EventId switch
    {
        101 => "应用",
        102 => "驱动",
        103 => "服务",
        104 => "后台预取",
        105 => "组策略",
        106 => "后台优化",
        107 => "驱动（关机）",
        108 => "应用（关机）",
        109 => "服务（关机）",
        110 => "设备",
        _ => "其他",
    };

    public string DisplayName =>
        !string.IsNullOrWhiteSpace(FriendlyName) ? FriendlyName :
        !string.IsNullOrWhiteSpace(Name) ? Name : "(未命名)";
}

/// <summary>Aggregated culprit across many boots: repeat offenders rank first.</summary>
public sealed class CulpritSummary
{
    public string Kind { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Path { get; set; } = "";
    public int Hits { get; set; }
    public long TotalDegradationMs { get; set; }
    public long MaxDegradationMs { get; set; }
    public long AvgTotalTimeMs { get; set; }
    public DateTime LastSeenUtc { get; set; }
    public double AvgDegradationSeconds => Hits == 0 ? 0 : TotalDegradationMs / 1000.0 / Hits;
}

/// <summary>One phase of a boot, for the waterfall chart.</summary>
public sealed class BootPhase
{
    public string Name { get; set; } = "";
    public string Detail { get; set; } = "";
    public long DurationMs { get; set; }
    public string ColorHex { get; set; } = "#4C8DFF";
    public double Seconds => DurationMs / 1000.0;
}
