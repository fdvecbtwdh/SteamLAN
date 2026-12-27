# gbe_fork 直测试记录（2026-12-28 00:20 ~ 01:00）

结论先行：**gbe_fork 通过了 init / 门禁 / 多人页列表 / CreateLobby（大厅创建成功，游戏开始写 lobby data），随后在 `ConvertPingLocationToString` 之后立刻崩溃（0xc0000005，跳到 0x0，模块 unknown）。** 换真实 ping 字符串也照崩。下一步要先解决这一点，才谈「建房 → 开战」。

## 测试目录

| 目录 | 内容 |
| --- | --- |
| `D:\SteamLANTest\defilade_gbe` | 原版文件 hardlink + `steam_api64.dll` = gbe_fork release-2026_09_27 `release/regular/x64/steam_api64.dll`（11.2MB，1282 导出，含全部 1064 个 Valve 导出与 `SteamNetworkingSockets_v013`） |
| `D:\SteamLANTest\defilade_gbe2` | 同上，但 `steam_api64.dll` = 我们的 trace proxy（`src/proxy`），`steam_api64_orig.dll` = gbe_fork 的 dll（即 proxy → gbe 串联，能同时抓调用） |
| `D:\SteamLANTest\defilade` | 原版 `steam_api64_orig.dll` + 我们的 trace proxy（对照） |

`steam_settings`（两个 gbe 目录都有）：`steam_appid.txt`=5246700、`steam_interfaces.txt`（用 `tools/generate_interfaces_x64.exe` 对原版 dll 生成，含 SteamMatchMaking009 / SteamNetworkingSockets013 / SteamUser023 / SteamFriends018 / STEAMTIMELINE_INTERFACE_V004 等）、`configs.user.ini`（`account_name=LANTest`, `language=schinese`）。

## 已验证 OK（gbe_fork）

- 启动：`[steam] on: LANTest (76561199948937516), app 5246700` → `[gate] open: Steam has this account's copy` → 主菜单正常（`[boot] tester menu up` 35~64s）。
  - 有一行轻微警告 `[steam] the timeout settings are not where expected (, )`（gbe 不支持 `SetGlobalConfigValueInt32` 的 TimeoutInitial/TimeoutConnected/SendBufferSize，无害）。
- 多人页：`RequestLobbyList` 正常回调（显示「目前没有公开房间」= gbe 的 LAN 大厅列表空），无报错。
- 点「创建房间」→ **CreateLobby 成功**：gbe 回调 `LobbyCreated_t`，游戏随后 `SetLobbyData(game/build/host/find1..find6/state=open/map/kind/sgen/...)`（trace_gbe2/gbe3 可见）。

## 崩溃点（可复现 3 次）

点「创建房间」后，trace 最后几步：

```
SteamAPI_ISteamMatchmaking_GetLobbyData(lobby=…, key="flay") / "fbot" / "fai" / "fog" / "acap" -> ""
SteamAPI_SteamNetworkingUtils_SteamAPI_v004
SteamAPI_ISteamNetworkingUtils_GetLocalPingLocation(self, result=0x…C510)
    → gbe 返回 2.0（gbe 实现：m_data[2]=123; m_data[8]=67; return 2.0）
SteamAPI_ISteamNetworkingUtils_ConvertPingLocationToString(self, loc, buf, size=1024)
    → gbe 实现：strncpy(buf,"fra=10+2",1024)
【此时游戏进程崩溃：0xc0000005，faulting module unknown，offset 0x0（间接跳转/调用到 0）】
```

- Windows 事件 1000/1001（Application Error / WER）：`Defilade.exe 1.0.0.0, 0xc0000005, 模块 unknown 0x0, BEX64`，出现时间 0:27:29 / 0:38:10 / 0:40:22，对应 gbe / gbe2 各次点击。
- 之后没有任何 Steam API 调用再发生（trace 停在上行）。
- 试过在 proxy 里拦截 `ConvertPingLocationToString` 改成输出真实 Steam 拿到的完整 ping 串（`tyo=33+3,hkg=34+3,…`）——**仍然崩**（trace_gbe4.log 同位置结束）。所以不是字符串内容的问题。
- 对照（真实 Steam，`D:\SteamLANTest\defilade` + trace_live.log）：`GetLocalPingLocation` → `ConvertPingLocationToString` → 之后游戏继续 `SetLobbyMemberData(hplace=…)`、`SetLobbyMemberData(want)`、`SetLobbyMemberData(ready)` 等，正常不崩。

## 线索 / 怀疑

- gbe_fork 源码（GitHub `Detanup01/gbe_fork` @dev）：
  - `dll/steam_matchmaking.cpp` `create_pending_lobbies()`：到点后 `callback_results->addCallResult(LobbyCreated_t)`、`callbacks->addCBResult(LobbyCreated_t/LobbyEnter_t)`、`on_self_enter_leave_lobby()`、`trigger_lobby_dataupdate()`。
  - `dll/steam_networking_utils.cpp` `GetLocalPingLocation`（relay_initialized? 写 m_data[2]/[8] 返回 2.0 : 返回 -1）、`ConvertPingLocationToString`（`strncpy(pszBuf,"fra=10+2",cchBufSize)`，即上面的 stub）。
- 崩溃是跳到 0（调用空函数指针），发生在 `ConvertPingLocationToString` 返回之后、下一次 Steam API 调用之前 → 可能是游戏（GodotSteam）对 `getLocalPingLocation` 返回的 `SteamNetworkPingLocation_t` 数据的后续处理（gbe 只写了 2 个字节，其余可能未初始化/旧值？），或 GodotSteam 的某条路径调用了空指针。
- 注意 GodotSteam 的 `getLocalPingLocation()` 返回结构/字典形式（512 字节 `m_data`）需要核实（GodotSteam 源码 GitHub 已 archived 只剩 readme？需要从别处找：Codeberg godotsteam 或 Steamworks/GDExtension 源码）。
- 备选：`orca`+`cdb` 调试、或启用 WER LocalDumps 抓 `.dmp` 看栈；或干脆自己写 shim（`docs/design-defilade.md` §3.3）。

## 复现步骤（自动）

```powershell
# 1) 启动（env 给 trace 文件；窗口模式）
$env:STEAMLAN_TRACE_FILE='D:\SteamLANTest\trace_gbe4.log'; $env:STEAMLAN_TRACE_PER_FUNC='300'
Start-Process 'D:\SteamLANTest\defilade_gbe2\Defilade.exe' -WorkingDirectory 'D:\SteamLANTest\defilade_gbe2'
# 2) 等 40~70s 到主菜单（%APPDATA%\Godot\app_userdata\Defilade\logs\godot.log 出现 [boot] tester menu up）
# 3) 用 PostMessage 点击（窗口 client 2048x1154，坐标 = 下面这两个）：
#    powershell -File C:\Users\gusiy\AppData\Local\Temp\opencode\clickwin.ps1 -x 186 -y 512 -h <hwnd>   ← 主菜单「多人游戏」
#    powershell -File ...\clickwin.ps1 -x 172 -y 464 -h <hwnd>                                        ← 多人页「创建房间」（1.5s 后点）
# 4) 观察 D:\SteamLANTest\trace_gbe*.log 尾 与进程是否消失
```

辅助脚本在 `C:\Users\gusiy\AppData\Local\Temp\opencode\`：`clickwin.ps1`（PostMessage 点击）、`keywin.ps1`（按键，VK 27=ESC）、`pwshot.ps1`（PrintWindow 截图，注意有时 GetWindowRect 得 0 会失败）、`shotwin.ps1`/`shot.ps1`（屏幕截图）。

## 参考：真实 Steam 下的完整流程（trace_live.log / trace_mm2.log）

见 `docs/defilade-api-trace.md`：列表过滤 → CreateLobby(type=2,max=4) → SetLobbyData(...) → SetLobbyMemberData(hplace/want/ready) → 开战：`CreateListenSocketP2P(vport=0,nopt=1)` + `CreatePollGroup` → `state=ready`→`playing` → 每帧 `ReceiveMessagesOnPollGroup`。
