using System.Globalization;
using System.Xml.Linq;

namespace BootScope.Core;

/// <summary>
/// Parses the XML of Microsoft-Windows-Diagnostics-Performance/Operational events.
/// Event 100 = one boot's full timing breakdown.
/// Events 101-110 = a named app/driver/service that slowed that boot down.
/// Unknown or missing fields degrade to 0 instead of failing: the event schema
/// changes between Windows versions, and a wrong number is worse than no number.
/// </summary>
public static class BootEventParser
{
    private static readonly XNamespace Ns = "http://schemas.microsoft.com/win/2004/08/events/event";

    public static (BootRecord? Boot, CulpritEvent? Culprit) Parse(string eventXml)
    {
        XDocument doc;
        try { doc = XDocument.Parse(eventXml); }
        catch { return (null, null); }

        var root = doc.Root;
        if (root == null) return (null, null);

        int eventId = (int)GetLong(root, "EventID");
        var timeCreated = ParseTime(root.Descendants(Ns + "TimeCreated").FirstOrDefault()
            ?.Attribute("SystemTime")?.Value) ?? DateTime.UtcNow;

        var data = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in root.Descendants(Ns + "Data"))
        {
            var name = d.Attribute("Name")?.Value;
            if (!string.IsNullOrEmpty(name)) data[name] = d.Value?.Trim() ?? "";
        }
        // Some locales/versions emit unnamed <Data> in a fixed order; named is the norm.
        if (data.Count == 0) return (null, null);

        long L(string key) => data.TryGetValue(key, out var v) &&
            long.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0;
        bool B(string key) => data.TryGetValue(key, out var v) &&
            (v.Equals("true", StringComparison.OrdinalIgnoreCase) || v == "1");
        string S(string key) => data.TryGetValue(key, out var v) ? v : "";

        if (eventId == 100)
        {
            var boot = new BootRecord
            {
                EventTimeUtc = timeCreated,
                BootStartUtc = ParseTime(S("BootStartTime")) ?? timeCreated,
                BootTimeMs = L("BootTime"),
                MainPathBootTimeMs = L("MainPathBootTime"),
                PostBootTimeMs = L("BootPostBootTime"),
                KernelInitMs = L("BootKernelInitTime"),
                DriverInitMs = L("BootDriverInitTime"),
                DevicesInitMs = L("BootDevicesInitTime"),
                PrefetchInitMs = L("BootPrefetchInitTime"),
                AutoChkMs = L("BootAutoChkTime"),
                SmssInitMs = L("BootSmssInitTime"),
                CriticalServicesInitMs = L("BootCriticalServicesInitTime"),
                UserProfileMs = L("BootUserProfileProcessingTime"),
                MachineProfileMs = L("BootMachineProfileProcessingTime"),
                ExplorerInitMs = L("BootExplorerInitTime"),
                OsLoaderMs = L("OSLoaderDuration"),
                UserLogonWaitMs = L("UserLogonWaitDuration"),
                NumStartupApps = (int)L("BootNumStartupApps"),
                IsDegradation = B("BootIsDegradation"),
                IsRebootAfterInstall = B("BootIsRebootAfterInstall"),
                DegradationDeltaMs = L("BootDegradationDelta"),
                ImprovementDeltaMs = L("BootImprovementDelta"),
            };
            // A boot with no main-path time is a truncated/odd record; skip it
            // rather than charting a misleading zero.
            if (boot.MainPathBootTimeMs <= 0 && boot.BootTimeMs <= 0) return (null, null);
            if (boot.MainPathBootTimeMs <= 0) boot.MainPathBootTimeMs = boot.BootTimeMs;
            return (boot, null);
        }

        if (eventId is >= 101 and <= 110)
        {
            var culprit = new CulpritEvent
            {
                EventId = eventId,
                EventTimeUtc = timeCreated,
                Name = S("Name"),
                FriendlyName = S("FriendlyName"),
                Version = S("Version"),
                Path = S("Path"),
                TotalTimeMs = L("TotalTime"),
                DegradationTimeMs = L("DegradationTime"),
            };
            if (string.IsNullOrWhiteSpace(culprit.Name) &&
                string.IsNullOrWhiteSpace(culprit.FriendlyName)) return (null, null);
            return (null, culprit);
        }

        return (null, null);
    }

    private static long GetLong(XElement root, string elementName)
    {
        var el = root.Descendants(Ns + elementName).FirstOrDefault()
                 ?? root.Descendants(elementName).FirstOrDefault();
        return el != null && long.TryParse(el.Value.Trim(), out var n) ? n : 0;
    }

    private static DateTime? ParseTime(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var dt))
            return DateTime.SpecifyKind(dt, DateTimeKind.Utc);
        return null;
    }
}
