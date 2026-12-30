using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace TunBridge
{
    public class TunConfig
    {
        // Routing mode: "rule_cn", "global", "process_only"
        public string RoutingMode = "rule_cn";

        // Upstream proxy
        public string UpstreamType = "socks5"; // "socks5" or "http"
        public string UpstreamHost = "127.0.0.1";
        public int UpstreamPort = 10808;
        public string UpstreamUser = "";
        public string UpstreamPass = "";
        public bool UpstreamUdp = false;

        // Network & local proxy
        public string InterfaceName = "AUTO"; // "AUTO" or specific physical NIC name
        public int MixedPort = 17890; // 0 = disabled
        public bool AllowLan = false;
        public bool TcpConcurrent = true;
        public bool UnifiedDelay = true;

        // TUN settings
        public string TunStack = "mixed"; // "mixed", "system", "gvisor"
        public string TunDevice = "TunBridge";
        public int TunMtu = 9000;
        public bool AutoRoute = true;
        public bool AutoRedirect = false;
        public bool StrictRoute = false;
        public bool DnsHijack = true;
        public bool EnableIpv6 = false;

        // DNS & Sniffer settings
        public string DnsMode = "redir-host"; // "fake-ip" or "redir-host"
        public string FakeIpRange = "198.18.0.1/16";
        public string DirectDns = "223.5.5.5, 119.29.29.29";
        public string RemoteDns = "https://dns.google/dns-query, https://cloudflare-dns.com/dns-query";
        public string FakeIpFilter = "*.lan\n*.local\nlocalhost.ptlogin2.qq.com\n*.msftconnecttest.com\n*.msftncsi.com\n+.ntp.org\n+.pool.ntp.org\ntime.*.com\nwggames.cn\n*.wggames.cn\nwotgame.cn\n*.wotgame.cn";
        public bool EnableSniffer = true;

        // Rules & Anti-loop lists
        public bool BypassLan = true;
        public bool BypassCn = true;
        public string BypassProcesses = "xray.exe\nv2ray.exe\nsing-box.exe\nclash.exe\nmihomo.exe\nTunBridge.exe";
        public string DirectRules = "wggames.cn\nwotgame.cn";
        public string ProxyRules = "googleapis.com\ngoogle.com\ngithub.com\ngithubusercontent.com";
        public string ProxyOnlyProcesses = "Antigravity.exe\nlanguage_server_windows_x64.exe\ngmail.exe\ngdrive.exe\ngsheets.exe\nnode.exe";

        // General app settings
        public bool AutoStartTunOnLaunch = true;
        public bool MinimizeToTrayOnClose = true;
        public bool StartMinimizedToTray = false;
        public string LogLevel = "info"; // "silent", "error", "warning", "info", "debug"

        private static string _cachedDataDir;

        public static string GetDataDir()
        {
            if (_cachedDataDir != null) return _cachedDataDir;
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                string probe = Path.Combine(baseDir, ".tb_write_probe");
                File.WriteAllText(probe, "");
                File.Delete(probe);
                _cachedDataDir = baseDir;
                return _cachedDataDir;
            }
            catch
            {
                string appData = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TunBridge");
                try { Directory.CreateDirectory(appData); } catch { }
                _cachedDataDir = appData;
                return _cachedDataDir;
            }
        }

        public static string ConfigFilePath
        {
            get { return Path.Combine(GetDataDir(), "tunbridge.ini"); }
        }

        public static string GeneratedYamlPath
        {
            get { return Path.Combine(GetDataDir(), "runtime_config.yaml"); }
        }

        public static TunConfig Load(string path)
        {
            TunConfig cfg = new TunConfig();
            try
            {
                if (!File.Exists(path)) return cfg;
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                foreach (string raw in lines)
                {
                    string line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line.Substring(0, eq).Trim();
                    string v = Unescape(line.Substring(eq + 1).Trim());
                    ApplyField(cfg, k, v);
                }
            }
            catch { }
            return cfg;
        }

        public void Save(string path)
        {
            List<string> lines = new List<string>();
            lines.Add("# TunBridge Configuration");
            lines.Add("RoutingMode=" + Escape(RoutingMode));
            lines.Add("UpstreamType=" + Escape(UpstreamType));
            lines.Add("UpstreamHost=" + Escape(UpstreamHost));
            lines.Add("UpstreamPort=" + UpstreamPort);
            lines.Add("UpstreamUser=" + Escape(UpstreamUser));
            lines.Add("UpstreamPass=" + Escape(UpstreamPass));
            lines.Add("UpstreamUdp=" + UpstreamUdp);
            lines.Add("InterfaceName=" + Escape(InterfaceName));
            lines.Add("MixedPort=" + MixedPort);
            lines.Add("AllowLan=" + AllowLan);
            lines.Add("TcpConcurrent=" + TcpConcurrent);
            lines.Add("UnifiedDelay=" + UnifiedDelay);
            lines.Add("TunStack=" + Escape(TunStack));
            lines.Add("TunDevice=" + Escape(TunDevice));
            lines.Add("TunMtu=" + TunMtu);
            lines.Add("AutoRoute=" + AutoRoute);
            lines.Add("AutoRedirect=" + AutoRedirect);
            lines.Add("StrictRoute=" + StrictRoute);
            lines.Add("DnsHijack=" + DnsHijack);
            lines.Add("EnableIpv6=" + EnableIpv6);
            lines.Add("DnsMode=" + Escape(DnsMode));
            lines.Add("FakeIpRange=" + Escape(FakeIpRange));
            lines.Add("DirectDns=" + Escape(DirectDns));
            lines.Add("RemoteDns=" + Escape(RemoteDns));
            lines.Add("FakeIpFilter=" + Escape(FakeIpFilter));
            lines.Add("EnableSniffer=" + EnableSniffer);
            lines.Add("BypassLan=" + BypassLan);
            lines.Add("BypassCn=" + BypassCn);
            lines.Add("BypassProcesses=" + Escape(BypassProcesses));
            lines.Add("DirectRules=" + Escape(DirectRules));
            lines.Add("ProxyRules=" + Escape(ProxyRules));
            lines.Add("ProxyOnlyProcesses=" + Escape(ProxyOnlyProcesses));
            lines.Add("AutoStartTunOnLaunch=" + AutoStartTunOnLaunch);
            lines.Add("MinimizeToTrayOnClose=" + MinimizeToTrayOnClose);
            lines.Add("StartMinimizedToTray=" + StartMinimizedToTray);
            lines.Add("LogLevel=" + Escape(LogLevel));
            File.WriteAllLines(path, lines.ToArray(), new UTF8Encoding(false));
        }

        private static string Escape(string s)
        {
            if (s == null) return "";
            return s.Replace("\\", "\\\\").Replace("\r", "").Replace("\n", "\\n");
        }

        private static string Unescape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                if (s[i] == '\\' && i + 1 < s.Length)
                {
                    char n = s[i + 1];
                    if (n == 'n') { sb.Append('\n'); i++; continue; }
                    if (n == '\\') { sb.Append('\\'); i++; continue; }
                }
                sb.Append(s[i]);
            }
            return sb.ToString();
        }

        private static bool ParseBool(string v, bool def)
        {
            bool b;
            return bool.TryParse(v, out b) ? b : def;
        }

        private static int ParseInt(string v, int def, int min, int max)
        {
            int n;
            if (!int.TryParse(v, out n)) return def;
            if (n < min) return min;
            if (n > max) return max;
            return n;
        }

        private static void ApplyField(TunConfig c, string k, string v)
        {
            switch (k)
            {
                case "RoutingMode": if (v == "rule_cn" || v == "global" || v == "process_only") c.RoutingMode = v; break;
                case "UpstreamType": if (v == "socks5" || v == "http") c.UpstreamType = v; break;
                case "UpstreamHost": if (!string.IsNullOrEmpty(v)) c.UpstreamHost = v; break;
                case "UpstreamPort": c.UpstreamPort = ParseInt(v, 10808, 1, 65535); break;
                case "UpstreamUser": c.UpstreamUser = v; break;
                case "UpstreamPass": c.UpstreamPass = v; break;
                case "UpstreamUdp": c.UpstreamUdp = ParseBool(v, true); break;
                case "InterfaceName": if (!string.IsNullOrEmpty(v)) c.InterfaceName = v; break;
                case "MixedPort": c.MixedPort = ParseInt(v, 17890, 0, 65535); break;
                case "AllowLan": c.AllowLan = ParseBool(v, false); break;
                case "TcpConcurrent": c.TcpConcurrent = ParseBool(v, true); break;
                case "UnifiedDelay": c.UnifiedDelay = ParseBool(v, true); break;
                case "TunStack": if (v == "mixed" || v == "system" || v == "gvisor") c.TunStack = v; break;
                case "TunDevice": if (!string.IsNullOrEmpty(v)) c.TunDevice = v; break;
                case "TunMtu": c.TunMtu = ParseInt(v, 9000, 1280, 65535); break;
                case "AutoRoute": c.AutoRoute = ParseBool(v, true); break;
                case "AutoRedirect": c.AutoRedirect = ParseBool(v, false); break;
                case "StrictRoute": c.StrictRoute = ParseBool(v, true); break;
                case "DnsHijack": c.DnsHijack = ParseBool(v, true); break;
                case "EnableIpv6": c.EnableIpv6 = ParseBool(v, false); break;
                case "DnsMode": if (v == "fake-ip" || v == "redir-host") c.DnsMode = v; break;
                case "FakeIpRange": if (!string.IsNullOrEmpty(v)) c.FakeIpRange = v; break;
                case "DirectDns": if (!string.IsNullOrEmpty(v)) c.DirectDns = v; break;
                case "RemoteDns": if (!string.IsNullOrEmpty(v)) c.RemoteDns = v; break;
                case "FakeIpFilter": c.FakeIpFilter = v; break;
                case "EnableSniffer": c.EnableSniffer = ParseBool(v, true); break;
                case "BypassLan": c.BypassLan = ParseBool(v, true); break;
                case "BypassCn": c.BypassCn = ParseBool(v, true); break;
                case "BypassProcesses": c.BypassProcesses = v; break;
                case "DirectRules": c.DirectRules = v; break;
                case "ProxyRules": c.ProxyRules = v; break;
                case "ProxyOnlyProcesses": c.ProxyOnlyProcesses = v; break;
                case "AutoStartTunOnLaunch": c.AutoStartTunOnLaunch = ParseBool(v, true); break;
                case "MinimizeToTrayOnClose": c.MinimizeToTrayOnClose = ParseBool(v, true); break;
                case "StartMinimizedToTray": c.StartMinimizedToTray = ParseBool(v, false); break;
                case "LogLevel": if (v == "silent" || v == "error" || v == "warning" || v == "info" || v == "debug") c.LogLevel = v; break;
            }
        }
    }

    public class DetectedUpstream
    {
        public string Host = "127.0.0.1";
        public int Port = 0;
        public string SuggestedType = "socks5";
        public List<string> RelatedProcesses = new List<string>();
        public string Summary = "";
    }

    public static class NetworkHelper
    {
        public static List<string> GetPhysicalInterfaces()
        {
            List<string> list = new List<string>();
            list.Add("AUTO");
            try
            {
                NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                foreach (NetworkInterface nic in nics)
                {
                    if (nic.OperationalStatus != OperationalStatus.Up) continue;
                    if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                        nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    string desc = (nic.Description ?? "").ToLowerInvariant();
                    string name = (nic.Name ?? "").ToLowerInvariant();
                    if (desc.Contains("wintun") || desc.Contains("wireguard") || desc.Contains("clash") ||
                        desc.Contains("mihomo") || desc.Contains("tunbridge") || desc.Contains("virtual") ||
                        name.Contains("tunbridge") || name.Contains("wintun")) continue;
                    list.Add(nic.Name);
                }
            }
            catch { }
            return list;
        }

        public static bool ProbeTcpPort(string host, int port, int timeoutMs, out int elapsedMs)
        {
            elapsedMs = 0;
            Stopwatch sw = Stopwatch.StartNew();
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    bool ok = ar.AsyncWaitHandle.WaitOne(timeoutMs, false);
                    if (!ok) return false;
                    client.EndConnect(ar);
                    sw.Stop();
                    elapsedMs = (int)sw.ElapsedMilliseconds;
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        public static string ProbeUpstreamProtocol(string host, int port, out int elapsedMs)
        {
            elapsedMs = 0;
            Stopwatch sw = Stopwatch.StartNew();
            // Try SOCKS5 greeting: 0x05 0x01 0x00 -> expects 0x05 <method>
            try
            {
                using (TcpClient client = new TcpClient())
                {
                    IAsyncResult ar = client.BeginConnect(host, port, null, null);
                    if (!ar.AsyncWaitHandle.WaitOne(1500, false)) return "OFFLINE";
                    client.EndConnect(ar);
                    NetworkStream ns = client.GetStream();
                    ns.ReadTimeout = 1200;
                    ns.WriteTimeout = 1200;
                    byte[] hello = new byte[] { 0x05, 0x01, 0x00 };
                    ns.Write(hello, 0, hello.Length);
                    byte[] resp = new byte[2];
                    int read = ns.Read(resp, 0, 2);
                    sw.Stop();
                    elapsedMs = (int)sw.ElapsedMilliseconds;
                    if (read == 2 && resp[0] == 0x05)
                    {
                        return "SOCKS5";
                    }
                    return "HTTP";
                }
            }
            catch
            {
                int tcpMs;
                if (ProbeTcpPort(host, port, 1200, out tcpMs))
                {
                    elapsedMs = tcpMs;
                    return "HTTP";
                }
                return "OFFLINE";
            }
        }

        public static DetectedUpstream AutoDetectLocalProxy()
        {
            DetectedUpstream res = new DetectedUpstream();
            Dictionary<int, int> portPid = ReadListeningPortsWithPid();

            // Check WinINET System Proxy first
            int winInetPort = 0;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings", false))
                {
                    if (key != null)
                    {
                        object en = key.GetValue("ProxyEnable");
                        object srv = key.GetValue("ProxyServer");
                        if (en != null && Convert.ToInt32(en) == 1 && srv != null)
                        {
                            string s = srv.ToString();
                            Match m = Regex.Match(s, @"127\.0\.0\.1:(\d+)");
                            if (m.Success) int.TryParse(m.Groups[1].Value, out winInetPort);
                        }
                    }
                }
            }
            catch { }

            // Preferred order: SOCKS5 companion port (winInetPort - 1 if 10809->10808), then common ports
            List<int> candidates = new List<int>();
            if (winInetPort == 10809 && portPid.ContainsKey(10808)) candidates.Add(10808);
            if (winInetPort > 0) candidates.Add(winInetPort);
            int[] common = new int[] { 10808, 10809, 7890, 7897, 7891, 1080, 2080, 10810 };
            foreach (int p in common)
            {
                if (!candidates.Contains(p)) candidates.Add(p);
            }

            foreach (int port in candidates)
            {
                if (!portPid.ContainsKey(port)) continue;
                int pid = portPid[port];
                if (pid <= 4) continue;
                string procName = GetProcessExeName(pid);
                if (string.Equals(procName, "mihomo.exe", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(procName, "TunBridge.exe", StringComparison.OrdinalIgnoreCase)) continue;

                int ms;
                string proto = ProbeUpstreamProtocol("127.0.0.1", port, out ms);
                if (proto == "OFFLINE") continue;

                res.Host = "127.0.0.1";
                res.Port = port;
                res.SuggestedType = proto == "SOCKS5" ? "socks5" : "http";
                if (!string.IsNullOrEmpty(procName) && !res.RelatedProcesses.Contains(procName))
                    res.RelatedProcesses.Add(procName);

                string parentName = GetParentProcessExeName(pid);
                if (!string.IsNullOrEmpty(parentName) &&
                    !string.Equals(parentName, "explorer.exe", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(parentName, "services.exe", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(parentName, "svchost.exe", StringComparison.OrdinalIgnoreCase) &&
                    !res.RelatedProcesses.Contains(parentName))
                {
                    res.RelatedProcesses.Add(parentName);
                }

                res.Summary = string.Format("127.0.0.1:{0} ({1}, {2}ms) · 进程: {3}",
                    port,
                    proto,
                    ms,
                    string.Join(" + ", res.RelatedProcesses.ToArray()));
                return res;
            }

            res.Summary = "未探测到活跃的本机上游代理端口（请确认原代理客户端已开启）";
            return res;
        }

        private static Dictionary<int, int> ReadListeningPortsWithPid()
        {
            Dictionary<int, int> map = new Dictionary<int, int>();
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("netstat.exe", "-ano -p TCP");
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.CreateNoWindow = true;
                using (Process p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    string[] lines = output.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                    foreach (string raw in lines)
                    {
                        string line = raw.Trim();
                        if (!line.StartsWith("TCP", StringComparison.OrdinalIgnoreCase)) continue;
                        if (line.IndexOf("LISTENING", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        string[] parts = Regex.Split(line, @"\s+");
                        if (parts.Length < 5) continue;
                        string local = parts[1];
                        int colon = local.LastIndexOf(':');
                        if (colon < 0) continue;
                        string addr = local.Substring(0, colon);
                        if (addr != "127.0.0.1" && addr != "0.0.0.0" && addr != "[::1]" && addr != "[::]") continue;
                        int port, pid;
                        if (int.TryParse(local.Substring(colon + 1), out port) && int.TryParse(parts[parts.Length - 1], out pid))
                        {
                            if (!map.ContainsKey(port)) map[port] = pid;
                        }
                    }
                }
            }
            catch { }
            return map;
        }

        private static string GetProcessExeName(int pid)
        {
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    return p.ProcessName + ".exe";
                }
            }
            catch { return ""; }
        }

        private static string GetParentProcessExeName(int pid)
        {
            try
            {
                using (ManagementObjectSearcher s = new ManagementObjectSearcher(
                    "SELECT ParentProcessId FROM Win32_Process WHERE ProcessId = " + pid))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        object ppidObj = mo["ParentProcessId"];
                        if (ppidObj != null)
                        {
                            int ppid = Convert.ToInt32(ppidObj);
                            if (ppid > 4) return GetProcessExeName(ppid);
                        }
                    }
                }
            }
            catch { }
            return "";
        }
    }

    public static class MihomoConfigGenerator
    {
        public static string GenerateYaml(TunConfig cfg, int apiPort, string apiSecret)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("# Generated by TunBridge - Do not edit manually while running");
            sb.AppendLine("mode: rule");
            sb.AppendLine("log-level: " + cfg.LogLevel);
            sb.AppendLine("ipv6: " + (cfg.EnableIpv6 ? "true" : "false"));
            sb.AppendLine("allow-lan: " + (cfg.AllowLan ? "true" : "false"));
            sb.AppendLine("bind-address: " + (cfg.AllowLan ? "'*'" : "'127.0.0.1'"));
            if (cfg.MixedPort > 0) sb.AppendLine("mixed-port: " + cfg.MixedPort);
            sb.AppendLine("find-process-mode: always");
            sb.AppendLine("unified-delay: " + (cfg.UnifiedDelay ? "true" : "false"));
            sb.AppendLine("tcp-concurrent: " + (cfg.TcpConcurrent ? "true" : "false"));
            sb.AppendLine("external-controller: 127.0.0.1:" + apiPort);
            sb.AppendLine("secret: " + YamlQuote(apiSecret));
            sb.AppendLine("geodata-mode: false");
            sb.AppendLine("geo-auto-update: false");
            sb.AppendLine("profile:");
            sb.AppendLine("  store-selected: false");
            sb.AppendLine("  store-fake-ip: true");

            bool useManualNic = !string.IsNullOrEmpty(cfg.InterfaceName) &&
                                !string.Equals(cfg.InterfaceName, "AUTO", StringComparison.OrdinalIgnoreCase);
            if (useManualNic)
            {
                sb.AppendLine("interface-name: " + YamlQuote(cfg.InterfaceName));
            }

            // DNS
            sb.AppendLine("");
            sb.AppendLine("dns:");
            sb.AppendLine("  enable: true");
            sb.AppendLine("  listen: 127.0.0.1:15353");
            sb.AppendLine("  ipv6: " + (cfg.EnableIpv6 ? "true" : "false"));
            sb.AppendLine("  enhanced-mode: " + cfg.DnsMode);
            sb.AppendLine("  fake-ip-range: " + cfg.FakeIpRange);
            sb.AppendLine("  respect-rules: false");

            List<string> fakeFilters = SplitLines(cfg.FakeIpFilter);
            if (fakeFilters.Count > 0)
            {
                sb.AppendLine("  fake-ip-filter:");
                foreach (string f in fakeFilters)
                {
                    sb.AppendLine("    - " + YamlQuote(f));
                }
            }

            List<string> directDns = SplitCommaOrLines(cfg.DirectDns);
            if (directDns.Count == 0) { directDns.Add("223.5.5.5"); directDns.Add("119.29.29.29"); }
            List<string> remoteDns = SplitCommaOrLines(cfg.RemoteDns);
            if (remoteDns.Count == 0) { remoteDns.Add("https://dns.google/dns-query"); }

            sb.AppendLine("  default-nameserver:");
            foreach (string d in directDns) sb.AppendLine("    - " + YamlQuote(d));

            sb.AppendLine("  proxy-server-nameserver:");
            foreach (string d in directDns) sb.AppendLine("    - " + YamlQuote(d));

            sb.AppendLine("  nameserver:");
            if (cfg.DnsMode == "fake-ip")
            {
                foreach (string d in directDns) sb.AppendLine("    - " + YamlQuote(d));
            }
            else
            {
                foreach (string d in remoteDns)
                {
                    string ep = d.Contains("#") ? d : (d + "#UPSTREAM");
                    sb.AppendLine("    - " + YamlQuote(ep));
                }
                sb.AppendLine("  nameserver-policy:");
                sb.AppendLine("    'geosite:cn,private':");
                foreach (string d in directDns) sb.AppendLine("      - " + YamlQuote(d));
            }

            // Sniffer
            if (cfg.EnableSniffer)
            {
                sb.AppendLine("");
                sb.AppendLine("sniffer:");
                sb.AppendLine("  enable: true");
                sb.AppendLine("  parse-pure-ip: true");
                sb.AppendLine("  sniff:");
                sb.AppendLine("    HTTP:");
                sb.AppendLine("      ports: [80, 8080-8880]");
                sb.AppendLine("      override-destination: true");
                sb.AppendLine("    TLS:");
                sb.AppendLine("      ports: [443, 8443]");
                sb.AppendLine("    QUIC:");
                sb.AppendLine("      ports: [443, 8443]");
                sb.AppendLine("  skip-domain:");
                sb.AppendLine("    - 'Mijia Cloud'");
                sb.AppendLine("    - '+.push.apple.com'");
            }

            // TUN
            sb.AppendLine("");
            sb.AppendLine("tun:");
            sb.AppendLine("  enable: true");
            sb.AppendLine("  stack: " + cfg.TunStack);
            sb.AppendLine("  device: " + YamlQuote(string.IsNullOrEmpty(cfg.TunDevice) ? "TunBridge" : cfg.TunDevice));
            sb.AppendLine("  mtu: " + cfg.TunMtu);
            sb.AppendLine("  auto-route: " + (cfg.AutoRoute ? "true" : "false"));
            sb.AppendLine("  auto-redirect: " + (cfg.AutoRedirect ? "true" : "false"));
            sb.AppendLine("  auto-detect-interface: " + (useManualNic ? "false" : "true"));
            sb.AppendLine("  strict-route: " + (cfg.StrictRoute ? "true" : "false"));
            if (cfg.DnsHijack)
            {
                sb.AppendLine("  dns-hijack:");
                sb.AppendLine("    - any:53");
                sb.AppendLine("    - tcp://any:53");
            }
            if (cfg.BypassLan)
            {
                sb.AppendLine("  route-exclude-address:");
                sb.AppendLine("    - 192.168.0.0/16");
                sb.AppendLine("    - 10.0.0.0/8");
                sb.AppendLine("    - 172.16.0.0/12");
                sb.AppendLine("    - 169.254.0.0/16");
                sb.AppendLine("    - 127.0.0.0/8");
                sb.AppendLine("    - fc00::/7");
                sb.AppendLine("    - fe80::/10");
            }

            // Upstream proxy
            sb.AppendLine("");
            sb.AppendLine("proxies:");
            sb.AppendLine("  - name: UPSTREAM");
            sb.AppendLine("    type: " + cfg.UpstreamType);
            sb.AppendLine("    server: " + YamlQuote(cfg.UpstreamHost));
            sb.AppendLine("    port: " + cfg.UpstreamPort);
            if (!string.IsNullOrEmpty(cfg.UpstreamUser))
                sb.AppendLine("    username: " + YamlQuote(cfg.UpstreamUser));
            if (!string.IsNullOrEmpty(cfg.UpstreamPass))
                sb.AppendLine("    password: " + YamlQuote(cfg.UpstreamPass));
            if (cfg.UpstreamType == "socks5")
                sb.AppendLine("    udp: " + (cfg.UpstreamUdp ? "true" : "false"));

            // Rules (Anti-loop first!)
            sb.AppendLine("");
            sb.AppendLine("rules:");
            HashSet<string> addedBypass = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            List<string> bypassProcs = SplitLines(cfg.BypassProcesses);
            // Always guarantee self + common core safety
            string[] mandatoryBypass = new string[] { "mihomo.exe", "TunBridge.exe" };
            foreach (string m in mandatoryBypass)
            {
                if (addedBypass.Add(m)) sb.AppendLine("  - PROCESS-NAME," + m + ",DIRECT");
            }
            foreach (string p in bypassProcs)
            {
                if (addedBypass.Add(p)) sb.AppendLine("  - PROCESS-NAME," + p + ",DIRECT");
            }

            if (cfg.BypassLan)
            {
                sb.AppendLine("  - IP-CIDR,127.0.0.0/8,DIRECT,no-resolve");
                sb.AppendLine("  - IP-CIDR,10.0.0.0/8,DIRECT,no-resolve");
                sb.AppendLine("  - IP-CIDR,172.16.0.0/12,DIRECT,no-resolve");
                sb.AppendLine("  - IP-CIDR,192.168.0.0/16,DIRECT,no-resolve");
                sb.AppendLine("  - IP-CIDR,169.254.0.0/16,DIRECT,no-resolve");
                sb.AppendLine("  - IP-CIDR6,::1/128,DIRECT,no-resolve");
                sb.AppendLine("  - IP-CIDR6,fc00::/7,DIRECT,no-resolve");
                sb.AppendLine("  - IP-CIDR6,fe80::/10,DIRECT,no-resolve");
                sb.AppendLine("  - GEOSITE,private,DIRECT");
            }

            // Custom Direct rules
            foreach (string entry in SplitLines(cfg.DirectRules))
            {
                sb.AppendLine("  - " + FormatRuleLine(entry, "DIRECT"));
            }

            // Custom Proxy rules
            foreach (string entry in SplitLines(cfg.ProxyRules))
            {
                sb.AppendLine("  - " + FormatRuleLine(entry, "UPSTREAM"));
            }

            if (cfg.RoutingMode == "process_only")
            {
                foreach (string proc in SplitLines(cfg.ProxyOnlyProcesses))
                {
                    sb.AppendLine("  - PROCESS-NAME," + proc + ",UPSTREAM");
                }
                sb.AppendLine("  - MATCH,DIRECT");
            }
            else if (cfg.RoutingMode == "global")
            {
                sb.AppendLine("  - MATCH,UPSTREAM");
            }
            else // rule_cn
            {
                if (cfg.BypassCn)
                {
                    sb.AppendLine("  - GEOSITE,cn,DIRECT");
                    sb.AppendLine("  - GEOIP,CN,DIRECT,no-resolve");
                }
                sb.AppendLine("  - MATCH,UPSTREAM");
            }

            return sb.ToString();
        }

        private static string FormatRuleLine(string raw, string target)
        {
            string s = raw.Trim();
            // Already full clash rule format (e.g. DOMAIN-KEYWORD,xxx)
            if (s.Contains(","))
            {
                int parts = s.Split(',').Length;
                if (parts >= 3) return s;
                return s + "," + target;
            }
            // IPv4/IPv6 CIDR or plain IP
            if (Regex.IsMatch(s, @"^\d{1,3}(\.\d{1,3}){3}(/\d{1,2})?$"))
            {
                string cidr = s.Contains("/") ? s : (s + "/32");
                return "IP-CIDR," + cidr + "," + target + ",no-resolve";
            }
            if (s.Contains(":"))
            {
                string cidr6 = s.Contains("/") ? s : (s + "/128");
                return "IP-CIDR6," + cidr6 + "," + target + ",no-resolve";
            }
            if (s.StartsWith("*.")) s = s.Substring(2);
            if (s.StartsWith(".")) s = s.Substring(1);
            return "DOMAIN-SUFFIX," + s + "," + target;
        }

        private static string YamlQuote(string s)
        {
            if (s == null) return "''";
            return "'" + s.Replace("'", "''") + "'";
        }

        public static List<string> SplitLines(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            string[] lines = text.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string t = raw.Trim();
                if (t.Length == 0 || t.StartsWith("#")) continue;
                list.Add(t);
            }
            return list;
        }

        private static List<string> SplitCommaOrLines(string text)
        {
            List<string> list = new List<string>();
            if (string.IsNullOrEmpty(text)) return list;
            string[] parts = text.Split(new char[] { ',', ';', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in parts)
            {
                string t = raw.Trim();
                if (t.Length > 0) list.Add(t);
            }
            return list;
        }
    }

    public sealed class KernelJobObject : IDisposable
    {
        private IntPtr _handle;

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string lpName);

        [DllImport("kernel32.dll")]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfoLength);

        [DllImport("kernel32.dll")]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount;
            public ulong WriteOperationCount;
            public ulong OtherOperationCount;
            public ulong ReadTransferCount;
            public ulong WriteTransferCount;
            public ulong OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

        public KernelJobObject()
        {
            _handle = CreateJobObject(IntPtr.Zero, null);
            if (_handle == IntPtr.Zero) return;
            JOBOBJECT_EXTENDED_LIMIT_INFORMATION info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
            int length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
            IntPtr ptr = Marshal.AllocHGlobal(length);
            try
            {
                Marshal.StructureToPtr(info, ptr, false);
                SetInformationJobObject(_handle, JobObjectExtendedLimitInformation, ptr, (uint)length);
            }
            finally
            {
                Marshal.FreeHGlobal(ptr);
            }
        }

        public void AddProcess(Process proc)
        {
            if (_handle == IntPtr.Zero || proc == null) return;
            try { AssignProcessToJobObject(_handle, proc.Handle); } catch { }
        }

        public void Dispose()
        {
            if (_handle != IntPtr.Zero)
            {
                CloseHandle(_handle);
                _handle = IntPtr.Zero;
            }
        }
    }

    public class LiveTrafficStats
    {
        public bool Connected;
        public long UpBytesPerSec;
        public long DownBytesPerSec;
        public long TotalUpBytes;
        public long TotalDownBytes;
        public int ActiveConnections;
    }

    public class MihomoRunner : IDisposable
    {
        private Process _proc;
        private KernelJobObject _job;
        private readonly object _sync = new object();
        private long _lastUpTotal = -1;
        private long _lastDownTotal = -1;
        private DateTime _lastPollUtc = DateTime.MinValue;

        public int ApiPort = 19090;
        public string ApiSecret = Guid.NewGuid().ToString("N");
        public event Action<string> OnLog;
        public event Action<bool> OnStateChanged;

        public bool IsRunning
        {
            get
            {
                lock (_sync)
                {
                    return _proc != null && !_proc.HasExited;
                }
            }
        }

        public string CoreDir
        {
            get { return Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "core"); }
        }

        public string MihomoExePath
        {
            get { return Path.Combine(CoreDir, "mihomo.exe"); }
        }

        public bool Start(TunConfig cfg, out string error)
        {
            error = "";
            Stop();

            if (!File.Exists(MihomoExePath))
            {
                error = "未找到 Mihomo 内核: " + MihomoExePath;
                return false;
            }
            if (!File.Exists(Path.Combine(CoreDir, "wintun.dll")))
            {
                error = "未找到 Wintun 驱动库: " + Path.Combine(CoreDir, "wintun.dll");
                return false;
            }

            // Pre-flight upstream reachability check
            int tcpMs;
            if (!NetworkHelper.ProbeTcpPort(cfg.UpstreamHost, cfg.UpstreamPort, 1800, out tcpMs))
            {
                error = string.Format("上游代理 {0}:{1} 未响应，请先启动你的代理客户端并确认端口正确。", cfg.UpstreamHost, cfg.UpstreamPort);
                return false;
            }

            ApiSecret = Guid.NewGuid().ToString("N");
            string yaml = MihomoConfigGenerator.GenerateYaml(cfg, ApiPort, ApiSecret);
            string yamlPath = TunConfig.GeneratedYamlPath;
            File.WriteAllText(yamlPath, yaml, new UTF8Encoding(false));

            // Validate config via mihomo -t
            string testOut;
            if (!ValidateConfig(yamlPath, out testOut))
            {
                error = "Mihomo 配置校验失败：\n" + testOut;
                EmitLog("[ERR] " + error);
                return false;
            }

            EmitLog(string.Format("[INFO] 上游 {0}://{1}:{2} 探测连通 ({3}ms)，正在拉起 Clash TUN...",
                cfg.UpstreamType, cfg.UpstreamHost, cfg.UpstreamPort, tcpMs));

            lock (_sync)
            {
                _job = new KernelJobObject();
                _lastUpTotal = -1;
                _lastDownTotal = -1;
                _lastPollUtc = DateTime.MinValue;

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = MihomoExePath;
                psi.Arguments = string.Format("-d \"{0}\" -f \"{1}\"", CoreDir, yamlPath);
                psi.WorkingDirectory = CoreDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;

                _proc = new Process();
                _proc.StartInfo = psi;
                _proc.EnableRaisingEvents = true;
                _proc.OutputDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (!string.IsNullOrEmpty(e.Data)) EmitLog(e.Data);
                };
                _proc.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e)
                {
                    if (!string.IsNullOrEmpty(e.Data)) EmitLog("[ERR] " + e.Data);
                };
                _proc.Exited += delegate
                {
                    EmitLog("[INFO] Mihomo 内核进程已退出，虚拟网卡已回收。");
                    if (OnStateChanged != null) OnStateChanged(false);
                };

                _proc.Start();
                _job.AddProcess(_proc);
                _proc.BeginOutputReadLine();
                _proc.BeginErrorReadLine();
            }

            // Wait briefly to confirm it stays alive and API responds
            for (int i = 0; i < 15; i++)
            {
                Thread.Sleep(200);
                if (!IsRunning)
                {
                    error = "Mihomo 启动后异常退出，请查看「常规与日志」页面详情。";
                    return false;
                }
                int apiMs;
                if (NetworkHelper.ProbeTcpPort("127.0.0.1", ApiPort, 200, out apiMs))
                {
                    if (OnStateChanged != null) OnStateChanged(true);
                    return true;
                }
            }

            if (IsRunning)
            {
                if (OnStateChanged != null) OnStateChanged(true);
                return true;
            }
            error = "Mihomo 启动超时，请查看日志。";
            return false;
        }

        public bool ValidateConfig(string yamlPath, out string output)
        {
            output = "";
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = MihomoExePath;
                psi.Arguments = string.Format("-t -d \"{0}\" -f \"{1}\"", CoreDir, yamlPath);
                psi.WorkingDirectory = CoreDir;
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                psi.StandardErrorEncoding = Encoding.UTF8;
                using (Process p = Process.Start(psi))
                {
                    string stdOut = p.StandardOutput.ReadToEnd();
                    string stdErr = p.StandardError.ReadToEnd();
                    p.WaitForExit(15000);
                    output = (stdOut + "\n" + stdErr).Trim();
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                output = ex.Message;
                return false;
            }
        }

        public LiveTrafficStats PollStats()
        {
            LiveTrafficStats st = new LiveTrafficStats();
            if (!IsRunning) return st;
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create("http://127.0.0.1:" + ApiPort + "/connections");
                req.Method = "GET";
                req.Proxy = null;
                req.Timeout = 1000;
                req.ReadWriteTimeout = 1000;
                req.Headers["Authorization"] = "Bearer " + ApiSecret;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                {
                    string json = sr.ReadToEnd();
                    st.Connected = true;
                    long downTotal = ExtractJsonLong(json, "downloadTotal");
                    long upTotal = ExtractJsonLong(json, "uploadTotal");
                    st.TotalDownBytes = downTotal;
                    st.TotalUpBytes = upTotal;

                    MatchCollection mc = Regex.Matches(json, "\"id\"\\s*:\\s*\"");
                    st.ActiveConnections = mc.Count;

                    DateTime now = DateTime.UtcNow;
                    if (_lastUpTotal >= 0 && _lastPollUtc != DateTime.MinValue)
                    {
                        double sec = (now - _lastPollUtc).TotalSeconds;
                        if (sec > 0.2)
                        {
                            long dUp = Math.Max(0, upTotal - _lastUpTotal);
                            long dDown = Math.Max(0, downTotal - _lastDownTotal);
                            st.UpBytesPerSec = (long)(dUp / sec);
                            st.DownBytesPerSec = (long)(dDown / sec);
                        }
                    }
                    _lastUpTotal = upTotal;
                    _lastDownTotal = downTotal;
                    _lastPollUtc = now;
                }
            }
            catch { }
            return st;
        }

        private static long ExtractJsonLong(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*(\\d+)");
            long val;
            if (m.Success && long.TryParse(m.Groups[1].Value, out val)) return val;
            return 0;
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (_proc != null)
                {
                    try
                    {
                        if (!_proc.HasExited)
                        {
                            _proc.Kill();
                            _proc.WaitForExit(2500);
                        }
                    }
                    catch { }
                    try { _proc.Dispose(); } catch { }
                    _proc = null;
                }
                if (_job != null)
                {
                    _job.Dispose();
                    _job = null;
                }
                _lastUpTotal = -1;
                _lastDownTotal = -1;
            }
            if (OnStateChanged != null) OnStateChanged(false);
        }

        private void EmitLog(string msg)
        {
            if (OnLog != null) OnLog(msg);
        }

        public void Dispose()
        {
            Stop();
        }
    }

    public static class AutoStartHelper
    {
        private const string TaskName = "TunBridge_AutoStart";

        public static bool IsEnabled()
        {
            return RunSchtasks("/Query /TN \"" + TaskName + "\"");
        }

        public static bool SetEnabled(bool enable)
        {
            if (!enable)
            {
                return RunSchtasks("/Delete /TN \"" + TaskName + "\" /F");
            }
            string exePath = Process.GetCurrentProcess().MainModule.FileName;
            string workDir = Path.GetDirectoryName(exePath) ?? "";
            string userId = Environment.UserDomainName + "\\" + Environment.UserName;
            string xml =
                "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                "  <RegistrationInfo><Description>TunBridge Clash TUN Bridge Elevated AutoStart</Description></RegistrationInfo>\r\n" +
                "  <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + XmlEscape(userId) + "</UserId></LogonTrigger></Triggers>\r\n" +
                "  <Principals><Principal id=\"Author\"><UserId>" + XmlEscape(userId) + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
                "  <Settings>\r\n" +
                "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                "    <AllowHardTerminate>false</AllowHardTerminate>\r\n" +
                "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                "    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n" +
                "    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
                "    <Enabled>true</Enabled>\r\n" +
                "    <Hidden>false</Hidden>\r\n" +
                "    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
                "    <Priority>7</Priority>\r\n" +
                "  </Settings>\r\n" +
                "  <Actions Context=\"Author\"><Exec><Command>" + XmlEscape(exePath) + "</Command><WorkingDirectory>" + XmlEscape(workDir) + "</WorkingDirectory></Exec></Actions>\r\n" +
                "</Task>";
            string xmlPath = Path.Combine(Path.GetTempPath(), "tunbridge_task_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                File.WriteAllText(xmlPath, xml, Encoding.Unicode);
                return RunSchtasks("/Create /TN \"" + TaskName + "\" /XML \"" + xmlPath + "\" /F");
            }
            catch { return false; }
            finally { try { File.Delete(xmlPath); } catch { } }
        }

        private static string XmlEscape(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&apos;");
        }

        private static bool RunSchtasks(string args)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("schtasks.exe", args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi))
                {
                    p.WaitForExit(6000);
                    return p.ExitCode == 0;
                }
            }
            catch { return false; }
        }
    }
}
