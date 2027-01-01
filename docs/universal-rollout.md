# 阶段 1 follow-up：本机已装游戏批量侦察 + 实测记录（2026-12-29）

> 接 `docs/universal-method.md` 阶段 1（PZ 试点见 [`docs/pilot-projectzomboid.md`](pilot-projectzomboid.md)）。
> 方法：`SteamLAN-Manager-v1.7.exe --analyse --dir <游戏目录> --json`（只读静态侦察，判型 S1–S7，见 `docs/manager.md` §15.1）；只对判成 S1/S2/S3/S6 的候选做实测。
> 实测规矩：正版目录不动；`F:\SteamLANTest\<id>_test\`（F: 上的游戏）/ `D:\SteamLANTest\<id>_test\`（D: 上的游戏）用 hardlink（同卷，大文件零额外空间）+ 拷贝小文件建轻量副本；基座 `steam-base-v1.zip`（proxy + gbe_fork）装到该游戏的 `steam_api64.dll` 所在目录（`target_dir`）；测完删副本。

## 1. 静态侦察结果（本机已装游戏）

重点候选（最终版侦察器）：

| 游戏 | AppID | 引擎 | 判型 | 置信 | 关键证据 |
| --- | --- | --- | --- | --- | --- |
| Project Zomboid | 108600 | Java | **S6** | 72% | steam_api64 + RakNet64 + ZNetNoSteam64；`-nosteam`；Steam 服务器列表（S3 候选） |
| Deep Rock Galactic | 548430 | Unreal Engine | **S1** | 66% | `FSD-Win64-Shipping.exe`(110MB) 含 SteamMatchMaking009 / SteamNetworking006 / NetworkingSockets；steam_api64 在 `Steamv151/Win64` |
| Euro Truck Simulator 2 | 227300 | Native | **S1** | 66% | `eurotrucks2.exe` 含 SteamMatchMaking009 / NetworkingSockets；目录里有第三方代理 DLL（Juij_Steam.dll / version.dll / winmm.dll）已排除 |
| Barotrauma | 602960 | Native (.NET/MonoGame) | **S6** | 64% | Facepunch.Steamworks + Lidgren（自有传输，直连 IP）；steam_api64 在根目录 |
| Cosmoteer | 799600 | Native (.NET) | **S1** | 86% | Steam 接口全 + P2P/IP 标记；steam_api64 在 `Bin` |
| Hearts of Iron IV | 394360 | Native | **S1** | 66% | hoi4.exe 含 SteamMatchMaking / SteamNetworking 接口版本名 |
| ASTRONEER | 361420 | Unreal Engine | **S1** | 66% | `Astro-Win64-Shipping.exe`(111MB) 含 SteamMatchMaking / Networking 接口名 |
| Don't Starve Together | 322330 | Unknown (Klei) | **S1** | 66% | bin64/steam_api64.dll + Matchmaking / Networking(legacy) / GameServer |
| Worst Class Ever | 5175310 | Unity | **S6** | 64% | Mirror + Telepathy + Steam（托管 DLL 不判接口）；商店带 *LAN PvP* 标签 |
| Draw & Guess | 1483870 | Unity | S6 | 64% | Mirror + Telepathy + Steam（静态误判；实测定性 **S5**，见 §2.6） |
| Buckshot Roulette | 2835570 | Unknown | S3 | 42% | 只有 steam_api64（未见联机接口/网络库字符串；商店无多人标签；实际有 Steam 在线多人，需动态侦察） |
| Ready Or Not | — | Unreal Engine | **S4** | 82% | EOSSDK + Steam |
| Subnautica 2 | — | Unreal Engine | **S4** | 82% | EOSSDK + Steam |
| Big Walk | 1478500 | Unity（IL2CPP） | **S4** | 82% | EOSSDK + Steam（已有 EOS-Reimagined 组件） |
| Destroyer: The U-Boat Hunter | 1272010 | Unity（IL2CPP） | **S4** | 82% | EOSSDK + Steam |

其它已装游戏（D: 库首轮批量 + 部分重扫；完整 JSON 保留在本地 `D:\SteamLANTest\analyse\`）：

| 游戏 | 引擎 | 判型 | 主要证据 |
| --- | --- | --- | --- |
| Captain of Industry | Unity | S1 86% | Facepunch.Steamworks + Steam |
| Iron Nest Heavy Turret Simulator | Unity IL2CPP | S1 86% | Steam（全接口 + P2P 标记） |
| NavalArt | Unity | S1 86% | Mirror + Telepathy + Steam |
| RimWorld | .NET | S1 86% | Steam（接口/标记） |
| SovietRepublic | Native | S1 86% | Steam |
| UBOAT | Unity | S1 86% | Steam |
| WOG | Unity IL2CPP | S1 86% | Steam |
| Turing Complete | Native | S1 66% | Steam |
| Factorio | Native | S3 42% | Steam（有多人标签但未找到接口；Factorio 自带直连 IP，实际偏 S6） |
| KARDS | Unreal Engine | S3 42% | Steam（在线卡牌，服务器权威倾向 S5） |
| Real Pool 3D | Unreal Engine | S3 42% | Steam |
| BOMBANANA! | Unity IL2CPP | S6 64% | Steam + Netcode for GameObjects |
| World of Warships | Unreal Engine | S4 62% | EOS 依赖（服务器权威，S7/S5） |
| Escape from Tarkov | Unity IL2CPP | **S7** 92% | 反作弊文件（BattlEye 等 6 个）+ EOS |
| Gray Zone Warfare | Unreal Engine | **S7** 92% | 反作弊（EAC）+ EOS |
| War Thunder | Unreal Engine | **S7** 92% | 反作弊（EAC/BattlEye 等 15 个） |
| Blender / Godot Engine / People Playground / Children of a Dead Earth / Cities Skylines II / Teardown / The Outlast Trials / Kerbal Space Program / ASTRONEER? 等 | — | S7 42–60% | 未发现联网库/多人证据（单机或目录不完整）→ 跳过 |

（说明：`S1 86%` 来自「Steam 接口 + ConnectP2P/ConnectByIPAddress 标记」；`S1 66%` 是「有 Steam 联机接口但没有显式 P2P/IP 标记」的保守档；`S3 42%` 是「商店有多人标签但静态找不到接口」，需要动态侦察。D: 库首轮批量时侦察器还没做反误报加固（见 `docs/manager.md` §15.1），上表已剔除明显的误报项；重点候选都用最终版重扫过。）

## 2. 逐游戏实测记录

### 2.1 Project Zomboid（S6，完全验证 → `presets/pz.json`，`verified: 2026-12-29`）

见 [`docs/pilot-projectzomboid.md`](pilot-projectzomboid.md)：基座离线进主菜单；专用服务器（Host，`GameServer -nosteam`）+ 客户端直连 IP（`-Dzomboid.steam=0`、`-Dargs.server.connect=127.0.0.1:16261`）登录成功并进入选出生点；卸载还原。截图 `docs/pz-main-menu.png`、`docs/pz-multiplayer-connect.png`。

### 2.2 Deep Rock Galactic（S1，离线启动 + 进游戏验证 → `presets/drg.json`，联机未测）

- 轻量副本 `F:\SteamLANTest\drg_test\`（hardlink 3.9 GB + 拷贝 0 MB）；基座按 `target_dir = Engine/Binaries/ThirdParty/Steamworks/Steamv151/Win64` 安装（管理器 `--install --game drg --components lan`：`steam_api64.dll` 470,528 B / `steam_api64_orig.dll` 11,235,240 B / `steam_settings/steam_appid.txt=548430`，原版 265,504 B 备份；`--uninstall` 还原原版 sha256 `CA1FA9A7…`）。
- 运行 `FSD.exe`：proxy `resolved=1282/1282`，`SteamAPI_Init` 走 gbe_fork，无 Steam 报错；赛季新闻（「按任意键继续」→新闻→继续）→ 教程（能进游戏世界/太空站）→ 跳过教程 → 太空站枢纽（`docs/drg-offline-hub.png`）。真实鼠标/键盘注入对该 UE 窗口有效。
- **未验证**：Host 大厅 / 加入（需开第二份副本并走任务终端多级菜单）；`presets/drg.json` 的 `verified` 留空、`notes` 标明 experimental。

### 2.3 Don't Starve Together（S1 66%，离线卡在 Klei 登录 → 不写 preset）

- **发现并修复基座 bug**：原代理只导出新版 Valve 的 1064 个导出，缺 `SteamAPI_Init` 等 97 个旧导出（DST 弹「无法定位程序输入点 SteamAPI_Init」）。把 gbe_fork 的 1282 个导出并入 `src/exports/steam_api64_exports.txt` 重建代理（427,008 → 470,528 B）→ DST 正常过 `SteamAPI_Init`；`steam-base-v1.zip` 已重新上传 `components-v1`（size 3,734,627，sha256 `ddc4acfc…`）。
- 实测（`F:\SteamLANTest\dst_test`，基座在 `bin64`）：proxy `resolved=1282/1282`，到 Klei 登录框「Logging in... / Play Offline / Cancel」；日志 `[Steam] Got Auth Session Ticket` → `[200] Account Failed (3): "E_INVALID_TICKET"`（gbe 假 ticket 过不了 Klei 账号校验）。
- **受限**：合成鼠标（mouse_event/SendInput/PostMessage）点「Play Offline」对 DST 窗口不生效（WinForms 对照测试证明注入本身可用），无法进主菜单；未验证离线菜单/联机。结论：基座可装且离线身份 OK，但 DST 依赖 Klei 账号，点 Play Offline 后的行为未验证；不写 preset。

### 2.4 Barotrauma（S6 64%，离线启动验证）

- 轻量副本 `F:\SteamLANTest\baro_test\`（hardlink 1.27 GB + 拷贝 161 MB）；基座装根目录；`Barotrauma.exe` → proxy `resolved=1282/1282` → 「按任意键继续」启动画面（`docs/rollout-barotrauma.png`），无 Steam 报错。
- 未验证：主菜单 → Host / 直连 IP（Barotrauma 自带 `DedicatedServer.exe` 与游戏内直连 IP；留待后续）。不写 preset（等联机实测）。

### 2.5 Buckshot Roulette（静态 S3 42%，离线启动验证）

- 基座装 `Buckshot Roulette_windows/`；游戏到主菜单（圣诞节活动「打开礼物」界面，`docs/rollout-buckshot.png`）→ 离线可用；静态未识别到联机接口（实际有 Steam 在线多人），需要动态侦察；不写 preset。

### 2.6 Draw & Guess（静态 S6 64% → 实测定性 S5）

- 基座装 `beta/Draw&Guess_Data/Plugins/x86_64/`；到主界面显示 **「正在连接服务器并登录.....」**（`docs/rollout-drawguess.png`），按钮灰掉 → 依赖官方服务器 = **S5**（服务器权威在线），不在局域网改造范围；静态器对 Mirror+Steam 判 S6 属误判（托管 DLL 不做接口判定导致丢失 Steam 信号）。

### 2.7 Cosmoteer（S1 86%，离线启动到加载画面）

- 基座装 `Bin/`；`Bin/Cosmoteer.exe` → proxy `resolved=1282/1282` → 「正在初次加载新增或更新后的游戏文件…」进度条（`docs/rollout-cosmoteer.png`）。冷启动加载慢（40 s 截图时仍在进度条），未等到主菜单；联机未测；不写 preset。

### 2.8 Worst Class Ever（S6 64%，离线启动验证）

- 基座装 `Worst Class Ever_Data/Plugins/x86_64/`；到主菜单（开始游戏/设置/开发人员名单/退出游戏/模组，`docs/rollout-wce.png`），proxy `resolved=1282/1282`，无 Steam 报错。商店带 LAN PvP 标签（Mirror + Telepathy，偏原生局域网）；未做双开/建房实测；不写 preset。

### 2.9 Hearts of Iron IV（S1 66%；v1.8 加 gbe_fork DLC 列表后复测 → `presets/hoi4.json`）

- 首测（v1.7）：基座装根目录；`hoi4.exe` 离线到主菜单（`docs/rollout-hoi4.png`），右下角红字 **「COULDN'T VERIFY OWNERSHIP OF ITEM(S) / Please verify integrity of game files in steam」**。
- v1.8 复测（详见 [`docs/pilot-hoi4.md`](pilot-hoi4.md)）：gbe_fork（release-2026_09_27）的 DLC 列表是 `steam_settings/configs.app.ini` 的 `[app::dlcs]`（`unlock_all=0` + `ID=Name` 行，**不是** `DLC.txt`）；管理器 preset 新增 `dlc` / `dlc_unlock_all` → 模板 `${DLC}` / `${DLC_UNLOCK_ALL}` → 基座生成该文件。HOI4 `presets/hoi4.json` 带 65 个 DLC（store `dlc` 29 + 游戏 `dlc/*/*.dlc` 的 `steam_id` 40 + 已知 id 并集）。
- 复测结果：gbe probe `GetDLCCount=65 / BIsDlcInstalled=true`；HOI4 `system.log` **Active DLC Count 从 8（原版 Juij 破解）→ 40**（本地 40 个 DLC 内容全部激活）；`error.log` 23 条 `Could not find DLC … in store backend` 消失。**红色警告框仍在**——但原版 Juij 破解（不装基座）上同样显示，根因是本地 DLC 文件 checksum 不符（`incorrect checksum for DLC`/`dlc_signature`），不是 DLC 所有权列表。卸载还原原版 `steam_api64.dll` sha256 `F1EB58…`。截图 `docs/pilot-hoi4-main-menu.png`。联机（Steam 大厅）仍未测。

### 2.10 ASTRONEER（S1 66%，启动未成功）

- `Astro.exe`（428 KB）是 Steam 启动壳（启动了 `steamwebhelper :: ASTRONEER`，没加载基座）；直接跑 `Astro/Binaries/Win64/Astro-Win64-Shipping.exe` 立即退出（无日志/无窗口）。未验证离线/联机；不写 preset。

### 2.11 Euro Truck Simulator 2（S1 66%，启动后退出）

- 轻量副本 `F:\SteamLANTest\ets2_test\`（hardlink 40 GB）；基座装 `bin/win_x64/`；`eurotrucks2.exe` 启动后进程退出、无窗口（目录自带第三方代理 DLL：`Juij_Steam.dll` / `version.dll` / `winmm.dll`，可能与替换 `steam_api64.dll` 冲突，或需要 Steam 启动参数）。未验证；不写 preset。

### 2.12 其它（未测，说明）

- Ready Or Not / Subnautica 2（S4）→ 走 EOS-Reimagined 路线（Big Walk 同型），需另做基座 B 的通用化，本阶段未测。
- War Thunder / World of Warships / Escape from Tarkov / Gray Zone Warfare / Destiny 2 / Battlefield / PUBG 等 → 反作弊（EAC/BattlEye）或服务器权威在线 → 判 S7/S5，跳过。

## 3. 结论与下一步

- **静态侦察器**：能稳定区分 PZ（S6/S3）、DRG/ETS2/Cosmoteer/HOI4/ASTRONEER（S1）、Barotrauma（S6）、EOS 系（S4）、反作弊（S7）；对 Unity+Mirror/Steamworks、DLC 校验、Steam 启动壳（ASTRONEER Astro.exe）等边角仍需动态侦察兜底（这正是方案里「动态侦察」阶段的事）。
- **通用基座**：`steam-base-v1.zip` + `target_dir` 已覆盖根目录 DLL 与子目录 DLL（DRG / DST / WCE / Cosmoteer / ETS2 / Draw & Guess 的安装都验证过）；修了旧导出缺失（`SteamAPI_Init`）后对老 Steamworks 游戏（DST）也能 `SteamAPI_Init`。
- **真正跑通联机的只有 Project Zomboid（S6，原生 IP 直连，走 `-nosteam`）**。S1 游戏（DRG/ETS2/HOI4/ASTRONEER）的「gbe 局域网大厅 + Host/加入」双开实测受时间与本机输入注入限制（DST 窗口点击失效、多级菜单/第二副本），留待下一轮；其中 DRG 已离线进游戏并写好 experimental 预设，ETS2/HOI4/ASTRONEER 各自还有 Steam 壳/DLC 校验/破解代理冲突要走通。
- **本机输入注入结论**（给下一轮参考）：DPIAware 的 `SetCursorPos` + `mouse_event` 对 WinForms 与 UE 窗口（DRG）有效；对 PZ/GLFW 与 DST/Klei 窗口无效；`PostMessage` 对 WinForms 有效、对 PZ/DST 无效；键盘 `keybd_event` 对 WinForms/UE（DRG）有效。

## 4. v1.9 补记：管理器「未知游戏」流程 + 通用 EOS 基座（2026-12-29）

- v1.9 起不用手写 preset 也能在管理器里试：未知游戏 →「分析这个游戏」→ 推荐方法 →「自动尝试（推荐）」（S1/S2/S3 装 `steam-base-v1.zip`；S4 装新增的通用 `eos-base-v1.zip`；S6 仅离线 steam-base；S5/S7 不建议）→「启动游戏」/「卸载 / 还原」/「保存为预设草稿」；另有「手动尝试…」（5 种方法、可改 `target_dir`/AppID/自选组件 zip）。详见 `docs/manager.md` §16、`docs/universal-method.md` §10；截图 `docs/unknown-game-flow-*.png`。
- 本机验证用的是 `Worst Class Ever` 轻量副本（S6）和假 S4 目录（EOS 哑文件）：装/卸后原版文件 sha256 一致；真实 S4 游戏（Ready Or Not / Subnautica 2）上的 EOS 效果留待后续。

## 5. 2027-01-02 新游戏：Scam With Your Friends（AppID 4954910）→ 判型 S5（官方后端校验 Steam 票据），不可行、不写 preset

> 触发：主人新下载该游戏（2026-10-15 抢先体验；Action/Casual/Indie/Simulation + Early Access；商店类别 Single-player、Multi-player、Co-op、Online Co-op、Steam Achievements、Steam Workshop、Steam Cloud、Family Sharing；开发/发行 JakeHub / Metater，官网 https://jataterworldwide.com/scam-with-your-friends/）。版本 `0.1.106-swyf`（Unity 6000.3.26f1，Mono 非 IL2CPP），路径 `F:\SteamLibrary\steamapps\common\Scam With Your Friends`（SizeOnDisk 7.0 GB，depot 4954911，TargetBuildID 27350014）。按 `docs/universal-method.md` 走一遍通用流程，结论：**无法用通用基座改成离线/局域网，属 S5，不新增 preset**。

### 5.1 静态侦察（管理器 v2.6，`--analyse`）

- 命令：`SteamLAN-Manager-v2.6.exe --analyse --dir "F:\SteamLibrary\steamapps\common\Scam With Your Friends" --json` → rc=0。
- 输出要点：`engine: "Unity"`；`libs: ["Mirror","Steam","Telepathy"]`；`anticheat: []`；`steam_api: true`、`eos: false`；`method: "S6"`、`confidence: 64`、`recommend: "offline"`（推荐：仅离线）；`flags: "SteamStub DRM（bind 节）: Scam With Your Friends.exe"`；`steam_api_dir: "Scam With Your Friends_Data/Plugins/x86_64"`；`main_exe: "Scam With Your Friends.exe"`；商店类别含 Multi-player / Co-op / **Online Co-op**；未发现 LAN 标签。
- 关键文件：`Scam With Your Friends_Data\Managed\` 下 `Assembly-CSharp.dll`（3,366,400 B）、`Mirror.dll`、`Mirror.Transports.dll`、`Mirror.Authenticators.dll`、`Mirror.Components.dll`、`kcp2k.dll`、`Telepathy.dll`、`SimpleWebTransport.dll`、`com.rlabrecque.steamworks.net.dll`（Steamworks.NET）；`Plugins\x86_64\steam_api64.dll` 317,080 B / sha256 `E3FE06E2D802C2F753AEB46869E2AF898F34715CE85F08001456FD8A80ECD21E`；根目录已有 `steam_appid.txt`=4954910。
- 字符串/类型补充（只读）：`Assembly-CSharp.dll` 含 **`MetaFizzySteamworks`**（Mirror 的 Steam transport，走 SteamNetworkingSockets P2P）、`SteamManager`、`SteamMatchmaking`、`GetLobbyData`/`SetLobbyData`、`SteamCreateLobbyForServer`、`SteamLobbyId`、ICE 中继 RPC（`CmdRelayIce`/`TargetReceiveIce`，配合 `Unity.WebRTC`）、`EdgegapKcpTransport`/`EdgegapLobbyKcpTransport`（`Mirror.Transports.dll`）；`KolkataApi` 后端域名 **`kolkata-auth.jataterworldwide.com`**、身份 `kolkata-auth`、错误码 `STEAM_REJECTED` / `STEAM_NOT_OWNED` / `PiracyAlarm`、字符串「检测到 Steam 盗版」「Steam Piracy Detected」。

### 5.2 实测 1：通用基座（steam-base-v1，仅离线）→ 被官方后端判定盗版，进不去

- 测试副本（正版目录未动，原版 `steam_api64.dll` 哈希始终 `E3FE06E2…`）：`F:\SteamLANTest\scam_test\`，hardlink 136 个文件 6.34 GB + 拷贝 1,198 个小文件 189.2 MB。
- 安装：`dist\SteamLAN-Manager-v2.6.exe --try --dir "F:\SteamLANTest\scam_test" --method recommended` → **rc=0**；`[try] method=S6 confidence=64% engine=Unity`、`recommend=offline`、`plan: 仅离线（steam-base 离线身份） target_dir=Scam With Your Friends_Data/Plugins/x86_64`、`安装完成 / OK`。落盘：proxy `steam_api64.dll` 470,528 B、`steam_api64_orig.dll`（gbe_fork）11,235,240 B、`steam_api64_valve_backup.dll` 317,080 B、`steam_settings/steam_appid.txt`=4954910、`configs.user.ini`（account_name=gusiy / steamid 76561198327211618 / language=schinese）。
- 启动测试副本 `Scam With Your Friends.exe`（Unity 正常起来，GPU/输入/语音管线初始化正常，窗口标题 `Scam With Your Friends`）。`Player.log`（`%USERPROFILE%\AppData\LocalLow\Jatater Worldwide\Scam With Your Friends\Player.log`）关键行：
  - `[MetaterSteam] Steam API initialized on attempt 1: steamId=76561198327211618, appId=4954910.` → gbe_fork 假身份初始化成功；
  - `[KolkataApi] Steam web auth requested ... identity=kolkata-auth ...`
  - `[KolkataApi] Steam web auth callback: ... result=k_EResultOK (1) ticketBytes=234 validData=True` → gbe 对 `GetAuthTicketForWebApi` 返回的假票据「本地」是 OK 的；
  - `[KolkataApi] Auth HTTP ... host=kolkata-auth.jataterworldwide.com path=/auth result=ProtocolError http=401 ... bytes=73` → `Auth HTTP rejected: ... http=401 code=STEAM_REJECTED`（服务端拿票据去 Valve 验证失败）；
  - 之后 `/auth/ownership` http=200，`Sign-in failure: ... phase=backend_auth exception=KolkataAiServiceException`、`Backend sign-in failed; retrying in 15 seconds` —— 每 15 s 循环重试，一直卡住。
  - 画面：全屏红字 **「检测到 Steam 盗版」+ `STEAM_NOT_OWNED` + `k_EAuthSessionResponseNoLicenseOrExpired (2)`**（截图 `docs/rollout-scamwithfriends.png`），无按钮可跳过，到不了主菜单；单机/离线同样被挡（登录是启动门禁）。

### 5.3 实测 2（对照）：还原原版 `steam_api64.dll` + 正在运行的真 Steam → 登录成功、到主菜单

- 把 `steam_api64_valve_backup.dll` 拷回 `steam_api64.dll`、删 `steam_api64_orig.dll` / `steam_settings` / `SteamLAN_*`，启动同一副本：`Player.log` → `[MetaterSteam] Steam API initialized on attempt 1: steamId=76561199242182902, appId=4954910`（真 Steam 客户端身份，`familySharing=True`）→ `Steam web auth callback ... ticketBytes=234` → `Auth HTTP ... path=/auth result=Success http=200 bytes=386` → `Token validated: kind=session remainingSeconds=43199` → `Sign-in completed: ... role=Normal`。主菜单出现：提示条款弹窗（AI 通话与录制/你的数据，接受/拒绝并退出），背后「开始游戏 / 来电管理器 / 设置 / 退出」，左下角 `STEAM: 已连接  服务器: 已登录`（截图 `docs/rollout-scamwithfriends-real.png`）。
- 对照说明：差别只在 Steam 身份真假 —— 真票据能过官方 `/auth` 校验，gbe_fork 假票据被 `STEAM_REJECTED` 拒掉并触发防盗版画面。

### 5.4 结论

- **判型：S5（官方服务器权威在线）**（注：B1 补丁 + gbe 局域网**运行时可联机**，结论见 §5.6），静态侦察器的 `S6 64% / 仅离线` 是误判（与 Draw & Guess 同型：Unity + Mirror + Steamworks.NET 托管 DLL 不做接口判定，丢掉 Steam 信号）。联机方式：Steam 大厅（Steamworks.NET `SteamMatchmaking`）+ Mirror 传输 **MetaFizzySteamworks**（SteamNetworkingSockets P2P，可能走 Steam 中继；另有 Edgegap KCP、WebRTC ICE 中继 RPC），且**启动即需官方后端 `kolkata-auth.jataterworldwide.com` 用真 Steam web auth ticket 换会话**（所有权也在服务端判）。
- **可行性**：通用基座（proxy + gbe_fork 假身份）无法伪造 Valve 可验证的 web auth ticket → 登录 401 `STEAM_REJECTED` → 防盗版画面，改离线/局域网都不可行；不属「无解补丁」之外还能做的东西。**不新增 preset**（`presets/` 无改动、`presets/index.json` 不变；`steam-base-v1.zip` 等组件也无新增）。管理器对它的自动推荐（仅离线）会失败在防盗版画面，属静态判型边角（若以后改侦察器：托管 DLL 出现 `Steamworks.NET` + `MetaFizzySteamworks` / `SteamMatchmaking` / `SteamLobby` 时应保留 S1 候选并标注「可能服务端校验」）。
- **未做/未验证**：没尝试伪造或劫持 `kolkata-auth`（需要伪造 Valve 侧票据验证/会话 token，不可行且超出通用基座范围）；没试浏览器登录兜底（`BrowserSignIn`，要真 Steam 账号在官方网页登录）；没做同机双开（登录门禁过不去，到不了大厅）；没有测真 Steam 下的房主/加入/联机流程（正常在线游戏，非本流程范围）。

### 5.5 2027-01-02 补：KolkataApi 调用链追踪 + B1 客户端绕过门禁补丁（静态）

- **只读逆向结论**（详见 `docs/scamwithfriends-kolkataapi.md`）：登录门禁就是一个布尔值 `KolkataApi.CanStartGame`（所有入口都查 `BackendAuthenticationStatusSource.RequireGameSignIn()`），红屏/警报只看 `KolkataApi.ShowPiracyMarkers`；**联机传输不依赖官方后端**（Steam 大厅 `SteamCreateLobbyForServer`/`SteamJoinFriendsThroughOverlay` + Mirror `MetaFizzySteamworks` 的 SteamNetworkingSockets P2P，大厅码 = Steam lobby id，没有服务端发房间码）；**登录后真正依赖后端的是 AI**（`kolkata-ai.jataterworldwide.com`：`/auth/ai-token` → `/v1/limits` → `/v1/prompts` → `/v1/chat/completions`，云语音 ws `/v1/speech/dialogue`；失败走 `VictimCall.GetFallbackLine` 固定台词、不卡局），另有 Discord VIP/公告/云端语音/Feedback 等非核心功能。→ 结论：「绕过门禁」对能进游戏/能联机**有意义**，但恢复不了 AI 原版体验，属降级版 LAN；能否真 LAN 取决于 gbe_fork 对 Steam 大厅+P2P 的模拟（未验证）。全部端点/token 字段/状态机见 `docs/scamwithfriends-kolkataapi.md` §2–§5。
- **B1 补丁**（静态完成，产物 `D:\SteamLANTest\scam_b1\`，测试副本 `F:\SteamLANTest\scam_test\`，正版目录未动）：只改 `Assembly-CSharp.dll` 的 4 个方法体（`get_CanStartGame`→true、`get_ShowPiracyMarkers`→false、`get_BackendAuthStatus`→SignedIn、`ShouldShowPiracyWarning`→false），全程序集 13,673 个方法除这 4 个外 IL 一致；原版/补丁 sha256 `42C10993…7901` / `3FD4EF03…2B83`，`apply.ps1`/`revert.ps1` 可来回切换。**运行时验证尚未做**（等电脑空闲）；步骤见 `docs/scamwithfriends-kolkataapi.md` §7.4。

### 5.6 2027-01-02 补：运行时验证通过 → **可行（B1 补丁 + gbe 局域网）**，已写 preset

- **结论更新**：§5.4 的「不可行、不写 preset」作废。用 **B1 客户端门禁绕过补丁 + 通用 `steam-base-v1` 基座** 实测：
  - 启动不再红屏/响警报，进主菜单（`docs/scamwithfriends-b1-mainmenu.png`）；
  - 单机能建房→开局（`Day 1 started. Quota: $600 for 1 player(s)`）、来电振铃、NPC 入场；
  - **同机双开联机能通**：两个不同 gbe 身份（`gusiy/76561198327211618`、`PlayerB/76561199948937517`）→ 客机用大厅码（`通过房间号加入`，输入框留空走剪贴板）加入 →
    `Lobby entered successfully … members=2`、`Preparing Mirror client … transport=MetaFizzySteamworks`、`Steam P2P connection established`、
    房主 `Incoming Steam P2P connection / Accepted`；任意一方对准门板按住 E → 双方 `Day 1 started. Quota: $960 for 2 player(s)`；角色移动/NPC 同步（`docs/scamwithfriends-mp-*.png`）。
  - gbe_fork 的 `SteamMatchmaking.CreateLobby/JoinLobby/Get/SetLobbyData` 与 `SteamNetworkingSockets` P2P 在本作**可用**（回环直连，无 Valve 中继）。
  - 降级仍在：AI 对话/云语音走固定 fallback 台词（`/auth` 401 STEAM_REJECTED、`AI token renewal failed; retrying in 5 seconds`、「服务器未响应…VPN」提示是预期现象、不挡操作）。
- **落地**：`presets/scamwithfriends.json`（appid 4954910，`status: supported`，`method: S5`，`verified: 2027-01-02`，组件 `b1` + `lan`）已加进 `presets/index.json`；
  新组件 `scamwithfriends-b1-v1.zip`（1,263,741 B，sha256 `b4eed7cc…5939`，payload = B1 版 `Assembly-CSharp.dll`，备份 `Assembly-CSharp_orig.dll` 卸载还原）已传 `components-v1` 并同步 GitLab；
  `manager/build_components.py` 新增 `build_scam_b1` / `--only b1`。管理器 CLI 在全新副本 `F:\SteamLANTest\scam_cli` 上装/卸验证通过（哈希回原版）。
- 详细日志摘录、命令退出码、截图清单、操作步骤与未验证项见 `docs/scamwithfriends-kolkataapi.md` §9（未验证：两台真机跨网、接电话后 fallback 台词完整流程）。
