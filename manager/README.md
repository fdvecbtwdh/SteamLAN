# SteamLAN 管理器 v2.6（使用说明）

一个 **约 127.5 KB（130,560 B）的单文件 EXE**（v2.0 起为压缩加载壳 stub，薄客户端，免安装，.NET Framework 4.x 系统自带）：打开时扫本机 Steam 库 → 从 GitHub 拉兼容列表（`presets/`）、工具数据（`presets/tools.json`）与更新信息（`manager/latest.json`）→ 列出所有已装游戏并标出哪些受支持 → 勾选组件 / mod → 安装 / 卸载；窗口底部还会检测本机 **Radmin VPN**（已装/未装、运行中/未运行，可一键安装/运行）；启动时会异步检查管理器新版本、**查带 `upstream` 配置的组件（Defilade_zh）的上游最新版本**。组件本体：带 `upstream` 的组件（Defilade_zh）**优先直连上游 GitHub Release**（直连→gh-proxy 等镜像，10 分钟缓存；上游不可用/校验失败自动回退本仓库 `components-v1` zip，校验 size / sha256）；带 `nexus` 配置的 mod 优先从 Nexus Mods 下载（需 API Key；失败/超时自动回退 GitHub Release 附件）；Radmin VPN 安装包从官网下载（失败回退 GitHub 镜像）；新版本管理器 EXE 从 `manager/latest.json` 的 url/镜像下载；**都不内嵌**。标题栏金色 **「↻ 刷新」按钮 / F5** 一键重做所有网络/刷新流程（不重开软件）。

产物：`dist\SteamLAN-Manager-v2.6.exe`（脚本生成，不提交到 git）。
技术细节（presets schema、组件 manifest、怎么加新游戏、验证记录）见 [`docs/manager.md`](../docs/manager.md)；v1.0 旧版记录见 [`docs/installer.md`](../docs/installer.md)。

## 怎么用

1. 双击 `SteamLAN-Manager-v2.6.exe`（免安装）。
2. 左边是 Steam 库里的游戏：**已支持**（金色，如 Defilade）、**即将支持**（蓝色）、**未支持**（灰色，只是让你看到以后会扩）。
   扫不到 / 非 Steam 目录可以点左下的「选择目录…」；测试时可用环境变量 `STEAMLAN_GAME_DIR=<目录>` 指定（会作为「自定义目录」排在最前）。
   每次打开都会联网拉最新兼容列表；拉不到时右栏黄字会提示原因，离线可设 `STEAMLAN_PRESETS_BASE` 指向本地 `presets` 目录。
3. 选中游戏 → 右栏上方是核心**组件卡片**，下方是可折叠的 **`MOD（n）▾`** 区块（点标题行折叠/展开；折叠时只显示标题和数量）。每张卡片：复选框、名字、小字 `已安装/未安装 · v版本 · 大小 · 作者 · 需要 前置`、一句说明、右侧「详情」按钮（已装时还有「卸载」）。「详情」弹窗可看状态/版本/大小/作者/依赖/来源链接 + 可滚动完整说明（有「打开来源页」）。点卡片（非按钮处）= 勾选/取消。
   - `联机补丁（SteamLAN）`：SteamLAN 代理 `steam_api64.dll` + gbe_fork `steam_api64_orig.dll` + `steam_settings\`（昵称 / 机器 SteamID / 语言）+ 自动备份原版 `steam_api64.dll` → `steam_api64_valve_backup.dll` + 卸载入口。
   - `完整汉化 + 字体加粗（Defilade_zh v0.5.4）`：`hid.dll` + `defilade_zh\`；**v2.2 起优先直连上游 GitHub Release**（自动跟随上游最新版；卡片元信息显示 `上游 v0.5.4`，详情有「下载：上游优先…」行），上游访问不了/资产不对/校验失败自动**回退仓库 `components-v1` zip**，日志/状态写 `来源：上游 Minidoracat/Defilade_zh v0.5.4（直连/镜像）` 或 `上游不可用（…）→ 回退仓库组件`。
   - MOD 区（Defilade，6 个 mod；**都依赖 DefiladeSE**，勾选任意一个会自动勾上/先装 DefiladeSE，黄字提示 `需要前置：DefiladeSE（已自动勾选）`；取消 DefiladeSE 会连带取消它们）：
     - `DefiladeSE — Script Extender`（v1.3.2，F9 Mod 菜单 / Mod 加载器 / **全部 mod 的前置**）：替换 `libsentry.windows.release.x86_64.dll`（44,544 B；原版备份 `libsentry_orig.dll`），装 `mods\DefiladeSE\` + 示例 mod；
     - `Defilade Cheat & Sandbox Menu`（v1.2.5，F10 作弊/沙盒面板）：仅单人/沙盒/私人合作主持人生效，在线/LAN 多人自动禁用；新增 `i18n.gd`（EN/简中/韩/TR）；
     - `Low Tide — Zombie Evacuation Mode`（v0.60.0，退潮：僵尸撤离模式 Beta）：主菜单「退潮」进入，登船登陆搜救平民并撤回船上；单人可玩，双人合作测试中（两台需同一版）；需 DefiladeSE ≥ 1.3.2；
     - `Mayo Defense Pack — HESCO, TOW, HMG & AA Defences`（v0.16.5）：DEFENCES 标签新增 HESCO 哨塔（F7）、TOW 塔、HMG 巢、AA 炮/C-RAM、战壕顶棚；Nexus 原包根 `hesco_guard_tower/` 会自动落到 `mods\hesco_guard_tower\`；
     - `Urban Warfare — Mega City Generator`（v1.8.0）：城市地图生成器（混合街区 / Autumn V2 / 单人与 RTS 大厅 Beta）；
     - `Smooth Camera Rotation`（v1.3.3，平滑相机旋转）：Q/E 旋转、Shift+中键倾斜、Left Alt+Q/E 90° 转向、F7 Freecam、F9 设置。
   - **v1.4 Nexus 优先（6 个 mod 都适用）**：先尝试从 Nexus Mods 下载（`设置` 里填 API Key，或环境变量 `NEXUS_API_KEY`；Nexus 取下载链接仅 Premium 账号可用）；没有 Key、超时（默认 10 秒）、失败、包校验不过都会自动回退 GitHub `components-v1`，日志/状态行会写 `来源：Nexus mod X，file Y` 或 `Nexus 失败（原因）→ 回退 GitHub 仓库…`。Nexus 原包无 manifest：按预设 `nexus.expect`（remap 前原始路径）校验，`nexus.remap` 按 zip 内相对路径精确映射（如 Mayo 的 54 个 `hesco_guard_tower/*` → `mods/hesco_guard_tower/*`，CheatMenu 根 `README.md` → `mods/defilade_cheat_menu/README.md`）。
4. 点「安装所选（N）」→ 下载（带进度）→ 校验 → 先装前置（依赖按拓扑序）→ 安装 → `✓ 安装完成：… · Steam 切离线模式 → 启动游戏 → 多人游戏。`
   - **更新（v2.1，v2.2 目标版本优先用上游）**：已装组件版本（`SteamLAN_<id>.json` 的 `version`）比目标版本旧时，卡片状态变金色 `可更新 v0.5.3 → v0.5.4`（带 `upstream` 的组件目标=上游最新版，元信息 `上游 v0.5.4`）、自动勾选、按钮变「更新所选（n）」；点击 = 先按旧 manifest 卸载/还原 → 再装新版（zh 先试上游、失败回退仓库；lan/mod 同前；版本按数字点分比较 `0.5.10 > 0.5.9`）。
   已安装的卡片有「卸载」（只卸该组件，lan 还原原版 `steam_api64.dll`、DefiladeSE 还原原版 `libsentry…dll`）；**前置还被别的组件依赖时不能单独卸**（红字提示先卸依赖它的）；「全部卸载」需点两次确认（第一次变红「确认全部卸载」），按依赖逆序卸载。
5. 装好后直接运行游戏目录里的游戏 exe：`多人游戏` → 一人「创建房间」，同局域网（或 Radmin VPN / ZeroTier）的其他人列表里看到后加入。防火墙首次弹窗请点允许。**所有人 Steam 切离线模式**。
6. **Radmin VPN（状态条在窗口底部）**：启动时自动检测本机是否已装 + 是否运行：`未安装` / `已装 · 未运行 · 2.1.2（2.1.4952.2）` / `已装 · 运行中 · 2.1.2（2.1.4952.2）`（+ 安装位置 / 服务 / 网卡）。
   - 未装时点「安装 Radmin VPN…」→ 在对话框里确认安装位置（默认 `C:\Program Files\Radmin VPN`，可改，「浏览…」选文件夹）→「开始静默安装」：从官网下载（带进度，失败自动回退 GitHub 镜像）→ 校验 size + sha256 → 弹 **UAC** 管理员确认（Radmin VPN Setup，发布者 Famatech；装到 Program Files、装服务/驱动需要管理员）→ 静默安装（Inno Setup `/VERYSILENT /DIR=…`）→ 自动重新检测，状态变「已安装」。
   - 想自己点安装向导：对话框里点「手动安装…」——同样下载后打开官方安装包（交互式向导）；下载失败会打开官方下载页 https://www.radmin-vpn.com/ 。装完回管理器点「↻ 刷新」（或 F5）即可看到「已安装」。
   - **已装未运行**：状态条上有金色「运行」按钮 → 启动 `C:\Program Files (x86)\Radmin VPN\RvRvpnGui.exe`（按注册表安装位置找）→ 自动刷新为 `运行中` + 绿字 `✓ Radmin VPN 已启动（运行中）`；找不到程序/启动失败给红字中文提示。
   - 安装/启动失败会给中文原因（下载失败 / sha256 不符 / UAC 被取消 / 安装器退出码 + 日志路径 / 找不到主程序）。

7. **GitLab 第一备选源（v2.5）+ GitHub 加速镜像（v1.6）**：直连 GitHub 失败/超时的尝试顺序为 **直连 → GitLab → 上次成功的镜像 → `gh-proxy.com` 等前缀镜像 → jsDelivr 等 raw CDN**。GitLab 候选由 `mirrors.json` 的 `gitlab` 块（exe 内置同值）驱动：
   - 仓库 raw 文件（`raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main/<path>`、`github.com/.../raw/main/<path>`）→ `https://gitlab.com/steamlan/SteamLAN/-/raw/main/<path>`（含 `presets/`、`manager/latest.json`、`manager/mirrors.json`）；
   - Release 附件（`github.com/fdvecbtwdh/SteamLAN/releases/download/<tag>/<file>`）→ `https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/<tag>/<file>`（GitLab Generic Package Registry，匿名可下）。
   每个源短超时，失败/坏包换下一个，最终仍校验 `size` + `sha256`；界面/日志显示 `GitLab 直连`（CLI `[presets] mirror=GitLab 直连`、`[update] mirror=GitLab 直连`）。GitLab 仓库/资产用 `python tools\mirror_to_gitlab.py` 幂等同步。
   - **手动选择下载节点（v2.6）**：标题栏「设置」→「下载节点 / 下载源」列出 16 个选项：自动（推荐，默认行为）/ 关闭（只直连）/ GitHub 直连 / GitLab / `mirrors.json` 的每个前缀镜像（gh-proxy.com、gh-proxy.org、fastgit.cc、ghproxy.imciel.com、github.ednovas.xyz、tvv.tw、xsadwsd.kdns.fr、gh.gh-proxy.cn）/ 每个 raw CDN（jsDelivr cdn / fastly / gcore）/ 自定义前缀（输入框）。选中节点排第一，失败后自动回退（直连 → GitLab → 上次成功 → 其它前缀 → CDN）；raw CDN 只作用于仓库 raw 文件，release 资产自动跳过并走默认顺序。节点列表数据驱动（`mirrors.json` + 内置默认），改列表不用重发 EXE。设置写 `settings.json` 的 `download_node`（`auto|off|direct|gitlab|prefix:<url>|cdn:<url>|custom`），旧 `github_mirror` / `github_mirror_custom` 继续可读。截图 `docs/v2.6-settings-download-node.png`，详见 `docs/manager.md` §24。
8. **设置 + 自动更新（v1.4）**：标题栏「设置」→ Nexus Mods API Key（密码框不回显；保存在 `%APPDATA%\SteamLAN\settings.json`，环境变量 `NEXUS_API_KEY` 优先；可清除）。启动时自动检查 `manager/latest.json`：有新版时标题栏右上角出现 `发现新版本 vX.Y · 立即更新` → 点击下载+校验（size/sha256）→ 旧 EXE 改名 `.old`、写入新 EXE、自动重启；失败红字提示且当前版本不受影响。

8. **标题栏「↻ 刷新」/ F5（v2.2）**：一键重拉 presets（index + 各预设）+ `presets/tools.json`（不读缓存）、重扫本机 Steam 库、重查管理器更新 `manager/latest.json`、**强制重查上游最新版本（清掉/忽略 10 分钟 TTL 缓存）**、重查 Radmin VPN 状态；完成时状态行 `✓ 已刷新 · presets 更新于 HH:mm · 来源：…`（失败：`✗ 刷新失败：…（已保留旧数据）`）。保留你已勾选/取消勾选的组件，不重开软件。
9. **右侧组件 / MOD 列表滚动（v2.3；v2.4 文字裁剪修复）**：右侧内容区超过可视高度时垂直裁剪 + 滚轮/拖动滚动条滚动（鼠标在右栏即可，不要求焦点；左栏列表照旧），卡片勾选/详情/卸载/MOD 标题折叠的命中区域跟着滚动偏移；滚出可视区的卡片不画也点不到；MOD 折叠/切游戏/刷新/缩放后自动 clamp（折叠时滚动归零）。


窗口：`800×690` 逻辑像素（v1.1 800×540；v1.3 为右栏组件区 + 可折叠 MOD 区块 + 状态文字加高），PerMonitorV2 DPI 感知（125%/150% 下清晰）、暗色 + 金色强调、可拖动、Esc 关闭、Enter 安装、F5 刷新（等于点标题栏「↻ 刷新」）。

截图（v2.6）：`docs/v2.6-settings-download-node.png`（设置对话框：下载节点列表 2 列 8 行，选中 `gh-proxy.com` 金色高亮 + 底部说明「先试该前缀镜像；失败后自动回退 …」）。截图（v2.4）：`docs/v2.4-modlist-scroll.png`（顶部：卡片底+文字都被裁在可视区，状态行独立）、`docs/v2.4-modlist-bottom.png`（滚到底 Smooth Camera + 详情/卸载）、`docs/v2.4-modlist-toggled.png`、`docs/v2.4-modlist-collapsed.png`。旧 v2.3 截图：`docs/v2.3-modlist-scroll.png`（Defilade 2 核心卡 + MOD（6）展开：卡片不越界、右侧滚动条）、`docs/v2.3-modlist-bottom.png`（滚到底看到 Smooth Camera Rotation + 详情/卸载）、`docs/v2.3-modlist-toggled.png`（滚到底点 Smooth Camera 卡片勾选响应）、`docs/v2.3-modlist-collapsed.png`（MOD 折叠无滚动条）。
截图（v2.2）：`docs/v2.2-upstream-update.png`（Defilade 副本：zh 已装 0.5.3、上游 v0.5.4 → 卡片「可更新 v0.5.3 → v0.5.4 · 上游 v0.5.4」）、`docs/v2.2-upstream-updated.png`（一键更新完成：`已安装 · 上游 v0.5.4`）、`docs/v2.2-refresh.png`（改本地 preset/上游 tag 后按 F5：新「可更新 v0.5.3 → v0.5.6 · 上游 v0.5.6 · 仓库 v0.5.5」+ 状态行 `✓ 已刷新 · presets 更新于 19:08 · 来源：本地/自定义`）。
截图（v1.5）：`docs/ui-manager-v1.5.png`（标题栏多了 — / □ / × 三个窗口按钮）。v1.4 截图：`docs/ui-manager-v1.4.png`（主界面 + 设置按钮）、`docs/ui-manager-v1.4-details-cheatmenu.png`（详情含「下载：Nexus 优先 / 回退 GitHub」行）、`docs/ui-manager-v1.4-settings.png` / `-settings-key.png` / `-settings-saved.png`（Nexus API Key 对话框，输入只显示圆点）、`docs/ui-manager-v1.4-update-available.png`（发现新版本 v9.9 · 立即更新）、`docs/ui-manager-v1.4-updated.png`（自更新重启后 v9.9）、`docs/ui-manager-v1.4-update-failed.png`（更新失败保留旧版）；v1.3 截图：`docs/ui-manager-v1.3.png`（4 个卡片：核心组件 + MOD（2）▾ 展开）、`docs/ui-manager-v1.3-mods-collapsed.png`（MOD 折叠）、`docs/ui-manager-v1.3-details-cheatmenu.png` / `docs/ui-manager-v1.3-details-defiladese.png`（详情弹窗）、`docs/ui-manager-v1.3-dependency-hint.png`（自动勾前置提示）、`docs/ui-manager-v1.3-dependency-off.png`（取消前置连带取消依赖方）、`docs/ui-manager-v1.3-installed.png`（只勾 cheatmenu 自动装前置）、`docs/ui-manager-v1.3-uninstall-blocked.png`（卸载前置被拦截）、`docs/ui-manager-v1.3-radmin-notrunning.png` / `docs/ui-manager-v1.3-radmin-running.png`（Radmin 未运行→运行中）、`docs/ui-game-v1.3-defiladese-f9.png` / `docs/ui-game-v1.3-cheatmenu-f10.png`（游戏内 F9/F10 面板）；v1.2 Radmin 对话框图：`docs/ui-manager-v1.2-radmin-dialog.png`、`docs/ui-manager-v1.2-radmin-customdir.png`、`docs/ui-manager-v1.2-radmin-notinstalled.png`、`docs/ui-manager-v1.2-radmin-success.png`、`docs/ui-manager-v1.2-radmin-manual.png`。

## 命令行（测试 / 自动化）

```powershell
# 扫描（列预设 + 全部游戏）
.\dist\SteamLAN-Manager-v2.6.exe --scan

# 只装 lan / 只装 zh / 两个都装（--components 省略 = 预设里全部组件 + mod）
.\dist\SteamLAN-Manager-v2.6.exe --install --dir 'D:\...\Defilade' --components lan
.\dist\SteamLAN-Manager-v2.6.exe --install --dir 'D:\...\Defilade' --components zh
.\dist\SteamLAN-Manager-v2.6.exe --install --dir 'D:\...\Defilade' --components lan,zh

# mod（v1.3）：只写 cheatmenu 会自动带上前置 defiladese 并先装
.\dist\SteamLAN-Manager-v2.6.exe --install --dir 'D:\...\Defilade' --components cheatmenu
# 全装（4 个：lan,zh,defiladese,cheatmenu）
.\dist\SteamLAN-Manager-v2.6.exe --install --dir 'D:\...\Defilade' --components lan,zh,defiladese,cheatmenu

# 卸载（--components 省略 = 该目录已装的全部组件，按依赖逆序先卸 mod 再卸前置）
.\dist\SteamLAN-Manager-v2.6.exe --uninstall --dir 'D:\...\Defilade' --components lan
# 前置还被依赖方需要时不能单独卸：会报「不能卸载「DefiladeSE…」：「Defilade Cheat & Sandbox Menu…」还依赖它…」

# Radmin VPN：检测 / 只下载校验 / 下载+校验+静默安装（安装会弹 UAC）
.\dist\SteamLAN-Manager-v2.6.exe --radmin-status
.\dist\SteamLAN-Manager-v2.6.exe --radmin-download --out .\Radmin_VPN_2.1.4952.2.exe
.\dist\SteamLAN-Manager-v2.6.exe --radmin-install --dir 'C:\Program Files\Radmin VPN'

# 版本 / 检查管理器更新 / 按 latest.json 下载并校验更新 exe（验证用）
.\dist\SteamLAN-Manager-v2.6.exe --version
.\dist\SteamLAN-Manager-v2.6.exe --check-update
.\dist\SteamLAN-Manager-v2.6.exe --download-update --out .\SteamLAN-Manager-v2.6.exe

# 测试覆盖：STEAMLAN_GAME_DIR 指定目录（--dir 省略时用它；也用于 GUI）
$env:STEAMLAN_GAME_DIR = 'D:\SteamLANTest\defilade_inst'
.\dist\SteamLAN-Manager-v2.6.exe
```

`--silent` 是 `--install` 的别名；安装/卸载要求游戏进程没在跑，否则报错。`--radmin-*` 的输出前缀是 `[tools]` / `[radmin]`；`--check-update` 输出 `[update] …`；`--download-update`（v2.5，验证用）按 `latest.json` 走 `DownloadVerified` 下载/校验并输出 `[update-download] …`；`--version` 打印 `SteamLAN Manager v2.6`。`--radmin-status` 输出含 `installed= / running= / exe= / version= / build= / dir= / service= / adapter=`。

环境变量：

| 变量 | 作用 |
| --- | --- |
| `STEAMLAN_GAME_DIR` | 自定义游戏目录（最前、默认选中） |
| `STEAMLAN_PRESETS_BASE` | presets 的 base：本地目录（如 `<repo>\presets`）或 http(s) URL；设了就不走默认镜像（`presets/tools.json` 也用它） |
| `STEAMLAN_ASSETS_BASE` | 组件下载 base：保留文件名替换目录（本地目录或 URL） |
| `STEAMLAN_NICK` | 写进 `steam_settings\configs.user.ini` 的昵称（默认 Windows 用户名） |
| `STEAMLAN_PROXY` | 下载用的 HTTP 代理，如 `http://127.0.0.1:7890`（不设时用系统代理） |
| `NEXUS_API_KEY` | Nexus Mods API Key（优先于「设置」里保存的 `%APPDATA%\SteamLAN\settings.json`） |
| `STEAMLAN_NEXUS_API_BASE` / `STEAMLAN_NEXUS_TIMEOUT_MS` | 测试钩子：Nexus API base / 超时毫秒（默认 10000） |
| `STEAMLAN_UPDATE_BASE` | 更新信息 base：本地目录（`manager\latest.json` 或 `latest.json`）/ URL |
| `STEAMLAN_UPDATE_DISABLE` | `1` = 启动时不检查管理器更新 |\n| `STEAMLAN_UPDATE_ONLY_MIRROR` | 测试钩子（v2.5）：`1` = 自更新下载跳过 `url` 只用 `mirror_url` |\n| `STEAMLAN_MIRROR_NODE` | 测试钩子（v2.6）：覆盖设置里的下载节点（`auto` / `off` / `direct` / `gitlab` / `prefix:<url>` / `cdn:<url>` / `custom`），优先于 `STEAMLAN_MIRROR_MODE` 与 settings.json |
| `STEAMLAN_MIRROR_MODE` / `STEAMLAN_MIRROR_CUSTOM` | 旧镜像方式钩子（auto / off / custom）与前缀（v2.6 仍兼容） |\n| `STEAMLAN_GH_DIRECT_BLOCK` | 测试钩子：`1` = 模拟 GitHub 直连被墙（跳过直连，只走镜像） |\n| `STEAMLAN_GITLAB_RAW_BASE` / `STEAMLAN_GITLAB_PACKAGE_URL` | 测试钩子（v2.5）：覆盖 GitLab raw / Generic Package 地址（可指向不可用 host 验证旧兜底） |
| `STEAMLAN_UPSTREAM_OFFLINE` | 测试钩子（v2.2）：`1` = 强制上游版本查询/下载失败 → 验证自动回退仓库组件 |
| `STEAMLAN_UPSTREAM_BASE` | 测试钩子（v2.2）：假上游 base（本地目录或 URL），替换 `https://github.com`：`<base>/<repo>/releases.atom`、`<base>/<repo>/releases/download/<tag>/<asset>` |
| `STEAMLAN_UPSTREAM_TTL_MS` | 上游版本缓存 TTL 毫秒（默认 600000 = 10 分钟；刷新按钮/F5 忽略缓存强制重查） |
| `STEAMLAN_RADMIN_STATE` | 测试钩子：`notinstalled` = 强制按「未安装」显示/判断（在已装机器上看未装界面、测安装流程） |
| `STEAMLAN_RADMIN_OFFICIAL_URL` / `STEAMLAN_RADMIN_MIRROR_URL` | 测试钩子：覆盖官网 / 镜像下载地址（本地路径或 URL） |
| `STEAMLAN_RADMIN_NO_ELEVATE` | 测试钩子：`1` = 启动 Radmin 安装器不加 `runas`（自动化测试；正常使用别设） |

## 数据从哪来（薄客户端）

- 兼容列表：`https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main/presets/index.json` → `presets/<id>.json`
  （失败时按所选下载节点优先；默认自动顺序为 **GitLab** `https://gitlab.com/steamlan/SteamLAN/-/raw/main/` → `gh-proxy.com` 等前缀镜像 → `cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main` 等 raw CDN → `github.com/fdvecbtwdh/SteamLAN/raw/main`；v2.6 可在设置里手动选节点）。
- 工具数据：`presets/tools.json`（同一组镜像）→ `radmin-vpn` 的 `url`（官网 `download.radmin-vpn.com`）/ `mirror_url`（GitHub Release `radmin-vpn`）/ `size` / `sha256` / `version` / `build`。
- 组件 zip：**带 `upstream` 的组件（Defilade_zh，v2.2）先试上游 GitHub Release**（`releases.atom` 查最新 tag → `releases/download/<tag>/Defilade_zh-win64-<tag>.zip`，直连→gh-proxy 等镜像，10 分钟缓存；可选 `SHA256SUMS.txt` + `expect` 校验；按预设 `upstream` 的 `expect`/`remap`/`backup`/`uninstall` 安装，`SteamLAN_zh.json` 的 `source=upstream`）→ 失败/超时/校验不过回退预设里 `url` 指向的 GitHub Release 附件（`components-v1`，校验 `size` + `sha256`，用 zip 里的 `manifest.json` 安装/卸载，`source=github`）。
- 组件 zip（mod）：**先试 Nexus**（预设组件里的 `nexus`: game / mod_id / file_id 可选；Nexus API v1 `files.json` → 最新 MAIN 文件 → `download_link.json`；需 `NEXUS_API_KEY`，且 Nexus 取下载链接仅 Premium 账号可用）→ 失败/超时/校验不过回退预设里 `url` 指向的 GitHub Release 附件（当前 tag：`components-v1`，校验 `size` + `sha256`，用 zip 里的 `manifest.json` 安装/卸载；Nexus 上游原包按预设 `nexus` 的 `expect`/`remap`/`backup`/`uninstall` 安装）。
- 管理器更新：`manager/latest.json`（同一组镜像）→ `version` / `url` / `mirror_url`（v2.5 起为 GitLab Generic Package URL）/ `size` / `sha256` / `notes`。
- 加游戏 = 加 `presets/<id>.json` + 在 `presets/index.json` 登记 + 组件 zip 传 Release；**不用改 EXE、不用重发 EXE**（步骤见 `docs/manager.md` §6）。

## 卸载入口

- 管理器窗口里逐个「卸载」或「全部卸载」（点两次确认）；
- 游戏目录里的 `SteamLAN_卸载.cmd`（→ `SteamLAN_uninstall.ps1`，由 lan 组件装入）：还原原版 `steam_api64.dll` 并删掉 SteamLAN 文件（不含管理器本身）。

## 自己重新构建

```powershell
# 管理器 EXE（需要 .NET Framework 4.x csc：C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe）
python manager\build_manager.py
# → dist\SteamLAN-Manager-v2.6.exe
# 发版时把实际 size/sha256 填进 manager/latest.json（见 docs/manager.md §11.3）

# 组件 zip（可选：先编 proxy）
cmd /c src\proxy\build.cmd
python manager\build_components.py --update-presets
# → dist\defilade-lan-v1.zip、defilade-zh-v0.5.2.zip、defilade-defiladese-v1.3.0.zip、defilade-cheatmenu-v1.1.4.zip、components-info.json；自动回填 presets\defilade.json
#   默认取本机 gbe_fork / Defilade_zh / DefiladeSE / cheatmenu zip 路径，可 --gbe-dll / --zh-zip / --se-zip / --cheat-zip 覆盖
#   没有 proxy dll 时用 --only defiladese,cheatmenu 只打两个 mod zip
```

上游汉化同步（仓库兜底 zip）：`python tools\sync_defilade_zh.py`（默认取上游最新；`--tag v0.5.4`、`--dry-run`、`--no-upload`、`--force`；只改 name/version/url/size/sha256/details，保留 `upstream` 块）；CI `.github/workflows/sync-defilade-zh.yml` 每 2 小时自动跑并提交 preset，详见 `docs/zh-update.md`。管理器端已优先上游直连，仓库 zip 是兜底。

同步 GitLab 镜像（v2.5，幂等）：`python tools\mirror_to_gitlab.py --what all`（token 来自 env `GITLAB_TOKEN` 或 `D:\SteamLANTest\gitlab_token.txt`，不要提交；默认 `--tags components-v1,v2.6,v2.5,v2.4,v2.3` 可指定要传的 Release；`--what packages|git|all`、`--dry-run`）。GitLab 仓库 `https://gitlab.com/steamlan/SteamLAN`，资产 `https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/<tag>/<file>`。

上传组件资产：`gh release create components-v1 dist\defilade-lan-v1.zip dist\defilade-zh-v0.5.2.zip --latest=false`（已存在则 `gh release upload components-v1 <zip> --clobber`；v1.3 另传 `defilade-defiladese-v1.3.0.zip`、`defilade-cheatmenu-v1.1.4.zip`）。

`manager/` 里有什么：

| 文件 | 说明 |
| --- | --- |
| `ManagerGui.cs` | 管理器本体（C# 5，WinForms 自绘：扫描、拉 presets/tools/latest、上游 GitHub Release 客户端（releases.atom→api、镜像、10 分钟缓存、SHA256SUMS/expect、回退仓库）、Nexus 客户端（API Key/设置/回退）、下载节点选择（v2.6：settings download_node + 节点列表来自 mirrors.json）、下载/校验、manifest 安装/卸载、组件依赖/详情弹窗/可折叠 MOD 区块、Radmin VPN 检测/安装/运行、自动更新（下载/校验/自替换/重启）、标题栏「↻ 刷新」/ F5 全量刷新、CLI） |
| `app.manifest` | `PerMonitorV2` DPI 感知 + `asInvoker` |
| `assets/steamlan.ico` | 应用图标（amber 圆角方块 + SL） |
| `latest.json` | 管理器更新信息（version/url/mirror_url/size/sha256/notes；发版时更新） |\n| `mirrors.json` | 镜像 / 下载节点列表：v2.5 `gitlab` 块（raw_base + package_url，直连后第一备选源）+ v1.6 prefix_mirrors 前缀镜像 + raw_cdns 仓库 raw CDN 模板；v2.6 设置对话框的节点列表直接由它驱动（prefix_mirrors / raw_cdns / gitlab），内置默认与文件一致；改这个文件即可轮换镜像/节点 |
| `build_manager.py` | csc 编译 → `dist\SteamLAN-Manager-v2.6.exe` |
| `build_components.py` | 打 defilade / DefiladeSE / CheatMenu 组件 zip + 回填 `presets/defilade.json` |
| `README.md` | 本文件 |

`presets/`（仓库根）：`index.json` + `<id>.json`（含 `kind/author/page/details/requires/nexus/upstream` 等字段）+ `tools.json`（Radmin VPN 下载信息；GitHub 上管理器拉取的就是这里）。`installer/` 里是 v1.0 旧脚本（见 `installer/README.md`）。
