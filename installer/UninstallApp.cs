using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

[assembly: AssemblyTitle("TunBridge 卸载程序")]
[assembly: AssemblyProduct("TunBridge")]
[assembly: AssemblyVersion("1.0.0.0")]

namespace TunBridgeUninstall
{
    public static class Program
    {
        public const string UninstallRegPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\TunBridge";

        [STAThread]
        public static int Main(string[] args)
        {
            bool silent = false;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string u = (args[i] ?? "").ToUpperInvariant();
                    if (u == "/S" || u == "-S" || u == "/SILENT") silent = true;
                }
            }
            string installDir = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\', '/');
            if (silent)
            {
                RunUninstall(installDir, true);
                return 0;
            }
            Application app = new Application();
            app.ShutdownMode = ShutdownMode.OnMainWindowClose;
            app.Run(new UninstallWindow(installDir));
            return 0;
        }

        public static void RunUninstall(string installDir, bool removeConfig)
        {
            StopProc("TunBridge");
            StopProc("mihomo");
            RunHidden("schtasks.exe", "/Delete /TN \"TunBridge_AutoStart\" /F");

            try
            {
                string dLnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), "TunBridge.lnk");
                if (File.Exists(dLnk)) File.Delete(dLnk);
            }
            catch { }
            try
            {
                string smDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "TunBridge");
                if (Directory.Exists(smDir)) Directory.Delete(smDir, true);
            }
            catch { }
            try { Registry.LocalMachine.DeleteSubKeyTree(UninstallRegPath, false); } catch { }

            if (removeConfig)
            {
                try
                {
                    string ld = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TunBridge");
                    if (Directory.Exists(ld)) Directory.Delete(ld, true);
                }
                catch { }
            }

            try
            {
                string coreDir = Path.Combine(installDir, "core");
                if (Directory.Exists(coreDir)) Directory.Delete(coreDir, true);
                string exe = Path.Combine(installDir, "TunBridge.exe");
                if (File.Exists(exe)) File.Delete(exe);
                string yml = Path.Combine(installDir, "runtime_config.yaml");
                if (File.Exists(yml)) File.Delete(yml);
                if (removeConfig)
                {
                    string ini = Path.Combine(installDir, "tunbridge.ini");
                    if (File.Exists(ini)) File.Delete(ini);
                }
            }
            catch { }

            if (!string.IsNullOrEmpty(installDir) && installDir.Length > 6)
            {
                string selfExe = Process.GetCurrentProcess().MainModule.FileName;
                string cmdArgs = removeConfig
                    ? "/C ping 127.0.0.1 -n 3 >nul & del /f /q \"" + selfExe + "\" >nul 2>&1 & rmdir /s /q \"" + installDir + "\" >nul 2>&1"
                    : "/C ping 127.0.0.1 -n 3 >nul & del /f /q \"" + selfExe + "\" >nul 2>&1 & rmdir \"" + installDir + "\" >nul 2>&1";
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", cmdArgs);
                    psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WindowStyle = ProcessWindowStyle.Hidden;
                    psi.WorkingDirectory = Path.GetTempPath();
                    Process.Start(psi);
                }
                catch { }
            }
        }

        private static void StopProc(string name)
        {
            try
            {
                foreach (Process p in Process.GetProcessesByName(name))
                {
                    try
                    {
                        if (!p.HasExited) { p.CloseMainWindow(); if (!p.WaitForExit(1000)) p.Kill(); p.WaitForExit(2000); }
                    }
                    catch { }
                    finally { p.Dispose(); }
                }
                Thread.Sleep(200);
            }
            catch { }
        }

        private static void RunHidden(string file, string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = false; psi.CreateNoWindow = true; psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi)) { p.WaitForExit(5000); }
            }
            catch { }
        }
    }

    public class UninstallWindow : Window
    {
        public UninstallWindow(string installDir)
        {
            Title = "卸载 TunBridge";
            Width = 430; Height = 230;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontFamily = new FontFamily("Microsoft YaHei UI");
            Background = new SolidColorBrush(Color.FromRgb(15, 23, 42));
            Foreground = new SolidColorBrush(Color.FromRgb(241, 245, 249));

            StackPanel sp = new StackPanel { Margin = new Thickness(24, 20, 24, 16) };
            sp.Children.Add(new TextBlock { Text = "确定要卸载 TunBridge 吗？", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = Brushes.White, Margin = new Thickness(0, 0, 0, 8) });
            sp.Children.Add(new TextBlock { Text = "将自动关闭 TUN 虚拟网卡、移除开机自启与快捷方式并清理目录：\n" + installDir, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(148, 163, 184)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 14) });
            CheckBox chkCfg = new CheckBox { Content = "同时删除个人配置文件 (tunbridge.ini)", IsChecked = true, Foreground = new SolidColorBrush(Color.FromRgb(226, 232, 240)), Margin = new Thickness(0, 0, 0, 18) };
            sp.Children.Add(chkCfg);

            StackPanel btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            Button bCancel = new Button { Content = "取消", Width = 80, Height = 32, Margin = new Thickness(0, 0, 10, 0), Background = new SolidColorBrush(Color.FromRgb(30, 41, 59)), Foreground = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(71, 85, 105)) };
            bCancel.Click += delegate { Close(); };
            Button bOk = new Button { Content = "确认卸载", Width = 96, Height = 32, FontWeight = FontWeights.Bold, Background = new SolidColorBrush(Color.FromRgb(239, 68, 68)), Foreground = Brushes.White, BorderThickness = new Thickness(0) };
            bOk.Click += delegate
            {
                bOk.IsEnabled = false;
                Program.RunUninstall(installDir, chkCfg.IsChecked == true);
                MessageBox.Show(this, "TunBridge 已卸载完成。", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
                Close();
            };
            btns.Children.Add(bCancel); btns.Children.Add(bOk);
            sp.Children.Add(btns);
            Content = sp;
        }
    }
}
