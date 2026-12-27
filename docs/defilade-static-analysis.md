# Defilade 静态分析记录（2026-12-27）

所有结论都来自本机安装文件与运行日志，**未改动游戏目录**。改动用的是 `%APPDATA%` 的只读拷贝。

## 1. 安装信息

| 项 | 值 |
| --- | --- |
| AppID | `5246700`（Defilade，RBGames，2026-12-15 Early Access） |
| BuildID（appmanifest） | `27690032` |
| 安装目录 | `D:\SteamLibrary\steamapps\common\Defilade` |
| 磁盘占用 | 7,136,864,542 字节 |
| 游戏版本（日志） | `v0.1.277 build 26 Dec 12:20` |
| 用户存档/日志 | `%APPDATA%\Godot\app_userdata\Defilade\`（`logs\godot.log` 等） |

### 目录文件

| 文件 | 大小 | 说明 |
| --- | --- | --- |
| `Defilade.exe` | 259,065,065 | PE x64，Godot 自定义构建 `4.7.1.stable.defilade_mt9g.a13da4feb` |
| `Defilade.pck` | 6,868,075,484 | **不是**标准 `GDPC` 包：开头是随机字节（自定义/加密包格式），无法直接静态导出脚本 |
| `libgodotsteam.windows.template_release.x86_64.dll` | 3,980,800 | GodotSteam GDExtension（GDExtension 入口 `godotsteam_init`） |
| `steam_api64.dll` | 319,128 | Valve Steamworks SDK，FileVersion `10.83.75.46` |
| `libsentry.windows.release.x86_64.dll` | 1,666,560 | Sentry 崩溃上报 |
| `crashpad_handler.exe` / `crashpad_wer.dll` | ~3.7 MB | 崩溃处理 |
| `Defilade (older PCs - OpenGL).bat` | 1,473 | 用 OpenGL 启动的批处理 |

### 引擎特征（exe）

- 版本串：`Godot Engine v4.7.1.stable.defilade_mt9g`（自定义 fork 的 suffix；上分 `Godot Engine v4.7.1.stable.defilade_mt9g.a13da4feb (2026-07-13 21:00:28 UTC)`）。
- PE 节：`.text`（~236 MB，很大，疑似自带大量静态代码/保护）、`.data`、`.rdata`、`.buildid`、`pck`（8 字节、当前为全 0，未嵌 pack）、`.pdata`、`.xdata`、`.bss`、`.edata`、`.idata`、`.tls`、`.rsrc`、`.reloc`、`/4`（0x3c 字节）。文件尾有 ~31 KB overlay（非 `GDPC`）。
- exe 的导入表**不**直接引用 `steam_api64.dll`；Steam 完全走 GDExtension 那一层。

## 2. GodotSteam → steam_api64 的绑定方式（shim 的关键约束）

`libgodotsteam....dll` 的导入表里**静态导入** 了 `steam_api64.dll` 的 770 个导出符号：

- 766 个 `SteamAPI_*`（扁平 API，如 `SteamAPI_ISteamMatchmaking_CreateLobby`、`SteamAPI_SteamNetworkingSockets_SteamAPI_v013`、`SteamAPI_RegisterCallback`、`SteamAPI_RunCallbacks`、`SteamAPI_RestartAppIfNecessary`、`SteamInternal_SteamAPI_Init`…）
- 4 个 `SteamInternal_*`：`SteamInternal_SteamAPI_Init`、`SteamInternal_CreateInterface`、`SteamInternal_ContextInit`、`SteamInternal_FindOrCreateUserInterface`
- 按名字导入 → **Windows 加载器在 `LoadLibrary` 时就要解析全部 770 个名字**，少一个名字 GDExtension 就直接加载失败。
  ⇒ 替代用的 `steam_api64.dll` 必须导出完整的 766+4 名字（多数可以做成转发/桩），再逐个拦截需要改的少数。
- GodotSteam 这一份里用到的接口版本常量（DLL 内字符串）：
  - `SteamClient023`、`SteamUser023`、`SteamFriends018`、`SteamUtils011`、`SteamApps009`
  - `SteamMatchMaking009`、`SteamMatchMakingServers003`
  - `SteamNetworking006`、`SteamNetworkingMessages002`、`SteamNetworkingSockets013`、`SteamNetworkingUtils004`
  - 其它：SteamHTTP003、SteamInput007、SteamInventory003、SteamUGC、SteamRemotePlay004、SteamParties002、SteamMusic、SteamParentalSettings 等（Steamworks SDK 1.62 左右的全量绑定）
- DLL 中**没有** `SteamMultiplayerPeer` 相关字符串 → 游戏没有用 GodotSteam 的 MultiplayerPeer 子模块；Godot 侧直接面向 `Steam` 单例（GDScript）调用 `createLobby/joinLobby/createListenSocketP2P/createListenSocketIP/connectByIPAddress/connectP2P/sendMessage…` 这类方法。

## 3. 运行日志给的事实（未改动游戏，日志来自本机历史运行）

`%APPDATA%\Godot\app_userdata\Defilade\logs\*.log` 里：

```
Godot Engine v4.7.1.stable.defilade_mt9g.a13da4feb (2026-07-13 21:00:28 UTC)
[steam] send buffer: 32768 KB (set)
[steam] connection timeouts: initial 60000 ms (set), connected 120000 ms (set)
[steam] on: <昵称> (76561199242182902), app 5246700
[gate] open: Steam has this account's copy (app 5246700)
[lobby] opened 109775243297175448
[net] hosting on port 24850 (LAN 192.168.71.44, 192.168.137.1, 26.193.232.204)
[net] joining 127.0.0.1:24850
[net] peer 1734927019 connected from 127.0.0.1
[net] hello from DESKTOP-MBA47AI (v0.1.238  build 15 Dec 13:13)
```

由此可确定：

1. **联机数据通道是 IP 直连 UDP 24850（SteamNetworkingSockets 的 IP 模式）**，不是只能靠 SDR：
   - `send buffer 32768 KB`、`connection timeouts initial 60000 / connected 120000 ms` 是 `SteamNetworkingUtils()->SetConfigValue` 的 `SendBufferSize` / `TimeoutInitial` / `TimeoutConnected` 设置（SteamNetworkingSockets 的全局配置）。
   - 主机启动战斗时 `hosting on port 24850`，并把本机 IP 列出来；本机网卡里还有 **Radmin VPN 的 26.193.232.204**（26.0.0.0/8），说明游戏把所有非环回 IPv4 当「LAN 地址」展示/使用。
   - 单人模式也是同一套：`solosplit` 把战斗放到第二个进程，主窗口 `joining 127.0.0.1:24850` 当客户端连上去 → 游戏联机代码路径 = 「host 开 24850 监听 + 客户端连 IP:24850」。
   - 日志里还有 `[net] peer <32bit id> connected from <ip>`、`[net] hello from <hostname> (版本)`、`[net] peer ... silent for 45 s -- cutting the connection`，是游戏自建的会话层。
2. **Steam 只承担「门禁 + 大厅/发现 + 身份显示」**：
   - `[gate] open: Steam has this account's copy` = 启动时的 Steam 所有权校验（SteamApps 一类）。
   - `[lobby] opened 109775243297175448` = `ISteamMatchmaking::CreateLobby` 返回的 lobby id。
   - 商店公告说明：游戏列表/搜索/快速匹配全走 Steam 大厅（「一次最多 50 个」「按房主 Steam 昵称搜」），房间带版本号、密码、座位等元数据。
3. 还没从日志里看到「联机真实加入时客户端连的是 IP 还是 SteamID/ConnectP2P」——用户本机目前只有单人 solosplit 记录，需要 Phase 0 动态抓调用确认。

## 4. 结论（对方案的影响）

- 要做的事集中在 **`steam_api64.dll` 这一层**：写一个「覆盖安装式」的 shim `steam_api64.dll`（原 dll 改名 `steam_api64_orig.dll` 作转发底），加载时导出全部 766+4 个名字，其中：
  - 大厅类（`SteamAPI_ISteamMatchmaking_*`、`SteamAPI_SteamMatchmaking_v009`）→ 改为走局域网/自建 broker 的伪大厅实现；
  - 所有权门禁、User/Friends（昵称、SteamID）→ 返回可控的假/本地值；
  - `SteamNetworkingSockets` 的 `ConnectP2P/CreateListenSocketP2P`（若确认用到）→ 改写成 IP 直连；
  - 其它非联机接口原样转发给 `steam_api64_orig.dll`（或纯桩）。
- 该 shim 与 `Defilade.pck` 的自定义加密无关，不碰 pck、不碰 exe → 游戏小版本更新只要还静态导同一批符号就不受影响；大版本更新换 GodotSteam（符号表变了）时重新生成导出清单即可。
- 单人模式不经过 Steam 大厅，不影响。
