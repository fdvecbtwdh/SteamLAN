# SteamLAN

把 Steam 联机游戏的「大厅 + 联机服务」改造成**局域网 / 虚拟局域网（Radmin VPN、ZeroTier 等）**联机，做成覆盖安装式的 DLL 外挂（不碰游戏本体），面向 **Steam 家庭库（各人离线模式启动）** 场景：不能同时上线用 Steam 联机服务时，大家靠它互相看见房间、直连开打。

目前支持：**Defilade**（AppID 5246700）和 **Big Walk**（AppID 1478500，联机走 EOS 的那位）。

| 游戏 | AppID | 引擎 / Steam 接入 | 状态 |
| --- | --- | --- | --- |
| **Defilade** | 5246700 | Godot 4.7.1 自定义构建 + GodotSteam GDExtension（静态导入 `steam_api64.dll`） | 已可用：gbe_fork 局域网大厅/P2P + Defilade_zh 中文化（v2.2 起优先直连上游最新 release，失败回退仓库 zip） + DefiladeSE v1.3.2（F9 Mod 菜单，全部 mod 前置）+ 6 个 mod：Cheat & Sandbox Menu v1.2.5（F10）、Low Tide 僵尸撤离模式 v0.60.0、Mayo Defense Pack v0.16.5、Mega City Generator v1.8.0、Smooth Camera Rotation v1.3.3（均 Nexus 优先下载/失败回退 GitHub），SteamLAN 管理器 v2.2 安装 |
| **Big Walk** | 1478500 | Unity IL2CPP，联机走 Epic Online Services（EOSSDK 1.19 + Mirror/EpicTransport） | 已可用：EOS-Reimagined 分叉把 EOS 换成局域网 P2P（6 位 Join Code + 密码），gbe_fork 做 Steam 离线身份；管理器 presets 的 `bigwalk` |

## 下载 · SteamLAN 管理器（Windows，v2.7）

管理器是个**薄客户端**（v2.0 起为压缩加载壳 stub，v2.7 约 131.5 KB / 134,656 B，原 237 KB；C# WinForms 单文件 EXE，不内嵌任何游戏 payload）：

- **支持哪些游戏 / 每个游戏有哪些组件**：来自本仓库 [`presets/`](presets/)（`presets/index.json` → `presets/<id>.json`）。
- **组件本体**（联机补丁、汉化、mod 等 zip）：**带 `upstream` 配置的组件（Defilade_zh 汉化，v2.2）优先直连上游 GitHub Release**（自动跟随上游最新版；查版本用 `releases.atom`，直连失败走 gh-proxy 等镜像，10 分钟缓存；可选 SHA256SUMS + `expect` 校验）；上游访问不了 / 资产不对 / 校验失败自动**回退本仓库 `components-v1` 的组件 zip**（`size`/`sha256` 校验）。**带 `nexus` 配置的 mod（DefiladeSE、Cheat & Sandbox Menu）优先从 Nexus Mods 下载**（需要在「设置」里填 Nexus API Key，且 Nexus API 取下载链接仅 Premium 账号可用）；没有 Key / 超时 / 失败 / 校验不过自动回退 GitHub **Release 附件**（`components-v1` tag）。
- **右侧列表滚动（v2.3；v2.4 修复文字裁剪）**：核心组件 + MOD（6 个）统一为可滚动区（垂直裁剪、滚轮 / 滚动条拖动、细滚动条、卡片 详情/卸载 按钮随滚动显示隐藏），不会再压到底部状态行 / 按钮上；MOD 折叠后滚动归零。
- **「↻ 刷新」按钮 / F5（v2.2）**：标题栏金色按钮，一键重拉 presets + tools（不读缓存）、重扫本机 Steam 库、重查管理器更新 / 上游最新版本 / Radmin VPN 状态，状态行给反馈（`✓ 已刷新 · presets 更新于 HH:mm · 来源：…`）；保留已勾选组件。
- **Radmin VPN 安装包**：不内嵌，运行时从 Famatech 官网下载（失败回退 GitHub Release `radmin-vpn` 镜像）；下载信息在 [`presets/tools.json`](presets/tools.json)。
- **自动更新**：启动时读仓库 [`manager/latest.json`](manager/latest.json)，有新版本会提示 `发现新版本 vX.Y · 立即更新`，点一下下载校验后替换自身并重启。\n- **致谢 / 第三方许可（v2.7）**：设置对话框底部「致谢 / 第三方许可…」打开 `CreditsDialog`，离线内置列出引用的仓库、作者、许可证（GPL-3.0 / LGPL-3.0 / MIT / 未声明（按原样打包，作者要求可下架））与用途——SteamLAN、gbe_fork、EOS-Reimagined、Defilade_zh、DefiladeSE、Defilade Cheat & Sandbox Menu / Low Tide / Mayo Defense Pack / Mega City Generator / Smooth Camera Rotation、Radmin VPN、.NET Framework 4.x；底部按钮用浏览器打开仓库 `THIRD_PARTY_NOTICES.md` / `LICENSE` / `LICENSES/LGPL-3.0.txt`，条目里的链接也可点；截图 `docs/v2.7-credits.png`，详见 [`docs/manager.md`](docs/manager.md) §25。\n- **手动选择下载节点（v2.6）**：设置对话框里可手动选具体下载源——自动（默认）/ GitHub 直连 / GitLab / `mirrors.json` 里每个前缀镜像（gh-proxy.com、gh-proxy.org、fastgit.cc…）/ jsDelivr 各 CDN（cdn / fastly / gcore）/ 自定义前缀；选中的节点排第一，失败后自动回退（直连→GitLab→上次成功→其它前缀→CDN），raw CDN 只作用于仓库 raw 文件（release 资产自动跳过）。节点列表来自 `manager/mirrors.json`，改列表不用重发 EXE；设置存 `settings.json` 的 `download_node`（兼容旧 `github_mirror` 三态），测试钩子 `STEAMLAN_MIRROR_NODE`；截图 `docs/v2.6-settings-download-node.png`，详见 [`docs/manager.md`](docs/manager.md) §24。
- **国内网络 / GitLab 第一备选源（v2.5）+ 镜像兜底（v1.6）**：直连 GitHub 拉不下 presets、组件 zip、更新 exe 或 Radmin 镜像时，**先走 GitLab 镜像**（公开仓库 [`gitlab.com/steamlan/SteamLAN`](https://gitlab.com/steamlan/SteamLAN) 的 raw，以及 GitLab Generic Package Registry `projects/90940117/packages/generic/steamlan/<tag>/<file>` 上的 Release 附件），仍失败再按 [`manager/mirrors.json`](manager/mirrors.json) 里的 `gh-proxy.com` 等前缀镜像 + jsDelivr 等 raw CDN 重试；每个源都校验 size/sha256；标题栏「设置」里可切下载节点（v2.6：自动 / GitHub 直连 / GitLab / 各前缀镜像 / 各 CDN / 自定义前缀 / 只直连）。`tools/mirror_to_gitlab.py` 可幂等同步 GitHub → GitLab（仓库 + 资产）。

**未知游戏也能在软件里直接试（v1.9）**：左侧列表里没被支持的游戏也列出来（标「未支持」）→ 选中点「分析这个游戏」→ 弹窗给出引擎 / 联网库 / 判型（S1–S7）和**推荐方法** → 点「自动尝试（推荐）」或「手动尝试…」（仅离线 / 离线+局域网 / EOS 基座 / 自选组件 zip，可改落点与 AppID）→ 可直接对已安装目录安装（先自动备份、可一键「卸载 / 还原」）→ 成功后「保存为预设草稿」（`%APPDATA%\SteamLAN\presets`）。详见 [`docs/universal-method.md`](docs/universal-method.md) §10 与 [`docs/manager.md`](docs/manager.md) §16；CLI：`SteamLAN-Manager-v1.9.exe --try --dir <dir> --method recommended`。

用法：

1. 从 [Releases](https://github.com/fdvecbtwdh/SteamLAN/releases/latest) 下载 `SteamLAN-Manager-v2.7.exe`，双击（GitHub 直连不可达时管理器自身也可从 GitLab 镜像获取：`https://gitlab.com/steamlan/SteamLAN/-/raw/main/manager/latest.json` 与 `mirror_url`）。
2. 管理器每次打开都会：扫描本机 Steam 库（注册表 + `libraryfolders.vdf` + `appmanifest_*.acf`）→ 从 GitHub 拉取 presets（和 `presets/tools.json`、`manager/latest.json`）→ 列出所有已装游戏（`Defilade` 标「已支持」；其它灰显「未支持」）→ 检查管理器更新（有新版时标题栏右上角提示）。
3. 选中 `Defilade` → 右栏上方是**核心组件卡片**，下方是可折叠的 **`MOD（2）▾`** 区块（点标题行折叠/展开；折叠时只显示标题和数量）。每张卡片右侧有「详情」看完整信息（作者/版本/大小/依赖/来源链接/完整说明）→ 勾选 → 点「安装所选（N）」：
   - `联机补丁（SteamLAN）`：`steam_api64.dll`（我们的代理）+ `steam_api64_orig.dll`（gbe_fork）+ `steam_settings\`（昵称 / 机器 SteamID / 语言）+ 自动备份原版 `steam_api64.dll` → `steam_api64_valve_backup.dll` + 卸载入口；
   - `完整汉化 + 字体加粗（Defilade_zh v0.5.4）`：`hid.dll` + `defilade_zh\`（[Defilade_zh](https://github.com/Minidoracat/Defilade_zh)）；**v2.2 起优先直连上游最新 release 下载（直连/镜像），上游不可用或校验失败自动回退本仓库 `components-v1` 组件 zip**；卡片元信息显示 `上游 v0.5.4`，日志/状态写 `来源：上游 Minidoracat/Defilade_zh v0.5.4（直连/镜像）` 或 `上游不可用（…）→ 回退仓库组件`；
   - **组件可更新（v2.1，v2.2 用上游版本）**：已装组件版本（`SteamLAN_<id>.json` 的 `version`）比目标版本旧时，卡片状态显示金色「**可更新 v0.5.3 → v0.5.4**」并自动勾选，主按钮变「更新所选（n）」；点一下先卸载/还原旧版再装新版（lan / zh / mod 通用）。Defilade_zh 的优先上游 + 同步兜底机制见 [`docs/zh-update.md`](docs/zh-update.md)。
   - MOD 区（6 个 mod，均 **依赖 DefiladeSE**，勾选会自动勾上/先装 DefiladeSE；均 **优先从 Nexus Mods 下载**，没 Key/超时/失败/校验不过自动回退 GitHub `components-v1`，安装日志显示来源）：
     - `DefiladeSE — Script Extender`（v1.3.2，F9 Mod 菜单 / Mod 加载器 / **全部 mod 的前置**）：把 `libsentry.windows.release.x86_64.dll` 换成 DefiladeSE（原版备份 `libsentry_orig.dll`），装 `mods\DefiladeSE\` 与示例 mod；
     - `Defilade Cheat & Sandbox Menu`（v1.2.5，F10 作弊/沙盒面板）：仅单人/沙盒/私人合作主持人生效，PvP/在线/LAN 多人自动锁定；新增 `i18n.gd`（EN/简中/韩/TR）；
     - `Low Tide — Zombie Evacuation Mode`（v0.60.0，退潮：僵尸撤离模式 Beta）：主菜单「退潮」进入，登船登陆、搜救平民撤回船上；单人可玩，双人合作测试中（需同一版）；需 DefiladeSE ≥ 1.3.2；
     - `Mayo Defense Pack — HESCO, TOW, HMG & AA Defences`（v0.16.5）：DEFENCES 标签加 HESCO 哨塔（F7）、TOW 塔、HMG 巢、AA 炮/C-RAM、战壕顶棚；
     - `Urban Warfare — Mega City Generator`（v1.8.0）：城市地图生成器（混合街区 / Autumn V2 / 单人与 RTS 大厅 Beta）；
     - `Smooth Camera Rotation`（v1.3.3，平滑相机旋转）：Q/E 旋转、Shift+中键倾斜、Left Alt+Q/E 90° 转向、F7 Freecam、F9 设置。
4. 卸载：卡片右侧「卸载」（只卸那一个），或「全部卸载」（点两次确认）；lan 会还原原版 `steam_api64.dll`，DefiladeSE 会还原原版 `libsentry…dll`。**前置/依赖**：DefiladeSE 还装着 Cheat & Sandbox Menu 时不能单独卸（会提示先卸依赖它的）；「全部卸载」/一次卸多个按依赖逆序（先卸 mod 再卸前置）。游戏目录里也会放一份独立的 `SteamLAN_卸载.cmd`。
5. **玩的时候**：每个人把 Steam 切成**离线模式**后启动游戏 → 多人游戏 → 创建房间 / 在公开房间列表里看到彼此 → 加入 → 开战。**所有人要在同一个局域网里**（异地的用 Radmin VPN / ZeroTier 组虚拟局域网；Windows 防火墙要放行游戏）。
   - **Big Walk**：管理器里选中 `Big Walk`，装 `EOS 局域网联机补丁` + `Steam 离线身份补丁` 两个组件；主机「建立主机」拿到 **6 位房间代码**，其他人「加入游戏 → 通过代码加入」输代码 + 主机存档密码。详见 [`docs/bigwalk-eos.md`](docs/bigwalk-eos.md)。
6. **Radmin VPN（v1.2 新增，v1.3 加运行状态）**：窗口底部状态条启动时自动检测本机是否已装 + 是否运行（`未安装` / `已安装 · 未运行 · 2.1.2（2.1.4952.2）` / `已安装 · 运行中 · 2.1.2（2.1.4952.2）`）。未装时点「安装 Radmin VPN…」→ 在对话框里选安装位置（默认 `C:\Program Files\Radmin VPN`，可「浏览…」）→「开始静默安装」：管理器从官网下载（失败自动回退 GitHub 镜像）→ 校验 sha256/size → 弹 UAC 管理员确认（Radmin VPN Setup，发布者 Famatech）→ 静默安装到所选目录 → 自动重新检测。不想自动装就点对话框里的「手动安装…」：下载后打开官方安装向导，装完回管理器点「刷新」。**已装未运行**时状态条上有「运行」按钮 → 启动 `RvRvpnGui.exe` 并刷新为「运行中」。工具数据在 [`presets/tools.json`](presets/tools.json)，细节见 [`docs/manager.md`](docs/manager.md) §8。
7. **设置 + 自动更新（v1.4）**：标题栏右上角「设置」→ 填 Nexus Mods API Key（密码框不回显；存 `%APPDATA%\SteamLAN\settings.json`，环境变量 `NEXUS_API_KEY` 优先；有「清除已保存的 Key」）；设置里还有「致谢 / 第三方许可…」按钮（v2.7，见上）。管理器启动时自动检查 `manager/latest.json`：有新版时标题栏右上角出现 `发现新版本 vX.Y · 立即更新` → 点它下载+校验新 EXE → 旧 EXE 改名 `.old`、写入新版并自动重启（新进程启动时清理 `.old`）；下载/校验/写入失败会红字提示且当前版本不受影响。细节见 [`docs/manager.md`](docs/manager.md) §10、§11。

> 离线 / 测试：`STEAMLAN_PRESETS_BASE` 可指向本地 `presets` 目录（或镜像 URL），`STEAMLAN_ASSETS_BASE` 可覆盖组件下载地址，`STEAMLAN_GAME_DIR` 可指定自定义游戏目录（测试副本）；Nexus：`NEXUS_API_KEY` / `STEAMLAN_NEXUS_API_BASE` / `STEAMLAN_NEXUS_TIMEOUT_MS`；更新：`STEAMLAN_UPDATE_BASE` / `STEAMLAN_UPDATE_DISABLE=1`；上游（v2.2）：`STEAMLAN_UPSTREAM_OFFLINE=1`（强制上游失败→回退仓库）/ `STEAMLAN_UPSTREAM_BASE=<本地目录|URL>`（假上游）/ `STEAMLAN_UPSTREAM_TTL_MS`；GitLab 镜像测试钩子（v2.5）：`STEAMLAN_GITLAB_RAW_BASE` / `STEAMLAN_GITLAB_PACKAGE_URL`（默认值见 `manager/mirrors.json` 的 `gitlab` 块）；Radmin 测试钩子 `STEAMLAN_RADMIN_STATE=notinstalled` / `STEAMLAN_RADMIN_OFFICIAL_URL` / `STEAMLAN_RADMIN_MIRROR_URL` / `STEAMLAN_RADMIN_NO_ELEVATE=1`（见 `docs/manager.md` §2.1、§19、§23）；下载节点测试钩子（v2.6）：`STEAMLAN_MIRROR_NODE`（auto/off/direct/gitlab/prefix:<url>/cdn:<url>/custom，优先于旧 `STEAMLAN_MIRROR_MODE` 与设置），见 `docs/manager.md` §24。
> Defilade_zh（汉化）：管理器 v2.2 **优先直连上游 GitHub Release**（自动跟随最新版，失败回退 `components-v1` 仓库 zip）；`.github/workflows/sync-defilade-zh.yml` 每 2 小时同步仓库兜底 zip（`tools/sync_defilade_zh.py`，保留 `upstream` 块），见 [`docs/zh-update.md`](docs/zh-update.md)。
> v1.0 的「懒人包」（单文件 `.cmd`，内嵌 payload 的旧方案）仍在 Releases 里保留，已被管理器取代（记录见 `docs/installer.md`）。

## 文档

- [调研：Steam 联机改局域网的既有方案](docs/research.md)
- [Defilade 实现方案](docs/design-defilade.md)
- [Defilade 静态分析（本机取证）](docs/defilade-static-analysis.md)
- [Defilade 真实 Steam 调用序列（trace）](docs/defilade-api-trace.md)
- [gbe_fork 实测与崩溃修复](docs/gbe-fork-fix.md)
- [SteamLAN 管理器 v1.4（薄客户端）：presets schema、组件依赖/详情、可折叠 MOD 区块、Nexus 优先下载（回退 GitHub）、管理器自动更新、组件 manifest、如何加新游戏、Radmin VPN 安装/运行、验证记录](docs/manager.md) · [使用说明](manager/README.md)
- [Big Walk 局域网联机（EOS → LAN）：取证、EOS-Reimagined 分叉、安装与验证记录](docs/bigwalk-eos.md)
- [v1.0 旧版安装器记录（已取代）](docs/installer.md)

## 目录

```
docs/            调研、方案、分析、取证记录
presets/         GitHub 拉取的兼容列表（index.json + <id>.json；加新游戏改这里）+ tools.json（Radmin VPN 下载信息）
manager/         管理器源码（ManagerGui.cs / app.manifest / build_manager.py / build_components.py / README.md 使用说明）
installer/       v1.0 旧版安装器脚本（install.ps1 / uninstall.ps1 / stub.cmd 等；uninstall.ps1 仍随 lan 组件分发）
src/proxy/       steam_api64 代理源码（trace + hook + 修复；build.cmd = MSVC）
third_party/eos-reimagined/  EOS-Reimagined 分叉源码（Big Walk 用，GPL-3.0；FORK-NOTES.md 记改动）
bigwalk/         Big Walk 组件打包脚本（build_components.py）、steam_settings 资产、分叉 patch
games/defilade/  Defilade 专用笔记
games/bigwalk/   Big Walk 笔记
dist/            构建产物（.gitignore；脚本生成）
```

## 原理（一句话）

Defilade 用 GodotSteam 调 steam_api64：大厅（ISteamMatchmaking）+ SteamNetworkingSockets **P2P**（CreateListenSocketP2P / ConnectP2P，走 Steam 中继）。
我们把 `steam_api64.dll` 换成自家代理 → 转发给 gbe_fork（它用局域网广播实现大厅和 P2P 连接，不需要 Steam 在线）→ 顺带修掉 gbe_fork 的 `ConvertPingLocationToString` 栈溢出崩溃（`strncpy` 按 1024 补 0 写爆 GodotSteam 513 字节缓冲）。

## 原则 / 致谢

- 只替换/新增游戏目录里的 DLL；不修改 `Defilade.exe` / `Defilade.pck` / `libgodotsteam*.dll`，卸载可还原。
- 仅限已购买/家庭库共享的自用游戏、好友间联机使用；不用于绕过 DRM 或商业分发。
- 依赖 [gbe_fork](https://github.com/Detanup01/gbe_fork)（**LGPL-3.0**，以独立 DLL 动态加载方式随包分发，源码见上游）、[Defilade_zh](https://github.com/Minidoracat/Defilade_zh)（**MIT**，v0.5.4，含其 `hid.dll` 与 `defilade_zh/`）、[EOS-Reimagined](https://github.com/anishgoyal1108/EOS-Reimagined)（**GPL-3.0**，Big Walk 用的分叉源码在本仓库 `third_party/eos-reimagined/`）与 [DefiladeSE](https://github.com/P3LAYModding/DefiladeSE)（**MIT**，v1.3.2，作者 P3LAYModding）。
- 第三方 Defilade mod（Nexus Mods；**如作者要求可下架**，见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)）：**Defilade Cheat & Sandbox Menu** v1.2.5（mods/1，作者 DefiladeSE Team）、**Low Tide — Zombie Evacuation Mode (Beta)** v0.60.0（mods/338，作者 WEIK3）、**Mayo Defense Pack — HESCO, TOW, HMG & AA Defences** v0.16.5（mods/216，作者 Mayo）、**Urban Warfare — Mega City Generator** v1.8.0（mods/167）、**Smooth Camera Rotation** v1.3.3（mods/119）；按原样重打包为 `components-v1` 资产（`defilade-cheatmenu-v1.2.5.zip`、`defilade-lowtide-v0.60.0.zip`、`defilade-mayodefense-v0.16.5.zip`、`defilade-megacity-v1.8.0.zip`、`defilade-smoothcam-v1.3.3.zip`；旧版资产保留）。管理器可配置 Nexus API Key 优先从 Nexus Mods 下载（需要 Premium 才能通过 API 取下载链接），失败回退上述 GitHub 资产；DefiladeSE 对应 Nexus mod 3，CheatMenu mod 1。
- Radmin VPN（Radmin LAN）是 **Famatech Corp.** 的免费虚拟局域网工具（https://www.radmin-vpn.com/ ）；管理器只提供「检测 + 下载官方原版安装包并调用其安装器」的入口，安装包不随本仓库/管理器分发（GitHub Release `radmin-vpn` 里的镜像也是官方原包未修改，仅作官网下载失败时的回退）。

## 许可（License）

- 本仓库自己的代码（`src/`、`manager/`、`installer/`、`presets/` 等）：**[GPL-3.0](LICENSE)**（Copyright (c) 2026 fdvecbtwdh）。
- 随包分发的第三方组件：见 [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md)（gbe_fork = LGPL-3.0，全文在 [LICENSES/LGPL-3.0.txt](LICENSES/LGPL-3.0.txt)；Defilade_zh = MIT）。
