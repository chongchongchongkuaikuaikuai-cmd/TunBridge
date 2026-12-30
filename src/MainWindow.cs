using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

[assembly: AssemblyTitle("TunBridge · Clash TUN 虚拟网卡桥接器")]
[assembly: AssemblyDescription("将本机 HTTP/SOCKS5 代理无缝桥接为系统级 Clash TUN 虚拟网卡")]
[assembly: AssemblyProduct("TunBridge")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace TunBridge
{
    public static class Program
    {
        private static Mutex _mutex;

        [STAThread]
        public static void Main(string[] args)
        {
            bool createdNew;
            _mutex = new Mutex(true, @"Local\TunBridge_SingleInstance_v1", out createdNew);
            if (!createdNew)
            {
                MessageBox.Show("TunBridge 已在运行中，请检查右下角系统托盘图标。", "TunBridge", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                MainWindow win = new MainWindow();
                app.MainWindow = win;
                if (!win.StartHidden) win.Show();
                app.Run();
            }
            finally
            {
                try { _mutex.ReleaseMutex(); } catch { }
                try { _mutex.Dispose(); } catch { }
            }
        }
    }

    public class MainWindow : Window
    {
        private TunConfig _cfg;
        private MihomoRunner _runner;
        private DispatcherTimer _statsTimer;
        private System.Windows.Forms.NotifyIcon _tray;
        private System.Windows.Forms.ToolStripMenuItem _trayToggleItem;
        private bool _forceExit;
        private bool _busy;
        private readonly Queue<string> _logLines = new Queue<string>();
        private const int MaxLogLines = 300;

        public bool StartHidden { get; private set; }

        // Dashboard controls
        private Ellipse _statusDot;
        private TextBlock _lblStatusTitle;
        private TextBlock _lblStatusSub;
        private Button _btnToggleTun;
        private TextBlock _lblUpSpeed;
        private TextBlock _lblDownSpeed;
        private TextBlock _lblConns;
        private TextBlock _lblTotalTraffic;
        private TextBlock _lblDetectedInfo;
        private RadioButton _rbModeRuleCn;
        private RadioButton _rbModeGlobal;
        private RadioButton _rbModeProcess;

        // Upstream & Network controls
        private ComboBox _cmbUpstreamType;
        private TextBox _txtUpstreamHost;
        private TextBox _txtUpstreamPort;
        private TextBox _txtUpstreamUser;
        private TextBox _txtUpstreamPass;
        private CheckBox _chkUpstreamUdp;
        private ComboBox _cmbInterface;
        private TextBox _txtMixedPort;
        private CheckBox _chkAllowLan;
        private CheckBox _chkTcpConcurrent;
        private CheckBox _chkUnifiedDelay;
        private TextBox _txtBypassProcesses;

        // TUN / DNS controls
        private ComboBox _cmbTunStack;
        private TextBox _txtTunDevice;
        private TextBox _txtTunMtu;
        private CheckBox _chkAutoRoute;
        private CheckBox _chkAutoRedirect;
        private CheckBox _chkStrictRoute;
        private CheckBox _chkDnsHijack;
        private CheckBox _chkEnableIpv6;
        private ComboBox _cmbDnsMode;
        private TextBox _txtFakeIpRange;
        private TextBox _txtDirectDns;
        private TextBox _txtRemoteDns;
        private TextBox _txtFakeIpFilter;
        private CheckBox _chkEnableSniffer;

        // Rules controls
        private CheckBox _chkBypassLan;
        private CheckBox _chkBypassCn;
        private TextBox _txtDirectRules;
        private TextBox _txtProxyRules;
        private TextBox _txtProxyOnlyProcs;

        // General & Logs controls
        private CheckBox _chkAutoStartWin;
        private CheckBox _chkAutoStartTun;
        private CheckBox _chkMinToTray;
        private CheckBox _chkStartMinTray;
        private ComboBox _cmbLogLevel;
        private TextBox _txtLogs;

        // Footer
        private TextBlock _lblFooterHint;
        private Button _btnApplyRestart;

        // Theme brushes
        private static readonly Brush BgDark = new SolidColorBrush(Color.FromRgb(15, 23, 42));
        private static readonly Brush BgCard = new SolidColorBrush(Color.FromRgb(30, 41, 59));
        private static readonly Brush BgInput = new SolidColorBrush(Color.FromRgb(15, 23, 42));
        private static readonly Brush BorderSubtle = new SolidColorBrush(Color.FromRgb(51, 65, 85));
        private static readonly Brush FgPrimary = new SolidColorBrush(Color.FromRgb(241, 245, 249));
        private static readonly Brush FgMuted = new SolidColorBrush(Color.FromRgb(148, 163, 184));
        private static readonly Brush AccentBlue = new SolidColorBrush(Color.FromRgb(14, 165, 233));
        private static readonly Brush AccentGreen = new SolidColorBrush(Color.FromRgb(16, 185, 129));
        private static readonly Brush AccentRed = new SolidColorBrush(Color.FromRgb(239, 68, 68));
        private static readonly Brush AccentAmber = new SolidColorBrush(Color.FromRgb(245, 158, 11));

        public MainWindow()
        {
            _cfg = TunConfig.Load(TunConfig.ConfigFilePath);
            StartHidden = _cfg.StartMinimizedToTray;

            _runner = new MihomoRunner();
            _runner.OnLog += AppendLogAsync;
            _runner.OnStateChanged += OnRunnerStateChanged;

            Title = "TunBridge · Clash TUN 虚拟网卡桥接器 v1.0";
            Width = 780;
            Height = 640;
            MinWidth = 720;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Background = BgDark;
            Foreground = FgPrimary;

            ApplyDarkStyles();
            BuildLayout();
            PopulateUIFromConfig();
            SetupTrayIcon();

            _statsTimer = new DispatcherTimer();
            _statsTimer.Interval = TimeSpan.FromSeconds(1);
            _statsTimer.Tick += OnStatsTick;
            _statsTimer.Start();

            Loaded += OnWindowLoaded;
            Closing += OnWindowClosing;

            // Run initial upstream detection in background
            RunAutoDetectAsync(false);
            if (_cfg.AutoStartTunOnLaunch && StartHidden)
            {
                BeginToggleTun(true);
            }
        }

        private void ApplyDarkStyles()
        {
            // Dark TabItem template for crisp readability on Windows 11 Aero theme
            string tabXaml =
                "<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' " +
                "xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='TabItem'>" +
                "<Setter Property='Foreground' Value='#94A3B8'/>" +
                "<Setter Property='FontSize' Value='12.5'/>" +
                "<Setter Property='Cursor' Value='Hand'/>" +
                "<Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TabItem'>" +
                "<Border Name='Bd' Background='#1E293B' BorderBrush='#334155' BorderThickness='1,1,1,0' CornerRadius='6,6,0,0' Margin='0,0,4,0' Padding='14,7,14,7'>" +
                "<ContentPresenter ContentSource='Header' HorizontalAlignment='Center' VerticalAlignment='Center'/>" +
                "</Border>" +
                "<ControlTemplate.Triggers>" +
                "<Trigger Property='IsSelected' Value='True'>" +
                "<Setter TargetName='Bd' Property='Background' Value='#0EA5E9'/>" +
                "<Setter TargetName='Bd' Property='BorderBrush' Value='#38BDF8'/>" +
                "<Setter Property='Foreground' Value='#FFFFFF'/>" +
                "<Setter Property='FontWeight' Value='SemiBold'/>" +
                "</Trigger>" +
                "<Trigger Property='IsMouseOver' Value='True'>" +
                "<Setter TargetName='Bd' Property='BorderBrush' Value='#38BDF8'/>" +
                "</Trigger>" +
                "</ControlTemplate.Triggers>" +
                "</ControlTemplate></Setter.Value></Setter></Style>";
            Resources.Add(typeof(TabItem), (Style)System.Windows.Markup.XamlReader.Parse(tabXaml));

            Style cbiStyle = new Style(typeof(ComboBoxItem));
            cbiStyle.Setters.Add(new Setter(Control.BackgroundProperty, BgCard));
            cbiStyle.Setters.Add(new Setter(Control.ForegroundProperty, FgPrimary));
            cbiStyle.Setters.Add(new Setter(Control.PaddingProperty, new Thickness(8, 5, 8, 5)));
            Trigger hover = new Trigger { Property = ComboBoxItem.IsHighlightedProperty, Value = true };
            hover.Setters.Add(new Setter(Control.BackgroundProperty, AccentBlue));
            hover.Setters.Add(new Setter(Control.ForegroundProperty, Brushes.White));
            cbiStyle.Triggers.Add(hover);
            Resources.Add(typeof(ComboBoxItem), cbiStyle);

            Style cbStyle = new Style(typeof(CheckBox));
            cbStyle.Setters.Add(new Setter(Control.ForegroundProperty, FgPrimary));
            cbStyle.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            cbStyle.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(0, 4, 0, 4)));
            Resources.Add(typeof(CheckBox), cbStyle);

            Style rbStyle = new Style(typeof(RadioButton));
            rbStyle.Setters.Add(new Setter(Control.ForegroundProperty, FgPrimary));
            rbStyle.Setters.Add(new Setter(Control.FontSizeProperty, 12.5));
            Resources.Add(typeof(RadioButton), rbStyle);
        }

        private void BuildLayout()
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // Top Header
            Border header = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(18, 12, 18, 12)
            };
            DockPanel hd = new DockPanel();

            StackPanel titleBox = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            _statusDot = new Ellipse { Width = 12, Height = 12, Fill = FgMuted, Margin = new Thickness(0, 1, 10, 0) };
            titleBox.Children.Add(_statusDot);

            StackPanel titles = new StackPanel();
            _lblStatusTitle = new TextBlock { Text = "TunBridge · 已停止", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White };
            _lblStatusSub = new TextBlock { Text = "内核: Mihomo v1.19.36 + Wintun · 零回环系统级透明代理桥接", FontSize = 11.5, Foreground = FgMuted, Margin = new Thickness(0, 2, 0, 0) };
            titles.Children.Add(_lblStatusTitle);
            titles.Children.Add(_lblStatusSub);
            titleBox.Children.Add(titles);
            DockPanel.SetDock(titleBox, Dock.Left);
            hd.Children.Add(titleBox);

            _btnToggleTun = CreatePrimaryButton("开启 Clash TUN", AccentBlue, 136, 36);
            _btnToggleTun.Click += delegate { BeginToggleTun(!_runner.IsRunning); };
            DockPanel.SetDock(_btnToggleTun, Dock.Right);
            hd.Children.Add(_btnToggleTun);
            header.Child = hd;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            // Tabs
            TabControl tabs = new TabControl
            {
                Background = BgDark,
                BorderThickness = new Thickness(0),
                Margin = new Thickness(12, 10, 12, 6)
            };
            tabs.Items.Add(MakeTab("控制台", BuildDashboardTab()));
            tabs.Items.Add(MakeTab("上游与网络", BuildUpstreamTab()));
            tabs.Items.Add(MakeTab("TUN / DNS", BuildTunDnsTab()));
            tabs.Items.Add(MakeTab("分流规则", BuildRulesTab()));
            tabs.Items.Add(MakeTab("常规与日志", BuildGeneralLogsTab()));

            Grid.SetRow(tabs, 1);
            root.Children.Add(tabs);

            // Footer
            Border footer = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(0, 1, 0, 0),
                Padding = new Thickness(16, 10, 16, 10)
            };
            DockPanel fd = new DockPanel();
            _lblFooterHint = new TextBlock
            {
                Text = "配置文件: " + TunConfig.ConfigFilePath,
                FontSize = 11,
                Foreground = FgMuted,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            };
            DockPanel.SetDock(_lblFooterHint, Dock.Left);
            fd.Children.Add(_lblFooterHint);

            StackPanel fBtns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button btnSave = CreateSecondaryButton("保存设置", 92, 30);
            btnSave.Margin = new Thickness(0, 0, 8, 0);
            btnSave.Click += delegate
            {
                if (SaveUIToConfig(true))
                {
                    SetFooterHint("设置已保存到 " + TunConfig.ConfigFilePath);
                }
            };
            _btnApplyRestart = CreatePrimaryButton("应用并重启 TUN", AccentGreen, 128, 30);
            _btnApplyRestart.Click += delegate
            {
                if (SaveUIToConfig(true))
                {
                    BeginToggleTun(true);
                }
            };
            fBtns.Children.Add(btnSave);
            fBtns.Children.Add(_btnApplyRestart);
            fd.Children.Add(fBtns);
            footer.Child = fd;
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);

            Content = root;
        }

        private TabItem MakeTab(string header, UIElement content)
        {
            return new TabItem
            {
                Header = header,
                Content = content
            };
        }

        private UIElement BuildDashboardTab()
        {
            ScrollViewer sv = MakeScroll();
            StackPanel sp = new StackPanel { Margin = new Thickness(6, 10, 6, 10) };

            // Live metrics row
            Grid statsGrid = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            for (int i = 0; i < 4; i++) statsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            statsGrid.Children.Add(MakeMetricCard("实时下载", "0 B/s", out _lblDownSpeed, AccentBlue, 0));
            statsGrid.Children.Add(MakeMetricCard("实时上传", "0 B/s", out _lblUpSpeed, AccentGreen, 1));
            statsGrid.Children.Add(MakeMetricCard("活跃连接", "0", out _lblConns, AccentAmber, 2));
            statsGrid.Children.Add(MakeMetricCard("累计流量", "0 MB", out _lblTotalTraffic, FgPrimary, 3));
            sp.Children.Add(statsGrid);

            // Routing mode card
            Border modeCard = MakeCard("分流模式");
            StackPanel mp = (StackPanel)modeCard.Child;
            _rbModeRuleCn = new RadioButton { GroupName = "RouteMode", Content = "规则分流（推荐） — 绕过局域网与中国大陆直连，海外/Google/Antigravity 自动走上游代理", Margin = new Thickness(0, 4, 0, 6) };
            _rbModeGlobal = new RadioButton { GroupName = "RouteMode", Content = "全局接管 — 除防回环进程、局域网与自定义直连规则外，全部系统流量走上游代理", Margin = new Thickness(0, 4, 0, 6) };
            _rbModeProcess = new RadioButton { GroupName = "RouteMode", Content = "仅代理指定进程 — 仅白名单进程（如 Antigravity / gmail / gdrive）走代理，游戏与其余软件零干扰", Margin = new Thickness(0, 4, 0, 2) };
            mp.Children.Add(_rbModeRuleCn);
            mp.Children.Add(_rbModeGlobal);
            mp.Children.Add(_rbModeProcess);
            sp.Children.Add(modeCard);

            // Upstream auto-detect & quick test card
            Border probeCard = MakeCard("上游代理快速探测与诊断");
            StackPanel pp = (StackPanel)probeCard.Child;
            _lblDetectedInfo = new TextBlock
            {
                Text = "正在探测本机活跃代理端口...",
                FontSize = 12.5,
                Foreground = FgPrimary,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 2, 0, 10)
            };
            pp.Children.Add(_lblDetectedInfo);

            StackPanel pBtns = new StackPanel { Orientation = Orientation.Horizontal };
            Button btnDetect = CreateSecondaryButton("重新探测并自动填入", 150, 30);
            btnDetect.Margin = new Thickness(0, 0, 10, 0);
            btnDetect.Click += delegate { RunAutoDetectAsync(true); };

            Button btnTestUp = CreateSecondaryButton("测试当前上游连通性", 150, 30);
            btnTestUp.Margin = new Thickness(0, 0, 10, 0);
            btnTestUp.Click += OnTestUpstreamClick;

            Button btnClearSysProxyNote = CreateSecondaryButton("查看防回环原理", 120, 30);
            btnClearSysProxyNote.Click += delegate
            {
                MessageBox.Show(this,
                    "TunBridge 通过以下三重机制彻底避免套娃回环：\n\n" +
                    "1. 自动识别上游代理进程（如 xray.exe 等常见代理客户端），将其 PROCESS-NAME 规则置顶为 DIRECT；\n" +
                    "2. Mihomo 绑定物理出口网卡（auto-detect-interface 或手动锁定），DIRECT 流量直出物理网卡不进 Wintun；\n" +
                    "3. 私有局域网网段（192.168.0.0/16 等）写入 route-exclude-address，本地 NAS / HachiMic / ComfyUI 永远直连。\n\n" +
                    "此外，进程受 Windows 内核 JobObject 守护，关闭或强杀主程序时虚拟网卡会自动回收，不会断网。",
                    "防回环与安全机制", MessageBoxButton.OK, MessageBoxImage.Information);
            };

            pBtns.Children.Add(btnDetect);
            pBtns.Children.Add(btnTestUp);
            pBtns.Children.Add(btnClearSysProxyNote);
            pp.Children.Add(pBtns);
            sp.Children.Add(probeCard);

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildUpstreamTab()
        {
            ScrollViewer sv = MakeScroll();
            StackPanel sp = new StackPanel { Margin = new Thickness(6, 10, 6, 10) };

            Border upCard = MakeCard("上游代理服务器（指向你现有的代理客户端）");
            StackPanel up = (StackPanel)upCard.Child;

            Grid g1 = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(130) });
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(110) });

            _cmbUpstreamType = MakeDarkCombo(new string[] { "socks5", "http" });
            _txtUpstreamHost = MakeDarkTextBox("127.0.0.1");
            _txtUpstreamPort = MakeDarkTextBox("10808");

            AddLabeledCell(g1, 0, "协议类型", _cmbUpstreamType, 0, 8);
            AddLabeledCell(g1, 1, "上游主机地址", _txtUpstreamHost, 0, 8);
            AddLabeledCell(g1, 2, "端口", _txtUpstreamPort, 0, 0);
            up.Children.Add(g1);

            Grid g2 = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            g2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _txtUpstreamUser = MakeDarkTextBox("");
            _txtUpstreamPass = MakeDarkTextBox("");
            AddLabeledCell(g2, 0, "用户名（可选，无认证留空）", _txtUpstreamUser, 0, 8);
            AddLabeledCell(g2, 1, "密码（可选）", _txtUpstreamPass, 0, 0);
            up.Children.Add(g2);

            _chkUpstreamUdp = new CheckBox { Content = "启用上游 UDP 转发（仅 SOCKS5 有效；若你原客户端 10808 可用推荐选 SOCKS5 + UDP）" };
            up.Children.Add(_chkUpstreamUdp);
            sp.Children.Add(upCard);

            Border netCard = MakeCard("出口物理网卡与本地代理端口");
            StackPanel np = (StackPanel)netCard.Child;

            Grid g3 = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            g3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g3.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(140) });

            _cmbInterface = MakeDarkCombo(NetworkHelper.GetPhysicalInterfaces().ToArray());
            Button btnRefNic = CreateSecondaryButton("刷新网卡", 82, 30);
            btnRefNic.VerticalAlignment = VerticalAlignment.Bottom;
            btnRefNic.Margin = new Thickness(6, 0, 10, 0);
            btnRefNic.Click += delegate
            {
                string cur = _cmbInterface.SelectedItem as string;
                _cmbInterface.Items.Clear();
                foreach (string n in NetworkHelper.GetPhysicalInterfaces()) _cmbInterface.Items.Add(n);
                if (!string.IsNullOrEmpty(cur) && _cmbInterface.Items.Contains(cur)) _cmbInterface.SelectedItem = cur;
                else _cmbInterface.SelectedIndex = 0;
            };
            _txtMixedPort = MakeDarkTextBox("17890");

            AddLabeledCell(g3, 0, "物理出口网卡（AUTO 自动选择，或锁定具体网卡防回环）", _cmbInterface, 0, 0);
            Grid.SetColumn(btnRefNic, 1);
            g3.Children.Add(btnRefNic);
            AddLabeledCell(g3, 2, "本地混合端口 (0=关)", _txtMixedPort, 0, 0);
            np.Children.Add(g3);

            WrapPanel flags = new WrapPanel { Margin = new Thickness(0, 2, 0, 0) };
            _chkAllowLan = new CheckBox { Content = "允许局域网设备连接混合端口 (allow-lan)", Margin = new Thickness(0, 4, 22, 4) };
            _chkTcpConcurrent = new CheckBox { Content = "TCP 并发连接 (tcp-concurrent)", Margin = new Thickness(0, 4, 22, 4) };
            _chkUnifiedDelay = new CheckBox { Content = "统一延迟测算 (unified-delay)", Margin = new Thickness(0, 4, 0, 4) };
            flags.Children.Add(_chkAllowLan);
            flags.Children.Add(_chkTcpConcurrent);
            flags.Children.Add(_chkUnifiedDelay);
            np.Children.Add(flags);
            sp.Children.Add(netCard);

            Border bypassCard = MakeCard("防回环强制直连进程（上游代理本体及内核进程，每行一个 .exe）");
            StackPanel bp = (StackPanel)bypassCard.Child;
            _txtBypassProcesses = MakeMultilineBox(92);
            bp.Children.Add(_txtBypassProcesses);
            Button btnAddDet = CreateSecondaryButton("探测本机代理进程并追加到防回环列表", 240, 28);
            btnAddDet.Margin = new Thickness(0, 8, 0, 0);
            btnAddDet.HorizontalAlignment = HorizontalAlignment.Left;
            btnAddDet.Click += delegate { RunAutoDetectAsync(true); };
            bp.Children.Add(btnAddDet);
            sp.Children.Add(bypassCard);

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildTunDnsTab()
        {
            ScrollViewer sv = MakeScroll();
            StackPanel sp = new StackPanel { Margin = new Thickness(6, 10, 6, 10) };

            Border tunCard = MakeCard("TUN 虚拟网卡核心参数");
            StackPanel tp = (StackPanel)tunCard.Child;

            Grid g1 = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g1.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });

            _cmbTunStack = MakeDarkCombo(new string[] { "mixed", "system", "gvisor" });
            _txtTunDevice = MakeDarkTextBox("TunBridge");
            _txtTunMtu = MakeDarkTextBox("9000");

            AddLabeledCell(g1, 0, "协议栈 (stack)", _cmbTunStack, 0, 8);
            AddLabeledCell(g1, 1, "虚拟网卡名称 (device)", _txtTunDevice, 0, 8);
            AddLabeledCell(g1, 2, "MTU (1280-9000)", _txtTunMtu, 0, 0);
            tp.Children.Add(g1);

            WrapPanel tunFlags = new WrapPanel();
            _chkAutoRoute = new CheckBox { Content = "自动写入系统路由 (auto-route)", Margin = new Thickness(0, 4, 18, 4) };
            _chkStrictRoute = new CheckBox { Content = "严格路由防泄漏 (strict-route)", Margin = new Thickness(0, 4, 18, 4) };
            _chkDnsHijack = new CheckBox { Content = "劫持系统 DNS 53 端口 (dns-hijack)", Margin = new Thickness(0, 4, 18, 4) };
            _chkAutoRedirect = new CheckBox { Content = "自动重定向 (auto-redirect)", Margin = new Thickness(0, 4, 18, 4) };
            _chkEnableIpv6 = new CheckBox { Content = "启用 IPv6 代理（若上游不支持 IPv6 建议保持关闭）", Margin = new Thickness(0, 4, 18, 4) };
            _chkEnableSniffer = new CheckBox { Content = "启用流量域名嗅探 Sniffer（HTTP/TLS/QUIC）", Margin = new Thickness(0, 4, 0, 4) };
            tunFlags.Children.Add(_chkAutoRoute);
            tunFlags.Children.Add(_chkStrictRoute);
            tunFlags.Children.Add(_chkDnsHijack);
            tunFlags.Children.Add(_chkAutoRedirect);
            tunFlags.Children.Add(_chkEnableIpv6);
            tunFlags.Children.Add(_chkEnableSniffer);
            tp.Children.Add(tunFlags);
            sp.Children.Add(tunCard);

            Border dnsCard = MakeCard("DNS 解析与 Fake-IP 设置");
            StackPanel dp = (StackPanel)dnsCard.Child;

            Grid g2 = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            g2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(160) });
            g2.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _cmbDnsMode = MakeDarkCombo(new string[] { "fake-ip", "redir-host" });
            _txtFakeIpRange = MakeDarkTextBox("198.18.0.1/16");
            AddLabeledCell(g2, 0, "DNS 增强模式", _cmbDnsMode, 0, 8);
            AddLabeledCell(g2, 1, "Fake-IP 网段", _txtFakeIpRange, 0, 0);
            dp.Children.Add(g2);

            Grid g3 = new Grid { Margin = new Thickness(0, 2, 0, 8) };
            g3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g3.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _txtDirectDns = MakeDarkTextBox("223.5.5.5, 119.29.29.29");
            _txtRemoteDns = MakeDarkTextBox("https://dns.google/dns-query, https://cloudflare-dns.com/dns-query");
            AddLabeledCell(g3, 0, "国内直连 DNS（逗号分隔）", _txtDirectDns, 0, 8);
            AddLabeledCell(g3, 1, "海外解析 DNS（redir-host 时经上游转发）", _txtRemoteDns, 0, 0);
            dp.Children.Add(g3);

            dp.Children.Add(new TextBlock { Text = "Fake-IP 过滤域名（不返回假 IP 的域名，每行一条）", FontSize = 11.5, Foreground = FgMuted, Margin = new Thickness(0, 2, 0, 4) });
            _txtFakeIpFilter = MakeMultilineBox(96);
            dp.Children.Add(_txtFakeIpFilter);
            sp.Children.Add(dnsCard);

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildRulesTab()
        {
            ScrollViewer sv = MakeScroll();
            StackPanel sp = new StackPanel { Margin = new Thickness(6, 10, 6, 10) };

            Border baseCard = MakeCard("基础绕过开关");
            StackPanel bp = (StackPanel)baseCard.Child;
            _chkBypassLan = new CheckBox { Content = "绕过局域网与私有网段（保护本地 NAS 192.168.x.x、HachiMic、ComfyUI 始终直连）" };
            _chkBypassCn = new CheckBox { Content = "规则分流模式下绕过中国大陆网站与 IP（内置 GeoSite CN + GeoIP CN，离线秒生效）" };
            bp.Children.Add(_chkBypassLan);
            bp.Children.Add(_chkBypassCn);
            sp.Children.Add(baseCard);

            Grid split = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            split.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            Border dirCard = MakeCard("强制直连域名 / IP（每行一条）");
            dirCard.Margin = new Thickness(0, 0, 6, 0);
            _txtDirectRules = MakeMultilineBox(115);
            ((StackPanel)dirCard.Child).Children.Add(_txtDirectRules);
            Grid.SetColumn(dirCard, 0);
            split.Children.Add(dirCard);

            Border prxCard = MakeCard("强制代理域名 / IP（每行一条）");
            prxCard.Margin = new Thickness(6, 0, 0, 0);
            _txtProxyRules = MakeMultilineBox(115);
            ((StackPanel)prxCard.Child).Children.Add(_txtProxyRules);
            Grid.SetColumn(prxCard, 1);
            split.Children.Add(prxCard);
            sp.Children.Add(split);

            Border procCard = MakeCard("「仅代理指定进程」模式白名单（每行一个 .exe，仅在该模式下生效）");
            StackPanel pp = (StackPanel)procCard.Child;
            _txtProxyOnlyProcs = MakeMultilineBox(96);
            pp.Children.Add(_txtProxyOnlyProcs);
            Button btnPickProc = CreateSecondaryButton("从当前运行进程中选取添加...", 196, 28);
            btnPickProc.Margin = new Thickness(0, 8, 0, 0);
            btnPickProc.HorizontalAlignment = HorizontalAlignment.Left;
            btnPickProc.Click += OnPickProcessClick;
            pp.Children.Add(btnPickProc);
            sp.Children.Add(procCard);

            sv.Content = sp;
            return sv;
        }

        private UIElement BuildGeneralLogsTab()
        {
            Grid g = new Grid { Margin = new Thickness(6, 10, 6, 6) };
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            Border genCard = MakeCard("程序行为与开机自启");
            StackPanel gp = (StackPanel)genCard.Child;
            WrapPanel wp = new WrapPanel();
            _chkAutoStartWin = new CheckBox { Content = "开机自动启动（管理员免 UAC 静默自启）", Margin = new Thickness(0, 4, 24, 4) };
            _chkAutoStartWin.Click += delegate
            {
                bool target = _chkAutoStartWin.IsChecked == true;
                if (!AutoStartHelper.SetEnabled(target))
                {
                    MessageBox.Show(this, "设置开机自启计划任务失败，请检查权限或安全软件拦截。", "提示", MessageBoxButton.OK, MessageBoxImage.Warning);
                    _chkAutoStartWin.IsChecked = AutoStartHelper.IsEnabled();
                }
                else
                {
                    SetFooterHint(target ? "已开启管理员免 UAC 开机自启任务" : "已关闭开机自启任务");
                }
            };
            _chkAutoStartTun = new CheckBox { Content = "启动 TunBridge 后自动开启 TUN", Margin = new Thickness(0, 4, 24, 4) };
            _chkMinToTray = new CheckBox { Content = "点击关闭按钮时最小化到系统托盘", Margin = new Thickness(0, 4, 24, 4) };
            _chkStartMinTray = new CheckBox { Content = "启动时最小化到托盘", Margin = new Thickness(0, 4, 0, 4) };
            wp.Children.Add(_chkAutoStartWin);
            wp.Children.Add(_chkAutoStartTun);
            wp.Children.Add(_chkMinToTray);
            wp.Children.Add(_chkStartMinTray);
            gp.Children.Add(wp);

            StackPanel toolsRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            toolsRow.Children.Add(new TextBlock { Text = "内核日志级别: ", VerticalAlignment = VerticalAlignment.Center, Foreground = FgMuted, FontSize = 12 });
            _cmbLogLevel = MakeDarkCombo(new string[] { "info", "warning", "error", "debug", "silent" });
            _cmbLogLevel.Width = 96;
            _cmbLogLevel.Margin = new Thickness(4, 0, 12, 0);
            toolsRow.Children.Add(_cmbLogLevel);

            Button btnViewYaml = CreateSecondaryButton("查看 config.yaml", 118, 28);
            btnViewYaml.Margin = new Thickness(0, 0, 8, 0);
            btnViewYaml.Click += OnViewYamlClick;

            Button btnOpenDir = CreateSecondaryButton("打开目录", 78, 28);
            btnOpenDir.Margin = new Thickness(0, 0, 8, 0);
            btnOpenDir.Click += delegate { try { Process.Start("explorer.exe", TunConfig.GetDataDir()); } catch { } };

            Button btnExport = CreateSecondaryButton("导出配置", 78, 28);
            btnExport.Margin = new Thickness(0, 0, 8, 0);
            btnExport.Click += OnExportConfigClick;

            Button btnImport = CreateSecondaryButton("导入配置", 78, 28);
            btnImport.Margin = new Thickness(0, 0, 8, 0);
            btnImport.Click += OnImportConfigClick;

            Button btnReset = CreateSecondaryButton("恢复默认", 78, 28);
            btnReset.Click += delegate
            {
                if (MessageBox.Show(this, "确定将所有设置恢复为出厂默认值吗？", "确认重置", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    _cfg = new TunConfig();
                    PopulateUIFromConfig();
                    _cfg.Save(TunConfig.ConfigFilePath);
                    SetFooterHint("已恢复默认配置");
                }
            };

            toolsRow.Children.Add(btnViewYaml);
            toolsRow.Children.Add(btnOpenDir);
            toolsRow.Children.Add(btnExport);
            toolsRow.Children.Add(btnImport);
            toolsRow.Children.Add(btnReset);
            gp.Children.Add(toolsRow);

            Grid.SetRow(genCard, 0);
            g.Children.Add(genCard);

            DockPanel logHeader = new DockPanel { Margin = new Thickness(2, 0, 2, 4) };
            TextBlock lhTitle = new TextBlock { Text = "实时运行日志 (Mihomo + TunBridge)", FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = FgMuted, VerticalAlignment = VerticalAlignment.Center };
            Button btnClearLog = CreateSecondaryButton("清空日志", 74, 24);
            btnClearLog.Click += delegate { _logLines.Clear(); _txtLogs.Text = ""; };
            DockPanel.SetDock(btnClearLog, Dock.Right);
            logHeader.Children.Add(btnClearLog);
            logHeader.Children.Add(lhTitle);
            Grid.SetRow(logHeader, 1);
            g.Children.Add(logHeader);

            _txtLogs = new TextBox
            {
                IsReadOnly = true,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = new SolidColorBrush(Color.FromRgb(10, 15, 28)),
                Foreground = new SolidColorBrush(Color.FromRgb(186, 230, 253)),
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11.5,
                Padding = new Thickness(8)
            };
            Grid.SetRow(_txtLogs, 2);
            g.Children.Add(_txtLogs);
            return g;
        }

        private void PopulateUIFromConfig()
        {
            _rbModeRuleCn.IsChecked = (_cfg.RoutingMode == "rule_cn");
            _rbModeGlobal.IsChecked = (_cfg.RoutingMode == "global");
            _rbModeProcess.IsChecked = (_cfg.RoutingMode == "process_only");

            _cmbUpstreamType.SelectedItem = _cfg.UpstreamType;
            if (_cmbUpstreamType.SelectedIndex < 0) _cmbUpstreamType.SelectedIndex = 0;
            _txtUpstreamHost.Text = _cfg.UpstreamHost;
            _txtUpstreamPort.Text = _cfg.UpstreamPort.ToString();
            _txtUpstreamUser.Text = _cfg.UpstreamUser;
            _txtUpstreamPass.Text = _cfg.UpstreamPass;
            _chkUpstreamUdp.IsChecked = _cfg.UpstreamUdp;

            if (!_cmbInterface.Items.Contains(_cfg.InterfaceName)) _cmbInterface.Items.Add(_cfg.InterfaceName);
            _cmbInterface.SelectedItem = _cfg.InterfaceName;
            _txtMixedPort.Text = _cfg.MixedPort.ToString();
            _chkAllowLan.IsChecked = _cfg.AllowLan;
            _chkTcpConcurrent.IsChecked = _cfg.TcpConcurrent;
            _chkUnifiedDelay.IsChecked = _cfg.UnifiedDelay;
            _txtBypassProcesses.Text = _cfg.BypassProcesses;

            _cmbTunStack.SelectedItem = _cfg.TunStack;
            if (_cmbTunStack.SelectedIndex < 0) _cmbTunStack.SelectedIndex = 0;
            _txtTunDevice.Text = _cfg.TunDevice;
            _txtTunMtu.Text = _cfg.TunMtu.ToString();
            _chkAutoRoute.IsChecked = _cfg.AutoRoute;
            _chkAutoRedirect.IsChecked = _cfg.AutoRedirect;
            _chkStrictRoute.IsChecked = _cfg.StrictRoute;
            _chkDnsHijack.IsChecked = _cfg.DnsHijack;
            _chkEnableIpv6.IsChecked = _cfg.EnableIpv6;

            _cmbDnsMode.SelectedItem = _cfg.DnsMode;
            if (_cmbDnsMode.SelectedIndex < 0) _cmbDnsMode.SelectedIndex = 0;
            _txtFakeIpRange.Text = _cfg.FakeIpRange;
            _txtDirectDns.Text = _cfg.DirectDns;
            _txtRemoteDns.Text = _cfg.RemoteDns;
            _txtFakeIpFilter.Text = _cfg.FakeIpFilter;
            _chkEnableSniffer.IsChecked = _cfg.EnableSniffer;

            _chkBypassLan.IsChecked = _cfg.BypassLan;
            _chkBypassCn.IsChecked = _cfg.BypassCn;
            _txtDirectRules.Text = _cfg.DirectRules;
            _txtProxyRules.Text = _cfg.ProxyRules;
            _txtProxyOnlyProcs.Text = _cfg.ProxyOnlyProcesses;

            _chkAutoStartWin.IsChecked = AutoStartHelper.IsEnabled();
            _chkAutoStartTun.IsChecked = _cfg.AutoStartTunOnLaunch;
            _chkMinToTray.IsChecked = _cfg.MinimizeToTrayOnClose;
            _chkStartMinTray.IsChecked = _cfg.StartMinimizedToTray;
            _cmbLogLevel.SelectedItem = _cfg.LogLevel;
            if (_cmbLogLevel.SelectedIndex < 0) _cmbLogLevel.SelectedIndex = 0;
        }

        private bool SaveUIToConfig(bool writeDisk)
        {
            int port;
            if (!int.TryParse(_txtUpstreamPort.Text.Trim(), out port) || port < 1 || port > 65535)
            {
                MessageBox.Show(this, "上游端口必须是 1 - 65535 之间的整数。", "输入错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            int mixed;
            if (!int.TryParse(_txtMixedPort.Text.Trim(), out mixed) || mixed < 0 || mixed > 65535)
            {
                MessageBox.Show(this, "本地混合端口必须是 0 - 65535 之间的整数（0 表示关闭）。", "输入错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }
            int mtu;
            if (!int.TryParse(_txtTunMtu.Text.Trim(), out mtu) || mtu < 1280 || mtu > 65535)
            {
                MessageBox.Show(this, "MTU 必须是 1280 - 65535 之间的整数（推荐 9000 或 1500）。", "输入错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            if (_rbModeGlobal.IsChecked == true) _cfg.RoutingMode = "global";
            else if (_rbModeProcess.IsChecked == true) _cfg.RoutingMode = "process_only";
            else _cfg.RoutingMode = "rule_cn";

            _cfg.UpstreamType = (_cmbUpstreamType.SelectedItem as string) ?? "socks5";
            _cfg.UpstreamHost = string.IsNullOrEmpty(_txtUpstreamHost.Text.Trim()) ? "127.0.0.1" : _txtUpstreamHost.Text.Trim();
            _cfg.UpstreamPort = port;
            _cfg.UpstreamUser = _txtUpstreamUser.Text.Trim();
            _cfg.UpstreamPass = _txtUpstreamPass.Text.Trim();
            _cfg.UpstreamUdp = _chkUpstreamUdp.IsChecked == true;

            _cfg.InterfaceName = (_cmbInterface.SelectedItem as string) ?? "AUTO";
            _cfg.MixedPort = mixed;
            _cfg.AllowLan = _chkAllowLan.IsChecked == true;
            _cfg.TcpConcurrent = _chkTcpConcurrent.IsChecked == true;
            _cfg.UnifiedDelay = _chkUnifiedDelay.IsChecked == true;
            _cfg.BypassProcesses = _txtBypassProcesses.Text.Replace("\r\n", "\n").Trim();

            _cfg.TunStack = (_cmbTunStack.SelectedItem as string) ?? "mixed";
            _cfg.TunDevice = string.IsNullOrEmpty(_txtTunDevice.Text.Trim()) ? "TunBridge" : _txtTunDevice.Text.Trim();
            _cfg.TunMtu = mtu;
            _cfg.AutoRoute = _chkAutoRoute.IsChecked == true;
            _cfg.AutoRedirect = _chkAutoRedirect.IsChecked == true;
            _cfg.StrictRoute = _chkStrictRoute.IsChecked == true;
            _cfg.DnsHijack = _chkDnsHijack.IsChecked == true;
            _cfg.EnableIpv6 = _chkEnableIpv6.IsChecked == true;

            _cfg.DnsMode = (_cmbDnsMode.SelectedItem as string) ?? "fake-ip";
            _cfg.FakeIpRange = string.IsNullOrEmpty(_txtFakeIpRange.Text.Trim()) ? "198.18.0.1/16" : _txtFakeIpRange.Text.Trim();
            _cfg.DirectDns = _txtDirectDns.Text.Trim();
            _cfg.RemoteDns = _txtRemoteDns.Text.Trim();
            _cfg.FakeIpFilter = _txtFakeIpFilter.Text.Replace("\r\n", "\n").Trim();
            _cfg.EnableSniffer = _chkEnableSniffer.IsChecked == true;

            _cfg.BypassLan = _chkBypassLan.IsChecked == true;
            _cfg.BypassCn = _chkBypassCn.IsChecked == true;
            _cfg.DirectRules = _txtDirectRules.Text.Replace("\r\n", "\n").Trim();
            _cfg.ProxyRules = _txtProxyRules.Text.Replace("\r\n", "\n").Trim();
            _cfg.ProxyOnlyProcesses = _txtProxyOnlyProcs.Text.Replace("\r\n", "\n").Trim();

            _cfg.AutoStartTunOnLaunch = _chkAutoStartTun.IsChecked == true;
            _cfg.MinimizeToTrayOnClose = _chkMinToTray.IsChecked == true;
            _cfg.StartMinimizedToTray = _chkStartMinTray.IsChecked == true;
            _cfg.LogLevel = (_cmbLogLevel.SelectedItem as string) ?? "info";

            if (writeDisk)
            {
                try { _cfg.Save(TunConfig.ConfigFilePath); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "保存配置失败：" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    return false;
                }
            }
            return true;
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (_cfg.AutoStartTunOnLaunch && !StartHidden && !_runner.IsRunning)
            {
                BeginToggleTun(true);
            }
        }

        private void BeginToggleTun(bool start)
        {
            if (_busy) return;
            if (start && !SaveUIToConfig(true)) return;

            _busy = true;
            _btnToggleTun.IsEnabled = false;
            _btnApplyRestart.IsEnabled = false;
            _btnToggleTun.Content = start ? "正在启动..." : "正在停止...";
            _statusDot.Fill = AccentAmber;

            Thread t = new Thread(delegate()
            {
                string err = "";
                bool ok = true;
                if (start)
                {
                    ok = _runner.Start(_cfg, out err);
                }
                else
                {
                    _runner.Stop();
                }

                Dispatcher.BeginInvoke((Action)delegate()
                {
                    _busy = false;
                    _btnToggleTun.IsEnabled = true;
                    _btnApplyRestart.IsEnabled = true;
                    UpdateStatusVisuals(_runner.IsRunning);
                    if (start && !ok)
                    {
                        SetFooterHint("启动失败：" + err);
                        if (IsVisible) MessageBox.Show(this, err, "无法启动 Clash TUN", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    else
                    {
                        SetFooterHint(start ? "Clash TUN 已就绪并接管系统流量" : "Clash TUN 已停止，网络已恢复直连");
                    }
                });
            });
            t.IsBackground = true;
            t.Start();
        }

        private void OnRunnerStateChanged(bool running)
        {
            Dispatcher.BeginInvoke((Action)delegate() { UpdateStatusVisuals(running); });
        }

        private void UpdateStatusVisuals(bool running)
        {
            string modeLabel = _cfg.RoutingMode == "global" ? "全局接管" : (_cfg.RoutingMode == "process_only" ? "仅指定进程" : "规则分流");
            if (running)
            {
                _statusDot.Fill = AccentGreen;
                _lblStatusTitle.Text = "TunBridge · 运行中 (" + modeLabel + ")";
                _lblStatusSub.Text = string.Format("上游 {0}://{1}:{2}  ·  TUN: {3} ({4})  ·  DNS: {5}  ·  IPv6: {6}",
                    _cfg.UpstreamType, _cfg.UpstreamHost, _cfg.UpstreamPort, _cfg.TunDevice, _cfg.TunStack, _cfg.DnsMode, _cfg.EnableIpv6 ? "开" : "关");
                _btnToggleTun.Content = "停止 Clash TUN";
                _btnToggleTun.Background = AccentRed;
                if (_tray != null) _tray.Text = "TunBridge · 运行中 (" + modeLabel + ")";
                if (_trayToggleItem != null) _trayToggleItem.Text = "停止 Clash TUN";
            }
            else
            {
                _statusDot.Fill = FgMuted;
                _lblStatusTitle.Text = "TunBridge · 已停止";
                _lblStatusSub.Text = "内核: Mihomo v1.19.36 + Wintun · 点击右上角按钮一键开启虚拟网卡";
                _btnToggleTun.Content = "开启 Clash TUN";
                _btnToggleTun.Background = AccentBlue;
                _lblDownSpeed.Text = "0 B/s";
                _lblUpSpeed.Text = "0 B/s";
                _lblConns.Text = "0";
                if (_tray != null) _tray.Text = "TunBridge · 已停止";
                if (_trayToggleItem != null) _trayToggleItem.Text = "开启 Clash TUN";
            }
        }

        private void OnStatsTick(object sender, EventArgs e)
        {
            if (!_runner.IsRunning) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                LiveTrafficStats st = _runner.PollStats();
                if (!st.Connected) return;
                Dispatcher.BeginInvoke((Action)delegate()
                {
                    if (!_runner.IsRunning) return;
                    _lblDownSpeed.Text = FormatBytes(st.DownBytesPerSec) + "/s";
                    _lblUpSpeed.Text = FormatBytes(st.UpBytesPerSec) + "/s";
                    _lblConns.Text = st.ActiveConnections.ToString();
                    _lblTotalTraffic.Text = FormatBytes(st.TotalDownBytes + st.TotalUpBytes);
                });
            });
        }

        private void RunAutoDetectAsync(bool applyToFields)
        {
            _lblDetectedInfo.Text = "正在扫描本机监听端口与上游代理进程...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                DetectedUpstream det = NetworkHelper.AutoDetectLocalProxy();
                Dispatcher.BeginInvoke((Action)delegate()
                {
                    _lblDetectedInfo.Text = "探测结果：" + det.Summary;
                    if (applyToFields && det.Port > 0)
                    {
                        _cmbUpstreamType.SelectedItem = det.SuggestedType;
                        _txtUpstreamHost.Text = det.Host;
                        _txtUpstreamPort.Text = det.Port.ToString();
                        _chkUpstreamUdp.IsChecked = (det.SuggestedType == "socks5");

                        // Merge detected processes into anti-loop bypass list
                        List<string> existing = MihomoConfigGenerator.SplitLines(_txtBypassProcesses.Text);
                        HashSet<string> set = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
                        foreach (string p in det.RelatedProcesses)
                        {
                            if (set.Add(p)) existing.Add(p);
                        }
                        _txtBypassProcesses.Text = string.Join("\n", existing.ToArray());
                        SetFooterHint("已自动填入上游 " + det.SuggestedType + "://" + det.Host + ":" + det.Port + " 并更新防回环进程");
                    }
                });
            });
        }

        private void OnTestUpstreamClick(object sender, RoutedEventArgs e)
        {
            if (!SaveUIToConfig(false)) return;
            string host = _cfg.UpstreamHost;
            int port = _cfg.UpstreamPort;
            SetFooterHint("正在测试上游 " + host + ":" + port + "...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                int ms;
                string proto = NetworkHelper.ProbeUpstreamProtocol(host, port, out ms);
                Dispatcher.BeginInvoke((Action)delegate()
                {
                    if (proto == "OFFLINE")
                    {
                        MessageBox.Show(this, "无法连接到 " + host + ":" + port + "，请确认你的代理客户端已开启且端口无误。", "上游不可达", MessageBoxButton.OK, MessageBoxImage.Warning);
                        SetFooterHint("上游探测失败: " + host + ":" + port + " 无响应");
                    }
                    else
                    {
                        string tip = string.Format("上游 {0}:{1} 连接成功！\n\n握手延迟：{2} ms\n识别协议：{3}", host, port, ms, proto);
                        if (!string.Equals(proto, _cfg.UpstreamType, StringComparison.OrdinalIgnoreCase))
                            tip += string.Format("\n\n提示：当前设置为 {0}，建议切换为 {1} 以获得最佳兼容性。", _cfg.UpstreamType, proto.ToLowerInvariant());
                        MessageBox.Show(this, tip, "上游连通正常", MessageBoxButton.OK, MessageBoxImage.Information);
                        SetFooterHint("上游连通正常: " + proto + " " + host + ":" + port + " (" + ms + "ms)");
                    }
                });
            });
        }

        private void OnPickProcessClick(object sender, RoutedEventArgs e)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (Process p in Process.GetProcesses())
                {
                    try { names.Add(p.ProcessName + ".exe"); } catch { }
                    finally { p.Dispose(); }
                }
            }
            catch { }
            List<string> sorted = new List<string>(names);
            sorted.Sort(StringComparer.OrdinalIgnoreCase);

            Window picker = new Window
            {
                Title = "选择要加入代理白名单的进程",
                Width = 360,
                Height = 420,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = BgDark,
                Foreground = FgPrimary,
                FontFamily = FontFamily
            };
            Grid g = new Grid { Margin = new Thickness(12) };
            g.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            ListBox lb = new ListBox
            {
                Background = BgCard,
                Foreground = FgPrimary,
                BorderBrush = BorderSubtle,
                SelectionMode = SelectionMode.Extended
            };
            foreach (string n in sorted) lb.Items.Add(n);
            Grid.SetRow(lb, 0);
            g.Children.Add(lb);

            Button btnOk = CreatePrimaryButton("添加到白名单", AccentBlue, 120, 30);
            btnOk.HorizontalAlignment = HorizontalAlignment.Right;
            btnOk.Margin = new Thickness(0, 10, 0, 0);
            btnOk.Click += delegate
            {
                List<string> existing = MihomoConfigGenerator.SplitLines(_txtProxyOnlyProcs.Text);
                HashSet<string> set = new HashSet<string>(existing, StringComparer.OrdinalIgnoreCase);
                foreach (object item in lb.SelectedItems)
                {
                    string s = item as string;
                    if (!string.IsNullOrEmpty(s) && set.Add(s)) existing.Add(s);
                }
                _txtProxyOnlyProcs.Text = string.Join("\n", existing.ToArray());
                picker.Close();
            };
            Grid.SetRow(btnOk, 1);
            g.Children.Add(btnOk);
            picker.Content = g;
            picker.ShowDialog();
        }

        private void OnViewYamlClick(object sender, RoutedEventArgs e)
        {
            if (!SaveUIToConfig(false)) return;
            string yaml = MihomoConfigGenerator.GenerateYaml(_cfg, _runner.ApiPort, "(runtime-secret)");
            Window w = new Window
            {
                Title = "预览生成的 Mihomo config.yaml",
                Width = 640,
                Height = 520,
                Owner = this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = BgDark,
                Foreground = FgPrimary
            };
            w.Content = new TextBox
            {
                Text = yaml,
                IsReadOnly = true,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = new SolidColorBrush(Color.FromRgb(10, 15, 28)),
                Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(12),
                BorderThickness = new Thickness(0)
            };
            w.ShowDialog();
        }

        private void OnExportConfigClick(object sender, RoutedEventArgs e)
        {
            if (!SaveUIToConfig(false)) return;
            Microsoft.Win32.SaveFileDialog dlg = new Microsoft.Win32.SaveFileDialog();
            dlg.Filter = "TunBridge 配置 (*.ini)|*.ini";
            dlg.FileName = "tunbridge_backup.ini";
            if (dlg.ShowDialog(this) == true)
            {
                _cfg.Save(dlg.FileName);
                SetFooterHint("配置已导出至 " + dlg.FileName);
            }
        }

        private void OnImportConfigClick(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Filter = "TunBridge 配置 (*.ini)|*.ini";
            if (dlg.ShowDialog(this) == true)
            {
                _cfg = TunConfig.Load(dlg.FileName);
                PopulateUIFromConfig();
                _cfg.Save(TunConfig.ConfigFilePath);
                SetFooterHint("已导入配置，点击「应用并重启 TUN」即可生效");
            }
        }

        private void SetupTrayIcon()
        {
            _tray = new System.Windows.Forms.NotifyIcon();
            try
            {
                _tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            }
            catch
            {
                _tray.Icon = System.Drawing.SystemIcons.Shield;
            }
            _tray.Text = "TunBridge · 已停止";
            _tray.Visible = true;
            _tray.DoubleClick += delegate { RestoreWindow(); };

            System.Windows.Forms.ContextMenuStrip menu = new System.Windows.Forms.ContextMenuStrip();
            _trayToggleItem = new System.Windows.Forms.ToolStripMenuItem("开启 Clash TUN");
            _trayToggleItem.Click += delegate { Dispatcher.BeginInvoke((Action)delegate { BeginToggleTun(!_runner.IsRunning); }); };
            menu.Items.Add(_trayToggleItem);

            System.Windows.Forms.ToolStripMenuItem mShow = new System.Windows.Forms.ToolStripMenuItem("打开主界面");
            mShow.Click += delegate { Dispatcher.BeginInvoke((Action)delegate { RestoreWindow(); }); };
            menu.Items.Add(mShow);

            menu.Items.Add(new System.Windows.Forms.ToolStripSeparator());

            System.Windows.Forms.ToolStripMenuItem mExit = new System.Windows.Forms.ToolStripMenuItem("退出并关闭 TUN");
            mExit.Click += delegate
            {
                Dispatcher.BeginInvoke((Action)delegate
                {
                    _forceExit = true;
                    ShutdownCleanly();
                });
            };
            menu.Items.Add(mExit);
            _tray.ContextMenuStrip = menu;
        }

        private void RestoreWindow()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
        }

        private void OnWindowClosing(object sender, System.ComponentModel.CancelEventArgs e)
        {
            if (!_forceExit && _cfg.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                return;
            }
            ShutdownCleanly();
        }

        private void ShutdownCleanly()
        {
            try { SaveUIToConfig(true); } catch { }
            try { _statsTimer.Stop(); } catch { }
            try { _runner.Dispose(); } catch { }
            try
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                    _tray = null;
                }
            }
            catch { }
            Application.Current.Shutdown();
        }

        private void AppendLogAsync(string line)
        {
            Dispatcher.BeginInvoke((Action)delegate()
            {
                string stamped = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + line;
                _logLines.Enqueue(stamped);
                while (_logLines.Count > MaxLogLines) _logLines.Dequeue();
                if (_txtLogs != null)
                {
                    _txtLogs.Text = string.Join("\r\n", _logLines.ToArray());
                    _txtLogs.ScrollToEnd();
                }
            });
        }

        private void SetFooterHint(string text)
        {
            if (_lblFooterHint != null) _lblFooterHint.Text = text;
        }

        private static string FormatBytes(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024L * 1024L) return string.Format("{0:F1} KB", bytes / 1024.0);
            if (bytes < 1024L * 1024L * 1024L) return string.Format("{0:F2} MB", bytes / (1024.0 * 1024.0));
            return string.Format("{0:F2} GB", bytes / (1024.0 * 1024.0 * 1024.0));
        }

        // UI Helpers
        private static ScrollViewer MakeScroll()
        {
            return new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
        }

        private static Border MakeCard(string title)
        {
            Border b = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(14, 10, 14, 12),
                Margin = new Thickness(0, 0, 0, 12)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock
            {
                Text = title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = new SolidColorBrush(Color.FromRgb(125, 211, 252)),
                Margin = new Thickness(0, 0, 0, 6)
            });
            b.Child = sp;
            return b;
        }

        private static Border MakeMetricCard(string label, string initial, out TextBlock valueBlock, Brush accent, int col)
        {
            Border b = new Border
            {
                Background = BgCard,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 10, 12, 10),
                Margin = new Thickness(col == 0 ? 0 : 4, 0, col == 3 ? 0 : 4, 0)
            };
            StackPanel sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Foreground = FgMuted });
            valueBlock = new TextBlock { Text = initial, FontSize = 18, FontWeight = FontWeights.Bold, Foreground = accent, Margin = new Thickness(0, 4, 0, 0) };
            sp.Children.Add(valueBlock);
            b.Child = sp;
            Grid.SetColumn(b, col);
            return b;
        }

        private static void AddLabeledCell(Grid grid, int col, string label, FrameworkElement control, double leftPad, double rightPad)
        {
            StackPanel sp = new StackPanel { Margin = new Thickness(leftPad, 0, rightPad, 0) };
            sp.Children.Add(new TextBlock { Text = label, FontSize = 11.5, Foreground = FgMuted, Margin = new Thickness(0, 0, 0, 4) });
            sp.Children.Add(control);
            Grid.SetColumn(sp, col);
            grid.Children.Add(sp);
        }

        private static TextBox MakeDarkTextBox(string text)
        {
            return new TextBox
            {
                Text = text,
                Height = 30,
                Padding = new Thickness(8, 4, 8, 4),
                Background = BgInput,
                Foreground = FgPrimary,
                CaretBrush = Brushes.White,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                FontSize = 12.5,
                VerticalContentAlignment = VerticalAlignment.Center
            };
        }

        private static TextBox MakeMultilineBox(double height)
        {
            return new TextBox
            {
                Height = height,
                AcceptsReturn = true,
                TextWrapping = TextWrapping.NoWrap,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                Background = BgInput,
                Foreground = FgPrimary,
                CaretBrush = Brushes.White,
                BorderBrush = BorderSubtle,
                BorderThickness = new Thickness(1),
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
                Padding = new Thickness(8, 6, 8, 6)
            };
        }

        private static ComboBox MakeDarkCombo(string[] items)
        {
            ComboBox cb = new ComboBox
            {
                Height = 30,
                Background = BgInput,
                Foreground = Brushes.Black,
                BorderBrush = BorderSubtle,
                FontSize = 12.5,
                VerticalContentAlignment = VerticalAlignment.Center
            };
            foreach (string s in items) cb.Items.Add(s);
            if (cb.Items.Count > 0) cb.SelectedIndex = 0;
            return cb;
        }

        private static Button CreatePrimaryButton(string text, Brush bg, double width, double height)
        {
            return new Button
            {
                Content = text,
                Width = width,
                Height = height,
                Background = bg,
                Foreground = Brushes.White,
                FontWeight = FontWeights.Bold,
                FontSize = 12.5,
                BorderThickness = new Thickness(0),
                Cursor = Cursors.Hand
            };
        }

        private static Button CreateSecondaryButton(string text, double width, double height)
        {
            return new Button
            {
                Content = text,
                Width = width,
                Height = height,
                Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                Foreground = FgPrimary,
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                BorderThickness = new Thickness(1),
                FontSize = 12,
                Cursor = Cursors.Hand
            };
        }
    }
}
