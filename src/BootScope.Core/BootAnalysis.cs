using System.Text;

namespace BootScope.Core;

public static class BootAnalysis
{
    /// <summary>Median, not mean: one Windows-Update boot should not skew the baseline.</summary>
    public static double Median(IEnumerable<long> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        if (sorted.Count == 0) return 0;
        int mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2.0;
    }

    /// <summary>Phases of one boot in boot order, zero-length phases dropped.
    /// Note: phases overlap in reality (much runs in parallel), so the waterfall
    /// shows each phase's own duration in sequence order, not a critical path.</summary>
    public static List<BootPhase> Phases(BootRecord b)
    {
        var all = new List<BootPhase>
        {
            new() { Name = "引导加载", Detail = "OS Loader 把内核读进内存", DurationMs = b.OsLoaderMs, ColorHex = "#7C9DBD" },
            new() { Name = "内核初始化", Detail = "内核与 HAL 初始化", DurationMs = b.KernelInitMs, ColorHex = "#46617F" },
            new() { Name = "驱动初始化", Detail = "启动驱动加载（杀软/存储驱动常在此串行等待）", DurationMs = b.DriverInitMs, ColorHex = "#2DD4BF" },
            new() { Name = "设备初始化", Detail = "PnP 设备枚举", DurationMs = b.DevicesInitMs, ColorHex = "#38BDF8" },
            new() { Name = "预取", Detail = "Prefetch 预读启动文件", DurationMs = b.PrefetchInitMs, ColorHex = "#818CF8" },
            new() { Name = "磁盘检查", Detail = "AutoChk（非正常关机后出现）", DurationMs = b.AutoChkMs, ColorHex = "#F87171" },
            new() { Name = "会话初始化", Detail = "Smss 建立会话", DurationMs = b.SmssInitMs, ColorHex = "#4C8DFF" },
            new() { Name = "关键服务", Detail = "关键系统服务启动", DurationMs = b.CriticalServicesInitMs, ColorHex = "#60A5FA" },
            new() { Name = "机器策略", Detail = "计算机组策略处理", DurationMs = b.MachineProfileMs, ColorHex = "#A78BFA" },
            new() { Name = "用户配置", Detail = "用户配置文件加载", DurationMs = b.UserProfileMs, ColorHex = "#C084FC" },
            new() { Name = "等待登录", Detail = "在登录界面等待输入的时间", DurationMs = b.UserLogonWaitMs, ColorHex = "#64748B" },
            new() { Name = "桌面初始化", Detail = "Explorer 桌面绘制", DurationMs = b.ExplorerInitMs, ColorHex = "#F2A93B" },
            new() { Name = "开机后沉降", Detail = "桌面可用后到系统空闲（启动项多在此阶段）", DurationMs = b.PostBootTimeMs, ColorHex = "#FB923C" },
        };
        return all.Where(p => p.DurationMs > 0).ToList();
    }

    public static List<CulpritSummary> AggregateCulprits(IEnumerable<CulpritEvent> events)
    {
        return events
            .GroupBy(e => e.Kind + "|" + (string.IsNullOrWhiteSpace(e.Name) ? e.DisplayName : e.Name),
                     StringComparer.OrdinalIgnoreCase)
            .Select(g => new CulpritSummary
            {
                Kind = g.First().Kind,
                Name = g.First().Name,
                DisplayName = g.First().DisplayName,
                Path = g.Select(e => e.Path).FirstOrDefault(p => !string.IsNullOrWhiteSpace(p)) ?? "",
                Hits = g.Count(),
                TotalDegradationMs = g.Sum(e => e.DegradationTimeMs),
                MaxDegradationMs = g.Max(e => e.DegradationTimeMs),
                AvgTotalTimeMs = (long)g.Average(e => e.TotalTimeMs),
                LastSeenUtc = g.Max(e => e.EventTimeUtc),
            })
            .OrderByDescending(s => s.TotalDegradationMs)
            .ThenByDescending(s => s.Hits)
            .ToList();
    }

    /// <summary>One-sentence verdict comparing the latest boot with the median of earlier ones.</summary>
    public static string Verdict(IReadOnlyList<BootRecord> bootsNewestFirst)
    {
        if (bootsNewestFirst.Count == 0) return "还没有读到开机记录。";
        var latest = bootsNewestFirst[0];
        if (bootsNewestFirst.Count < 4)
            return $"最近一次开机到桌面可用用了 {latest.MainPathSeconds:0.0} 秒（共记录 {bootsNewestFirst.Count} 次开机，样本还少，先多用几天再看趋势）。";
        double medianMs = Median(bootsNewestFirst.Skip(1).Take(20).Select(b => b.MainPathBootTimeMs));
        double deltaSec = (latest.MainPathBootTimeMs - medianMs) / 1000.0;
        string when = latest.BootStartLocal.ToString("M月d日 HH:mm");
        if (Math.Abs(deltaSec) < 1.0)
            return $"{when} 这次开机 {latest.MainPathSeconds:0.0} 秒到桌面，和以往中位数（{medianMs / 1000:0.0} 秒）基本一致，没有明显变慢。";
        return deltaSec > 0
            ? $"{when} 这次开机 {latest.MainPathSeconds:0.0} 秒到桌面，比以往中位数（{medianMs / 1000:0.0} 秒）慢了 {deltaSec:0.0} 秒。慢在哪，看下面的阶段和元凶。"
            : $"{when} 这次开机 {latest.MainPathSeconds:0.0} 秒到桌面，比以往中位数（{medianMs / 1000:0.0} 秒）快了 {-deltaSec:0.0} 秒。";
    }

    public static string BuildMarkdownReport(
        IReadOnlyList<BootRecord> boots, IReadOnlyList<CulpritSummary> culprits,
        string machineName, bool isDemo)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# BootScope 开机解剖报告");
        sb.AppendLine();
        sb.AppendLine($"- 机器：{machineName}");
        sb.AppendLine($"- 生成时间：{DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine($"- 数据来源：Windows 事件日志 Microsoft-Windows-Diagnostics-Performance/Operational（事件 100–110）{(isDemo ? "（示例数据）" : "")}");
        sb.AppendLine("- 说明：BootScope 只读不改；阶段存在并行，条长为各阶段自身耗时，不等于关键路径。");
        sb.AppendLine();
        sb.AppendLine("## 结论");
        sb.AppendLine();
        sb.AppendLine(Verdict(boots));
        sb.AppendLine();
        if (boots.Count > 0)
        {
            var latest = boots[0];
            sb.AppendLine("## 最近一次开机阶段");
            sb.AppendLine();
            sb.AppendLine("| 阶段 | 耗时 | 说明 |");
            sb.AppendLine("|---|---:|---|");
            foreach (var p in Phases(latest))
                sb.AppendLine($"| {p.Name} | {p.Seconds:0.00} 秒 | {p.Detail} |");
            sb.AppendLine();
            sb.AppendLine($"到桌面可用 {latest.MainPathSeconds:0.0} 秒，开机后沉降 {latest.PostBootTimeMs / 1000.0:0.0} 秒，启动应用 {latest.NumStartupApps} 个。");
            sb.AppendLine();
        }
        if (culprits.Count > 0)
        {
            sb.AppendLine("## 被 Windows 点名的拖慢元凶（累计）");
            sb.AppendLine();
            sb.AppendLine("| 类型 | 名称 | 次数 | 累计多耗时 | 单次平均多耗时 | 路径 |");
            sb.AppendLine("|---|---|---:|---:|---:|---|");
            foreach (var c in culprits.Take(20))
                sb.AppendLine($"| {c.Kind} | {c.DisplayName} | {c.Hits} | {c.TotalDegradationMs / 1000.0:0.0} 秒 | {c.AvgDegradationSeconds:0.0} 秒 | {c.Path} |");
            sb.AppendLine();
        }
        if (boots.Count > 0)
        {
            sb.AppendLine("## 开机历史");
            sb.AppendLine();
            sb.AppendLine("| 开机时间 | 到桌面 | 沉降 | 总计 | 启动应用 | 备注 |");
            sb.AppendLine("|---|---:|---:|---:|---:|---|");
            foreach (var b in boots.Take(30))
                sb.AppendLine($"| {b.BootStartLocal:yyyy-MM-dd HH:mm} | {b.MainPathSeconds:0.0} 秒 | {b.PostBootTimeMs / 1000.0:0.0} 秒 | {b.TotalSeconds:0.0} 秒 | {b.NumStartupApps} | {(b.IsDegradation ? "Windows 判定变慢" : "")}{(b.IsRebootAfterInstall ? " 安装后重启" : "")} |");
            sb.AppendLine();
        }
        sb.AppendLine("---");
        sb.AppendLine("由 BootScope 生成（由 GitHub YouQiaa 开源 · Xuexue 开发）。它是体检报告，不是优化工具：不禁用启动项、不改设置、不上传数据。");
        return sb.ToString();
    }
}
