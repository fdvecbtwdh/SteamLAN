# 试点：Project Zomboid（AppID 108600，Build 42.23.0）

> 日期：2026-12-29。阶段 1 的第一个落地试点（见 `docs/universal-method.md`）。
> 结论先行：**判型 S6（兼 S3）** —— PZ 原生支持 IP 直连（RakNet UDP 16261/16262）与 `-nosteam`（自带 `ZNetNoSteam64.dll`），联机**不需要** Steam 大厅补丁；
> 装通用基座 `steam-base-v1.zip`（proxy + gbe_fork + steam_settings）后**离线可进主菜单**（Steam 在线/离线都走 gbe 假身份）；
> 同机实测「专用服务器（Host）→ 另一客户端直连 IP」**登录成功、进到选出生点**，前提是**联机双方都带 `-nosteam`（`-Dzomboid.steam=0`）**。
> 正版目录 `D:\SteamLibrary\steamapps\common\ProjectZomboid` 全程只读未改动（卸载后副本 `steam_api64.dll` 哈希与原版一致）。

## 1. 静态侦察（管理器 CLI）

```powershell
dist\SteamLAN-Manager-v1.7.exe --analyse --dir D:\SteamLibrary\steamapps\common\ProjectZomboid
```

输出（节选，`[analyse]` 前缀省略）：

```
dir=D:\SteamLibrary\steamapps\common\ProjectZomboid
appid=108600
engine=Java  (Java)
anticheat=none
libs=NoSteam, RakNet, Steam
steam_api=yes eos=no nosteam=yes
imports:
  ZNetNoSteam64.dll → raknet64.dll（29 个导入函数）
  ProjectZomboid64.exe → steam_api64.dll（7 个导入函数：SteamInternal_ContextInit, SteamInternal_SteamAPI_Init, SteamAPI_IsSteamRunning, SteamAPI_RestartAppIfNecessary, SteamAPI_Shutdown, SteamInternal_FindOrCreateUserInterface, SteamAPI_GetHSteamUser）
  ZNetJNI64.dll → steam_api64.dll（16 个导入函数；其中 Steam 函数 16 个）
  ZNetJNI64.dll → raknet64.dll（39 个导入函数）
steam_interfaces=Matchmaking, MatchmakingServers, NetworkingSockets, NetworkingMessages, Networking (legacy), NetworkingUtils, GameServer, Friends, UGC, UserStats, RemoteStorage, Apps
markers=ConnectToSteamServer, Steam Server Browser, NoSteam
store: name=Project Zomboid; categories=Single-player, Multi-player, PvP, Online PvP, Co-op, Online Co-op, Shared/Split Screen Co-op, Shared/Split Screen, Cross-Platform Multiplayer, …; genres=Indie, RPG, Simulation, Early Access
verdict=S6  confidence=72%
reason=原生 IP 直连/无 Steam 模式（-nosteam / NoSteam 模块）+ 游戏自有传输库 → 只需离线身份（基座 A 的离线部分）；Steam 服务器列表属 S3 备选
candidates=S6 72% | S3（Steam 服务器列表 + 自有传输，可用大厅 shim） 72%
```

判读：`steam_api64.dll` 只用于所有权 / Steam 服务器列表（`ZNetJNI64.dll` 里的 `SteamServerQuery` / `ConnectToSteamServer` + `RakNet64.dll` 传输），同时自带 `ZNetNoSteam64.dll` 与 `-nosteam`（exe 字符串）→ **S6 原生 IP 直连**，S3 为备选（Steam 服务器列表只做发现）。
`steam_api64.dll 自身字符串/导出含：Matchmaking、NetworkingSockets、Networking、GameServer（Valve 官方导出表均有，仅作存在性参考）`。

## 2. 基座安装（管理器 CLI，作用于轻量副本）

- 轻量副本 `D:\SteamLANTest\pz_test\`：`media/jre64/launcher/license/Workshop/win64` 下全部文件 + 根目录 `.jar` 用 hardlink（47,795 个文件 / 10.26 GB 零额外空间），根目录 51 个小文件（exe/dll/json/bat/ini 等，46 MB）真实拷贝；原版 `steam_api64.dll`（319,584 B，sha256 `E082BF5C…`）被基座备份为 `steam_api64_valve_backup.dll`。
- 命令（`STEAMLAN_PRESETS_BASE=<repo>\presets`、`STEAMLAN_ASSETS_BASE=<repo>\dist`）：

```powershell
SteamLAN-Manager-v1.7.exe --install --dir D:\SteamLANTest\pz_test --game pz --components lan --nick PZHost
```

- 结果（`[install]` 输出 `已安装：Steam 离线身份 + 局域网基座（SteamLAN）（来源：GitHub 仓库）` / `安装完成` / `OK`）：
  - `steam_api64.dll` = SteamLAN proxy（427,008 B）
  - `steam_api64_orig.dll` = gbe_fork（11,235,240 B）
  - `steam_settings/steam_appid.txt` = `108600`（manifest `generate` 模板 `${APPID}` 由预设 appid 填入）
  - `steam_settings/steam_interfaces.txt`（通用接口表）、`configs.user.ini`（`account_name=PZHost`、`account_steamid=76561198327211618`、`language=schinese`）
  - `SteamLAN_lan.json`、`SteamLAN_安装信息.txt`

## 3. 离线进主菜单（Steam 在线但游戏不连 Valve：proxy → gbe_fork）

启动：`D:\SteamLANTest\pz_test\ProjectZomboid64.exe -cachedir=D:\SteamLANTest\pz_cache_host`（`-cachedir=` 隔离存档/日志/配置，不影响真实 `%USERPROFILE%\Zomboid`）。

- proxy trace（`%TEMP%\steamlan_trace_<pid>.log` 重定向到 `pz_trace_host.log`）：
  `=== steamlan proxy init pid=… orig_loaded=1 resolved=1064/1064`
  `SteamAPI_IsSteamRunning` → `SteamAPI_RestartAppIfNecessary(108600) -> orig 0, forced 0` → `SteamInternal_SteamAPI_Init` → `SteamAPI_RunCallbacks` 周期调用。
- 主菜单正常（`docs/pz-main-menu.png`：TUTORIAL / SOLO / MULTIPLAYER / HOST / OPTIONS），离线单机可用。
- 首次用新 `-cachedir=` 会有 Terms of Service 弹窗（`zombie/gameStates/TermsOfServiceState`）；把 `options.ini` 里 `termsOfServiceVersion=-1` 改成 `1`（`ISTermsOfServiceUI.lua` 的 `TERMS_OF_SERVICE_VERSION = 1`）即可跳过（仅测试/脚本用；正常玩家点一次 ACCEPT 即可）。

## 4. 联机实测：专用服务器（Host）+ 客户端直连 IP

本机合成鼠标点击被环境拦截（mouse_event/SendInput 对任何窗口都无效，键盘/PostMessage 正常），所以用 PZ 自带的命令行入口做最小验证，**不点菜单**：

1. **服务器（Host）**：`zombie.network.GameServer`（同 `ProjectZomboidServer.bat`），工作目录 = `pz_test`（带基座），参数
   `-cachedir=D:\SteamLANTest\pz_srv -servername=servertest -adminusername admin -adminpassword pztest123 -nosteam`，JVM `-Dzomboid.steam=0`。
   日志（`pz_srv_out.txt`）：
   - `server name is "servertest"` → `Loading networking libraries...` → `Loading steam_api64...` → `Loading RakNet64...` → `Loading ZNetJNI64...` → `SteamUtils initialised successfully`
   - `*** SERVER STARTED ****` → `*** Steam is not enabled` → `server is listening on port 16261`
   （Steam 模式 `-Dzomboid.steam=1` 也能起来：`*** Steam is enabled` / `Server is listening on port 16261 (for Steam connection) and port 16262 (for UDPRakNet connection)`，依赖基座的 gbe 完成 `SteamInternal_GameServer_Init_V2`，但见下方限制。）
2. **客户端（第二份轻量副本 `pz_test2`，基座 + `--nick PZClient`）**：`ProjectZomboid64.json` vmArgs 加 `-Dzomboid.steam=0`、`-Dargs.server.connect=127.0.0.1:16261`，`-cachedir=D:\SteamLANTest\pz_cache_client`；直连弹窗由副本里改过的 `ServerConnectPopup.lua` 自动填 `pzclient` / 账号密码并点 Connect（只改测试副本）。
   日志：`args.server.connect=127.0.0.1:16261` → `Initialising RakNet...` → 服务器日志 **`Connected new client 504403659369523791 ID # 0`** → 客户端 `server was reset, deleting Multiplayer\127.0.0.1_16261_…` → 进入 **SELECT SPAWN LOCATION（Muldraugh / West Point / Rosewood / Riverside）** 选出生点界面（`docs/pz-multiplayer-connect.png`）。
3. **卸载**：`SteamLAN-Manager-v1.7.exe --uninstall --dir D:\SteamLANTest\pz_test2` → `[uninstall] OK`，`steam_api64.dll` 还原为 319,584 B / sha256 `E082BF5C…`（与原版一致），`steam_api64_orig.dll`、`steam_settings/`、`SteamLAN_*` 全部清掉。

## 5. 联机方式结论 / 注意事项

- **类型：S6（原生 IP 直连）+ S3 备选**（Steam 服务器列表 / `ConnectToSteamServer` 只用于发现；数据面是 RakNet）。
- **基座够用（离线身份）**：装 `lan` 基座后离线主菜单正常，假身份来自 gbe_fork（`steam_settings/configs.user.ini`）。
- **联机要 `-nosteam`**：
  - 客户端 `-Dzomboid.steam=0`（或 `ProjectZomboid64.json` vmArgs / `-nosteam` 游戏参数）——`getSteamModeActive()` 为 false 时走 `ServerConnectPopup` → `ConnectToServer:connect(..., IP, port, ...)` 真·直连 RakNet；
  - Steam 模式下直连（`args.server.connect`）会先走 `steamRequestServerDetails`（Steam 服务器详情查询），gbe_fork 下无响应 → 「Server Invite: The server failed to respond」；
  - 服务器也要 `-nosteam`（`-Dzomboid.steam=0` / `GameServer -nosteam`）：Steam 模式服务器会拒绝非 Steam 客户端（`Reminder: This non-Steam client can only connect to non-Steam servers.`）。
- **账号**：非 Steam 服务器首次登录取用户名 + 账号密码（空密码会被拒：`ReceiveAccessDenied: An account password is required`），服务器自动建号；`servertest.ini` 默认 `Map=Muldraugh, KY`、`DefaultPort=16261`、`DoLuaChecksum=true`、无密码。
- **HOST 菜单**：B42 主菜单的 HOST = Coop 主机（`CoopOptionsScreen` → `CoopServer:launch`）；本次未点菜单（合成鼠标被拦截），用 GameServer 等价验证了「离线 Host + 客户端直连」。若之后要全走菜单：主菜单 Host → 选设置/用户名 → Host；另一侧 MULTIPLAYER → 直连 IP:16261。
- **`presets/pz.json`**：`method: "S6"`、`engine: "Java (LibGDX)"`、`components: [lan → steam-base-v1.zip]`、`notes` 写上述 `-nosteam` 要求。

## 6. 没验证 / 留到以后

- 主菜单点 HOST（CoopMaster）路径与「选出生点后真正进入游戏世界」：本次只到选出生点界面（连通性 + 授权 + 地图同步已通）。
- Steam 模式客户端用 UI「Join → Add Server」走 gbe 的服务器列表查询是否能直连（当前看 `steamRequestServerDetails` 不响应，建议文档直接写 `-nosteam`）。
- 两台真实机器 / 虚拟局域网（Radmin）：本机 127.0.0.1 回环已通，UDP 16261/16262 放行即可。

> 注：PZ 试点时用的基座是首版（proxy 427,008 B / 1064 导出；trace 里的 `resolved=1064/1064`）。之后为 DST 补齐旧导出（`SteamAPI_Init` 等 218 个）重建为 proxy 470,528 B / 1282 导出、`steam-base-v1.zip` 3,734,627 B / sha256 `ddc4acfc…`（`presets/pz.json` 已指向新 zip）；新增的只是旧导出，PZ 用到的导出没变，但 PZ 没有用新版 proxy 重跑一遍（管理器对新基座的装/卸在 DRG 测试副本上验证）。
