using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

[assembly: AssemblyTitle("TunBridge 安装程序")]
[assembly: AssemblyDescription("TunBridge Clash TUN 虚拟网卡桥接器安装向导")]
[assembly: AssemblyProduct("TunBridge")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace TunBridgeSetup
{
    public static class Program
    {
        public const string DisplayName = "TunBridge · Clash TUN 虚拟网卡桥接器";
        public const string AppVersion = "1.0.0";
        public const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TunBridge";
        public const string PayloadResourceName = "TunBridge.payload.zip";

        [STAThread]
        public static int Main(string[] args)
        {
            bool silent = false;
            bool createDesktop = true;
            bool createStartMenu = true;
            bool autoStart = false;
            bool launchAfter = true;
            string customDir = null;

            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = args[i] ?? "";
                    string u = a.ToUpperInvariant();
                    if (u == "/S" || u == "-S" || u == "/SILENT") silent = true;
                    else if (u == "/NODESKTOP") createDesktop = false;
                    else if (u == "/NOSTARTMENU") createStartMenu = false;
                    else if (u == "/AUTOSTART") autoStart = true;
                    else if (u == "/NOLAUNCH" || u == "/NOSTART") launchAfter = false;
                    else if (u.StartsWith("/DIR=")) customDir = a.Substring(5).Trim().Trim('"');
                }
            }

            string defaultDir = DetectExistingInstallDir();
            if (!string.IsNullOrEmpty(customDir)) defaultDir = customDir;
            if (string.IsNullOrEmpty(defaultDir))
            {
                defaultDir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                    "TunBridge");
            }

            if (silent)
            {
                try
                {
                    RunInstall(defaultDir, createDesktop, createStartMenu, autoStart, launchAfter, null);
                    return 0;
                }
                catch { return 1; }
            }

            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            SetupWindow win = new SetupWindow(defaultDir, !string.IsNullOrEmpty(DetectExistingInstallDir()));
            app.Run(win);
            return 0;
        }

        public static string DetectExistingInstallDir()
        {
            try
            {
                using (RegistryKey key = Registry.LocalMachine.OpenSubKey(UninstallRegPath, false))
                {
                    if (key != null)
                    {
                        object loc = key.GetValue("InstallLocation");
                        if (loc != null && !string.IsNullOrEmpty(loc.ToString().Trim()))
                            return loc.ToString().Trim();
                    }
                }
            }
            catch { }
            return null;
        }

        public static void RunInstall(string installDir, bool desktopSc, bool startMenuSc, bool autoStart, bool launchAfter, Action<int, string> report)
        {
            Action<int, string> emit = delegate(int p, string m) { if (report != null) report(p, m); };
            installDir = installDir.Trim().TrimEnd('\\', '/');
            if (string.IsNullOrEmpty(installDir)) throw new InvalidOperationException("安装目录不能为空。");

            emit(5, "正在停止运行中的 TunBridge 与内核...");
            StopProcess("TunBridge");
            StopProcess("mihomo");

            emit(15, "正在准备目标目录: " + installDir);
            Directory.CreateDirectory(installDir);

            long totalBytes = 0;
            emit(25, "正在解压主程序、Mihomo 内核、Wintun 与 Geo 规则库...");
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream resStream = asm.GetManifestResourceStream(PayloadResourceName))
            {
                if (resStream == null) throw new InvalidOperationException("安装包内嵌数据缺失。");
                using (ZipArchive archive = new ZipArchive(resStream, ZipArchiveMode.Read))
                {
                    int total = archive.Entries.Count;
                    int idx = 0;
                    foreach (ZipArchiveEntry entry in archive.Entries)
                    {
                        idx++;
                        string norm = entry.FullName.Replace('/', '\\').TrimStart('\\');
                        if (string.IsNullOrEmpty(norm) || norm.EndsWith("\\")) continue;
                        string dest = Path.Combine(installDir, norm);
                        string dir = Path.GetDirectoryName(dest);
                        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                        if (string.Equals(norm, "tunbridge.ini", StringComparison.OrdinalIgnoreCase) && File.Exists(dest))
                            continue;
                        using (Stream src = entry.Open())
                        using (FileStream dst = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
                        {
                            src.CopyTo(dst);
                        }
                        totalBytes += entry.Length;
                        emit(25 + (int)(55.0 * idx / Math.Max(1, total)), "正在写入: " + norm);
                    }
                }
            }

            string exePath = Path.Combine(installDir, "TunBridge.exe");
            string uninstPath = Path.Combine(installDir, "Uninstall.exe");

            emit(84, "正在创建快捷方式...");
            if (desktopSc)
            {
                CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "TunBridge.lnk"),
                    exePath, installDir, DisplayName);
            }
            if (startMenuSc)
            {
                string groupDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "TunBridge");
                Directory.CreateDirectory(groupDir);
                CreateShortcut(Path.Combine(groupDir, "TunBridge.lnk"), exePath, installDir, DisplayName);
                CreateShortcut(Path.Combine(groupDir, "卸载 TunBridge.lnk"), uninstPath, installDir, "卸载 TunBridge");
            }

            emit(90, "正在注册 Windows 卸载信息...");
            using (RegistryKey key = Registry.LocalMachine.CreateSubKey(UninstallRegPath))
            {
                if (key != null)
                {
                    key.SetValue("DisplayName", DisplayName, RegistryValueKind.String);
                    key.SetValue("DisplayVersion", AppVersion, RegistryValueKind.String);
                    key.SetValue("Publisher", "TunBridge", RegistryValueKind.String);
                    key.SetValue("DisplayIcon", exePath + ",0", RegistryValueKind.String);
                    key.SetValue("InstallLocation", installDir, RegistryValueKind.String);
                    key.SetValue("UninstallString", "\"" + uninstPath + "\"", RegistryValueKind.String);
                    key.SetValue("QuietUninstallString", "\"" + uninstPath + "\" /S", RegistryValueKind.String);
                    key.SetValue("EstimatedSize", (int)Math.Max(1, totalBytes / 1024), RegistryValueKind.DWord);
                    key.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
            }

            if (autoStart)
            {
                emit(94, "正在配置管理员免 UAC 开机自启任务...");
                CreateAutoStartTask(exePath);
            }

            if (launchAfter && File.Exists(exePath))
            {
                emit(98, "正在启动 TunBridge...");
                ProcessStartInfo psi = new ProcessStartInfo(exePath);
                psi.WorkingDirectory = installDir;
                psi.UseShellExecute = true;
                Process.Start(psi);
            }

            emit(100, "安装完成！");
        }

        private static void StopProcess(string name)
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (!p.HasExited)
                        {
                            p.CloseMainWindow();
                            if (!p.WaitForExit(1000)) p.Kill();
                            p.WaitForExit(2000);
                        }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
                Thread.Sleep(200);
            }
            catch { }
        }

        private static void CreateShortcut(string lnkPath, string targetPath, string workingDir, string desc)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object shell = Activator.CreateInstance(t);
            try
            {
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnkPath });
                Type st = sc.GetType();
                st.InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, new object[] { targetPath });
                st.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, sc, new object[] { workingDir });
                st.InvokeMember("Description", BindingFlags.SetProperty, null, sc, new object[] { desc });
                st.InvokeMember("IconLocation", BindingFlags.SetProperty, null, sc, new object[] { targetPath + ",0" });
                st.InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            finally { try { System.Runtime.InteropServices.Marshal.FinalReleaseComObject(shell); } catch { } }
        }

        private static void CreateAutoStartTask(string exePath)
        {
            string workDir = Path.GetDirectoryName(exePath) ?? "";
            string userId = Environment.UserDomainName + "\\" + Environment.UserName;
            string escExe = exePath.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
            string escDir = workDir.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
            string escUser = userId.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + escUser + "</UserId></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + escUser + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Enabled>true</Enabled></Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + escExe + "</Command><WorkingDirectory>" + escDir + "</WorkingDirectory></Exec></Actions>\r\n" +
                "</Task>";
            string xmlPath = Path.Combine(Path.GetTempPath(), "tunbridge_inst_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(xmlPath, xml, Encoding.Unicode);
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", "/Create /TN \"TunBridge_AutoStart\" /XML \"" + xmlPath + "\" /F");
                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi)) { p.WaitForExit(6000); }
            }
            catch { }
            finally { try { File.Delete(xmlPath); } catch { } }
        }
    }

    public class SetupWindow : Window
    {
        private TextBox _txtPath;
        private CheckBox _chkDesktop;
        private CheckBox _chkStartMenu;
        private CheckBox _chkAutoStart;
        private CheckBox _chkLaunch;
        private ProgressBar _progress;
        private TextBlock _lblStatus;
        private Button _btnInstall;
        private Button _btnCancel;
        private bool _installing;
        private bool _finished;

        public SetupWindow(string defaultDir, bool isUpgrade)
        {
            Title = "TunBridge 安装向导 v" + Program.AppVersion;
            Width = 540;
            Height = 430;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Background = new SolidColorBrush(Color.FromRgb(15, 23, 42));
            Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249));

            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            Border header = new Border
            {
                Padding = new Thickness(24, 18, 24, 16),
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                BorderThickness = new Thickness(0, 0, 0, 1)
            };
            StackPanel hs = new StackPanel();
            hs.Children.Add(new TextBlock { Text = Program.DisplayName, FontSize = 17, FontWeight = FontWeights.Bold, Foreground = Brushes.White });
            hs.Children.Add(new TextBlock { Text = "内置 Mihomo v1.19.36 + 官方签名 Wintun + 离线 GeoIP/GeoSite 分流库", FontSize = 11.5, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), Margin = new Thickness(0, 4, 0, 0) });
            header.Child = hs;
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            StackPanel body = new StackPanel { Margin = new Thickness(24, 18, 24, 10) };
            body.Children.Add(new TextBlock { Text = "安装目录", FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)), Margin = new Thickness(0, 0, 0, 6) });
            Grid pg = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            pg.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            pg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _txtPath = new TextBox
            {
                Text = defaultDir, Height = 32, Padding = new Thickness(8, 5, 8, 5), FontSize = 12.5,
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)), Foreground = Brushes.White, CaretBrush = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)), VerticalContentAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(_txtPath, 0);
            pg.Children.Add(_txtPath);

            Button btnBrowse = new Button
            {
                Content = "浏览...", Width = 76, Height = 32, Margin = new Thickness(8, 0, 0, 0),
                Background = new SolidColorBrush(Color.FromRgb(51, 65, 85)), Foreground = Brushes.White,
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)), Cursor = System.Windows.Input.Cursors.Hand
            };
            btnBrowse.Click += delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog dlg = new System.Windows.Forms.FolderBrowserDialog())
                {
                    dlg.SelectedPath = _txtPath.Text;
                    if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK && !string.IsNullOrEmpty(dlg.SelectedPath))
                    {
                        string p = dlg.SelectedPath.TrimEnd('\\');
                        if (!p.EndsWith("\\TunBridge", StringComparison.OrdinalIgnoreCase)) p = Path.Combine(p, "TunBridge");
                        _txtPath.Text = p;
                    }
                }
            };
            Grid.SetColumn(btnBrowse, 1);
            pg.Children.Add(btnBrowse);
            body.Children.Add(pg);

            _chkDesktop = MakeCheck("创建桌面快捷方式", true);
            _chkStartMenu = MakeCheck("创建开始菜单快捷方式与卸载入口", true);
            _chkAutoStart = MakeCheck("开机自动启动（管理员免 UAC 静默自启）", false);
            _chkLaunch = MakeCheck("安装完成后立即启动 TunBridge", true);
            body.Children.Add(_chkDesktop);
            body.Children.Add(_chkStartMenu);
            body.Children.Add(_chkAutoStart);
            body.Children.Add(_chkLaunch);

            _progress = new ProgressBar
            {
                Height = 8, Minimum = 0, Maximum = 100, Value = 0, Margin = new Thickness(0, 14, 0, 6),
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)), Foreground = new SolidColorBrush(Color.FromRgb(56, 189, 248)),
                BorderThickness = new Thickness(0)
            };
            body.Children.Add(_progress);

            _lblStatus = new TextBlock
            {
                Text = isUpgrade ? "检测到已有安装，将保留配置并升级覆盖。" : "所有依赖已内嵌，点击按钮即可离线一键安装。",
                FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), TextTrimming = TextTrimming.CharacterEllipsis
            };
            body.Children.Add(_lblStatus);
            Grid.SetRow(body, 1);
            root.Children.Add(body);

            Border footer = new Border
            {
                Padding = new Thickness(24, 12, 24, 16),
                BorderBrush = new SolidColorBrush(Color.FromRgb(51, 65, 85)),
                BorderThickness = new Thickness(0, 1, 0, 0)
            };
            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            _btnCancel = new Button
            {
                Content = "取消", Width = 84, Height = 34, Margin = new Thickness(0, 0, 10, 0),
                Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)), Foreground = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
                BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)), Cursor = System.Windows.Input.Cursors.Hand
            };
            _btnCancel.Click += delegate { if (!_installing) Close(); };

            _btnInstall = new Button
            {
                Content = isUpgrade ? "立即升级" : "立即安装", Width = 112, Height = 34, FontWeight = FontWeights.Bold,
                Background = new SolidColorBrush(Color.FromRgb(14, 165, 233)), Foreground = Brushes.White,
                BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand
            };
            _btnInstall.Click += OnInstallClick;
            btns.Children.Add(_btnCancel);
            btns.Children.Add(_btnInstall);
            footer.Child = btns;
            Grid.SetRow(footer, 2);
            root.Children.Add(footer);
            Content = root;
        }

        private static CheckBox MakeCheck(string text, bool isChecked)
        {
            return new CheckBox
            {
                Content = text, IsChecked = isChecked,
                Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)),
                FontSize = 12.5, Margin = new Thickness(0, 4, 0, 4)
            };
        }

        private void OnInstallClick(object sender, RoutedEventArgs e)
        {
            if (_finished) { Close(); return; }
            if (_installing) return;
            _installing = true;
            _btnInstall.IsEnabled = false; _btnCancel.IsEnabled = false;
            _btnInstall.Content = "安装中...";
            string dir = _txtPath.Text;
            bool d = _chkDesktop.IsChecked == true, sm = _chkStartMenu.IsChecked == true;
            bool autoS = _chkAutoStart.IsChecked == true, run = _chkLaunch.IsChecked == true;

            Thread t = new Thread(delegate()
            {
                try
                {
                    Program.RunInstall(dir, d, sm, autoS, run, delegate(int pct, string msg)
                    {
                        Dispatcher.BeginInvoke((Action)delegate { _progress.Value = pct; _lblStatus.Text = msg; });
                    });
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        _installing = false; _finished = true;
                        _progress.Value = 100;
                        _progress.Foreground = new SolidColorBrush(Color.FromRgb(52, 211, 153));
                        _btnInstall.IsEnabled = true; _btnInstall.Content = "完成";
                        _btnInstall.Background = new SolidColorBrush(Color.FromRgb(16, 185, 129));
                        _btnCancel.Visibility = Visibility.Collapsed;
                        _lblStatus.Text = "TunBridge 已安装完成！";
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke((Action)delegate
                    {
                        _installing = false; _btnInstall.IsEnabled = true; _btnCancel.IsEnabled = true;
                        _btnInstall.Content = "重试安装";
                        _lblStatus.Text = "安装失败：" + ex.Message;
                        MessageBox.Show(this, "安装失败：\n" + ex.Message, "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    });
                }
            });
            t.IsBackground = true;
            t.Start();
        }
    }
}
