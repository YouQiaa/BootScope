using BootScope.Core;

int passed = 0, failed = 0;
void Check(string name, bool cond)
{
    if (cond) { passed++; Console.WriteLine($"  ok  {name}"); }
    else { failed++; Console.WriteLine($"FAIL  {name}"); }
}

const string Ns = "http://schemas.microsoft.com/win/2004/08/events/event";
string EventXml(int id, string data) => $"""
<Event xmlns="{Ns}"><System><Provider Name="Microsoft-Windows-Diagnostics-Performance"/>
<EventID>{id}</EventID><TimeCreated SystemTime="2026-12-30T01:05:39.0000000Z"/>
<Channel>Microsoft-Windows-Diagnostics-Performance/Operational</Channel></System>
<EventData>{data}</EventData></Event>
""";

// Event 100: full boot breakdown (field names as Windows actually writes them)
var (boot, culprit0) = BootEventParser.Parse(EventXml(100, """
<Data Name="BootStartTime">2026-12-30T01:02:36.7340004Z</Data>
<Data Name="BootTime">39600</Data><Data Name="MainPathBootTime">21400</Data>
<Data Name="BootPostBootTime">18200</Data><Data Name="BootKernelInitTime">60</Data>
<Data Name="BootDriverInitTime">3100</Data><Data Name="BootDevicesInitTime">3400</Data>
<Data Name="BootSmssInitTime">5200</Data><Data Name="BootCriticalServicesInitTime">2100</Data>
<Data Name="BootUserProfileProcessingTime">1800</Data>
<Data Name="BootMachineProfileProcessingTime">900</Data>
<Data Name="BootExplorerInitTime">6800</Data><Data Name="BootNumStartupApps">14</Data>
<Data Name="BootIsDegradation">true</Data><Data Name="OSLoaderDuration">2100</Data>
"""));
Check("event100 parsed", boot != null && culprit0 == null);
Check("main path ms", boot!.MainPathBootTimeMs == 21400);
Check("startup apps", boot.NumStartupApps == 14);
Check("degradation flag", boot.IsDegradation);
Check("boot start utc", boot.BootStartUtc.Hour == 1 && boot.BootStartUtc.Day == 30);

// Event 101: culprit app
var (boot1, culprit) = BootEventParser.Parse(EventXml(101, """
<Data Name="Name">CloudSync.exe</Data><Data Name="FriendlyName">CloudSync</Data>
<Data Name="Version">1.2.3</Data><Data Name="TotalTime">9200</Data>
<Data Name="DegradationTime">6100</Data><Data Name="Path">C:\Program Files\CloudSync\CloudSync.exe</Data>
"""));
Check("event101 parsed", boot1 == null && culprit != null);
Check("culprit kind", culprit!.Kind == "应用");
Check("culprit degradation", culprit.DegradationTimeMs == 6100);

// Garbage / unknown events degrade quietly
Check("garbage xml", BootEventParser.Parse("not xml") == (null, null));
Check("unknown id", BootEventParser.Parse(EventXml(999, "<Data Name=\"X\">1</Data>")) == (null, null));
Check("empty boot skipped", BootEventParser.Parse(EventXml(100,
    "<Data Name=\"BootTime\">0</Data><Data Name=\"MainPathBootTime\">0</Data>")).Boot == null);

// Median resists one update boot
Check("median odd", BootAnalysis.Median(new long[] { 10, 30, 20 }) == 20);
Check("median even", BootAnalysis.Median(new long[] { 10, 20, 30, 1000 }) == 25);
Check("median empty", BootAnalysis.Median(Array.Empty<long>()) == 0);

// Phases: zero dropped, order kept
var phases = BootAnalysis.Phases(boot);
Check("phases nonzero only", phases.All(p => p.DurationMs > 0));
Check("phases include explorer", phases.Any(p => p.Name == "桌面初始化" && p.DurationMs == 6800));
Check("phases include postboot", phases[^1].Name == "开机后沉降");

// Culprit aggregation: repeat offender ranks first
var events = new List<CulpritEvent>
{
    new() { EventId = 101, Name = "a.exe", FriendlyName = "A", DegradationTimeMs = 2000, TotalTimeMs = 3000, EventTimeUtc = DateTime.UtcNow },
    new() { EventId = 101, Name = "A.EXE", FriendlyName = "A", DegradationTimeMs = 2500, TotalTimeMs = 3500, EventTimeUtc = DateTime.UtcNow },
    new() { EventId = 103, Name = "Svc", FriendlyName = "S", DegradationTimeMs = 4000, TotalTimeMs = 5000, EventTimeUtc = DateTime.UtcNow },
};
var agg = BootAnalysis.AggregateCulprits(events);
Check("aggregate groups case-insensitively", agg.Count == 2 && agg[0].Hits == 2);
Check("aggregate sums degradation", agg[0].TotalDegradationMs == 4500);

// Verdict + report mention the delta and stay honest
var (demoBoots, demoCulprits) = DemoData.Create();
string verdict = BootAnalysis.Verdict(demoBoots);
Check("verdict mentions slower", verdict.Contains("慢了"));
string report = BootAnalysis.BuildMarkdownReport(demoBoots,
    BootAnalysis.AggregateCulprits(demoCulprits), "TEST-PC", isDemo: true);
Check("report has phases table", report.Contains("桌面初始化"));
Check("report labels demo", report.Contains("示例数据"));
Check("report has culprits", report.Contains("CloudSync"));

Console.WriteLine($"\n{passed} passed, {failed} failed");
return failed == 0 ? 0 : 1;
