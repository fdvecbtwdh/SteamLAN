# 阶段 1 follow-up：本机已装游戏批量侦察 + 实测记录（2026-12-29）

> 接 `docs/universal-method.md` 阶段 1（PZ 试点见 [`docs/pilot-projectzomboid.md`](pilot-projectzomboid.md)）。
> 方法：`SteamLAN-Manager-v1.7.exe --analyse --dir <游戏目录> --json`（只读静态侦察，判型 S1–S7，见 `docs/manager.md` §15.1）；只对判成 S1/S2/S3/S6 的候选做实测。
> 实测规矩：正版目录不动；`F:\SteamLANTest\<id>_test\`（F: 游戏）/ `D:\SteamLANTest\<id>_test\`（D: 游戏）用 hardlink（同卷，大文件零额外空间）+ 拷贝小文件建轻量副本；基座 `steam-base-v1.zip` 解压到该游戏的 `steam_api64.dll` 所在目录（`target_dir`）；测完删副本。

## 1. 静态侦察结果（本机已装游戏）

（表格见下，含引擎 / 判型 / 置信度 / 关键证据；`*` 表示用最终版侦察器重扫过的。）

| 游戏 | AppID | 引擎 | 判型 | 置信 | 关键证据 |
| --- | --- | --- | --- | --- | --- |
| Project Zomboid | 108600 | Java | **S6** | 72% | steam_api64 + RakNet64 + ZNetNoSteam64；`-nosteam`；Steam 服务器列表（S3 候选） |
| Deep Rock Galactic | 548430 | Unreal Engine | **S1** | 66% | `FSD-Win64-Shipping.exe` 含 SteamMatchMaking009 / SteamNetworking006 / SteamNetworkingSockets；steam_api64 在 `Steamv151/Win64` |
| Euro Truck Simulator 2 | 227300 | Native | **S1** | 66% | `bin/win_x64/eurotrucks2.exe` 含 SteamMatchMaking009 / SteamNetworkingSockets；目录里已有破解/代理 DLL（Juij_Steam.dll/version.dll/winmm.dll，侦察器跳过） |
| Barotrauma | 602960 | Native (.NET/MonoGame) | **S6** | 64% | Facepunch.Steamworks + Lidgren（自有传输）；steam_api64 在根目录 |
| Cosmoteer | 799600 | Native (.NET) | **S1** | 86% | Steam 接口全 + P2P/IP 标记；steam_api64 在 `Bin` |
| Hearts of Iron IV | 394360 | Native | **S1** | 66% | hoi4.exe 含 SteamMatchMaking / SteamNetworking 接口版本名 |
| ASTRONEER | 361420 | Unreal Engine | **S1** | 66% | `Astro-Win64-Shipping.exe` 含 SteamMatchMaking/Networking 接口名；steam_api64 在 `Engine/.../Steamv151/Win64` |
| Don't Starve Together | 322330 | Unknown (Klei) | **S1** | 66% | bin64/steam_api64.dll + Matchmaking/Networking(legacy)；实测见 §2 |
| Buckshot Roulette | 2835570 | Unknown | S3 | 42% | 仅 steam_api64（所有权/初始化），未见联机接口或网络库；商店无多人标签 |
| Draw & Guess | 1483870 | Unity | S6 | 64% | Mirror + Telepathy + Steam（托管 DLL 不判接口）；实测登录官方服务器 → 实为 S5 |
| Worst Class Ever | 5175310 | Unity | S6 | 64% | Mirror + Telepathy + Steam；商店带 *LAN PvP* 标签 |
| Ready Or Not | 1099200? | Unreal Engine | **S4** | 82% | EOSSDK + Steam |
| Subnautica 2 | — | Unreal Engine | **S4** | 82% | EOSSDK + Steam |
| Big Walk | 1478500 | Unity（IL2CPP） | **S4** | 82% | EOSSDK + Steam（已有 EOS-Reimagined 组件） |
| Destroyer: The U-Boat Hunter | 1272010 | Unity（IL2CPP） | **S4** | 82% | EOSSDK + Steam |

（其余已装单机 / 服务器权威在线游戏：见 §3「全量扫描结果」。）

## 2. 逐游戏实测记录

### 2.1 Project Zomboid（S6，已完全验证 → `presets/pz.json`，`verified: 2026-12-29`）

见 [`docs/pilot-projectzomboid.md`](pilot-projectzomboid.md)：基座离线进主菜单；专用服务器（Host，`GameServer -nosteam`）+ 客户端直连 IP（`-Dzomboid.steam=0`、`-Dargs.server.connect=127.0.0.1:16261`）登录成功并进入选出生点；卸载还原。截图 `docs/pz-main-menu.png`、`docs/pz-multiplayer-connect.png`。

### 2.2 Deep Rock Galactic（S1，离线启动验证 → `presets/drg.json`，联机未测）

- 静态：`Unreal Engine / S1 66%`；`steam_api64.dll` 位于 `Engine/Binaries/ThirdParty/Steamworks/Steamv151/Win64`（原版 265,504 B）。
- 轻量副本 `F:\SteamLANTest\drg_test\`（hardlink 3.9 GB + 拷贝 0 MB）；基座按 `target_dir` 装进 `Engine/.../Steamv151/Win64`（管理器 `--install --game drg --components lan` 验证：装了 `steam_api64.dll` 470,528 B / `steam_api64_orig.dll` 11,235,240 B / `steam_settings/steam_appid.txt=548430`，备份原版 265,504 B；`--uninstall` 还原到原版 sha256 `CA1FA9A7…`）。
- 运行 `FSD.exe`：proxy 加载 `resolved=1282/1282`，`SteamAPI_Init` 走 gbe_fork；无 Steam 报错；依次进入赛季新闻（"按任意键继续" → 新闻 → 继续）→ 新手教程（可进入游戏世界，太空站/任务终端都正常）→ 跳过教程到太空站枢纽（`docs/drg-offline-hub.png`）。屏幕坐标点击/按键注入对该窗口有效（UE 窗口能收到真实鼠标/键盘事件）。
- **未验证**：多人大厅 Host / 加入（需要开第二份副本 + 走任务终端多级菜单，时间不够，未做）；`presets/drg.json` 的 `verified` 留空、`notes` 标明 experimental。

### 2.3 Don't Starve Together（S1 66%，离线卡在 Klei 登录 → 未支持）

- 静态：bin64 下 `dontstarve_steam_x64.exe` 导入 `SteamAPI_Init` 等 14 个旧版 Valve 导出；`SteamMatchMaking009`/`SteamNetworking006`（S1 66%；Klei 账号 + 服务器）。
- **发现并修复了一个通用基座 bug**：代理最初只导出新版 Valve 的 1064 个导出，缺 `SteamAPI_Init` 等 97 个旧导出（DST 启动弹「无法定位程序输入点 SteamAPI_Init」）。把 gbe_fork 的 1282 个导出并进 `src/exports/steam_api64_exports.txt` 重建代理后（proxy 427,008 → 470,528 B，`steam-base-v1.zip` 重新上传，sha256 见 `docs/manager.md` §15.2），DST 正常过 `SteamAPI_Init`。
- 实测（`F:\SteamLANTest\dst_test`，基座在 `bin64`）：proxy `resolved=1282/1282`，游戏启动到 Klei 登录框：「Logging in... / Play Offline / Cancel」。日志 `[Steam] Got Auth Session Ticket` → `[200] Account Failed (3): "E_INVALID_TICKET"`（gbe 的假 ticket 过不了 Klei 账号校验）。
- **未验证/受限**：本机对 DST 窗口（Klei/SDL OpenGL）的合成鼠标（mouse_event/SendInput/PostMessage）点击「Play Offline」不生效（WinForms 对照测试证明注入本身可用），无法点到「Play Offline」进入主菜单；因此未验证离线菜单/联机。结论：**基座可装（离线身份 OK），但 DST 需要 Klei 账号登录，点 Play Offline 后是否可离线/联机未验证；不写 preset**。

### 2.4 Barotrauma（S6 64%，离线启动验证）

- 静态：`Native`（.NET/MonoGame）；Facepunch.Steamworks + Lidgren；`S6 64%`；`steam_api64.dll` 在根目录（原版 319,584 B）。
- 实测（`F:\SteamLANTest\baro_test`，hardlink 1.27 GB + 拷贝 161 MB）：基座装根目录；`Barotrauma.exe` 启动 → proxy `resolved=1282/1282`，到「按任意键继续」启动画面（`F:\SteamLANTest\shots\Barotrauma.png`），窗口正常、无 Steam 报错。
- 未验证：主菜单 → 多人 Host / 直连 IP（Barotrauma 有 DedicatedServer.exe + 游戏内直连 IP，属于后续可测项）。未写 preset（等联机实测）。

### 2.5 Buckshot Roulette（静态 S3 42%，离线启动验证）

- 静态：只找到 `steam_api64.dll`（301,928 B，在 `Buckshot Roulette_windows/`），没有联机接口/网络库字符串，商店无多人标签 → S3 42%（"可能单机/未发现联机接口"）。
- 实测（`D:\SteamLANTest\buckshot_test`，hardlink 1.27 GB）：基座装 `Buckshot Roulette_windows`；游戏正常到主菜单（圣诞节活动界面「打开礼物」，`F:\SteamLANTest\shots\Buckshot_Roulette.png`）→ 基座离线可用；**商店/游戏有在线多人（Steam）但静态未识别到接口**，需动态侦察；不写 preset。

### 2.6 Draw & Guess（静态 S6 64% → 实测定性 S5）

- 静态：Unity + Mirror + Telepathy + Steam（`S6 64%`）；`beta/Draw&Guess_Data/Plugins/x86_64/steam_api64.dll`（另 legacy 一份）。
- 实测（`D:\SteamLANTest\drawguess_test`，hardlink 964 MB）：基座装 beta 插件目录；游戏到主界面，**显示「正在连接服务器并登录.....」**（依赖官方/厂商服务器，`F:\SteamLANTest\shots\Draw_and_Guess.png`），功能按钮灰掉 → **S5（服务器权威在线）**，不在局域网改造范围；静态器对 Mirror+Steam 判 S6 是误判（托管 DLL 排除接口后丢失 Steam 信号），备注在案。

### 2.7 其他离线启动 / 待补

（见下方「补测结果」小节，按实际测试结果更新。）
