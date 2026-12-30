using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using BootScope.Core;
using Microsoft.Win32;

namespace BootScope;

public partial class MainWindow : Window
{
    private List<BootRecord> _boots = new();
    private List<CulpritSummary> _culprits = new();
    private List<StartupItem> _startupApps = new();
    private List<ServiceItem> _services = new();
    private int _selectedBoot;
    private bool _isDemo;
    private string _page = "overview";

    public MainWindow()
    {
        InitializeComponent();
        // AllowsTransparency windows maximize over the taskbar unless capped
        // to the work area.
        MaxWidth = SystemParameters.WorkArea.Width;
        MaxHeight = SystemParameters.WorkArea.Height;
        StateChanged += (_, _) => ApplyWindowState();
        Loaded += (_, _) => LoadRealData();
        SizeChanged += (_, _) => { if (_page == "overview") RenderWaterfall(); };
    }

    // ---------- data ----------

    private void LoadRealData()
    {
        var (boots, culpritEvents, error) = BootLogReader.Read();
        _startupApps = SystemInventory.StartupApps();
        _services = SystemInventory.AutoServices();
        if (boots.Count == 0)
        {
            var (demoBoots, demoCulprits) = DemoData.Create();
            _boots = demoBoots;
            _culprits = BootAnalysis.AggregateCulprits(demoCulprits);
            _isDemo = true;
            ShowBanner(error != null
                ? $"{error} 下面先用示例数据演示界面，数字不是这台机器的。"
                : "这台机器的开机性能日志里还没有记录（新装系统或日志被清理过都会这样）。下面先用示例数据演示界面；正常用几天、重启几次后点「重新读取真实数据」就能看到自己的。");
        }
        else
        {
            _boots = boots;
            _culprits = BootAnalysis.AggregateCulprits(culpritEvents);
            _isDemo = false;
            Banner.Visibility = Visibility.Collapsed;
        }
        _selectedBoot = 0;
        RenderAll();
    }

    private void LoadDemoData()
    {
        var (demoBoots, demoCulprits) = DemoData.Create();
        _boots = demoBoots;
        _culprits = BootAnalysis.AggregateCulprits(demoCulprits);
        _isDemo = true;
        _selectedBoot = 0;
        ShowBanner("这是示例数据，只用来演示界面，数字不是这台机器的。");
        RenderAll();
        ShowPage("overview");
    }

    private void ShowBanner(string text)
    {
        BannerText.Text = text;
        Banner.Visibility = Visibility.Visible;
    }

    // ---------- rendering ----------

    private void RenderAll()
    {
        SideMachine.Text = Environment.MachineName;
        var uptime = SystemInventory.Uptime;
        SideUptime.Text = $"本次开机 {SystemInventory.LastBootLocal:M月d日 HH:mm} · 已运行 {(int)uptime.TotalHours} 小时 {uptime.Minutes} 分";
        SideFastStartup.Text = SystemInventory.FastStartupEnabled() switch
        {
            true => "快速启动：开（关机再开机≠冷启动）",
            false => "快速启动：关（每次都是冷启动）",
            null => "快速启动：未知",
        };
        VerdictText.Text = BootAnalysis.Verdict(_boots);
        RenderKpis();
        RenderWaterfall();
        RenderTopCulprits();
        RenderHistory();
        RenderCulprits();
        RenderStartup();
    }

    private BootRecord? SelectedBoot =>
        _boots.Count == 0 ? null : _boots[Math.Clamp(_selectedBoot, 0, _boots.Count - 1)];

    private void RenderKpis()
    {
        KpiGrid.Children.Clear();
        var b = SelectedBoot;
        if (b == null) return;
        double medianSec = _boots.Count > 1
            ? BootAnalysis.Median(_boots.Where((_, i) => i != _selectedBoot)
                .Take(20).Select(x => x.MainPathBootTimeMs)) / 1000.0
            : b.MainPathSeconds;
        double delta = b.MainPathSeconds - medianSec;
        AddKpi("到桌面可用", $"{b.MainPathSeconds:0.0} 秒",
            _selectedBoot == 0 ? "最近一次开机" : $"{b.BootStartLocal:M月d日 HH:mm} 那次", "#2DD4BF");
        AddKpi("开机后沉降", $"{b.PostBootTimeMs / 1000.0:0.0} 秒", "桌面可用 → 系统空闲", "#FB923C");
        AddKpi("与以往中位数差",
            _boots.Count < 4 ? "样本不足" : $"{(delta >= 0 ? "+" : "")}{delta:0.0} 秒",
            _boots.Count < 4 ? $"已记录 {_boots.Count} 次开机" : $"中位数 {medianSec:0.0} 秒",
            delta > 1 ? "#F87171" : "#2DD4BF");
        AddKpi("启动应用", $"{b.NumStartupApps} 个",
            $"已记录 {_boots.Count} 次开机 · 元凶 {_culprits.Count} 个", "#4C8DFF");
    }

    private void AddKpi(string label, string value, string sub, string accentHex)
    {
        var panel = new StackPanel();
        panel.Children.Add(new TextBlock
        {
            Text = label, FontSize = 12,
            Foreground = (Brush)FindResource("MutedBrush"),
        });
        panel.Children.Add(new TextBlock
        {
            Text = value, FontSize = 26, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 4, 0, 0),
            Foreground = BrushFromHex(accentHex),
        });
        panel.Children.Add(new TextBlock
        {
            Text = sub, FontSize = 12, Margin = new Thickness(0, 3, 0, 0),
            Foreground = (Brush)FindResource("MutedBrush"), TextWrapping = TextWrapping.Wrap,
        });
        KpiGrid.Children.Add(new Border
        {
            Background = (Brush)FindResource("PanelBrush"),
            BorderBrush = (Brush)FindResource("BorderBrush2"), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14), Padding = new Thickness(16, 13, 16, 13),
            Margin = new Thickness(0, 0, 10, 0), Child = panel,
        });
    }

    private void RenderWaterfall()
    {
        WaterfallPanel.Children.Clear();
        var b = SelectedBoot;
        if (b == null)
        {
            WaterfallPanel.Children.Add(MutedText("没有可显示的开机记录。"));
            return;
        }
        WaterfallTitle.Text = _selectedBoot == 0
            ? "阶段瀑布图 · 最近一次开机"
            : $"阶段瀑布图 · {b.BootStartLocal:M月d日 HH:mm} 那次开机";
        var phases = BootAnalysis.Phases(b);
        long maxDuration = Math.Max(1, phases.Max(p => p.DurationMs));
        // Square-root scale: post-boot settling can be 70s+ while kernel init
        // is 0.06s; a linear scale would crush every other phase to a line.
        double totalSqrt = Math.Max(0.001, phases.Sum(p => Math.Sqrt(p.Seconds)));
        double cumulativeSqrt = 0;
        foreach (var phase in phases)
        {
            double offsetSqrt = cumulativeSqrt;          // per-row capture for the closure below
            double widthSqrt = Math.Sqrt(phase.Seconds);
            cumulativeSqrt += widthSqrt;
            var row = new Grid { Margin = new Thickness(0, 3, 0, 3) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(86) });

            var label = new TextBlock
            {
                Text = phase.Name, FontSize = 13, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = phase.Detail,
            };
            Grid.SetColumn(label, 0);
            row.Children.Add(label);

            var track = new Grid { Height = 22, VerticalAlignment = VerticalAlignment.Center };
            track.Children.Add(new Border
            {
                Background = BrushFromHex("#101E2B"), CornerRadius = new CornerRadius(6),
            });
            var barHost = new Canvas();
            track.Children.Add(barHost);
            track.SizeChanged += (_, _) =>
            {
                barHost.Children.Clear();
                double w = track.ActualWidth;
                if (w <= 0) return;
                double x = w * offsetSqrt / totalSqrt;
                double barW = Math.Max(5, w * widthSqrt / totalSqrt);
                if (x + barW > w) barW = Math.Max(4, w - x);
                var bar = new Border
                {
                    Width = barW, Height = 22, CornerRadius = new CornerRadius(6),
                    Background = BrushFromHex(phase.ColorHex),
                    Opacity = phase.DurationMs == maxDuration ? 1.0 : 0.82,
                    ToolTip = $"{phase.Name}：{phase.Seconds:0.00} 秒\n{phase.Detail}",
                };
                Canvas.SetLeft(bar, x);
                barHost.Children.Add(bar);
            };
            Grid.SetColumn(track, 1);
            row.Children.Add(track);

            var value = new TextBlock
            {
                Text = $"{phase.Seconds:0.00} 秒", FontSize = 13,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                FontWeight = phase.DurationMs == maxDuration ? FontWeights.Bold : FontWeights.Normal,
                Foreground = phase.DurationMs == maxDuration
                    ? BrushFromHex("#F2A93B") : (Brush)FindResource("TextBrush"),
            };
            Grid.SetColumn(value, 2);
            row.Children.Add(value);

            WaterfallPanel.Children.Add(row);
        }
        var slowest = phases.OrderByDescending(p => p.DurationMs).First();
        WaterfallPanel.Children.Add(new TextBlock
        {
            Text = $"最长阶段：{slowest.Name} {slowest.Seconds:0.00} 秒 — {slowest.Detail}。",
            FontSize = 12, Margin = new Thickness(0, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)FindResource("MutedBrush"),
        });
    }

    private void RenderTopCulprits()
    {
        TopCulpritsPanel.Children.Clear();
        if (_culprits.Count == 0)
        {
            TopCulpritsPanel.Children.Add(MutedText(
                "Windows 还没有点名过任何拖慢开机的应用、驱动或服务。这是好事。"));
            return;
        }
        foreach (var c in _culprits.Take(3))
            TopCulpritsPanel.Children.Add(CulpritRow(c, _culprits[0].TotalDegradationMs));
    }

    private void RenderCulprits()
    {
        CulpritsPanel.Children.Clear();
        if (_culprits.Count == 0)
        {
            CulpritsPanel.Children.Add(MutedText(
                "Windows 还没有点名过任何拖慢开机的应用、驱动或服务。如果开机仍然慢，看总览的阶段瀑布图找最长阶段。"));
            return;
        }
        long max = Math.Max(1, _culprits[0].TotalDegradationMs);
        foreach (var c in _culprits) CulpritsPanel.Children.Add(CulpritRow(c, max));
    }

    private Border CulpritRow(CulpritSummary c, long maxTotalMs)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(52) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });

        var kind = new Border
        {
            Background = BrushFromHex(c.Kind switch
            {
                "应用" => "#7C3A12", "驱动" => "#5B21B6", "服务" => "#1E3A5F", _ => "#334155",
            }),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(0, 4, 0, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock
            {
                Text = c.Kind, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = FontWeights.SemiBold,
            },
        };
        Grid.SetColumn(kind, 0);
        grid.Children.Add(kind);

        var middle = new StackPanel { Margin = new Thickness(14, 0, 14, 0) };
        middle.Children.Add(new TextBlock
        {
            Text = c.DisplayName, FontSize = 14, FontWeight = FontWeights.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = string.IsNullOrEmpty(c.Path) ? c.Name : c.Path,
        });
        middle.Children.Add(new TextBlock
        {
            Text = string.IsNullOrEmpty(c.Path) ? c.Name : c.Path,
            FontSize = 12, Margin = new Thickness(0, 2, 0, 0),
            Foreground = (Brush)FindResource("MutedBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var track = new Grid { Height = 8, Margin = new Thickness(0, 8, 0, 0) };
        track.Children.Add(new Border { Background = BrushFromHex("#101E2B"), CornerRadius = new CornerRadius(4) });
        var fill = new Border
        {
            Background = BrushFromHex("#F2A93B"), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        track.Children.Add(fill);
        track.SizeChanged += (_, _) =>
            fill.Width = Math.Max(4, track.ActualWidth * c.TotalDegradationMs / Math.Max(1, maxTotalMs));
        middle.Children.Add(track);
        Grid.SetColumn(middle, 1);
        grid.Children.Add(middle);

        var stats = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stats.Children.Add(new TextBlock
        {
            Text = $"累计多耗 {c.TotalDegradationMs / 1000.0:0.0} 秒", FontSize = 14,
            FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = BrushFromHex("#F2A93B"),
        });
        stats.Children.Add(new TextBlock
        {
            Text = $"被点名 {c.Hits} 次 · 单次平均多耗 {c.AvgDegradationSeconds:0.0} 秒",
            FontSize = 12, Margin = new Thickness(0, 3, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = (Brush)FindResource("MutedBrush"),
        });
        stats.Children.Add(new TextBlock
        {
            Text = $"最近 {c.LastSeenUtc.ToLocalTime():M月d日 HH:mm}",
            FontSize = 12, Margin = new Thickness(0, 2, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Foreground = (Brush)FindResource("MutedBrush"),
        });
        Grid.SetColumn(stats, 2);
        grid.Children.Add(stats);

        return Card(grid);
    }

    private void RenderHistory()
    {
        HistoryPanel.Children.Clear();
        if (_boots.Count == 0)
        {
            HistoryPanel.Children.Add(MutedText("没有开机记录。"));
            return;
        }
        double medianSec = BootAnalysis.Median(_boots.Select(b => b.MainPathBootTimeMs)) / 1000.0;
        HistoryHint.Text =
            $"共 {_boots.Count} 次开机，中位数 {medianSec:0.0} 秒到桌面。每条是一次开机，点任意一条，总览的瀑布图会切到那一次。红点表示 Windows 判定这次变慢了。";
        double maxSec = Math.Max(1, _boots.Max(b => b.MainPathSeconds));
        for (int i = 0; i < _boots.Count; i++)
        {
            int index = i;
            var b = _boots[i];
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(230) });

            var when = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            when.Children.Add(new TextBlock
            {
                Text = b.BootStartLocal.ToString("yyyy-MM-dd HH:mm"), FontSize = 13,
                FontWeight = index == _selectedBoot ? FontWeights.Bold : FontWeights.Normal,
            });
            when.Children.Add(new TextBlock
            {
                Text = index == 0 ? "最近一次" : (b.IsRebootAfterInstall ? "安装后重启" : ""),
                FontSize = 12, Foreground = (Brush)FindResource("MutedBrush"),
            });
            Grid.SetColumn(when, 0);
            grid.Children.Add(when);

            var track = new Grid { Height = 18, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 14, 0) };
            track.Children.Add(new Border { Background = BrushFromHex("#101E2B"), CornerRadius = new CornerRadius(6) });
            var fill = new Border
            {
                CornerRadius = new CornerRadius(6), HorizontalAlignment = HorizontalAlignment.Left,
                Background = BrushFromHex(b.IsDegradation ? "#F87171" :
                    b.MainPathSeconds > medianSec + 2 ? "#F2A93B" : "#2DD4BF"),
            };
            track.Children.Add(fill);
            track.SizeChanged += (_, _) =>
                fill.Width = Math.Max(4, track.ActualWidth * b.MainPathSeconds / maxSec);
            Grid.SetColumn(track, 1);
            grid.Children.Add(track);

            var stats = new TextBlock
            {
                Text = $"{(b.IsDegradation ? "● " : "")}到桌面 {b.MainPathSeconds:0.0} 秒 · 沉降 {b.PostBootTimeMs / 1000.0:0.0} 秒 · 启动应用 {b.NumStartupApps}",
                FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Right,
                Foreground = b.IsDegradation ? BrushFromHex("#F87171") : (Brush)FindResource("MutedBrush"),
            };
            Grid.SetColumn(stats, 2);
            grid.Children.Add(stats);

            var card = Card(grid, selected: index == _selectedBoot);
            card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (_, _) =>
            {
                _selectedBoot = index;
                RenderKpis();
                RenderWaterfall();
                RenderHistory();
                ShowPage("overview");
            };
            HistoryPanel.Children.Add(card);
        }
    }

    private void RenderStartup()
    {
        string filter = StartupSearch.Text?.Trim() ?? "";
        bool Match(string s) => filter.Length == 0 ||
            s.Contains(filter, StringComparison.CurrentCultureIgnoreCase);

        StartupSummary.Text =
            $"开机启动应用 {_startupApps.Count} 个（其中 {_startupApps.Count(a => !a.Exists && a.ExePath.Length > 0)} 个指向不存在的文件） · 自动服务 {_services.Count} 个（延迟启动 {_services.Count(s => s.DelayedStart)} 个）";

        StartupAppsPanel.Children.Clear();
        var apps = _startupApps.Where(a => Match(a.Name) || Match(a.Command)).ToList();
        if (apps.Count == 0) StartupAppsPanel.Children.Add(MutedText("没有匹配的启动应用。"));
        foreach (var app in apps)
        {
            var stack = new StackPanel();
            var title = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold };
            title.Inlines.Add(new System.Windows.Documents.Run(app.Name));
            if (!app.Exists && app.ExePath.Length > 0)
                title.Inlines.Add(new System.Windows.Documents.Run("   文件已不存在")
                { Foreground = BrushFromHex("#F87171"), FontSize = 12 });
            stack.Children.Add(title);
            stack.Children.Add(new TextBlock
            {
                Text = $"{app.Source} · {app.Command}", FontSize = 12,
                Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("MutedBrush"),
            });
            StartupAppsPanel.Children.Add(Card(stack));
        }

        ServicesPanel.Children.Clear();
        var services = _services.Where(s => Match(s.DisplayName) || Match(s.Name)).ToList();
        if (services.Count == 0) ServicesPanel.Children.Add(MutedText("没有匹配的自动服务。"));
        foreach (var svc in services)
        {
            var stack = new StackPanel();
            var title = new TextBlock { FontSize = 14, FontWeight = FontWeights.SemiBold };
            title.Inlines.Add(new System.Windows.Documents.Run(svc.DisplayName));
            var tags = new List<string>();
            if (svc.DelayedStart) tags.Add("延迟启动");
            if (!string.IsNullOrEmpty(svc.Status)) tags.Add(svc.Status);
            if (tags.Count > 0)
                title.Inlines.Add(new System.Windows.Documents.Run("   " + string.Join(" · ", tags))
                { Foreground = BrushFromHex("#93A7BB"), FontSize = 12 });
            stack.Children.Add(title);
            stack.Children.Add(new TextBlock
            {
                Text = $"{svc.Name} · {svc.ImagePath}", FontSize = 12,
                Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)FindResource("MutedBrush"),
            });
            ServicesPanel.Children.Add(Card(stack));
        }
    }

    // ---------- helpers ----------

    private Border Card(UIElement child, bool selected = false) => new()
    {
        Background = (Brush)FindResource(selected ? "Panel2Brush" : "PanelBrush"),
        BorderBrush = selected ? BrushFromHex("#2DD4BF") : (Brush)FindResource("BorderBrush2"),
        BorderThickness = new Thickness(selected ? 1.5 : 1),
        CornerRadius = new CornerRadius(14),
        Padding = new Thickness(16, 12, 16, 12),
        Margin = new Thickness(0, 0, 0, 10),
        Child = child,
    };

    private TextBlock MutedText(string text) => new()
    {
        Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap,
        Foreground = (Brush)FindResource("MutedBrush"),
    };

    private static Brush BrushFromHex(string hex) =>
        new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));

    // ---------- navigation & actions ----------

    private void Nav_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string page }) ShowPage(page);
    }

    private void ShowPage(string page)
    {
        _page = page;
        PageOverview.Visibility = page == "overview" ? Visibility.Visible : Visibility.Collapsed;
        PageHistory.Visibility = page == "history" ? Visibility.Visible : Visibility.Collapsed;
        PageCulprits.Visibility = page == "culprits" ? Visibility.Visible : Visibility.Collapsed;
        PageStartup.Visibility = page == "startup" ? Visibility.Visible : Visibility.Collapsed;
        PageAbout.Visibility = page == "about" ? Visibility.Visible : Visibility.Collapsed;
        CaptionTitle.Text = page switch
        {
            "history" => "开机历史",
            "culprits" => "拖慢元凶",
            "startup" => "启动项与服务",
            "about" => "关于与隐私",
            _ => "总览",
        };
        foreach (var (button, key) in new[]
                 {
                     (NavOverview, "overview"), (NavHistory, "history"),
                     (NavCulprits, "culprits"), (NavStartup, "startup"), (NavAbout, "about"),
                 })
        {
            button.Background = key == page ? BrushFromHex("#1B2F42") : Brushes.Transparent;
            button.Foreground = key == page
                ? (Brush)FindResource("TextBrush") : (Brush)FindResource("MutedBrush");
            button.FontWeight = key == page ? FontWeights.SemiBold : FontWeights.Normal;
        }
        if (page == "overview") RenderWaterfall();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e) => LoadRealData();
    private void Demo_Click(object sender, RoutedEventArgs e) => LoadDemoData();

    private void CopySummary_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(BootAnalysis.Verdict(_boots) +
                (_culprits.Count > 0
                    ? $" 头号元凶：{_culprits[0].DisplayName}（{_culprits[0].Kind}，累计多耗 {_culprits[0].TotalDegradationMs / 1000.0:0.0} 秒）。"
                    : ""));
            CaptionTitle.Text = "结论已复制";
        }
        catch { }
    }

    private void Export_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SaveFileDialog
        {
            Title = "导出 BootScope 报告",
            Filter = "Markdown 报告 (*.md)|*.md|文本文件 (*.txt)|*.txt",
            FileName = $"BootScope-Report-{DateTime.Now:yyyyMMdd-HHmm}.md",
        };
        if (dialog.ShowDialog(this) != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, BootAnalysis.BuildMarkdownReport(
                _boots, _culprits, Environment.MachineName, _isDemo));
            CaptionTitle.Text = "报告已导出";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"导出失败：{ex.Message}", "BootScope",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void StartupSearch_TextChanged(object sender, TextChangedEventArgs e) => RenderStartup();
    private void OpenStartupSettings_Click(object sender, RoutedEventArgs e) =>
        SystemInventory.OpenShell("ms-settings:startupapps");
    private void OpenServices_Click(object sender, RoutedEventArgs e) =>
        SystemInventory.OpenShell("services.msc");
    private void OpenEventViewer_Click(object sender, RoutedEventArgs e) =>
        SystemInventory.OpenShell("eventvwr.msc");

    // ---------- caption ----------

    private void Caption_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { ToggleMaximize(); return; }
        if (e.LeftButton == MouseButtonState.Pressed) DragMove();
    }

    private void ToggleMaximize()
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal : WindowState.Maximized;
    }

    private void ApplyWindowState()
    {
        bool maximized = WindowState == WindowState.Maximized;
        RootCard.Margin = new Thickness(maximized ? 0 : 8);
        RootCard.CornerRadius = new CornerRadius(maximized ? 0 : 20);
        Sidebar.CornerRadius = maximized
            ? new CornerRadius(0) : new CornerRadius(20, 0, 0, 20);
        MaximizeIcon.Data = Geometry.Parse(maximized
            ? "M3.2,0.7 H10.3 V7.8 H3.2 Z M0.7,3.2 H7.8 V10.3 H0.7 Z"
            : "M0.7,0.7 H10.3 V10.3 H0.7 Z");
        MaximizeButton.ToolTip = maximized ? "还原" : "最大化";
    }

    private void Minimize_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;
    private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
