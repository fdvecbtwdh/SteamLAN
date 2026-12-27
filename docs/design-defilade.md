# Defilade 实现方案：覆盖安装式 Steam→局域网 联机外挂（SteamLAN）

> 版本：2026-12-27 草案 v0.1（等 Phase 0 动态追踪数据回来后再定稿）
> 前置阅读：`defilade-static-analysis.md`（本机取证）、`research.md`（既有方案调研）

## 1. 目标与非目标

**目标**

- 不修改 `Defilade.exe` / `Defilade.pck` / `libgodotsteam*.dll`。
- 通过「往游戏目录放文件 / 覆盖一个 DLL」的方式启用；卸掉这些文件即恢复原状，Steam 更新与「验证文件完整性」不会把它冲掉。
- 联机**不依赖 Steam 的匹配与中继服务**：游戏列表/搜索/快速匹配改成本机局域网（或 Radmin VPN / ZeroTier 等虚拟 LAN）内发现；数据传输走游戏自带的 IP:24850 直连（或由 shim 接管）。
- 同一套 shim 框架能复用到别的游戏（二期 Big Walk 走 EOS 层另做，见 §9）。

**非目标**

- 不做盗版/绕过付费：仍要求你拥有游戏（门禁可以直接放行，但只在本机自用）。
- 不改游戏玩法/数值；不碰 pck 里的脚本。
- 不去接 Valve SDR（官方明确第三方不能接入）。

## 1.1 使用场景（2026-12-27 主人补充，定稿依据）

**Steam 家庭库 + 离线模式多人联机**：库里只有 1 份 Defilade，同时只能 1 人在线；大家把各自 Steam 调成**离线模式**后都能启动游戏（家庭库离线可启动），但此时拿不到 Steam 的联机服务（大厅列表、SDR relay、在线票据）。

对这场景的含义（直接决定方案）：

| 约束 | 对方案的要求 |
| --- | --- |
| Steam 处于 **离线模式**（客户端在跑、但不连 Valve 后端） | 不能依赖 Steam 任何在线服务：大厅匹配→必须由 shim 的局域网伪大厅接管；`ConnectP2P`/SDR → 必须改走 LAN/IP 直连 |
| 家庭库**借用者**离线时 License 不一定判给本地账号 | `[gate] open: Steam has this account's copy` 这一步在离线/借用者场景大概率会失败 → shim 必须**接管门禁**返回「已拥有」 |
| 不能改游戏本体（更新会失效） | 继续用 `hid.dll` 覆盖安装口 + 不动原档（见 §3.4） |
| 多人各自离线、互不依赖 Valve 服务器 | 只有**同一局域网/虚拟 LAN（Radmin、ZeroTier）**内互联可行 → 选 IP 直连（24850/UDP）+ LAN 广播发现（§3.3） |
| 不能靠 Steam 昵称/SteamID 做身份 | 昵称/SteamID 由 `steamlan.ini` 或机器名生成（每台机唯一） |

> 结论：家庭库离线场景 = **「Steam 在离线状态」**，它比「Steam 在跑但只用它做 init」更严格：我们连 `SteamAPI_Init` 的返回值都不能依赖真的 steam_api64（离线+借用者时可能失败/门禁失败）。所以默认走 **「steam_api64 完全由 shim 顶替」** 模式（真 dll 只作可选转发底），这也是 Goldberg / gbe_fork 的路线。
>
> 由此 M0 结束后会先花半天实测 **gbe_fork 直接覆盖**（离线 + 同 LAN 大厅/SNS 是它的主场）；如果它接口版本对得上（`SteamMatchmaking009`、`SteamNetworkingSockets013`、`SteamAPI_SteamNetworkingSockets_SteamAPI_v013`），我们就只做「配置 + 少量补丁」；对不上再走自写 shim。

## 2. 已确认的架构事实（决定方案形状）

1. `libgodotsteam.windows.template_release.x86_64.dll` **静态导入** `steam_api64.dll` 的 770 个导出（766 `SteamAPI_*` + 4 `SteamInternal_*`，按名字）。
   → 任何替代 snim 必须导出**全部 770 个名字**；少一个，GDExtension 直接加载失败。
2. 游戏界面走 GodotSteam `Steam` 单例（没用 `SteamMultiplayerPeer`）；用到的接口族：`ISteamMatchmaking`（大厅）、`ISteamNetworkingSockets`（含 IP 模式）、`ISteamNetworkingMessages`、`ISteamNetworking`（老）、`ISteamNetworkingUtils`、`SteamApps`、`SteamFriends`、`SteamUser`、`SteamUtils` 等。
3. 日志证据：
   - `[gate] open: Steam has this account's copy (app 5246700)` —— 有一个 **Steam 所有权门禁**。
   - `[steam] send buffer: 32768 KB` / `connection timeouts: initial 60000 ms, connected 120000 ms` —— 通过 `ISteamNetworkingUtils::SetConfigValue*` 设的 SNS 全局配置。
   - `[lobby] opened <lobby id>` —— `ISteamMatchmaking::CreateLobby`。
   - `[net] hosting on port 24850 (LAN 192.168.x.x, 26.x.x.x)` —— 主机开 **UDP 24850 IP 监听**；客户端 `[net] joining <ip>:24850`；单人模式是「第二个进程当主机 127.0.0.1:24850，主窗口当客户端」。
   - `[net] peer <id> connected from <ip>` / `hello from <hostname> (version)` / `silent for 45 s -- cutting` —— 游戏自己的会话层，与 Steam 无关。
4. GodotSteam 接口版本：`SteamClient023`、`SteamUser023`、`SteamFriends018`、`SteamUtils011`、`SteamApps009`、`SteamMatchMaking009`、`SteamNetworkingSockets013`、`SteamNetworkingUtils004`、`SteamNetworkingMessages002`、`SteamNetworking006`。
5. 覆盖安装入口（Defilade_zh 已实机验证的做法，同一 build 27690032）：
   - `Defilade.exe` 静态导入 `HID.DLL`（4 个 `HidD_*`），`hid.dll` 不在 KnownDLLs → **游戏目录放一个 `hid.dll` 代理**会被优先加载；
   - `DllMain` 里改 `Defilade.exe` 的 IAT `KERNEL32!GetProcAddress`，当引擎查 `godotsteam_init` 时返回包装函数，从而拿到 GDExtension 加载/初始化的控制点；
   - 不改任何游戏原档 → Steam 更新、验证完整性都不会覆盖。

## 3. 总体结构

```
Defilade 目录（只新增，不改原档）
├─ Defilade.exe / Defilade.pck / libgodotsteam...dll / steam_api64.dll （原样）
├─ hid.dll                  ← 我们的 loader 代理（转发 System32\hid.dll 的 4+ 个导出，DllMain 改 IAT）
└─ SteamLAN/
   ├─ steamlan.ini          ← 昵称、假 SteamID、组播/端口、broker 地址、互联名单、日志开关
   ├─ steamlan_core.dll     ← 核心 shim：steam_api64 全量导出转发 + 大厅/身份/门禁的局域网实现
   └─ logs/                 ← 调用追踪（可关）
```

数据流（目标形态）：

```
[host]                                    [client]
Defilade → GodotSteam → steamlan_core.dll   Defilade → GodotSteam → steamlan_core.dll
   CreateLobby()   → 本地伪大厅（内存）           RequestLobbyList() → 听 1 秒 LAN 信标/broker 目录
   SetLobbyData()  → 更新大厅元数据               JoinLobby(id)      → 取回元数据 → LobbyEnter_t 回调
   StartMatch      → 监听 UDP :24850              GetLobbyData()     → 拿到房主 IP/端口
        ▲                                               │
        └──────────── 游戏自己的 UDP 24850 直连 ──────────┘
             （SteamNetworkingSockets IP 模式，或 shim 的 UDP 实现）
```

### 3.1 为什么「只做匹配层」就可能够了

- 游戏的数据面已经是 **IP:24850 直连**（`ConnectByIPAddress`/`CreateListenSocketIP`，SteamNetworkingSockets 的纯 UDP 模式），不经过 SDR。
- Steam 只剩三件事挡路：① 门禁（`[gate]`）；② 大厅的建/列/搜/加入；③ 身份显示（Steam 昵称/SteamID）。
- 若追查证明在线 join 走的是 `ConnectP2P(steamid)`（经 SDR），则 shim 把它改写成「按 SteamID 查表→对应 IP:24850 的 ConnectByIPAddress」，不必重写协议。

### 3.2 Phase 0：动态追踪（先做，1 天内）

目的：把 pck 里看不到的调用面抓出来，避免盲写。

做法：做一版 **trace 模式**的 `steamlan_core.dll`（或直接替换 `steam_api64.dll` 的简易代理）：
- 用 770 个导出的生成的转发表（从 `libgodotsteam` 的导入表自动生成 `steamlan_exports.def`），每个导出包一层日志（函数名、关键入参、返回值、调用线程）。
- 特别记录：`CreateLobby`/`RequestLobbyList`/`JoinLobby`/`SetLobbyData`（key+value）/`GetLobbyData` 的 key、所有 `CreateListenSocket*`/`Connect*` 的地址与 port、`InitRelayNetworkAccess`/`GetSDRConfig` 调用、`SteamAPI_Init` 及返回、`Gate` 用的是哪个 Apps 函数。
- 用两台机器（本机 + 邻居/第二台虚拟机或同机双开）走一遍：建房 → 列表 → 加入 → 进图，产出 `docs/defilade-api-trace.md`。

产出后立刻能确定：
- 大厅 key 清单（版本号、密码、座位、模式、房主地址等）；
- 在线 join 是 `ConnectByIPAddress` 还是 `ConnectP2P`；
- 门禁具体函数（`BIsSubscribedApp` / `UserHasLicenseForApp` / `GetAppOwner` / `GetAppInstallDir`…）；
- 是否调用 `InitRelayNetworkAccess`、是否读 `GetSDRConfig`。

### 3.3 核心 shim（`steamlan_core.dll`）组件

| 模块 | 内容 | 依赖的 Steamworks 结构/回调 |
| --- | --- | --- |
| **导出转发层** | 770 个 `SteamAPI_*`/`SteamInternal_*` 导出。未实现的一律转给真 `steam_api64.dll`（改名放 `SteamLAN/steam_api64_orig.dll` 或直接无 Steam 时返回安全默认值） | `.def` 自动生成 |
| **Init/回调泵** | `SteamAPI_Init`/`SteamInternal_SteamAPI_Init`、`SteamAPI_RunCallbacks`、`RegisterCallback`/`UnregisterCallback`、`RegisterCallResult`/`UnregisterCallResult`、`GetHSteamPipe`/`GetHSteamUser`/`GetHSteamPipe`；自己维护回调队列，`RunCallbacks` 时按注册的回调 id 分发 | 回调用例：`LobbyCreated_t`(k_iSteamMatchmakingCallbacks+1, 513)、`LobbyEnter_t`(+2, 504)、`LobbyDataUpdate_t`(+4, 505)、`LobbyChatUpdate_t`(+3, 506)、`LobbyChatMsg_t`(+5, 507)、`LobbyGameCreated_t`(+6, 509)、`GameLobbyJoinRequested_t`(+7, 501)、`PersonaStateChange_t`、`SteamServersConnected_t` 等（以 Steamworks SDK 头 `isteammatchmaking.h` 为准） |
| **身份/门禁** | `SteamAPI_SteamUser_v023`→`GetSteamID`/`BLoggedOn`；`SteamFriends_v018`→`GetPersonaName`、`GetFriendPersonaName`、`GetPersonaState`、`RequestUserInformation`…；`SteamApps_v009`→ 门禁用到的 `BIsSubscribedApp`/`BIsSubscribedFromFreeWeekend`/`GetAppOwner`/`GetAppInstallDir`/`GetCurrentGameLanguage` 返回「已拥有」 | 假 SteamID 从 ini/sha 机器码生成（7656119xxxxxxxxxx 合法格式） |
| **局域网发现** | 主机周期广播大厅信标（UDP 广播 + 组播 239.198.7.4:47854，兼容 Radmin/ZeroTier；可选 `broker` 模式：UDP/TCP 小服务器，给不能广播的 Tailscale 用；再加 `peers=` 静态互联列表兜底） | 信标内容：lobby id、房主 nickname、SteamID、全部 lobby data、成员数、过期时间 |
| **伪大厅** | `ISteamMatchmaking`（009）：`RequestLobbyList`（+ `AddRequestLobbyList*` 各种过滤：String / Numerical / NearValue / SlotsAvailable / Distance / ResultCount）、`GetLobbyByIndex`、`CreateLobby`、`JoinLobby`、`LeaveLobby`、`GetLobbyData/SetLobbyData/DeleteLobbyData/GetLobbyDataCount/GetLobbyDataByIndex`、`GetLobbyMemberData/SetLobbyMemberData`、`SendLobbyChatMsg/GetLobbyChatEntry`、`RequestLobbyData`、`SetLobbyGameServer/GetLobbyGameServer`、`SetLobbyMemberLimit/GetLobbyMemberLimit`、`SetLobbyType`、`SetLobbyJoinable`、`GetLobbyOwner/SetLobbyOwner`、`GetNumLobbyMembers/GetLobbyMemberByIndex`、`InviteUserToLobby` | 大厅 id 用 `0x4000000000000000 | 随机32位`；房主成员槽=owner SteamID；元数据改动 → 一切在本地维护 + 向成员推 `LobbyDataUpdate_t`（局域网广播可只做拉取：`RequestLobbyData` 重读信标） |
| **SNS 桥（若需要）** | 若在线 join 走 `ConnectP2P(steamid)`：拦截 `ConnectP2P`/`CreateListenSocketP2P`，按「SteamID ↔ 房主信标里的 ip:24850」映射成 `ConnectByIPAddress`/`CreateListenSocketIP`（真 dll 的 IP 模式或我们自己的 UDP 实现） | `SteamNetworkingSockets013` vtable/扁平函数 |
| **NetworkingUtils** | `SetConfigValue*`/`GetConfigValue*` 吞掉并本地记账（游戏设的 send buffer/超时常量就是它们）；`InitRelayNetworkAccess` 返回成功；`GetRelayNetworkStatus` 返回 `AVAILABLE`/`NeverTried` 之类不报错状态 | |

> 兼容注意：GodotSteam 既有扁平 `SteamAPI_ISteamXxx_Fn(...)` 也有 `SteamAPI_SteamXxx_v0NN()` 取接口指针后再调其 vtable 的两条路。shim 必须**两条路都给到我们自己的实现**（扁平函数直接导出；`SteamAPI_SteamXxx_v0NN` 返回我们自建的 C++ 虚表对象）。Phase 0 追踪会告诉实际走哪条。

### 3.4 Loader（`hid.dll` 代理）

直接沿用 Defilade_zh 验证过的套路（源码是 GPL-3.0，可参考其思路自行实现，或按 GPL 兼容方式引用）：

1. 游戏目录 `hid.dll`：导出 `HidD_*` 等，转发 `System32\hid.dll` 的同名导出（LoadLibrary 绝对路径）。
2. `DllMain`（`DLL_PROCESS_ATTACH`）：改 `Defilade.exe` 的 IAT `KERNEL32!GetProcAddress` → 当 `lpProcName == "godotsteam_init"` 时返回我们的包装函数。
3. 包装函数：先 `LoadLibrary(game_dir\SteamLAN\steamlan_core.dll)`，**改 `libgodotsteam....dll` 的 IAT**，把要接管的 `SteamAPI_*` 槽指到 core 的实现（其余仍指真 `steam_api64.dll`），再调用原 `godotsteam_init`。
4. 这样 `steam_api64.dll` 原文件一个字节都不动（Steam 验证/更新不冲突），只新增 `hid.dll` + `SteamLAN\` 目录。
5. 卸载：删 `hid.dll` 和 `SteamLAN\` 即可；`install.ps1` / `uninstall.ps1` 做安装检查与回滚。

**备选（更简单，用于 Phase 0 快速起步）**：直接把 `steam_api64.dll` 改名 `steam_api64.dll.orig`，把 `steamlan_core.dll` 复制成 `steam_api64.dll`（自带全部导出）。Steam「验证文件完整性」会把它冲回原版，所以正式版用 `hid.dll` 方案；调试用这个 5 分钟能跑起来。

### 3.5 编译与工具链（本机现状：无 cl/gcc/cmake/rust）

- 首选：装 **VS Build Tools（Desktop C++ workload）**，用 MSVC 编 `/LD /MT /O2`，`.def` 文件导出 770 个名字。
- 或者免安装：下载 **llvm-mingw / w64devkit**（zip 解压即用），`x86_64-w64-mingw32-gcc -shared steamlan.def ...`。
- 语言 C（或 C++17，仅用于虚表）；不引入第三方依赖。

## 4. 分阶段里程碑

| 阶段 | 内容 | 验收 |
| --- | --- | --- |
| **M0 追踪** | 生成 770 导出 .def + 日志代理；跑通「带日志启动」，拿到完整 Steam API 调用序列 | `docs/defilade-api-trace.md` 列出大厅 key / 门禁函数 / 传输方式；游戏菜单能显示「Steam 已连接」 |
| **M1 单机自足** | 不启动 Steam（或 Steam 离线）也能进主菜单并开局（门禁+身份+初始化走自家实现，数据面用真 dll IP 模式或自写 UDP） | 关掉 Steam 仍能进主菜单、打单人、开房间不报错 |
| **M2 局域网大厅** | 伪大厅 + LAN 广播发现，两台机器（同 LAN 或 Radmin/ZeroTier）能互相在「游戏列表」看到、加入、开打 | 两台机互连打到结束不出错 |
| **M3 抗更新封装** | 改造成 `hid.dll` 加载器 + install/uninstall 脚本；Steam 验证完整性后再运行仍可用 | 验证完整性后直接能玩 |
| **M4 打磨** | 配置界面/ini、日志、错误提示（「Steam 未找到局域网游戏：检查防火墙 24850/UDP、47854/UDP」）、可选 broker | 使用文档 + README |

## 5. 配置（`SteamLAN/steamlan.ini` 草案）

```ini
[identity]
nickname=Alex
# steamid 留空则按机器名/账号生成一个稳定的 7656119xxxxxxxxxx
steamid=
appid=5246700

[discovery]
# 1=开广播+组播（同局域网/Radmin/ZeroTier），0=只连下面 peers/broker
lan_broadcast=1
multicast_group=239.198.7.4
port=47854
# Tailscale 之类不转发广播的网络，填对方的虚拟 IP:端口
peers=
# 可选：自建小 broker，填 host:port
broker=

[transport]
# 游戏默认 24850
host_port=24850
# 强制把 ConnectP2P 改写成按 SteamID->IP 直连（默认 on，等 M0 结论）
rewrite_p2p=1

[log]
level=info
trace_file=
```

## 6. 关键风险与对策

| 风险 | 表现 | 对策 |
| --- | --- | --- |
| 游戏用 `ConnectP2P`（SDR）而不是 IP 直连 | 客户端连不上主机 | shim 把 SteamID 映射到 IP:24850 直连（M0 就能确认） |
| 回调用例结构体/回调 id 对不上 | 大厅创建事件不触发、菜单卡住 | 用 Steamworks SDK 头文件里的确切定义；M0 先验证真 dll 下回调 id 与大小 |
| 真 `steam_api64.dll` 的 IP 模式仍需 Steam 客户端在跑 | 完全脱离 Steam 失败 | 两条路：①「Steam 在跑、只用它做 init」混合模式；②自己在 shim 里实现 IP 模式 SNS 子集（UDP） |
| Steam 更新换 GodotSteam/接口版本 | 新版本符号对不上 | 导出表从 `libgodotsteam` 导入表**自动生成**（脚本），更新后一键重建 |
| 游戏带完整性/反作弊校验 | 启动失败 | 用 `hid.dll` 入口不动原档；必要时把 core 也改名、只做 IAT 钩 |
| 杀软误报（未签名汇编式 hook / 伪造 DLL） | 被拦 | 纯 C 无 shellcode；只做 PE 导入表改写；开源；必要时本地编译 |
| Tailscale 不转发广播 | 列表看不到 | broker / peers 静态互联 |
| 防火墙挡 24850/UDP、47854/UDP | 连不上 | install 脚本加防火墙规则（或提示手动放行） |

## 7. 与既有项目的关系（别重复造轮子）

- **先试 gbe_fork**（§8 路线 B）：若它能覆盖 GodotSteam 的大厅 + SNS 接口，直接拿来改配置就能跑，我们的 shim 可以只做「gbe_fork 补丁」。M0 可并行花半天验证 gbe_fork（放 `steam_api64.dll`）= 立刻知道 Defilade 是否吃 Goldberg 生态。
- **Defilade_zh**：loader 实现可参考（它 GPL-3.0；我们要么也 GPL-3.0 兼容、要么自己独立实现同思路）。
- **ReFix**：导出表转发 + 只 hook 少数函数的写法和它的 `Uninstall_Refix` 设计可参考。

## 8. 备选路线

- **路线 B**：gbe_fork 整包替换 + ZeroTier/Radmin 虚拟 LAN；若覆盖度足够，几乎零开发。
- **路线 C**：不改 DLL，用虚拟 LAN + 官方 Steam 服务器（不满足「不用 Steam 服务」的要求，只作为对照/诊断）。

## 9. Big Walk（二期，不在本次范围）

- 联机走 **Epic Online Services**（官方 EULA 写明），不是 Steam。
- 方向：替换 `EOSSDK-Win64-Shipping.dll` 为 EOS LAN 模拟器（EOS-Reimagined / eosemu 为参考或改造）+ 虚拟 LAN；先确认该游戏链接的 EOS SDK 版本和导出表。
- 所以 `SteamLAN` 仓库里的 shim 框架（导出表转发、LAN 发现、回调查找）可以复用，但 EOS 适配放到 `games/bigwalk/`。

## 10. 已确认 / 仍待确认

已确认（2026-12-27）：

- 使用场景 = **Steam 家庭库 + 全员离线模式**（见 §1.1）。Steam 客户端可以在跑但必须处于离线状态；联机完全不走 Valve 服务器。

仍待定：

1. 互联范围：同一物理局域网 / Radmin VPN（本机已有）就能搜到即可，还是还要跨网 broker（ZeroTier 之类）？
2. `gbe_fork` 直测允许吗（会短暂把游戏目录 `steam_api64.dll` 换成 gbe_fork 的，测完还原；或复制一份游戏目录到别处测，7 GB 拷贝）？
