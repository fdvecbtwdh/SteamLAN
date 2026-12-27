# 调研：把 Steam 联机改成局域网 / 自建网络（既有方案与可行性）

> 调研日期 2026-12-27。标记：**[文档]** = 一手文档/源码写明；**[推断]** = 基于证据的推论，未实测；**未确认** = 一手资料不足。

## 0. 两个目标游戏的关键差异（先说结论）

| 游戏 | 联机后端 | 覆盖安装该换什么 |
| --- | --- | --- |
| **Defilade**（AppID 5246700，Godot 4.7.1 自编 + GodotSteam GDExtension） | Steam 大厅（匹配/列表）+ SteamNetworkingSockets（本机实测走 **IP 直连 UDP 24850**，见 `defilade-static-analysis.md`） | `steam_api64.dll` 层（或已有的 `hid.dll` 入口）挂自定义 shim |
| **Big Walk**（AppID 1478500，Unity IL2CPP） | **Epic Online Services（EOS）中继**，不是 Steam 联机 **[文档]**（官方 EULA：*"Network traffic is sent via Epic Online Services, which is used to relay game data between the Client and Host"* https://bigwalk.game/eula ；FAQ https://bigwalk.game/faq ；PCGamingWiki 中间件列 EOS 2026-10-08） | 换 `EOSSDK-Win64-Shipping.dll`（EOS 模拟器），不是 `steam_api64.dll` |

> 对 Big Walk 的 `steam_api64.dll` 替换**基本无效**（它联机不走 Steam）。二期改走 EOS 层（`eosemu` / `EOS-Reimagined`，见 §3）。

## 1. 覆盖安装式 Steam 模拟器（替换 `steam_api(64).dll`）

| 项目 | 链接 | 能力 | 成熟度 | 坑 |
| --- | --- | --- | --- | --- |
| **Goldberg Steam Emulator** | https://gitlab.com/Mr_Goldberg/goldberg_emulator · 官网 https://mr_goldberg.gitlab.io/goldberg_emulator/ | 替换 `steam_api(64).dll` + `steam_appid.txt`；实现了 `Steam_Matchmaking`、`Steam_Networking`（旧）、`Steam_Networking_Sockets`、`Steam_Networking_Messages`、`Steam_Networking_Utils` 等；`CreateListenSocketP2P`/`ConnectP2P`/`CreateListenSocketIP`/`ConnectByIPAddress` 有真实 LAN 实现；支持 `custom_broadcasts.txt`、`disable_networking.txt`、`offline.txt` | **上游停更**：最后提交 2023-05-08（SDK 1.56/1.57），最后 Release v0.2.5（2019） | 要求**同一局域网**；同机不能同时跑两个同 appid；`ConnectP2PCustomSignaling`/FakeIP/SDR 系列未实现；`Steam_Networking_Messages` 的 IP identity 返回 TODO；未破 SteamStub DRM |
| **gbe_fork（Detanup01）** | https://github.com/Detanup01/gbe_fork | Goldberg 活跃分叉，支持到 SDK 1.65；有 `networking_sockets_lib`（PR #495 修 Sockets lane/SendMessages，PR #575 修 `GetRelayNetworkStatus`）；按游戏 `configs.*.ini` | 3017★，最后推送 2026-12-25 | 与原版不兼容；README 标注 server-list 两项 "currently broken"；自签证书易被 AV 误报；同 LAN 要求 |
| **SmartSteamEmu** | https://word-9.itch.io/smartsteamemu · 反编译分支 https://github.com/MAXBURAOT/SmartSteamEmu | 启动器注入式（保留原版 `steam_api.dll`），模拟 lobby / server browser、无网 LAN | 老项目，2018 后基本停更 | 一手文档少；SNS 支持度**未确认**；社区报告新版游戏失效 |
| **CreamAPI / LumaEmu / Online-Fix / Unsteam** | CreamAPI: https://github.com/FroggMaster/CreamInstaller （发行版闭源） | CreamAPI 是 DLC 解锁 proxy，**不涉网络层**；其余闭源、机制**未确认** | — | 不作为可验证基线 |
| **Steamless** | https://github.com/atom0s/Steamless | 解 SteamStub DRM 壳，不涉网络 | 5303★，2024-03-30 | 一般要「先 Steamless 再上模拟器」；Defilade 未见 SteamStub |

## 2. 纯 DLL 代理 / 劫持 → LAN 或自建后端（最接近目标）

| 项目 | 链接 | 做法（且对我们有参考价值的点） | 成熟度 / 坑 |
| --- | --- | --- | --- |
| **ReFix** | https://github.com/Coronitaa/ReFix | C++ 代理替换 `steam_api` **和 EOS DLL**，不改游戏其他文件、带 `Uninstall_ReFix` 还原。模式 1 "LAN Offline" 完全不依赖 Steam/互联网（配 RadminVPN/Hamachi/ZeroTier）；模式 2 "Online via Steam (Spacewar 480)" 借用真 Steam 后端。`src/steam_proxy.cpp` 用 ASM 跳转表转发 1141 个导出到 `steam_api64_valve.dll`，hook `SteamAPI_Init`/`ISteamMatchmaking`，自动 UPnP + 防火墙规则，Rich Presence 写 `+connect <PUBLIC_IP>:7777` | 46★，2026-07-18 建，2026-12-26 仍更；GPL-3.0。**现成的「导出表转发 + 只 hook 少数函数」范式** |
| **SKYNET Steam Emulator** | https://github.com/Hackerprod/-SKYNET-Steam-Emulator | 保留原 `steam_api64.dll`，进程内注入 hook（EasyHook）改 Steam client 导入槽、内存改 `steamnetworkingsockets.dll` SDR CA；自建 .NET 后端（HTTP 27080 / UDP 发现 27081 / TCP relay 27082 / UDP SDR relay 28009），用 `ISteamApps/GetSDRConfig` 下发 `sdr-relays.ini` | 实验性，面向 Dota2/CS2/Deadlock；工作量大、自签 CA |
| **partyessenist/steamemu** | https://github.com/partyessenist/steamemu | drop-in 重实现 `steam_api(64).dll`：LAN 组播 `239.198.7.4:47854` 发现，`ISteamMatchmaking` lobby + `ISteamNetworkingSockets` UDP + `ISteamFriends` presence | 1★，极早期（2026-07） |
| **Defilade_zh** | https://github.com/Minidoracat/Defilade_zh · https://github.com/Minidoracat/Defilade_zh/blob/main/docs/architecture.md | **Defilade 专属的、已实机验证的覆盖安装位**：游戏目录放 `hid.dll` 代理（转发 `System32\hid.dll` 全部导出；`Defilade.exe` 静态导入 HID.DLL），`DllMain` 改 `Defilade.exe` 的 IAT `KERNEL32!GetProcAddress`，拦截 `godotsteam_init`/`sentry_gdextension_init` 并包初始化回调；**不改任何游戏原档**，Steam 更新/验证完整性不会覆盖（新增文件不在 manifest 里） | v0.5.2 支持 EA v0.1.277 / Build 27690032（正是本机版本）；**我们的 loader 直接照这个入口做** |

旁证：`Modrinth steam-bridge`（用内网 `ISteamNetworkingSockets` 走 SDR）https://modrinth.com/project/steam-bridge ；`coop-anything` Spacewar 480 中继手册 https://github.com/cranebeaker/coop-anything/blob/main/playbook/networking-steam-spacewar.md ；`Moon-River`（Steamworks 480 + LAN UDP 广播 39886 + 直连 IP 双栈）https://github.com/Zexyen/Moon-River/blob/main/docs/MULTIPLAYER.md 。

## 3. EOS 侧的 drop-in LAN 模拟器（Big Walk 二期用）

| 项目 | 链接 | 能力 | 成熟度 / 坑 |
| --- | --- | --- | --- |
| **EOS-Reimagined** | https://github.com/anishgoyal1108/EOS-Reimagined | 替换 `EOSSDK-Win64-Shipping.dll`；导出与真 SDK 一致的 C API；LAN 广播发现同游戏副本、加密 P2P 直连 lobby 主机；承载 lobby/sessions/presence/游戏流量；未实现桩 `EOS_NotImplemented` | 14★，GPL-3.0，2026-12-25 仍更；要求**同一 LAN**（跨网要 Tailscale/Hamachi）；只与 EOSR 客户端互通 |
| **partyessenist/eosemu** | https://github.com/partyessenist/eosemu | drop-in 重实现 EOS SDK 1.19.1.2；LAN UDP 广播 47100；支持 `EOS_Lobby`/`EOS_Sessions`/`EOS_P2P`（UDP + seq/ack/重传）；同机双开用 `EOSEMU_PROFILE` | 0★，极早期；Win64 only（EOS 1.19 无 Win32）；平台启动器可能把真 DLL 还原 |

## 4. Steam 网络层本体（SDR）的边界

- **GameNetworkingSockets（Valve 开源）** https://github.com/ValveSoftware/GameNetworkingSockets —— 与 Steam 版 `ISteamNetworkingSockets` 同一套 API 的开源实现：「Steam is not needed」；UDP 可靠/不可靠、加密、分片、lanes、ICE、**自定义 signaling**、`ISteamNetworkingMessages`。**SDR 中继代码不开源**（README：开源版不支持接入 SDR 中继网）。
- **SDR 官方文档** https://partner.steamgames.com/doc/features/multiplayer/steamdatagramrelay —— SDR 仅限 Steam 分发游戏；第三方接入需 GC SDK 签票据/证书，且需自己实现 `ConnectP2PCustomSignaling`/`ReceivedP2PCustomSignal` + 持久 signaling + STUN/TURN。**第三方游戏无法合法/技术上接入真实 SDR**。
- 官方明确：`ISteamNetworkingSockets` **支持「自定义 P2P signaling」**（自己用 ICE/STUN/TURN 或普通 UDP 交换地址），也支持纯 UDP 的 `ConnectByIPAddress` —— 也就是说「不用 SDR、自己走 IP」是 API 设计上就允许的路径。
- 老游戏官方 LAN 开关（`sv_lan 1`、`sv_allow_lobby_connect_only 0`）只对 Source 系等自带 LAN 模式的游戏有效（L4D2、Alien Swarm），Defilade 没有这种开关。

## 5. Godot / GodotSteam 侧 

- **GodotSteam** https://godotsteam.com/classes/networking_sockets/ —— `connectP2P(steam_id, virtual_port, options)` / `createListenSocketP2P(virtual_port, options)`（走 Steam 后端+SDR），`connectByIPAddress(ip:port)` / `createListenSocketIP(ip, options)`（纯 UDP）两套并存；`initRelayNetworkAccess`、`getRelayNetworkStatus` 为 SDR 准备。
- **GodotSteam MultiplayerPeer** https://godotsteam.com/classes/multiplayer_peer/ —— 用 `connectP2P`/`createListenSocketP2P` + SteamID；`server_relay` 把客户端流量经主机中转。**Defilade 的 `libgodotsteam...dll` 里不含 MultiplayerPeer 字符串 → 游戏没走这个子模块**（走 GodotSteam 的 raw 方法）。
- Godot 内置 `ENetMultiplayerPeer` 等：只有游戏本来支持 IP 路径时才有用（Defilade 的日志显示它确实有 IP 端口路径：`hosting on port 24850`）。
- ExpressoBits SteamMultiplayerPeer https://github.com/expressobits/steam-multiplayer-peer —— 第三方同功能 GDExtension，2025-12 已停更。

## 6. 虚拟局域网（把众人塞进同一个 LAN）

| 工具 | 链接 | 说明 | 对「LAN 广播发现」的影响 |
| --- | --- | --- | --- |
| ZeroTier | https://docs.zerotier.com/protocol | VL1 P2P + VL2 以太网仿真，免费 slow relay，可自建 | **最像真 LAN**，广播/组播可达（[推断] 首选） |
| Tailscale | https://tailscale.com/kb/1155/terminology-and-concepts | WireGuard overlay（L3），DERP 中继回退 | **不转发广播/组播** → 依赖广播发现的方案会失效，只能用获知 IP 的点对点 |
| Radmin VPN | https://www.radmin-vpn.com/ | 免费虚拟局域网，Direct P2P，AES-256，面向游戏 | 广播支持**未确认**；本机已装（网卡 26.193.232.204，Defilade 已把它当 LAN 地址列出） |
| Hamachi | https://www.vpn.net/ | 老牌托管虚拟 LAN | 托管在 LogMeIn；广播**未确认** |

> Defilade 日志已证实它会把 **Radmin VPN 的 26.x 地址**当作本机 LAN 地址列出来 → 「IP 直连 + Radmin/ZeroTier」这条路天然适配 Defilade。

## 7. 针对本项目两条路线的判断

### Defilade（先做）

- **路线 A（推荐，最轻）**：**只替换「大厅/发现」+「门禁/身份」，数据传输沿用游戏自带的 IP:24850 直连**。
  - 证据：日志里主机 `hosting on port 24850` 并把本机 LAN 地址列出来；客户端 `joining <ip>:24850`；`send buffer/timeouts` 是 SteamNetworkingSockets 的全局配置，说明游戏数据面走 `SteamNetworkingSockets` 的 IP 模式（`CreateListenSocketIP`/`ConnectByIPAddress`），**不依赖 SDR**。
  - 需要确认（Phase 0 动态抓调用）：客户端从大厅拿到的是房主 IP 还是 SteamID（`ConnectP2P`）；`GetSDRConfig`/`InitRelayNetworkAccess` 是否被调用。
  - 实现：`steam_api64.dll` shim（或 `hid.dll` 注入 + 进程内 IAT 钩）——大厅 API 改成「局域网广播 + 自建小 broker」伪大厅；`SteamApps` 门禁返回已拥有；`SteamFriends/User` 返回本地昵称与假 SteamID；`SteamNetworkingSockets` 的 IP 模式若因无 Steam 客户端无法初始化，则自己实现 UDP 版（或转发给真 Steam 时走「Steam 在跑」模式）。
- **路线 B（兜底）**：gbe_fork 整包替换 `steam_api64.dll` + ZeroTier/Radmin 虚拟 LAN（Goldberg 有 lobby + SNS 的 LAN 实现）。缺点：gbe_fork 的 lobby/SNS 接口覆盖面是否对上 GodotSteam 的 `SteamMatchmaking009` / `SteamNetworkingSockets013`（SDK 1.65）要实测；列举/版本号等大厅语义可能与 Defilade 的字段对不上（游戏列表要显示版本、密码、座位数、房主名）。
- **注入位（两种路线都适用）**：`hid.dll` 代理（Defilade_zh 已实机验证：不改游戏原档、Steam 更新/验证完整性不覆盖）。比直接替换 `steam_api64.dll` 更抗更新（Steam 验证会重下被替换的原文件）。

### Big Walk（二期）

- 联机走 **EOS**，不是 Steam。要做的是 **EOS DLL drop-in 模拟器**（EOS-Reimagined / eosemu 为参考或直接改）+ 虚拟 LAN；需先确认它实际链接的 `EOSSDK-Win64-Shipping.dll` 版本与导出。PS5/Switch 2 跨平台无法靠 PC DLL 替换实现。

## 8. 使用度数据（2026-12-27 实时抓取：GitHub API / GitLab API / Modrinth API）

> stars、fork、release 下载量都是抓取当时的数字；「下载量」= 该仓库所有 GitHub Release 附件的 download_count 之和（只算 GitHub Releases，不代表全部用户，很多项目靠网盘/QQ 群/其它镜像分发）。

| 项目 | 平台 | Stars | Forks | Release 下载 | 最后推送 | 备注 |
| --- | --- | ---: | ---: | ---: | --- | --- |
| **gbe_fork**（Detanup01） | GitHub | 3,017 | 371 | 624,898 | 2026-12-25 | 事实上的 Goldberg 主流分叉，活跃 |
| **Goldberg**（原版） | GitLab | 1,102 | 380 | —（GitLab 不计） | 2026-09（活动） | 停更但基数大，社区到处在用 |
| **Steamless** | GitHub | 5,303 | 329 | 993,583 | 2024-03-30 | SteamStub 解包，最热门 |
| **CreamInstaller**（CreamAPI 管理） | GitHub | 2,148 | 163 | 634,157 | 2026-12-18 | 只解锁 DLC，不涉联机 |
| **SteamKit** | GitHub | 3,263 | 545 | 17,483 | 2026-12-18 | Steam 客户端协议库（参考/工具用） |
| open-steamworks | GitHub | 262 | 90 | 0 | 2017-01-14 | 已归档 |
| **SKYNET Steam Emulator** | GitHub | 147 | 19 | 0 | 2026-12-13 | 内存 hook + 自建 SDR relay，小众 |
| **ReFix** | GitHub | 46 | 10 | 2,226 | 2026-12-26 | 很年轻但迭代快（48h 内 3 个 release）；fork `Getotem/ReFix-resocket` 32★ |
| **steamemu**（partyessenist） | GitHub | 1 | 0 | 82 | 2026-07-17 | 极早期实验品（但方向最贴近我们） |
| **eosemu** | GitHub | 0 | 0 | 10 | 2026-07-17 | 极早期 |
| **EOS-Reimagined** | GitHub | 14 | 7 | 540 | 2026-12-25 | EOS 侧唯一还在更新的，仍早期 |
| **Defilade_zh**（Defilade 中文化，含 hid.dll 覆盖安装 loader） | GitHub | 19 | — | 43,053 | 2026-12-27 | 本游戏作者在用，下载量不错 → loader 已被大量玩家验证 |
| **GameNetworkingSockets**（Valve 开源 SNS） | GitHub | 10,172 | 790 | 0 | 2026-12-05 | 官方开源实现 |
| **GodotSteam** | GitHub(已归档) | 3,780 | 225 | 32,423 | 2026-11-08 | 主开发已迁 Codeberg |
| **steam-multiplayer-peer**（ExpressoBits） | GitHub | 519 | 29 | — | 2025-12-04 | 已停更，作者推荐改用 GodotSteam |
| **ZeroTierOne** | GitHub | 17,362 | 2,008 | 242 | 2026-12-17 | |
| **Tailscale** | GitHub | 41,778 | 3,766 | 579 | 2026-12-26 | |
| **coop-anything**（Spacewar 480 手册） | GitHub | 2,372 | 329 | 0 | 2026-12-14 | 社区热度高，纯文档 |
| **Moon-River**（Steamworks 480 + LAN 双栈文档） | GitHub | 78 | 2 | 19,247 | 2026-12-27 | |
| **Joint-Operations**（Steam 接口研究文档） | GitHub | 5 | 3 | — | 2026-12-25 | 研究向 |
| **unsteam** | GitHub | 39 | 3 | 2,551 | 2025-08-01 | 教学性质 |
| **steam-bridge**（Modrinth，内部 SNS 走 SDR） | Modrinth | — | — | 2,109 次下载 | — | Minecraft mod |

**怎么读这些数**

- 「Steam 模拟器」大类里真正的赢家是 **gbe_fork**（3k★ + 62 万次下载）与老牌 **Goldberg**（1.1k★@GitLab）；它们自带「离线模式 + 同一 LAN 联机」路线，正好对我们**家庭库离线**的用法。
- 和我们最像的**drop-in 新项目**都还很年轻：ReFix 46★、EOS-Reimagined 14★、steamemu 1★、eosemu 0★ —— 说明「有人在做、方向对，但都别指望开箱即用」。
- **Defilade_zh 的 `hid.dll` loader 已有 4.3 万次下载**（本游戏玩家圈实打实使用），说明这条覆盖安装路线在 Defilade 上是被大量玩家验证过的。

## 9. 未确认清单

- Defilade 在线 join 时客户端到底调 `ConnectP2P`（SteamID）还是 `ConnectByIPAddress`（IP:24850）—— 读 pck 不可行（自定义加密包），要 Phase 0 动态钩一次。
- 游戏读大厅字段用的 key 名（版本号、密码、座位、模式、房主 IP 等）—— Phase 0 抓 `SetLobbyData` 即可列出。
- gbe_fork 对 `SteamMatchmaking009`/`SteamNetworkingSockets013` 的实际覆盖度。
- Big Walk 的 EOS DLL 文件名/SDK 版本、是否同时调 Steam API。
- Radmin VPN / ZeroTier 的实际广播行为。
