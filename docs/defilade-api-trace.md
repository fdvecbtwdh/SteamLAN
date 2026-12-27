# Defilade API trace（M0，进行中）

工具：`src/proxy`（1064 个导出 = 原版 `steam_api64.dll` 全部导出；每个导出是 MASM thunk：`trace_log(idx)` 后 `jmp [g_ptrs[idx]]`，默认转发给同目录 `steam_api64_orig.dll`，可换 `g_ptrs[idx]` 接管）。
构建：`src/proxy/build.cmd`（MSVC BuildTools 18 + ml64，`/MT`，产物 `gen/steam_api64.dll` 376 KB）。
测试目录：`D:\SteamLANTest\defilade\`（`Defilade.exe`/`Defilade.pck` 是指向 Steam 库的 hardlink，其余为拷贝；`steam_api64_orig.dll` = 原版，`steam_api64.dll` = 我们的 proxy，`steam_appid.txt`=5246700）。

## 运行 1：`--headless`（2026-12-27 23:2x）

- 游戏 headless 模式**不初始化 Steam**（godot.log 无 `[steam]` 行）。
- proxy 正常工作：`orig_loaded=1 resolved=1064/1064`，日志看到 100 次 `SteamAPI_RegisterCallback`（GodotSteam 初始化时注册回调）。
- 结论：trace 必须窗口模式跑。

## 运行 2：窗口模式，Steam 在线（2026-12-27 23:29，启动 70 s 后我手动结束）

godot.log 正常：`[steam] on: <昵称> (76561199242182902), app 5246700`、`[gate] open: Steam has this account's copy (app 5246700)`，正常进主菜单（`[boot] tester menu up …`）。
trace（`D:\SteamLANTest\trace_boot2.log`，按时间顺序，已合并重复）：

| 顺序 | 调用 | 次数 | 备注 |
| --- | --- | --- | --- |
| 1 | `SteamAPI_IsSteamRunning` | 1 | |
| 2 | `SteamInternal_SteamAPI_Init` | 1 | |
| 3 | `SteamAPI_SteamUser_v023` → `SteamAPI_ISteamUser_GetSteamID` | 3 / 2 | 取 SteamID |
| 4 | `SteamAPI_SteamFriends_v018` → `SteamAPI_ISteamFriends_GetPersonaName` | 2 / 1 | 昵称 |
| 5 | `SteamAPI_SteamNetworkingUtils_SteamAPI_v004` → `InitRelayNetworkAccess` ×1、`GetConfigValueInfo` ×3、`SetGlobalConfigValueInt32` ×3 | 14 / … | 对应日志 `[steam] send buffer: 32768 KB (set)`、`connection timeouts: initial 60000 ms, connected 120000 ms` → 设的是 `SendBufferSize`、`TimeoutInitial`、`TimeoutConnected` |
| 6 | `SteamAPI_SteamTimeline_v004` → `ISteamTimeline_SetTimelineGameMode` | 2 / 1 | 录制时间线（`[clips] …`） |
| 7 | `SteamAPI_RegisterCallback` | 112 | GodotSteam 初始化时注册的回调 |
| 8 | `SteamAPI_RunCallbacks` | 每帧 1~2 次 | 泵回调 |
| — | **其它** | 0 | 到主菜单为止没有 Matchmaking / Apps / NetworkingSockets 调用 |

**关键发现**：`[gate] open: Steam has this account's copy (app 5246700)` 打出时 **没有任何 ISteamApps 调用** → 门禁很可能是「`SteamInternal_SteamAPI_Init` 成功（+ GetSteamID 非 0）」推断出来的，不是单独查所有权。要用离线模式再验一次。

**没测到的**：进入 Multiplayer 界面（建大厅 / 列表 / 加入 / 开局）的调用 —— 需要 UI 点击（下一步用 Orca computer-use 或在游戏窗口里手动点一下）。

**打断**：运行 2 期间 Steam 弹出「另一个人正在玩这个家庭库游戏，2 分钟后关闭」提示（家庭库同时在线冲突）→ 我已结束测试进程。后续测试改在 **Steam 离线模式**下做（正好是目标场景）。

## 运行 3/4：进入 Multiplayer、创建房间、开战（2026-12-27 23:5x ~ 12-28 00:0x，Steam 在线）

加了 `hooks.c`（把 Matchmaking / NetworkingSockets 建连 / NetworkingUtils 的函数指针换成带参数日志的包装，见 `src/proxy/hooks.c`），trace 记为 `D:\SteamLANTest\trace_mm2.log`（23:53 run）与 `trace_live.log`（00:03 run，用户手动点）。

### 3.1 多人游戏列表页（RequestLobbyList）

每次刷列表的过滤条件（按出现顺序）：

| 调用 | 参数 |
| --- | --- |
| `AddRequestLobbyListStringFilter` | `key="game"`, `val="defilade"`, cmp=0 (Equal) |
| `AddRequestLobbyListStringFilter` | `key="build"`, `val="v0.1.277  build 26 Dec 12:20"`, cmp=0（看其它版本时 cmp=3 NotEqual） |
| `AddRequestLobbyListStringFilter` | `key="state"`, `val="open"`, cmp=0 |
| `AddRequestLobbyListFilterSlotsAvailable` | 1 |
| `AddRequestLobbyListDistanceFilter` | 3 (Worldwide) |
| `AddRequestLobbyListResultCountFilter` | 50 |
| `RequestLobbyList()` | 返回 SteamAPICall_t → `RegisterCallResult` → 回调后用 `GetLobbyByIndex(i)` 逐条取 |

每个大厅读的 key（`GetLobbyData`）：`away, build, fbot, flay, fmode, host, kick, lock, map, places, sbot, seats, slay, state`（另有 `game, find1, find2, find3, host_id, in, sgen, qm, soon, fai, fog, acap, colours, skplaying` 等在 lobby 页/建房时读）。

- `seats` 格式：`w1:<steamid>,w2:0,e1:<steamid>,e2:0,…,w10:0,e10:0,x1:0..x5:0,y1..y5,z1..z5,v1:0`（40 个槽：w=西 e=东，x/y/z/v 其它阵营；0=空，非 0=SteamID64）。
- 还会对每个大厅调 `GetNumLobbyMembers` / `GetLobbyMemberByIndex` / `GetLobbyOwner`。

### 3.2 创建房间（CreateLobby）

- `CreateLobby(type=2 /*Public*/, maxMembers=4)` → SteamAPICall_t → `RegisterCallResult`。
- 创建后 `SetLobbyData` 依次写：`game="defilade"`, `build="v0.1.277  build 26 Dec 12:20"`, `host="<昵称>"`, `find1/find2/find3="<昵称的截断/全名>"`（按房主昵称搜索用）, `state="open"`, `map="MAP GENERATOR"`, `kind="FRONTLINES"`(模式名), `sgen="A2-1C4T-R0L2H1W0-F-PN62P"`(地图种子), `seats=…`, `places="4"`，开战时 `state="ready"` → `"playing"`, `flay="2"`(玩家分布?), `fbot="e2"`(机器人座位), `lock="8166847ac1a30624"`(密码 hash), `in="<steamid>"`(入场)。
- 成员数据 `SetLobbyMemberData`：`want="w1"/"w2"…`（座位）、`ready="1"`、`hspd="1:8373"`（机器速度分）、`hplace="tyo=33+3,hkg=34+3,…"`（`GetLocalPingLocation` + `ConvertPingLocationToString` 的 Steam ping 位置串）。
- `GetLobbyOwner` 返回的 owner = 房主 SteamID。

### 3.3 开战 → **传输层是 SteamNetworkingSockets P2P（不是 IP 直连）** ⭐

`godot.log`：`[net] START from the lobby: …` → `[net] hosting on Steam as 76561199242182902`，同时 trace：

| 顺序 | 调用 | 结果 |
| --- | --- | --- |
| 1 | `SteamAPI_SteamNetworkingSockets_SteamAPI_v013()` | |
| 2 | `ISteamNetworkingSockets_CreateListenSocketP2P(vport=0, nopt=1)` | socket `65536` |
| 3 | `ISteamNetworkingSockets_CreatePollGroup()` | pollgroup `2147549184` |
| 4 | `SetLobbyData(state=ready)` → `SetLobbyData(state=playing)` | |
| 5 | 每帧 `ISteamNetworkingSockets_ReceiveMessagesOnPollGroup(pollgroup, …)` | |
| — | `GetLobbyData(state/host_id/seats/lock/…)`、`GetNumLobbyMembers`、`GetLobbyMemberData(want/ready/hspd/hplace)` 轮询 | |

**结论**：在线大厅开局时，主机 = `CreateListenSocketP2P(0, 1 个 option)` + `CreatePollGroup` + `ReceiveMessagesOnPollGroup`；客户端应当是 `ConnectP2P(房主 SteamID, vport=0, …)`（客户端侧未单独抓，但 API 对偶只有这一个）。也就是**走 SteamNetworkingSockets 的 P2P 通道（Steam 后端 rendezvous + SDR 中继）**。
之前日志里 `[net] hosting on port 24850 (LAN …)` / `joining 127.0.0.1:24850` 只出现在**单人 solosplit**（同机第二进程）——那是 IP 直连模式（`CreateListenSocketIP`/`ConnectByIPAddress`），大厅联机不走它。

**对 shim 的含义**：要接管的不只是 Matchmaking，还包括 **ISteamNetworkingSockets 的 P2P 子集**（`CreateListenSocketP2P` / `ConnectP2P` / `AcceptConnection` / `SendMessageToConnection` / `ReceiveMessagesOnPollGroup` / 连接状态回调），把它改写成 LAN 上的 steamid↔ip 直连（或直接靠 gbe_fork 的 LAN P2P 实现）。
未抓到的细节：`CreateListenSocketP2P` 的 1 个 config option 是哪个枚举（需要把 `SteamNetworkingConfigValue_t` 打出来）；客户端 `ConnectP2P` 的调用参数；`SendMessageToConnection` 用的 flags；连接状态回调 id（`SteamNetConnectionStatusChangedCallback_t`）。
