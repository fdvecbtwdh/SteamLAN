# SteamLAN

把 Steam 联机游戏的「大厅 + 联机服务」改造成**局域网 / 虚拟局域网（Radmin VPN、ZeroTier 等）**联机，做成覆盖安装式的 DLL 外挂（不碰游戏本体），面向 **Steam 家庭库（各人离线模式启动）** 场景：不能同时上线用 Steam 联机服务时，大家靠它互相看见房间、直连开打。

目前主目标：**Defilade**（AppID 5246700）。二期：**Big Walk**（AppID 1478500，联机走 EOS，另做）。

## 下载 · 懒人包（Windows）

到 [Releases](https://github.com/fdvecbtwdh/SteamLAN/releases/latest) 下载最新安装包（`SteamLAN-Defilade-*.cmd`），双击：

1. 自动扫描 Defilade 游戏目录（Steam 库里的 `steamapps\common\Defilade`）；扫不到就在窗口里点「浏览…」手动选。
2. 填一个昵称（默认你的 Windows 用户名，联机时显示）。
3. 点「安装」→ 完成。

装了什么：

| 文件 | 说明 |
| --- | --- |
| `steam_api64.dll` | 我们的代理（把 Steam 调用转给下一行的模拟器，并修掉它的崩溃 bug） |
| `steam_api64_orig.dll` | gbe_fork（Goldberg Steam Emulator 分叉）的 DLL：离线假账号 + 局域网大厅 + LAN P2P |
| `steam_api64_valve_backup.dll` | 原来的 Valve `steam_api64.dll` 备份（卸载时还原） |
| `steam_settings\` | 假账号名、appid（5246700）、interface 表 |
| `hid.dll` + `defilade_zh\` | [Defilade_zh](https://github.com/Minidoracat/Defilade_zh) v0.5.2 中文化（一并装上，介意可删掉这两个） |
| `SteamLAN_卸载.cmd` | 一键还原 |

**玩的时候**：每个人把 Steam 切成**离线模式**后启动游戏 → 多人游戏 → 创建房间 / 在公开房间列表里看到彼此 → 加入 → 开战。**所有人要在同一个局域网里**（异地的用 Radmin VPN / ZeroTier 组虚拟局域网；Windows 防火墙要放行游戏）。
如果要恢复原样：运行游戏目录里的 `SteamLAN_卸载.cmd`（或删掉上表新增文件、把 `steam_api64_valve_backup.dll` 改回 `steam_api64.dll`）。

> 安装包自身也是个 zip：把它改后缀成 `.zip` 可以用 7-Zip / WinRAR 打开，直接看/拿里面的文件（用不上安装器时）。

## 文档

- [调研：Steam 联机改局域网的既有方案](docs/research.md)
- [Defilade 实现方案](docs/design-defilade.md)
- [Defilade 静态分析（本机取证）](docs/defilade-static-analysis.md)
- [Defilade 真实 Steam 调用序列（trace）](docs/defilade-api-trace.md)
- [gbe_fork 实测与崩溃修复](docs/gbe-fork-fix.md)
- [懒人包安装器（设计 + 验证记录）](docs/installer.md) · [安装器使用说明](installer/README.md)

## 目录

```
docs/            调研、方案、分析、取证记录
installer/       懒人包安装器的源文件与构建脚本（产物在 dist/，不提交）
src/proxy/       steam_api64 代理源码（trace + hook + 修复；build.cmd = MSVC）
games/defilade/  Defilade 专用笔记
games/bigwalk/   Big Walk（二期）
```

## 原理（一句话）

Defilade 用 GodotSteam 调 steam_api64：大厅（ISteamMatchmaking）+ SteamNetworkingSockets **P2P**（CreateListenSocketP2P / ConnectP2P，走 Steam 中继）。
我们把 `steam_api64.dll` 换成自家代理 → 转发给 gbe_fork（它用局域网广播实现大厅和 P2P 连接，不需要 Steam 在线）→ 顺带修掉 gbe_fork 的 `ConvertPingLocationToString` 栈溢出崩溃（`strncpy` 按 1024 补 0 写爆 GodotSteam 513 字节缓冲）。

## 原则 / 致谢

- 只替换/新增游戏目录里的 DLL；不修改 `Defilade.exe` / `Defilade.pck` / `libgodotsteam*.dll`，卸载可还原。
- 仅限已购买/家庭库共享的自用游戏、好友间联机使用；不用于绕过 DRM 或商业分发。
- 依赖 [gbe_fork](https://github.com/Detanup01/gbe_fork)（**LGPL-3.0**，以独立 DLL 动态加载方式随包分发，源码见上游）与 [Defilade_zh](https://github.com/Minidoracat/Defilade_zh)（**MIT**，v0.5.2，含其 `hid.dll` 与 `defilade_zh/`）。

## 许可（License）

- 本仓库自己的代码（`src/`、`installer/` 等）：**[GPL-3.0](LICENSE)**（Copyright (c) 2026 fdvecbtwdh）。
- 随包分发的第三方组件：见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)（gbe_fork = LGPL-3.0，全文在 [LICENSES/LGPL-3.0.txt](LICENSES/LGPL-3.0.txt)；Defilade_zh = MIT）。
