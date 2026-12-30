# TunBridge

面向 Windows 的轻量透明 TUN 代理桥接器（WPF + Mihomo + Wintun）。专为仅提供本地 `SOCKS5` / `HTTP` 代理端口（无原生 TUN 模式）的代理客户端设计，自动将不支持系统代理的命令行工具、沙盒插件或特定桌面进程接管并桥接到现有上游代理。

## 特性

- **进程级 / 规则级透明分流**：支持 `process_only`（仅代理指定进程，其余直连）与常规规则路由，兼容 KCP/UDP 网游与国内应用。
- **三重防回环保护**：自动识别常见上游代理进程并置顶 `DIRECT`、绑定物理网卡直出、通过 `route-exclude-address` 自动排除局域网私有网段（保护本地 NAS / 局域网服务）。
- **零外部运行时依赖**：基于 Windows 系统自带 .NET Framework 4.x `csc.exe` 编译，内置 JobObject 内核进程守护，退出时自动干净回收子进程与虚拟网卡。
- **图形化管理与一键安装**：提供规则编辑、实时日志、连接观测、配置导入导出、开机自启计划任务及独立卸载程序。

## 使用方法

1. 从 [Releases](../../releases) 下载 `TunBridge_Setup_v1.0.exe` 并运行安装。
2. 在界面中确认上游本地代理端口（默认 `127.0.0.1:10808` SOCKS5 / `10809` HTTP），选择路由模式后点击启动 TUN。

## 从源码构建

本仓库源码不包含第三方内核二进制文件。如需自行打包，请将以下第三方组件放入 `core/` 目录后运行 `installer/build_tunbridge.ps1`：

- `core/mihomo.exe`（[MetaCubeX/mihomo](https://github.com/MetaCubeX/mihomo)，GPL-3.0）
- `core/wintun.dll`（[WireGuard Wintun](https://www.wintun.net/)，x64 签名版）
- `core/geoip.metadb`、`core/geosite.dat`

## 开源协议

本项目自研代码部分采用 MIT License；Release 安装包中内嵌的 Mihomo 内核遵循 GPL-3.0 协议，Wintun 驱动遵循 WireGuard 官方许可。
