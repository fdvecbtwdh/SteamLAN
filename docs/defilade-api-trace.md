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
