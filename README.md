# BootScope
BootScope turns Windows' own boot-performance records into one readable picture: how long this boot took to reach the desktop, which phase ate the time, which app, driver or service Windows blamed, and how it compares with your usual. No driver, no settings changed, no data uploaded. A diagnostic report, not an optimizer.
[README.md](https://github.com/user-attachments/files/36996471/README.md)
<p align="center">
  <img src="assets/bootscope-icon.png" width="128" alt="BootScope icon"/>
</p>

<h1 align="center">BootScope</h1>

<p align="center"><b>Where does your boot time actually go?</b></p>

<p align="center">
  <a href="README.md">English</a> · <a href="README.zh-CN.md">简体中文</a>
</p>

---

Windows already times every boot and writes the result to its event log — it just never shows you. BootScope reads that record and turns it into one picture: how long the last boot took to reach a usable desktop, which phase ate the time, which app, driver or service Windows itself blamed for slowing it down, and whether this boot was slower than your usual.

It is a diagnostic report, not an optimizer. It never disables startup items, never changes settings, installs no driver, and uploads nothing.

## What it shows

- **Verdict first** — "This boot took 21.4s to desktop, 4.5s slower than your median (16.9s)." Absolute numbers mean little; the delta is the story.
- **Phase waterfall** — OS loader, kernel, drivers, devices, session, services, profile, Explorer, post-boot settling, each as a staircase bar in boot order. The longest phase is highlighted.
- **Named culprits** — apps (event 101), drivers (102) and services (103) that Windows flagged, aggregated across boots so repeat offenders rank first, with cumulative extra time.
- **Boot history** — every recorded boot as a bar, degraded boots marked; click any boot to inspect its waterfall.
- **Startup apps & auto services** — full inventory from the registry and startup folders, including entries pointing at files that no longer exist, with one-click jumps to Windows Settings / Services. BootScope lists; you decide.
- **Markdown report export** — verdict, phases, culprits and history in one file, for support tickets or forum posts.

## Where the data comes from

A few minutes after each boot, Windows writes event **100** to `Microsoft-Windows-Diagnostics-Performance/Operational` with the full phase breakdown (`MainPathBootTime`, `BootPostBootTime`, driver/device/service/profile/Explorer times, startup app count, degradation flag). When something drags the boot down, it also writes **101/102/103** naming the culprit and how many extra milliseconds it cost.

So BootScope needs no driver, no ETW trace, no reboot to "measure" anything: open it and your past boots are already there. If the log is empty (fresh install, cleared logs), it says so and shows clearly-labelled sample data instead of pretending.

Two honest caveats, also stated in the app:

- Boot phases run largely **in parallel**. Waterfall bar lengths are each phase's own duration in sequence order, not a critical path — they sum to more than the total.
- With **Fast Startup** on, shutdown + power-on is a kernel-session restore, not a cold boot. BootScope shows the Fast Startup state so you don't compare unlike boots.

## Download

- **Full version** (`BootScope-Windows-x64.zip`) — self-contained single-file `BootScope.exe`, Windows 10/11 64-bit, no .NET install needed. Unsigned, so SmartScreen may warn on first launch ("More info" → "Run anyway").
- **Lite version** (`BootScope-Lite-Windows-x64.zip`) — a few hundred KB, requires the [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0).

## Build from source

Open `BootScope.sln` in Visual Studio 2022, or:

```powershell
dotnet publish src/BootScope -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true
dotnet run --project tests/BootScope.Tests -c Release   # core parser/analysis tests
```

`BootScope.Core` (event parsing, median/verdict, culprit aggregation, report) is plain `net8.0` with no Windows dependency, so its tests run anywhere. The WPF app is `net8.0-windows`.

## Roadmap

- ETW boot-trace capture (Autologger) for a true critical-path waterfall
- Per-culprit history sparkline ("it used to take 0.2s, since Tuesday it's 3s")
- Shutdown/standby performance (events 200/300 series)

## License

[MIT](LICENSE)

Developed by Xuexue · Open-sourced by [YouQiaa](https://github.com/YouQiaa) on GitHub
