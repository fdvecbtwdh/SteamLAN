# Big Walk 局域网联机（EOS → LAN）实现与验证

> 日期：2026-12-28。AppID `1478500`，游戏版本 `v1.6.0 2609301522`（日志里的 `Game Version = 1.6.0 2609301522`）。
> 结论：**已打通**。把 `Big Walk_Data\Plugins\x86_64\EOSSDK-Win64-Shipping.dll` 换成 EOS-Reimagined 分叉后，
> 同一局域网（同机双开、回环自动发现）里：主机「建立主机」拿到 6 位房间代码 → 客户端「加入游戏」输代码 →
> 输入存档密码 → 进入主机世界；双方 EOS P2P 双向收发游戏流量（Mirror 可靠/不可靠通道都有）。
> Steam 侧用 gbe_fork（假账号 + 机器 SteamID）替代 Valve `steam_api64.dll`，**不需要 Steam 在线**。

## 1. Big Walk 的联机栈（取证结果）

证据来源：`%USERPROFILE%\AppData\LocalLow\House House\Big Walk\Player.log`（原版在线跑过一局）、
EOS-Reimagined 的 `EOSR_TRACE=full` 调用序列、PlayEveryWare EOS Unity 插件源码、`global-metadata.dat` 字符串。

| 项 | 值 |
| --- | --- |
| 引擎 | Unity `6000.3.17f1` IL2CPP（`GameAssembly.dll` 71 MB）；`Big Walk.exe` 直接启动 |
| EOS 接入 | PlayEveryWare EOS Plugin（C# P/Invoke，`EOSSDK-Win64-Shipping.dll`），SDK 版本 `1.19.0.3-49960398`，679 个导出 |
| Platform 选项 | `ClientId=xyza78917WPNxRa2yuuxsvAv6oi2ZXXr`、`ProductId=6bafd12106404544b973ef4b4fd6f2d8`、`SandboxId=a37326984ba646ffabce803243faff28`、`DeploymentId=d716c06595674b149d76e87508f2acdc`，`Flags=DisableOverlay+DisableSocialOverlay` |
| 登录 | `EOS_Connect_Login`，凭证类型 **`EOS_ECT_STEAM_SESSION_TICKET`**（Steam ticket） |
| 大厅 | **EOS Lobby**（不是 Sessions）：`EOS_Lobby_CreateLobby`（api=10，`MaxLobbyMembers=12`，`PermissionLevel=1 JOINVIAPRESENCE`，`bEnableJoinById=true`，`bAllowInvites=true`，`bDisableHostMigration=true`，`LobbyId=6 位代码`）；加入用 `EOS_Lobby_JoinLobbyById(代码)`；建房后再 `EOS_Lobby_UpdateLobby` 写属性 |
| 房间代码 | 6 位大写字母数字（如 `83YUDZ`、`W6VG3Z`），= EOS LobbyId；屏幕上「房间代码」可直接选中/复制 |
| 游戏数据面 | **Mirror + 自带 `EpicTransport.EosTransport`**，底层 `EOS_P2P_SendPacket/ReceivePacket`（channel 0 可靠、1 不可靠、2 内部心跳），`SocketId` 由游戏自建；`EpicTransport.Server/Client` 做 CONNECT/ACCEPT 握手 |
| 进世界认证 | Mirror `HouseAuthenticator`：客户端发 `InitialialAuthRequestMessage`（平台用户 ID=SteamID64、昵称、版本 `1.6.0` 等）；主机 `EOS_Connect_QueryProductUserIdMappings` → `GetProductUserExternalAccountCount` → `CopyProductUserExternalAccountByIndex(0)` 核对 **Steam 外部账号**；再走 `PasswordResponseMessage` 校验存档密码（存档 `.sav` 是明文 JSON：`{"slotName":"114514","password":"114514",...}`） |
| 语音 | Dissonance（`AudioPluginDissonance.dll`、`opus.dll`），走 Mirror（`MirrorIgnorance`），与游戏数据同一个 EOS P2P 通道 |
| Steam 侧 | `steam_api64.dll`（Valve，295,336 字节）+ `Steamworks.NET`：Steam 昵称 / SteamID（= `InitialialAuthRequestMessage` 里的平台用户 ID）、Rich Presence `BigWalkLobbyData`（`SteamPresence:SetPresenceData`，用于 Steam 好友列表看到「正在玩」）、其它界面/统计项 |

所以「局域网」要做两层：**EOS 层**（大厅 + P2P + 身份）和 **Steam 层**（离线启动 + 代号身份）。

## 2. drop-in 实验：原版 EOS-Reimagined 已能跑大半

1. `EOS-Reimagined v0.1.0-alpha.2` 的 `EOSSDK-Win64-Shipping.dll`（638 导出）直接放进测试副本即可加载：
   - `EOS_Initialize` / `EOS_Platform_Create` 成功（游戏日志出现 `Reimagined startup … product_user_id=…`）；
   - `EOS_Connect_Login`（Steam ticket）直接成功；游戏的 `EosPluginValidator` 只检查文件存在（打日志里的大小），不校验签名；
   - 638 导出 vs 原版 679：缺 42 个（`EOS_Audio_*`、`EOS_BroadcastAudio_*`、`EOS_Mercury_*`、`EOS_BeginScopeEvent/EndScopeEvent`），Big Walk 实测**不调用**它们（语音走 Dissonance，不用 EOS Audio/RTC）。
2. 「建立主机」→ 界面显示 6 位房间代码（`[EOS] Lobby created successfully`），一切正常。
3. 「加入游戏」输代码 → 失败，两条拦路虎（都是 EOSR 行为与真实 EOS 不一致）：
   - `EOS_Lobby_JoinLobbyById` 回 **`EOS_Lobby_NotAllowed`**（9016）→ 游戏显示「无法连接！尝试连接主机服务器超时」。
     原因：EOSR 要求 by-id 加入的大厅必须是 `EOS_LPL_PUBLICADVERTISED`，而 Big Walk 用
     `EOS_LPL_JOINVIAPRESENCE (1)` + `bEnableJoinById=true`。
   - 修掉后：大厅加入成功、EOS P2P 直连建立、Mirror 握手到达主机，但主机回
     **`SERVER: rejecting client that is attempting to spoof someone else's identity.`**
     原因：EOSR 只提供 `EOS_EAT_EPIC` 外部账号（AccountId=PUID），`HouseAuthenticator` 核对的是
     **`EOS_EAT_STEAM` 且 AccountId == 客户端声称的 SteamID64**。
4. 修掉这两点后：客户端看到「需要密码」界面 → 输入存档密码 → 「加入服务器 / on server add player」→ 进世界。

### 2.1 客户端两种输入小坑（不是联机问题，仅自动化测试记录）

「输入密码」输入框需要先点一下输入框获得焦点（和「通过代码加入」输入框一样，点中后文字会高亮/出现光标）。
自动化时用 PostMessage 发 `WM_CHAR` 需要游戏窗口**真的是前台**（`Application.isFocused`），并且
在该密码界面先点一下「眼睛」切换显示密码、再点输入框，之后 `WM_CHAR` 才能输入进去（真实键盘无此问题）。
`%LOCALAPPDATA%Low\House House\Big Walk\user_data\save_games\*.sav` 是明文 JSON，含 `slotName` 与 `password`。

## 3. 分叉改动（EOS-Reimagined，GPL-3.0）

源码在 [`third_party/eos-reimagined/`](../third_party/eos-reimagined/)（上游 `v0.1.0-alpha.2`，commit `82f0af9`；
`FORK-NOTES.md` 有说明，`bigwalk/eos-reimagined-bigwalk-fork.patch` 是 5 个文件的完整 diff）。
`third_party/fltk`（只有管理器 GUI 用）没放进仓库；`BUILD_TESTING=OFF` 构建 `eos_shared`。

| 文件 | 改动 |
| --- | --- |
| `src/interfaces/lobby/join.cpp` | `JoinLobbyById`（含 probe）只要求 `allow_join_by_id`，不再要求 `PUBLICADVERTISED`（对应 §2 第 1 点） |
| `src/interfaces/connect.cpp` / `.h` | SteamID 识别（`EOSR_STEAM_ID` 环境变量 → 否则问进程里的 `steam_api64.dll`：`SteamAPI_SteamUser_v023..v020` + `SteamAPI_ISteamUser_GetSteamID`）；`connect_infos` 带 `steam_id`；外部账号在 SteamID 已知时返回 `EOS_EAT_STEAM`（count=1, index 0），并让各 mapping/复制接口支持 STEAM 类型；登录时写日志 `connect: steam id <数字>` |
| `src/net/messages.h` / `src/net/wire.cpp` | `connect_infos` 增加可选 `steam_id` 字段（旧版对端缺字段 = 空，向后兼容） |

产物：`EOSSDK-Win64-Shipping.dll` **1,573,376 字节**，sha256 `9c69abc9905fc3e55b9ad1b3827c9a335be040c75b3c587691bbbfc9b3d53014`（`-DBUILD_TESTING=OFF` Release / MSVC 19.51）。

> 说明：EOSR 本体是「同局域网自动发现（UDP 55789–55798 广播 + 回环，TCP mesh 端口自动选）+ 加密 P2P +
> 自家协议中转大厅/会话/P2P」，只与同样装了 EOSR 分叉的客户端互通；**不连 Epic**、不绕过反作弊/所有权。
> Big Walk 的 Join Code 就是 EOS LobbyId，EOSR 的 lobby 是本地 mesh 里广播的，所以**同局域网里的玩家自动能拿到代码加入**，
> 无需任何中转服务器。

## 4. 安装方式

### 4.1 管理器（推荐，薄客户端 preset）

`presets/bigwalk.json` 已加入 `presets/index.json`；组件资产在 GitHub Release **`components-v1`**：

| 组件 id | 文件 | 大小 | sha256 | 做什么 |
| --- | --- | --- | --- | --- |
| `eos` | `bigwalk-eos-v1.zip` | 716,891 | `e0585854154bb781ebf59c461e48f3656f900812763320efd55cf0f3c7d018c2` | 替换 `Big Walk_Data/Plugins/x86_64/EOSSDK-Win64-Shipping.dll` 为 EOS-Reimagined 分叉；写 `eosr-version.txt` 标记；备份原版到 `EOSSDK-Win64-Shipping_valve_backup.dll` |
| `steam` | `bigwalk-steam-v1.zip` | 3,586,163 | `15e77c45d9679391a9365cc7912abef63ac26c043cd8a7cde57e1ded040b38bc` | 替换 `Big Walk_Data/Plugins/x86_64/steam_api64.dll` 为 gbe_fork（11,235,240 字节，sha256 `4946d19c…`，与 Defilade 用同一个）+ `steam_settings/{steam_appid.txt=1478500, steam_interfaces.txt}`；按 `${NICK}`/`${STEAMID}` 生成 `steam_settings/configs.user.ini`；备份原版到 `steam_api64_valve_backup.dll` |

- 两个组件都装（只装 `eos` 时用 Valve Steam 在线也能联，但要家庭库离线/不启动 Steam 就必须有 `steam`）。
- 管理器 CLI 实测（`STEAMLAN_PRESETS_BASE=<repo>\presets`、`STEAMLAN_ASSETS_BASE=<repo>\dist`）：
  `--scan` 打出 `[preset] bigwalk appid=1478500 status=supported components=eos,steam`；
  `--install --game bigwalk --dir <副本> --components eos,steam --nick LANAlice` 成功（两次，`LANAlice`/`LANBob`）；
  `--uninstall` 后两个原版 DLL 的 sha256 还原为原版（`9821BEB8…` / `4DF999C0…`）、`steam_settings`、`eosr-version.txt`、
  `SteamLAN_eos.json`、`SteamLAN_steam.json`、`SteamLAN_安装信息.txt` 全部清掉。
- 注意：`backup` 规则要求组件 zip 里的 payload 路径与 `backup[].file` 相同（管理器在 `extractDir/<file>` 找原文件），
  所以 Big Walk 组件 zip 内的 payload 直接存成 `Big Walk_Data/Plugins/x86_64/...` 全路径（`bigwalk/build_components.py` 生成）。

### 4.2 手动安装

```
<游戏目录>\Big Walk_Data\Plugins\x86_64\
  EOSSDK-Win64-Shipping.dll          <- 用 bigwalk-eos-v1.zip 里的替换（原版改名备份）
  steam_api64.dll                    <- 用 bigwalk-steam-v1.zip 里的 gbe_fork 替换（原版改名备份）
  steam_settings\
    steam_appid.txt                  <- 1478500
    steam_interfaces.txt             <- bigwalk/assets/steam_settings/steam_interfaces.txt（用原版 steam_api64.dll 生成）
    configs.user.ini                 <- [user::general] account_name=<昵称> / account_steamid=<你的 SteamID> / language=schinese
```

（`steam_settings` 必须和 gbe_fork 的 `steam_api64.dll` 同目录；`steam_appid.txt` 放 `steam_settings\` 里即可。）

### 4.3 怎么玩

1. 每个人装好两个组件（管理器或手动），**所有人同一个游戏版本**。
2. 主机：「建立主机」→ 选存档（或新存档）→ 开始 → 屏幕左下 6 位「房间代码」。
3. 客户端：「加入游戏」→「通过代码加入」输 6 位代码 → 开始 → 输入主机存档的密码 → 加入游戏。
4. 所有人同一个局域网；跨地请用 **Radmin VPN / ZeroTier**（二层广播可过）。
   若虚拟网络不转发广播（Tailscale 等），可在 `eosr.json`（默认在 `%LOCALAPPDATA%\eos-reimagined\`）
   里填 `"peer_seeds": ["<对方虚拟 IP>"]` 或设环境变量 `EOSR_PEER_SEEDS`；EOSR 用 UDP 55789–55798，
   mesh 用一条 TCP 端口（随机，`mesh_port` 可固定）。Windows 防火墙放行游戏（专用网络）。
5. 同机双开测试：给两个实例不同的 `EOSR_DATA_DIR`（各自 profile key / display name；`EOSR_DISPLAY_NAME` 可设昵称），
   游戏存档是共享的 `LocalLow\House House\Big Walk\user_data`，要双开独立存档得用两份 Windows 用户或改 `local_save_path` 不适用（Big Walk 读 LocalLow）。

## 5. 验证记录（2026-12-28）

测试副本：`F:\SteamLANTest\BigWalk`（原版目录只读 hardlink 大文件 + 拷贝小文件）；
管理器装出来的副本：`F:\SteamLANTest\Managed\BW1`、`F:\SteamLANTest\Managed\BW2`（从正版目录 hardlink，但两个 DLL 是独立拷贝，
避免覆盖 hardlink 目标；正版目录 `EOSSDK-Win64-Shipping.dll` sha256 验证前后都是 `9821BEB8…`，`steam_api64.dll` 都是 `4DF999C0…`）。

日志：`-logFile` 分开写（`F:\SteamLANTest\logs\m1.log`、`m2.log`）；EOSR trace 在 `F:\SteamLANTest\eosr\p1|p2\traces\`。

### 5.1 场景 A：Valve `steam_api64.dll` + Steam 在线（只换 EOS DLL）

- 主机：`[EOS] Lobby created successfully` / `Lobby code will be : W6VG3Z` / `[LobbyKeeper] Hosting lobby W6VG3Z`；进世界。
- 客户端：`Joining lobby W6VG3Z :: Success` → P2P `Connection established` →（修好 Steam 外部账号后）不再出现 spoof 拒绝 →「需要密码」→ 输 `114514` → `SERVER AUTH: password is correct` → `on server add player` → 进入世界。
- 客户端进世界后两边 trace：`p2p_send` ≈3.7k 包 / 275 KB，`p2p_receive` ≈3.7k 包 / 231 KB（channel 0 可靠 234 次、channel 1 不可靠 7k 次）。
- 截图：`docs/bigwalk-host-menu.png`（主机「建立主机」+ 房间代码）、`docs/bigwalk-host-world.png` / `docs/bigwalk-client-world.png`（主机与客户端都在世界里，画面「使用鼠标环顾四周 / WASD 移动」）。

### 5.2 场景 B：管理器装好的两个副本（gbe_fork 假账号，不依赖 Steam）

- `configs.user.ini`：BW1 = `LANAlice`、BW2 = `LANBob`，`account_steamid=76561198327211618`（管理器的机器 SteamID）。
- 主机日志：`connect: steam id 76561198327211618` → `EOS Connect login succeeded` → `Lobby code will be : 9MSKRL` → `[LobbyKeeper] Hosting lobby 9MSKRL`。
- 客户端日志：`connect: steam id 76561198327211618` → `Joining lobby 9MSKRL :: Success` → 密码 → 进世界；主机 `SERVER AUTH: password is correct` ×2（主机自己的本地连接 + 客户端）、`on server add player` ×2。
- 双向数据：p1 `p2p_send` 1052 包 / 120 KB、`p2p_receive` 923 包 / 59 KB；p2 对称（941 包 / 61 KB 发、1069 包 / 121 KB 收）。
- 说明：同机双开时两个实例的 `account_steamid` 相同（机器级），Big Walk 没有因此拒绝（名字来自 `account_name`，不同）；不同机器自然不同。
- 之前的 `F:\SteamLANTest\Gbe1|Gbe2`（手工放 gbe_fork + `steam_settings` 假账号 `76561199948937517/18`）同样跑通（`connect: steam id …517/…518`）。

### 5.3 看见对方 / 流量走局域网

- 主机日志 `on server add player`、双方 `[Dissonance:Network] … Net_PlayerJoined`；两边 EOSR trace 都有成对的 `p2p_send`/`p2p_receive`。
- 传输：EOSR 同机走回环发现（`net discover`/`adopt`，UDP 55789/55790 + TCP mesh 端口），跨机走局域网广播发现 + 加密 TCP/UDP 直连；**不经过 Epic 服务器**（EOSR 从不联网到 Epic，日志里也没有 `api.epicgames.dev` / `wss://` 连接）。
- 没做的验证：**两台实体机器**（Radmin/ZeroTier 里的广播/直连）、3 人以上、长时间对局、真正 Steam 离线模式 + Valve dll（我们测的是 Steam 在线 + Valve dll 和 不依赖 Steam 的 gbe_fork）。

## 6. 已知限制 / 注意

- 只与同样使用 EOSR 分叉的客户端互通，不能和正版 EOS/跨平台联机；每个玩家都要装。
- 游戏内「好友列表加入」依赖 Steam 好友 + Rich Presence（离线/假账号下不可用）；**用 6 位房间代码加入**已验证。
  好友列表里的邀请（Steam overlay / EOS 邀请）没验证。
- 游戏语音（Dissonance）走 Mirror 同一个 EOS P2P，理论可用，未专门验证。
- 存档与密码在 `%LOCALAPPDATA%Low\House House\Big Walk\user_data`（主机存档的 `password` 就是加入时要输入的密码）。
- EOSR 自己的身份/配置在 `%LOCALAPPDATA%\eos-reimagined`（`profile.key` 是玩家身份，删掉就是新玩家）。同机双开用 `EOSR_DATA_DIR` 分开；
  `EOSR_DISPLAY_NAME` 可改 EOSR 里的名字（Big Walk 显示的名字来自 Steam 昵称 = `steam_settings` 的 `account_name`）。
- 端口/防火墙：UDP 55789–55798（发现 + 游戏数据），TCP 自动端口（或设 `EOSR_MESH_PORT`）；Windows 首次启动选「允许专用网络」。
- EOSR 不提供反作弊/所有权校验；仅用于已购/家庭库共享的自用游戏、好友间联机。
- 管理器 `--uninstall`：两个组件都会还原原版 DLL 并删干净，但 `%LOCALAPPDATA%\eos-reimagined` 的 EOSR 配置不会动。

## 7. 给 SteamLAN 管理器的 preset / payload（已落地）

- `presets/bigwalk.json`（`schema:1`，`status: supported`，`game_exe: "Big Walk.exe"`，
  `game_files: ["Big Walk_Data/Plugins/x86_64/EOSSDK-Win64-Shipping.dll"]`，`version: "v1.6.0 2609301522"`）
  + `presets/index.json` → `["defilade", "bigwalk"]`。
- 组件 zip 格式 = `manifest.json` + payload（zip 内按游戏目录全路径存放）；`bigwalk/build_components.py` 可重建：

  ```powershell
  python bigwalk\build_components.py --gbe-dll <gbe_fork release\regular\x64\steam_api64.dll> --update-presets
  # 产物 dist\bigwalk-eos-v1.zip / dist\bigwalk-steam-v1.zip / dist\components-info.json
  ```

- 上传：`gh release upload components-v1 dist\bigwalk-eos-v1.zip dist\bigwalk-steam-v1.zip --clobber`
  （`components-v1` 是和 Defilade 组件同一个「组件资产」release；下载 URL 形如
  `https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/bigwalk-eos-v1.zip`）。
- 组件设计细节见 §4.1；`installed_if`：`eos` = `Big Walk_Data/Plugins/x86_64/eosr-version.txt`，
  `steam` = `.../steam_settings/steam_appid.txt` + `.../steam_settings/steam_interfaces.txt`。
- 没做「中文化」组件：Big Walk **自带简中**（系统语言中文时界面就是中文，截图可见），无需额外补丁。

## 8. 已观察到的 EOS 调用（Big Walk 用到的面）

`EOS_Initialize`、`EOS_IntegratedPlatform_CreateIntegratedPlatformOptionsContainer/Add/Release`、`EOS_Platform_Create`、
`EOS_Platform_Tick`、`EOS_Logging_SetLogLevel/SetCallback`、`EOS_UI_AddNotifyDisplaySettingsUpdated/SetToggleFriendsButton`、
`EOS_Platform_Get{Connect,Lobby,P2P,UI,Reports}Interface`、`EOS_Platform_GetApplicationStatus`、`EOS_Connect_Login/GetLoginStatus/CopyIdToken/AddNotifyLoginStatusChanged/AddNotifyAuthExpiration`、
`EOS_Connect_QueryProductUserIdMappings/GetProductUserExternalAccountCount/CopyProductUserExternalAccountByIndex`、
`EOS_Lobby_CreateLobby/UpdateLobby/UpdateLobbyModification/AddAttribute/CopyLobbyDetailsHandle/JoinLobbyById/LeaveLobby/DestroyLobby/AddNotifyLobbyMemberStatusReceived`、
`EOS_LobbyDetails_GetMemberCount/GetMemberByIndex/CopyAttributeByKey/Release`、
`EOS_P2P_SetRelayControl/AddNotifyPeerConnection{Request,Established,Closed,Interrupted}/RemoveNotify…/AcceptConnection/SendPacket/ReceivePacket/CloseConnection/CloseConnections/ClearPacketQueue`、
`EOS_Connect_GetProductUserIdMapping`(备用) 等；未调用 `EOS_Sessions_*` / `EOS_Auth_*`（登录走 Connect + Steam ticket）/ EOS RTC / EOS Audio。
