# SteamLAN 管理器（v2.4，薄客户端）

> 日期：2026-12-30（v2.4：**修复 v2.3 右侧列表裁剪不干净**——`.NET TextRenderer` 走 GDI，不遵守 `Graphics.SetClip`，卡片文字仍会漏到状态行上；改把右侧可滚动内容画到 `_rRightView` 大小的离屏 `Bitmap` 再 `DrawImageUnscaled` 贴回，背景 / 文字 / 对号全部被真正裁在可视区内；滚动条 / 命中 / 按钮可见性 / MOD 折叠逻辑不变；详见 §22、截图 `docs/v2.4-modlist-scroll.png`）。
> 日期：2026-12-30（v2.3：**修复右侧组件 / MOD 列表溢出**——核心组件 + MOD 标题头 + MOD 卡片统一为可滚动内容区（可视区裁剪、滚轮 + 细滚动条拖动、命中测试随滚动偏移、按钮随可视区显示/隐藏、MOD 折叠滚动归零）；卡片 详情/卸载 按钮数组扩到 16（Defilade 8 个组件都能点）；详见 §21、截图 `docs/v2.3-modlist-scroll.png`）。
> 日期：2026-12-30（v2.2：**Defilade_zh 优先上游直连下载（自动跟随上游最新版）→ 失败回退仓库 zip** + **标题栏显眼「↻ 刷新」按钮 / F5 全部重刷**；preset 组件级 `upstream` 块（GitHub Releases：releases.atom 查最新 tag，直连→镜像，10 分钟缓存；下载上游 release 资产，可选 SHA256SUMS + `expect` 校验；任何一步失败自动回退 preset 的 `url`）；卡片/详情/状态行显示「上游 vX」；无 `upstream` 的组件行为不变；详见 §19 与 `docs/zh-update.md`）。
> 日期：2026-12-29（v2.1：**组件可更新检测 + 一键更新**——已装组件的 `SteamLAN_<id>.json` 里 `version` 对比预设 `version`（数字点分比较，`0.5.10 > 0.5.9`）；预设更新时卡片显示金色「**可更新 v0.5.2 → v0.5.3**」并自动勾选、主按钮变「更新所选（n）」，点击先按旧 manifest 卸载/还原再装新版；Defilade_zh 0.5.2 → 0.5.3；仓库端 `tools/sync_defilade_zh.py` + `.github/workflows/sync-defilade-zh.yml` 每日跟进上游，见 §18 与 `docs/zh-update.md`）。
> 日期：2026-12-29（v2.0：压缩加载壳 stub 打包——118,272 B / 约 115.5 KB（v1.9 242,688 B），功能不变，图标/清单在 stub，详见 §17。v1.9：管理器「未知游戏」流程——选未支持游戏 → 分析 → 推荐方法 → 自动尝试/手动尝试 → 卸载还原/保存预设草稿；通用 EOS 基座 eos-base-v1.zip；CLI `--try`；详见 §16。v1.8：gbe_fork DLC 列表接入通用基座——preset `dlc`/`dlc_unlock_all` → `steam_settings/configs.app.ini [app::dlcs]`、模板 `${DLC}`/`${DLC_UNLOCK_ALL}`、`tools/fetch_dlc_list.py`、`presets/hoi4.json`；详见 §15.5。v1.7：静态侦察器 `--analyse` + 通用基座 `steam-base-v1.zip` + `${APPID}` 模板 + 预设 schema 扩展 + PZ 试点；详见 §15）。历史：v1.6 日期 2026-12-28，产物 `dist\SteamLAN-Manager-v1.6.exe`（170,496 字节，sha256 `7c331e2b…`；`dist/` 不进 git，用 `manager/build_manager.py` 重建；csc 编译非确定性，每次构建 sha256 不同）。
> 数据：`presets/`（从 GitHub 拉取：哪些游戏受支持、各有哪些组件、组件包的 URL + size + sha256、可选的 Nexus 下载配置；`presets/tools.json` 放非游戏工具/网络工具的下载信息，如 Radmin VPN）；组件本体 = Nexus（优先，需 API Key，见 §10）或 GitHub Release `components-v1` 的附件（回退）；Radmin VPN 安装包 = 官网下载（失败回退 GitHub Release `radmin-vpn` 镜像），**不内嵌**；管理器更新信息 = `manager/latest.json`（见 §11）。
> 取代 v1.0「懒人包 .cmd」和上一版内嵌 payload 的多游戏管理器（v1.0 记录见 `docs/installer.md`）。
> v1.1 → v1.2：底部 **Radmin VPN** 状态条（检测已装/未装 → 官网下载+镜像回退 → 静默 `/DIR` 安装 / 手动向导）。详见 §8。
> v1.2 → v1.3：Defilade 新增 **DefiladeSE**（前置）与 **Cheat & Sandbox Menu**（依赖 DefiladeSE）两个 mod：组件卡片下方新增**可折叠 MOD 区块**（`MOD（2）▾`）、组件 **详情** 弹窗（作者/版本/大小/依赖/来源页/完整说明）、`requires` 依赖（自动勾选/先装/卸载拦截、全部卸载按依赖逆序）。详见 §9。Radmin VPN 状态区分 **运行中 / 未运行**，已装未运行时多一个「运行」按钮。详见 §8。
> v1.4 → v1.5：标题栏在关闭 × 左边新增 **最小化「—」** 与 **最大化/还原「□/▣」** 两个按钮（FlatButton，hover/点击样式与其它按钮一致）；最小化 = WindowState = Minimized，点任务栏还原（ShowInTaskbar = true）；最大化 = **等比放大到工作区能放下的最大尺寸**（保持 800:690，布局与字体按 _s 同步重建 RebuildFonts()，窗口在工作区居中，再点按钮或双击标题栏还原；因为自绘布局是固定比例，不做拉伸变形）；双击标题栏（y < 74 逻辑像素、非按钮区域）切换最大化/还原（OnMouseDown e.Clicks>=2 + WM_NCLBUTTONDBLCLK/HTCAPTION）；Esc 关闭 / 拖动 / F5 / Enter 等原有行为不变。截图 docs/ui-manager-v1.5.png。
> v1.5 → v1.6：**GitHub 加速镜像兜底**。国内直连 GitHub 不通时，拉 presets / tools / latest.json、下载组件 zip、下载管理器更新 exe、Radmin 镜像都自动改走镜像：manager/mirrors.json（仓库里可随时更新，内置默认与文件一致）给出 **前缀式镜像**（https://gh-proxy.com/ 等：把原始 GitHub URL 整个接在前缀后，raw / release 下载都行）和 **raw CDN 模板**（jsDelivr / fastly / gcore，只用于仓库 raw 文件）；顺序 直连 → 上次成功的源 → 前缀镜像 → raw CDN，每个源短超时（文本 6s / 镜像连接 8s），失败/超时/明显错误页（大小或 sha256 不符）自动换下一个；同一会话优先用上次成功的源。设置里新增「GitHub 加速镜像：自动（默认）/ 关闭（只直连）/ 自定义前缀」，界面「来自 …」和安装日志 来源：gh-proxy.com 镜像 显示实际用的源。详见 §12。截图 docs/ui-manager-v1.6-settings.png。
> v1.3 → v1.4：**组件下载 Nexus 优先、失败/超时回退 GitHub 仓库**（可复用的 Nexus 客户端 + 标题栏「设置」里填 Nexus API Key，见 §10）；**管理器 EXE 自动更新**（启动时异步检查 `manager/latest.json`，标题栏右上角提示 `发现新版本 vX.Y · 立即更新`，下载校验后替换自身并重启，见 §11）。`--version` / `--check-update` CLI。
> 面向玩家的使用说明：[`manager/README.md`](../manager/README.md)。

## 1. 它是什么（薄客户端）

一个 **约 154 KB 的单文件 EXE**（C# WinForms，.NET Framework 4.x csc 编译，免装运行时），**不内嵌任何 payload**（Radmin VPN 安装包、组件 zip、新版本管理器 EXE 都是运行时下载）。每次启动：

1. **扫本机 Steam 库**：注册表 `Valve\Steam`（InstallPath / SteamPath）→ 各库 `steamapps\libraryfolders.vdf` → 各库 `appmanifest_*.acf`（appid / name / installdir）→ `<lib>\steamapps\common\<installdir>` 存在才算。`STEAMLAN_GAME_DIR` 额外作为一个「自定义目录」项排在最前（可以点窗口里的「选择目录…」手动加目录）。
2. **拉兼容列表（presets）**：`presets/index.json` → 逐个 `presets/<id>.json`。默认按顺序回退：
   1. `https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main`
   2. `https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main`
   3. `https://github.com/fdvecbtwdh/SteamLAN/raw/main`

   每个来源先试 `<base>/presets/index.json`，失败再试 `<base>/index.json`（兼容 base 直接指向 `presets/` 目录）。设了 `STEAMLAN_PRESETS_BASE`（本地目录或 URL）就只用它，不走镜像。
3. **匹配游戏**：Steam 库里的游戏按 `appid` 匹配预设；自定义目录/没有 appid 时按预设的 `game_exe` + `game_files` 都在目录里来匹配。`status: supported` 显示「已支持」，`planned` 显示「即将支持」（不可安装），其余显示「未支持」。
4. **组件卡片 + 可折叠 MOD 区块**（右栏）：受支持的游戏，右栏上方是游戏标题 + 核心组件卡片（联机补丁 / 汉化：复选框、名字、`已安装/未安装`、`v版本 · 大小 · 作者 · 需要前置` 小字元信息、一行简述、`详情` 按钮）；`kind: "mod"` 的第三方 mod 放在下方 **`MOD（2）▾`** 可折叠区块里（点标题行折叠/展开；折叠时只显示标题和数量；展开后卡片样式、勾选、`详情`/`卸载` 与组件卡片一致）。点 `详情` 弹窗看完整信息（状态/版本/大小/作者/依赖/下载来源/来源链接 + 可滚动的完整说明）。`installed_if` 里的路径都在 = 已安装。
5. **安装**（v2.2 起上游优先；v1.4 起 Nexus 优先）：组件若在预设里带 `upstream` 配置 → 先试**上游 GitHub Release**（releases.atom 查最新 tag → `releases/download/<tag>/<asset>`，直连→镜像 → 可选 `SHA256SUMS.txt` + `expect` 校验 → 按 `upstream` 的 install/uninstall 规则安装；`source="upstream"`）；上游任何一步失败 → `上游不可用（<原因>）→ 回退仓库组件…` 走原逻辑。组件若带 `nexus` 配置 → 先走 **Nexus**（`NEXUS_API_KEY` 或「设置」里保存的 API Key；查最新 MAIN 文件/指定 file_id → download_link → 下上游原包 zip → 按预设 `nexus` 规则校验/备份/安装）；没有 Key、超时（默认 10 秒）、API/下载失败、zip 校验不过 → 自动回退到组件现有的 GitHub 仓库 zip（URL 来自预设；`STEAMLAN_ASSETS_BASE` 可覆盖；校验 `size`/`sha256` → 解压 → 读 `manifest.json` → `backup`/`files`/`generate`）。无论来源，最后都把「本次安装的 manifest + `requires` + `source` + 各文件 sha256」写进游戏目录 `SteamLAN_<组件id>.json`，并更新 `SteamLAN_安装信息.txt`。带 `requires` 的组件会**自动带上并先装前置**。详见 §19、§10。
6. **卸载**：用游戏目录里保存的 `SteamLAN_<组件id>.json` 执行 `uninstall.restore` / `uninstall.remove`（删空的父目录），删掉该 manifest 并更新 `SteamLAN_安装信息.txt`（全部卸完就删掉它）。还在被别的组件 `requires` 的前置**不能单独卸载**（提示先卸依赖它的组件）；一次卸多个/「全部卸载」按依赖逆序（先卸依赖方）。
7. **Radmin VPN**（`presets/tools.json`）：检测本机是否已装 + 是否运行（`RvRvpnGui` 进程），底部状态条显示 `未安装` / `已安装 · 未运行 · 2.1.2（2.1.4952.2）` / `已安装 · 运行中 · 2.1.2（2.1.4952.2）`。未装时可点「安装 Radmin VPN…」→ 选安装位置 → 从官网下载（失败回退 GitHub 镜像）→ 校验 size+sha256 → Inno Setup `/VERYSILENT /DIR=…` 静默安装（`runas` 触发 UAC）→ 重新检测；也可在对话框里选「手动安装…」走官方交互向导。已装未运行时显示「运行」按钮 → 启动 `RvRvpnGui.exe` → 刷新为「运行中」。详见 §8。
8. **管理器自动更新**（v1.4）：启动时（异步、不卡界面）从 `manager/latest.json`（raw → jsDelivr → github.com raw；`STEAMLAN_UPDATE_BASE` 可覆盖）检查最新版本；比当前版本新时标题栏右上角出现 `发现新版本 vX.Y · 立即更新` 按钮 → 点击下载新 EXE（`url` → `mirror_url` 回退，校验 size/sha256）→ 旧 EXE 改名 `<exe>.old`、写入新 EXE、拉起新版本、退出当前进程；失败保留当前版本并在状态行红字提示。详见 §11。

没有任何 Defilade 专属逻辑写死在 C# 里：游戏/组件全部由 `presets/*.json` + 组件 zip 里的 `manifest.json` 描述（见 §3、§4、§6）。

其他：

- 不常驻、不写全局配置；只读写选中的游戏目录（以及 `%TEMP%\SteamLAN_<随机>` 临时目录，结束即删）。
- `Program.Main` 里把 `ServicePointManager.SecurityProtocol` 打开 TLS 1.2/1.1（.NET Framework 4.x 默认旧协议，连 GitHub 会报「未能为 SSL/TLS 安全通道建立信任关系」）。
- 控制台输出（CLI）强制 UTF-8（重定向/管道里中文不会变 `?`）。
- 界面：PerMonitorV2 DPI 感知（`manager/app.manifest`）、`Microsoft YaHei UI`、暗色卡片 + 金 `#E8B33A`、自绘圆角控件（`FormBorderStyle=None` 可拖动，Esc 关闭，Enter 触发「安装所选」，F5 重新扫描）。窗口 800×690 逻辑像素（v1.1 800×540；v1.2 为 Radmin 状态条加高到 600；v1.3 为右栏组件区 + MOD 区块 + 状态文字加高到 690；125% → 1000×862，150% → 1200×1035）。
- 截图（v1.4，125% DPI = 1000×862；对话框 700×588 / 设置 700×412；**主界面用正常扫描（不设 `STEAMLAN_GAME_DIR`）、选中 Steam 库里的 Defilade**）：
  - `docs/ui-manager-v1.4.png` —— v1.4 主界面：标题栏新增「设置」按钮；左侧游戏列表；右栏 Defilade（本机真实 Defilade 目录里已装 4 个组件，所以卡片显示 `已安装` + `详情`/`卸载`）；MOD（2）展开；底部 Radmin VPN `已安装 · 运行中`。
  - `docs/ui-manager-v1.4-details-cheatmenu.png` —— Cheat & Sandbox Menu 的详情弹窗（v1.4 多了 `下载` 行：`Nexus 优先（mod 1，失败回退 GitHub 仓库）`；`状态` 显示 `已安装 · D:\SteamLibrary\steamapps\common\Defilade`）。
  - `docs/ui-manager-v1.4-settings.png` —— 点标题栏「设置」：Nexus Mods API Key 对话框（说明 Nexus 优先/回退规则与 Premium 限制；当前未设置；密码框）。`-settings-key.png`：输入 Key 时只显示圆点（不回显明文）；`-settings-saved.png`：保存后提示 `当前：已保存 API Key（长度 16，不回显）`。
  - `docs/ui-manager-v1.4-update-available.png` —— 用本地更新源（假版本 v9.9）启动：标题栏右上角出现金色 `发现新版本 v9.9 · 立即更新`；同时能看到 Big Walk 两张卡片完整显示（v1.4 修了无 MOD 的游戏卡片高度，恢复 100px+，长描述不再被切）。
  - `docs/ui-manager-v1.4-updated.png` —— 点「立即更新」后：旧进程退出、替换 EXE 并拉起新版，标题栏副标题变成 `v9.9`；`--version` → `SteamLAN Manager v9.9`；`.old` 已在新进程启动时清理。
  - `docs/ui-manager-v1.4-update-failed.png` —— 更新下载地址不可用（本地假源）：状态行红字 `✗ 更新失败：下载更新失败：主地址：本地找不到组件文件：C:\no_such_dir_update\missing.exe（当前版本不受影响）`，按钮变 `重试更新 v9.9`；当前 EXE 哈希不变、无 `.old` 残留。
  - v1.3 截图仍保留：`docs/ui-manager-v1.3.png`（展开）、`-mods-collapsed.png`（折叠）、`-details-cheatmenu.png`、`-details-defiladese.png`（详情）、`-dependency-hint.png`/`-dependency-off.png`（依赖联动）、`-installed.png`（只勾 cheatmenu 自动装前置）、`-uninstall-blocked.png`（卸载前置被拦截）、`-radmin-notrunning.png`/`-radmin-running.png`（Radmin 运行按钮）、`docs/ui-game-v1.3-defiladese-f9.png` / `docs/ui-game-v1.3-cheatmenu-f10.png`（游戏内 F9/F10 面板）。
  - v1.3 旧图说明（保留）：
  - `docs/ui-manager-v1.3-mods-collapsed.png` —— 点 `MOD（2）` 标题行后**折叠**：只显示 `MOD（2）▸`，下面不列 mod 卡片。
  - `docs/ui-manager-v1.3-details-cheatmenu.png` —— 点 Cheat & Sandbox Menu 的「详情」：状态/版本/大小/作者/依赖（`需要前置：DefiladeSE`）/来源（Nexus Mods 链接）+ 可滚动完整说明 +「打开来源页」/「关闭」。
  - `docs/ui-manager-v1.3-details-defiladese.png` —— 点 DefiladeSE 的「详情」（作者 P3LAY（P3LAYModding）、版本 v1.3.0、83 KB、依赖「无（独立组件）」、来源 GitHub P3LAYModding/DefiladeSE）。
  - `docs/ui-manager-v1.3-dependency-hint.png` —— 取消 DefiladeSE 后再勾 Cheat & Sandbox Menu：自动把前置 DefiladeSE 勾上，底部黄字提示 `「Defilade Cheat & Sandbox Menu」需要前置：DefiladeSE（已自动勾选）。`
  - `docs/ui-manager-v1.3-dependency-off.png` —— 取消勾选 DefiladeSE 时联动取消依赖它的 Cheat & Sandbox Menu（黄字提示）。
  - `docs/ui-manager-v1.3-installed.png` —— 测试副本（`STEAMLAN_GAME_DIR=D:\SteamLANTest\defilade_mods`，所以左侧第一项是「自定义目录」）里**只勾 Cheat & Sandbox Menu** 点「安装所选（2）」：自动带上 DefiladeSE 并先装；两张 mod 卡片变 `已安装` +「卸载」；绿字 `✓ 安装完成：DefiladeSE…、Defilade Cheat & Sandbox Menu…`。
  - `docs/ui-manager-v1.3-uninstall-blocked.png` —— 在测试副本里点 DefiladeSE 的「卸载」：被拦截，红字 `✗ 卸载失败：不能卸载「DefiladeSE …」：「Defilade Cheat & Sandbox Menu …」还依赖它，请先卸载依赖它的组件。`
  - `docs/ui-manager-v1.3-radmin-notrunning.png` —— 本机关掉 Radmin VPN 客户端后：`Radmin VPN 已安装 · 未运行 · 2.1.2（2.1.4952.2）` + 金色「运行」按钮 +「刷新」。
  - `docs/ui-manager-v1.3-radmin-running.png` —— 点「运行」后：进程 `RvRvpnGui` 启动，状态变 `已安装 · 运行中 · 2.1.2（2.1.4952.2）`（绿）+ `✓ Radmin VPN 已启动（运行中）`，「运行」按钮隐藏。
  - `docs/ui-game-v1.3-defiladese-f9.png` / `docs/ui-game-v1.3-cheatmenu-f10.png` —— 管理器装完 DefiladeSE + CheatMenu 的测试副本启动游戏：F9 打开 DefiladeSE v1.3.0 Mod 菜单（列出已加载的 2 个 mod），F10 打开 Cheat & Sandbox Menu v1.1.4 面板。
  - v1.2 的 Radmin 安装对话框截图仍然有效（对话框未改）：`docs/ui-manager-v1.2-radmin-dialog.png`（选安装位置）、`docs/ui-manager-v1.2-radmin-customdir.png`、`docs/ui-manager-v1.2-radmin-notinstalled.png`、`docs/ui-manager-v1.2-radmin-success.png`、`docs/ui-manager-v1.2-radmin-manual.png`；v1.1 旧图：`docs/ui-manager.png`、`docs/ui-manager-installed.png`、`docs/ui-manager-confirm.png`、`docs/ui-manager-nopresets.png`。

## 2. 环境变量与命令行

### 2.1 环境变量

| 变量 | 作用 |
| --- | --- |
| `STEAMLAN_GAME_DIR` | 把该目录作为「自定义目录」排在最前并默认选中（GUI）；CLI 里 `--dir` 省略时也用它。适合测试副本/非 Steam 目录。 |
| `STEAMLAN_PRESETS_BASE` | presets 的 base：本地目录（如 `<repo>\presets` 或含 `presets\` 的目录）或 http(s) URL（含 `/presets/` 的仓库根或直接指向 presets 目录都行）。设了就不走默认镜像。 |
| `STEAMLAN_ASSETS_BASE` | 组件下载的 base：保留组件 URL 的文件名，替换目录部分（本地目录或 URL）。离线/测试用。 |
| `STEAMLAN_NICK` | 写进生成配置文件（`${NICK}`/`${ACCOUNT_NAME}`）的昵称；默认 Windows 用户名。 |
| `STEAMLAN_PROXY` | 下载用的 HTTP 代理，如 `http://127.0.0.1:7890`（不设时 .NET 用系统代理 / IE 代理设置）。 |
| `NEXUS_API_KEY` | Nexus Mods API Key（v1.4）；设了优先于 `%APPDATA%\SteamLAN\settings.json` 里保存的 Key（「设置」对话框里填）。 |
| `STEAMLAN_NEXUS_API_BASE` / `STEAMLAN_NEXUS_TIMEOUT_MS` | **测试钩子**：覆盖 Nexus API base（默认 `https://api.nexusmods.com/v1`）/ 超时毫秒（默认 10000，下限 200）。 |
| `STEAMLAN_UPDATE_BASE` | 更新信息 base：本地目录（含 `manager\latest.json` 或 `latest.json`）或 http(s) URL；设了就不走默认镜像。 |
| `STEAMLAN_UPDATE_DISABLE` | `1` = 启动时不检查管理器更新（测试/离线用）。 |
| `STEAMLAN_UPSTREAM_OFFLINE` | **测试钩子**（v2.2）：`1` = 强制上游版本查询与下载失败 → 验证自动回退 `preset.url` 仓库组件。 |
| `STEAMLAN_UPSTREAM_BASE` | **测试钩子**（v2.2）：替换 `https://github.com` 作为上游 base（本地目录或 http(s) URL）：`<base>/<repo>/releases.atom`、`<base>/<repo>/releases/download/<tag>/<asset>`（`sums` 同目录）。设了它不吃上游缓存。 |
| `STEAMLAN_UPSTREAM_TTL_MS` | 上游最新版本缓存 TTL 毫秒（默认 600000 = 10 分钟；`0` = 每次不用缓存）。 |
| `STEAMLAN_RADMIN_STATE` | **测试钩子**：`notinstalled` 时检测一律返回未安装（用来在已装机器上看「未安装」界面 / 测安装流程）。 |
| `STEAMLAN_RADMIN_OFFICIAL_URL` / `STEAMLAN_RADMIN_MIRROR_URL` | **测试钩子**：覆盖 `presets/tools.json` 里的官方 / 镜像下载地址（本地路径或 URL；可用来模拟官网失败→镜像回退、校验失败）。 |
| `STEAMLAN_RADMIN_NO_ELEVATE` | **测试钩子**：`1` 时启动 Radmin 安装器不加 `runas`（不弹 UAC，自动化测试用；正常使用不要设）。 |

### 2.2 命令行（脚本/测试用）

```
SteamLAN-Manager-v1.4.exe                                                   # 不给参数 = GUI
SteamLAN-Manager-v1.4.exe --scan                                            # 列预设 + 全部游戏（--list-games 同义）
SteamLAN-Manager-v1.4.exe --install   [--dir <gameDir>] [--game <presetId>] [--components a,b] [--nick N]
SteamLAN-Manager-v1.4.exe --uninstall [--dir <gameDir>] [--components a,b]
SteamLAN-Manager-v1.4.exe --radmin-status                                  # 检测本机 Radmin VPN（含 running / exe）
SteamLAN-Manager-v1.4.exe --radmin-download [--out <file>]                 # 只下载+校验安装包（不安装）
SteamLAN-Manager-v1.4.exe --radmin-install  [--dir <installDir>]           # 下载+校验+静默安装（会弹 UAC）
SteamLAN-Manager-v1.4.exe --version                                         # 打印 SteamLAN Manager v1.4
SteamLAN-Manager-v1.4.exe --check-update                                    # 查 manager/latest.json 并打印是否有新版
（--silent 是 --install 的别名）
```

- 退出码：0 成功；1 失败（`[install] ERROR: …` / `[uninstall] ERROR: …` / `[radmin] ERROR: …` / `[update] ERROR: …`）。
- `--radmin-*` 输出行前缀：`[tools]` / `[radmin]`（详见 §8.5）；`--check-update` 输出 `[update] source=… current=… latest=… newer=0|1`（有新版时再打印 url/size/sha256/notes）与 `[update] OK`，失败 `[update] ERROR: …` rc=1。
- `--install` 的下载来源日志（v1.4）：`Nexus 优先：mod 3…` / `Nexus：mod 3 · file 222 v1.3.0 · xxx.zip` / `已安装：…（来源：Nexus mod 3，file 222）`；回退时 `Nexus 未配置 API Key → 使用 GitHub 仓库：…` 或 `Nexus 失败（<原因>）→ 回退 GitHub 仓库…`，最后 `已安装：…（来源：GitHub 仓库）`。
- v2.2 带 `upstream` 的组件日志：`下载：…（上游优先：Minidoracat/Defilade_zh v0.5.4…）` / `校验（上游 v0.5.4）：SHA256SUMS 校验通过` / `来源：上游 Minidoracat/Defilade_zh v0.5.4（直连） · 已安装：…`（镜像时 `（镜像 gh-proxy.com）`）；失败回退：`上游不可用（<原因>）→ 回退仓库组件…`，随后走原 GitHub 仓库日志，`SteamLAN_<id>.json` 的 `source` 为 `upstream` 或 `github`。
- `--dir` 省略：`--install` 用 `STEAMLAN_GAME_DIR`，否则自动挑扫描结果里第一个 supported 游戏；`--uninstall` 用 `STEAMLAN_GAME_DIR`（都没有就报错）。
- `--components` 省略：`--install` = 预设里的全部组件（核心组件 + mod）；`--uninstall` = 目录里所有 `SteamLAN_*.json` 对应的组件 id。
- `--components cheatmenu`（只写依赖方）：自动带上前置 `defiladese`（未装时先装它，输出 `组件「…」需要前置「…」，已自动加入安装。`）；`--uninstall --components defiladese` 在 `cheatmenu` 还装着时直接报错；一次卸多个/全部卸载按依赖逆序（先卸依赖方）。详见 §9.3。
- `--game <presetId>`：强制用某个预设（不按目录/AppID 推断）。
- 输出行前缀：`[presets]` / `[preset]` / `[scan]` / `[install]` / `[uninstall]`。
- 安装/卸载要求游戏进程没在跑（按游戏 exe 名查进程），否则报错。

## 3. presets（`presets/`，GitHub 拉取）

### 3.1 `presets/index.json`

```json
{
  "schema": 1,
  "updated": "2026-12-28",
  "presets": ["defilade"]
}
```

`presets` 数组每项可以是字符串 `"<id>"`（→ `<id>.json`），也可以是对象 `{"id": "defilade", "file": "defilade.json"}`。

当前列出 `defilade` 和 `bigwalk`（Big Walk，AppID 1478500，见 `presets/bigwalk.json` 与 `docs/bigwalk-eos.md`）。

### 3.2 `presets/<id>.json`

字段（`schema: 1`）：

| 字段 | 说明 |
| --- | --- |
| `id` | 预设 id（小写、唯一；CLI `--game` / 文件名用） |
| `name` | 显示名 |
| `appid` | Steam AppID（字符串；用于和 `appmanifest` 匹配） |
| `status` | `supported`（可安装；缺省值）或 `planned`（占位「即将支持」，不可安装） |
| `game_exe` | 游戏主 exe 文件名；自定义目录/无 appid 时靠它 + `game_files` 认游戏 |
| `game_files` | 除 `game_exe` 外必须存在的文件（数组，可空） |
| `version` | 适配的游戏版本说明（只展示/记录） |
| `summary` | 一句话介绍（右栏显示） |
| `components` | 组件数组（顺序 = 卡片顺序） |

`components[]`：

| 字段 | 说明 |
| --- | --- |
| `id` | 组件 id（唯一；CLI `--components` 用；必须和组件 zip 里 `manifest.id` 一致） |
| `name` | 显示名 |
| `description` | 卡片上的一句话说明（列表里 1 行；完整说明放 `details`） |
| `version` | 组件版本（展示，如 `1`、`0.5.2`、`1.3.0`） |
| `url` | 组件 zip 的下载地址（完整 URL，GitHub Release 附件；设了 `STEAMLAN_ASSETS_BASE` 时替换成 `<base>/<文件名>`） |
| `size` | zip 字节数（>0 时显示 MB/KB 并在下载后校验，不符拒绝安装） |
| `sha256` | zip 的 sha256 hex（非空时下载后校验，不一致拒绝安装） |
| `installed_if` | 相对游戏目录的路径数组（文件或目录）；全部存在 = 已安装（不读 manifest；旧安装器/手工装的也能认出来） |
| `kind` | **v1.3 可选**：`"mod"` = 第三方 mod（显示在右栏下方可折叠的 `MOD（n）` 区块里）；省略/`"component"` = 核心组件卡片（显示在游戏标题下面） |
| `author` | **v1.3 可选**：作者（卡片小字元信息 `v版本 · 大小 · 作者` + 详情弹窗） |
| `page` | **v1.3 可选**：来源页面 URL（详情弹窗显示 +「打开来源页」按钮） |
| `details` | **v1.3 可选**：完整说明（多行文本；详情弹窗里可滚动/复制；为空时退回 `description`） |
| `requires` | **v1.3 可选**：前置组件 id 数组（如 `["defiladese"]`）；规则见 §3.4 |
| `nexus` | **v1.4 可选**：Nexus 优先下载配置（`game` / `mod_id` / 可选 `file_id` / `expect` / `remap` / `backup` / `uninstall`）；规则见 §10.2 |

当前文件 `presets/defilade.json`（即 GitHub 上的 `main` 版本，`details` 在文档里省略为 `…`，完整内容见文件）：

```json
{
  "schema": 1,
  "id": "defilade",
  "name": "Defilade",
  "appid": "5246700",
  "status": "supported",
  "game_exe": "Defilade.exe",
  "game_files": ["Defilade.pck"],
  "version": "v0.1.277",
  "summary": "Godot 4 + GodotSteam。用 gbe_fork 把 Steam 大厅 / P2P 改成局域网直连，附简中补丁。",
  "components": [
    {
      "id": "lan",
      "name": "联机补丁（SteamLAN）",
      "description": "gbe_fork 局域网大厅 / P2P；自动备份原版 DLL。",
      "version": "1",
      "author": "SteamLAN",
      "page": "https://github.com/fdvecbtwdh/SteamLAN",
      "details": "…",
      "url": "https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/defilade-lan-v1.zip",
      "size": 3730702,
      "sha256": "9fa31b8b91aed6ad70e33f66048632bfb83bc528c1b4bf3fe98c0eea5ada1da5",
      "installed_if": ["steam_api64_orig.dll", "steam_settings/steam_appid.txt"]
    },
    {
      "id": "zh",
      "name": "完整汉化 + 字体加粗（Defilade_zh v0.5.2）",
      "description": "界面完整汉化 + 思源黑体加粗。",
      "version": "0.5.2",
      "author": "Minidoracat",
      "page": "https://github.com/Minidoracat/Defilade_zh",
      "details": "…",
      "url": "https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/defilade-zh-v0.5.2.zip",
      "size": 23933236,
      "sha256": "2a5a9cf90bc34fa50f971df38d853eff2e80307d252c59e4c44daf7642972cf0",
      "installed_if": ["hid.dll", "defilade_zh/VERSION"]
    },
    {
      "id": "defiladese",
      "kind": "mod",
      "name": "DefiladeSE — Script Extender（F9 Mod 菜单 / Mod 加载器）",
      "description": "F9 Mod 菜单 / 加载器；其他 mod 的前置。",
      "version": "1.3.0",
      "author": "P3LAY（P3LAYModding）",
      "page": "https://github.com/P3LAYModding/DefiladeSE",
      "details": "…",
      "url": "https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/defilade-defiladese-v1.3.0.zip",
      "size": 85170,
      "sha256": "3735b10d77a6f9aa0a869912e3ff55e6236d3e70e2a1aa28f06eb7851eb6ca80",
      "requires": [],
      "installed_if": ["libsentry_orig.dll", "mods/DefiladeSE/core/DefiladeSE.gd"]
    },
    {
      "id": "cheatmenu",
      "kind": "mod",
      "name": "Defilade Cheat & Sandbox Menu（F10 作弊 / 沙盒面板）",
      "description": "F10 作弊 / 沙盒面板（仅单人）；需要前置 DefiladeSE。",
      "version": "1.1.4",
      "author": "P3LAY",
      "page": "https://www.nexusmods.com/defilade/mods/1",
      "details": "…",
      "url": "https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/defilade-cheatmenu-v1.1.4.zip",
      "size": 45595,
      "sha256": "fc3bf62fa20a46372fc1650caf8619081b9e490ce3ebdeafcb6868b45e83bdfa",
      "requires": ["defiladese"],
      "installed_if": ["mods/defilade_cheat_menu/main.gd", "mods/defilade_cheat_menu/mod.json"]
    }
  ]
}
```

### 3.3 拉取失败时的表现

- GUI：右栏黄字 `没有加载到兼容列表（presets）。<错误> 点「重新扫描」重试；离线时可设 STEAMLAN_PRESETS_BASE 指向本地 presets 目录（或 http 镜像）。`，状态行红字 `✗ 读取兼容列表失败（详见右栏提示）。`，「安装所选」禁用；左列照常列出本机游戏（全部「未支持」）。见 `docs/ui-manager-nopresets.png`（`STEAMLAN_PRESETS_BASE=C:\no_such_dir`）。
- CLI `--scan`：打印 `[presets] ERROR: 本地找不到文件：C:\no_such_dir\presets\index.json`，照常列游戏，rc=0。
- CLI `--install`：`[install] ERROR: 读取兼容列表失败：本地找不到文件：…`，rc=1，不碰游戏目录。

### 3.4 组件依赖（`requires`，v1.3）

`requires: ["<组件id>", …]` 声明前置（可多个；规则数据驱动，C# 里没有写死组件名）：

- **勾选联动（GUI 卡片）**：勾上一个未满足依赖的组件（前置未安装且未勾选）→ 自动把前置（递归）也勾上，底部状态行黄字 `「<组件名>」需要前置：<前置简称>（已自动勾选）。`；前置在预设里不存在 → 拒绝勾选并红字说明。取消勾选一个被别的已勾组件依赖的前置 → 连带取消依赖它的组件，黄字 `取消「<前置>」也取消了依赖它的：<依赖方>。`
- **安装顺序**：`Core.ResolveInstallOrder` 做拓扑排序（前置先装）；`--components cheatmenu` 这种只写依赖方的调用会自动补上未安装的前置（`[install] 组件「…」需要前置「…」，已自动加入安装。`）；前置已安装则只装依赖方。依赖环 / 预设里找不到前置 → 报错不装。
- **卸载**：
  - 单个组件卸载时，如果还有已安装的组件 `requires` 它 → **阻止**：`不能卸载「<前置>」：「<依赖方>」还依赖它，请先卸载依赖它的组件。`（GUI 卡片「卸载」→ 状态行红字；CLI rc=1）。
  - 一次卸多个（`--uninstall --components cheatmenu,defiladese`）或「全部卸载」→ 允许，并按**依赖逆序**卸载（先卸依赖方，再卸前置）。
  - 判断用安装时写进 `SteamLAN_<id>.json` 的 `requires`（来自预设；CLI 卸载不需要重新拉 presets），所以卸载后仍能拦截/排序。`/` 的定义只依赖 `presets/*.json`，新增依赖不用改 EXE。
- **`kind: "mod"` 分区的依赖**：mod 与核心组件可以互相 `requires`（当前 cheatmenu → defiladese；lan/zh 独立）；折叠 MOD 区块不影响已勾选状态与安装流程（勾选数、依赖自动勾、安装顺序照旧）。

## 4. 组件包（zip）与 `manifest.json`

组件 zip 就两层：根下 `manifest.json` + payload 文件。

```
<component>.zip
├── manifest.json
└── …（files[].from 引用的文件，路径为 zip 内相对路径）
```

`manifest.json` 字段（`schema: 1`，目前不校验 schema 值）：

| 字段 | 说明 |
| --- | --- |
| `id` | 组件 id；必须等于预设里该组件的 `id`（不一致拒绝安装） |
| `name` / `version` / `game` | 记录信息（`game` = 预设 id） |
| `requires` | v1.3：前置组件 id 数组（安装时以**预设**里的 `requires` 为准写入 `SteamLAN_<id>.json`，卸载拦截/排序读它） |
| `source` | v1.4：安装来源 `github`（我们的 zip + manifest）或 `nexus`（上游原包，按预设 `nexus` 规则生成 manifest；v1.4 起写入 `SteamLAN_<id>.json`） |
| `files` | `[{"from": "<zip 内路径>", "to": "<游戏目录相对路径>"}]`：覆盖拷贝；zip 里缺 `from` 报「组件包缺少文件」 |
| `generate` | `[{"to": "<相对路径>", "template": "<文本>"}]`：写文本文件（UTF-8 无 BOM）。模板替换 `${NICK}`、`${ACCOUNT_NAME}`（都 = 昵称）和 `${STEAMID}`（机器 SteamID，见下） |
| `backup` | `[{"file": "<游戏目录相对路径>", "to": "<备份相对路径>"}]`：安装时若 `to` 不存在、`file` 存在、且 `file` 的 sha256 ≠ zip 里同名 `from` 文件的 sha256 → 复制 `file` → `to`（`to` 已存在则不覆盖：重复安装不会毁掉原始备份） |
| `uninstall.restore` | `[{"from": "<备份相对路径>", "to": "<还原目标>"}]`：`from` 存在 → 拷回 `to` 并删备份；否则若 `to` 存在且其 sha256 == 安装时记录的 sha → 删掉（并提示可在 Steam 里验证文件完整性）；否则不动 |
| `uninstall.remove` | 相对路径数组：文件删除；目录递归删除（重试 5 次） |

（manifest 里的 `installed_if` 字段不参与判断——「是否已安装」只看预设里的 `installed_if`。）

### 4.1 安装时写到游戏目录的东西

- 组件文件：`files[].to`、`generate[].to`。
- `SteamLAN_<组件id>.json`：zip 里的 manifest（Nexus 来源时由 `nexus` 规则生成）+ `source` + `requires`（来自预设）+ `installed_files`（`{相对路径: sha256}`，本次写入的全部文件），以后卸载就靠它。
- `SteamLAN_安装信息.txt`（`[SteamLAN]` 段，UTF-8 无 BOM）：

  ```
  [SteamLAN]
  version=1.1
  installed=2026-12-28 04:12:36
  game=defilade
  game_exe=Defilade.exe
  nick=gusiy
  account_steamid=76561198327211618
  components=lan,zh
  ```

  `components` 只列 `installed_if` 全部成立的组件。全部组件卸载后这个文件和所有 `SteamLAN_*.json` 都不存在了。

### 4.2 机器 SteamID

`76561197960265728 + x`，其中 `x = FNV-1a-32(lower(COMPUTERNAME + "|steamlan")) % 2^31`，若 `x < 2^24` 则 `x += 2^24`（本机：`76561198327211618`）。同一台机器固定、不同机器不同（不经 Steam 服务器）。

### 4.3 其他行为

- **运行中检查**：安装前按 `game_exe` 去扩展名的进程名查进程；卸载前读 `SteamLAN_安装信息.txt` 的 `game_exe` 同样查。有进程 → `Defilade 正在运行，请先关闭游戏再安装。`（卸载同理）。
- **校验顺序**：先下载 → 校验 size → 校验 sha256 → 解压（`Core.ExtractZipSafe`：逐条校验 zip entry 路径，`..`/绝对路径/盘符直接拒绝，防 zip-slip）→ 读 manifest → 校验 `manifest.id` → 校验所有 `from`/`to`/`backup`/`restore`/`remove` 相对路径（`Core.SafePath`：解析后必须落在对应目录内，否则 `组件路径越界（拒绝访问）：<路径>`）与 `from` 文件存在 → 才写游戏目录。
- **临时目录**：`%TEMP%\SteamLAN_<10位随机>`，`finally` 里删（重试）。
- **不回滚**：一次装多个组件时，如果第 2 个失败，第 1 个已装好的不回滚（修好后重跑即可；已装组件重复安装是幂等的）。

## 5. 组件资产（GitHub Release `components-v1`）

| Release | 资产 | 大小（字节） | sha256 | 对应 |
| --- | --- | --- | --- | --- |
| `components-v1` | `defilade-lan-v1.zip` | 3,730,702 | `9fa31b8b91aed6ad70e33f66048632bfb83bc528c1b4bf3fe98c0eea5ada1da5` | defilade / `lan` |
| `components-v1` | `defilade-zh-v0.5.2.zip` | 23,933,236 | `2a5a9cf90bc34fa50f971df38d853eff2e80307d252c59e4c44daf7642972cf0` | defilade / `zh` |
| `components-v1` | `defilade-defiladese-v1.3.0.zip` | 85,170 | `3735b10d77a6f9aa0a869912e3ff55e6236d3e70e2a1aa28f06eb7851eb6ca80` | defilade / `defiladese`（旧版保留） |
| `components-v1` | `defilade-cheatmenu-v1.1.4.zip` | 45,595 | `fc3bf62fa20a46372fc1650caf8619081b9e490ce3ebdeafcb6868b45e83bdfa` | defilade / `cheatmenu`（旧版保留） |
| `components-v1` | `defilade-defiladese-v1.3.2.zip` | 90,763 | `312838f6f687e25f0005d7f59451d5150aa02aa234b683b27e446274e69824fb` | defilade / `defiladese`（当前，v2.2 数据更新） |
| `components-v1` | `defilade-cheatmenu-v1.2.5.zip` | 84,943 | `e9e4e9d3193ed00855fd456c6466ca85840b304cfbb9c586e523593a095de190` | defilade / `cheatmenu`（当前） |
| `components-v1` | `defilade-lowtide-v0.60.0.zip` | 33,542,376 | `8191ff16a157ad2c4366c86acecfc39643a7c23cdf881ab1fdd0674a5b725f2b` | defilade / `lowtide` |
| `components-v1` | `defilade-mayodefense-v0.16.5.zip` | 78,869,363 | `9975f0b9666e7a03c95677534340f4e89d119e3a1d1141fe18f8d12687162c14` | defilade / `mayodefense` |
| `components-v1` | `defilade-megacity-v1.8.0.zip` | 33,611 | `f459eedb4f9d8855f05b88dafa12529a867d4b05f4485bd24960bd07dbe53375` | defilade / `megacity` |
| `components-v1` | `defilade-smoothcam-v1.3.3.zip` | 33,099 | `a25002851831a602285ee57d76cc9681b0cbe105a23c1cef6835137e22122932` | defilade / `smoothcam` |
| `components-v1` | `bigwalk-eos-v1.zip` | 716,891 | `e0585854154bb781ebf59c461e48f3656f900812763320efd55cf0f3c7d018c2` | bigwalk / `eos` |
| `components-v1` | `bigwalk-steam-v1.zip` | 3,586,163 | `15e77c45d9679391a9365cc7912abef63ac26c043cd8a7cde57e1ded040b38bc` | bigwalk / `steam` |
| `components-v1` | `scamwithfriends-b1-v1.zip` | 1,263,741 | `b4eed7ccff2df232c8dffd872a2fb3e0051514f84f0d8fcff5ab26ffee365939` | scamwithfriends / `b1` |
| `components-v1` | `scamwithfriends-byok-v1.zip` | 1,205,830 | `a10b575d070ca09903fbb9176125c70fd9652e0ff964ff6bd92adcdbd433b3d0` | scamwithfriends / `byok`（OpenRouter BYOK 开关） |

下载地址：`https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/<文件>`。
`components-v1` 是「组件下载源」专用 release（`--latest=false`；v1.0 的懒人包 release 仍是 Latest，保留不动）。

- `defilade-lan-v1.zip`（6 个 payload 文件 + manifest）：
  - `steam_api64.dll` = SteamLAN proxy（427,008 B，sha256 `ca0cb9de…`）
  - `steam_api64_orig.dll` = gbe_fork regular x64（11,235,240 B，sha256 `4946d19c…`）
  - `steam_settings/steam_appid.txt`、`steam_settings/steam_interfaces.txt`
  - `SteamLAN_卸载.cmd`、`SteamLAN_uninstall.ps1`（BOM UTF-8；独立卸载脚本，来自 `installer/`）
  - `generate`: `steam_settings/configs.user.ini`（`account_name=${NICK}`、`account_steamid=${STEAMID}`、`language=schinese`）
  - `backup`: `steam_api64.dll` → `steam_api64_valve_backup.dll`
  - `uninstall.restore`: `steam_api64_valve_backup.dll` → `steam_api64.dll`；`remove`: `steam_api64_orig.dll`、`steam_settings`、`SteamLAN_卸载.cmd`、`SteamLAN_uninstall.ps1`
- `defilade-zh-v0.5.2.zip`（22 个 payload 文件 + manifest）：`hid.dll`（115,200 B）+ `defilade_zh/`（21 个文件）；`uninstall.remove`: `hid.dll`、`defilade_zh`。
- `defilade-defiladese-v1.3.0.zip`（10 个 payload 文件 + manifest，由 `manager/build_components.py --only defiladese` 从上游 `DefiladeSE_v1.3.0.zip` 重打包）：
  - `libsentry.windows.release.x86_64.dll`（39,424 B）= DefiladeSE 原生引导/bridge（替换游戏根目录原版 1,666,561 B，原版自动备份为 `libsentry_orig.dll`；DefiladeSE 启动日志 `Original libsentry_orig.dll initialized and chained cleanly.`）
  - `mods/DefiladeSE/core/{DefiladeAPI.gd,DefiladeSE.gd,UnitKit.gd}`、`mods/DefiladeSE/ui/ModMenu.gd`
  - `mods/example_tactical_tweaks/{main.gd,mod.json}`（示例 mod，F8 慢动作等）
  - `docs/MODDER_SDK_GUIDE.md`、`README.md`、`LICENSE`
  - `backup`: `libsentry.windows.release.x86_64.dll` → `libsentry_orig.dll`；`uninstall.restore`: `libsentry_orig.dll` → `libsentry.windows.release.x86_64.dll`；`uninstall.remove`: `mods/DefiladeSE`、`mods/example_tactical_tweaks`、`docs/MODDER_SDK_GUIDE.md`、`README.md`、`LICENSE`
  - 来源：GitHub `P3LAYModding/DefiladeSE` v1.3.0（MIT，作者 P3LAYModding / DefiladeSE Team）。zip 与上游一致，只多了 `manifest.json`。
- `defilade-cheatmenu-v1.1.4.zip`（旧版保留）；当前 `defilade-cheatmenu-v1.2.5.zip`（4 个 payload 文件 + manifest，由 `build_components.py --only cheatmenu` 从 Nexus 原包重打包）：
  - `mods/defilade_cheat_menu/{main.gd,i18n.gd,mod.json,README.md}`（上游包根目录的 README.md 移进 mod 目录；v1.2.5 新增 i18n.gd）
  - `uninstall.remove`: `mods/defilade_cheat_menu`；`requires`: `["defiladese"]`
  - 来源：Nexus Mods <https://www.nexusmods.com/defilade/mods/1>（Defilade Tactical Cheat & Sandbox Menu v1.2.5，作者 DefiladeSE Team；第三方 mod，**如作者要求可下架**）。仅单人/沙盒生效，在线/LAN 多人自动禁用。
- 4 个新 mod（v2.2 数据更新，2026-12-30；`manager/build_components.py --only lowtide,mayodefense,megacity,smoothcam`，详见 §20）：
  - `defilade-lowtide-v0.60.0.zip`：`mods/zombie_mode/**`（244 个 payload 文件），`uninstall.remove`: `mods/zombie_mode`；`requires`: `["defiladese"]`
  - `defilade-mayodefense-v0.16.5.zip`：`mods/hesco_guard_tower/**`（54 个 payload 文件；Nexus 原包根目录是 `hesco_guard_tower/`，重打包时映射到 `mods/hesco_guard_tower/`），`uninstall.remove`: `mods/hesco_guard_tower`；`requires`: `["defiladese"]`
  - `defilade-megacity-v1.8.0.zip`：`mods/mega_city_generator/**`（3 个 payload 文件），`uninstall.remove`: `mods/mega_city_generator`；`requires`: `["defiladese"]`
  - `defilade-smoothcam-v1.3.3.zip`：`mods/smooth_camera_rotation/**`（3 个 payload 文件），`uninstall.remove`: `mods/smooth_camera_rotation`；`requires`: `["defiladese"]`
  - 来源均为 Nexus Mods（mods 338 / 216 / 167 / 119；第三方 mod，如作者要求可下架）。
- `bigwalk-eos-v1.zip` / `bigwalk-steam-v1.zip`（Big Walk，payload 按游戏目录全路径存成 `Big Walk_Data/Plugins/x86_64/...`，由 `bigwalk/build_components.py` 生成）：
  - `eos`：`EOSSDK-Win64-Shipping.dll` = EOS-Reimagined 分叉（1,573,376 B，sha256 `9c69abc9…`）+ `eosr-version.txt`；`backup` 原版到 `EOSSDK-Win64-Shipping_valve_backup.dll`；`installed_if` = `eosr-version.txt`
  - `steam`：`steam_api64.dll` = gbe_fork（同 `defilade/lan`，`4946d19c…`）+ `steam_settings/{steam_appid.txt=1478500, steam_interfaces.txt}`；`generate` `steam_settings/configs.user.ini`；`backup` 原版到 `steam_api64_valve_backup.dll`
  - 详细说明与验证记录：[`docs/bigwalk-eos.md`](bigwalk-eos.md)

## 6. 给新游戏加支持（不用改 C#、不用重发 EXE）

前提：只改 `presets/` + 传 Release 资产，客户端下次启动/点「重新扫描」就生效。以 Big Walk（AppID 1478500，Unity IL2CPP，联机走 EOS）为例（**当前仓库还没有 bigwalk 预设**，由另一个 worker/分支按下面步骤补）：

1. **写 `presets/bigwalk.json`**（先占位 `planned`，做成 `supported` 时再填组件）：

   ```json
   {
     "schema": 1,
     "id": "bigwalk",
     "name": "Big Walk",
     "appid": "1478500",
     "status": "planned",
     "game_exe": "Big Walk.exe",
     "game_files": [],
     "version": "",
     "summary": "Unity IL2CPP；联机走 EOS，计划做 EOS LAN 模拟器（二期）。",
     "components": []
   }
   ```

   做成 `supported` 时：`status` 改 `"supported"`，`components` 里每个组件填 `id/name/description/version/url/size/sha256/installed_if`（字段见 §3.2）。
2. **登记到 `presets/index.json`**：`"presets": ["defilade", "bigwalk"]`。
3. **做组件 zip**：根放 `manifest.json`（§4），payload 按 `files[].from` 放好。Defilade 的组件 zip 由 `manager/build_components.py` 生成；新游戏可以仿照它写个小脚本（或手工 zip，注意 zip 内路径用 `/`）。
4. **上传成 Release 资产**：

   ```powershell
   # 已有 release（components-v1）追加/替换同名资产：
   gh release upload components-v1 path\to\bigwalk-xxx-v1.zip --clobber
   # 或者为这个游戏新开一个 release（不加 --latest，免得顶掉 Latest）：
   gh release create bigwalk-components-v1 path\to\bigwalk-xxx-v1.zip --latest=false --title "..." --notes "..."
   ```

   然后把完整下载地址填进组件 `url`（形如 `https://github.com/fdvecbtwdh/SteamLAN/releases/download/<tag>/<文件名>`）。
5. **填 `size` 和 `sha256`**：对 defilade，`python manager/build_components.py --update-presets` 会自动回填 `presets/defilade.json`；其它游戏的组件手动填（`Get-FileHash <zip> -Algorithm SHA256`、`(Get-Item <zip>).Length`），或在 `build_components.py` 里加对应的打包函数。
6. **提交 `presets/` 到 `main`**（`git push origin HEAD:main`）。管理器端：`presets/index.json` 多一条 → 启动多拉一个 `presets/<id>.json` → 该游戏显示「已支持」+ 组件卡片。

## 7. 自己重新构建

### 7.1 管理器 EXE

```powershell
python manager\build_manager.py              # 两段构建：inner.exe -> raw deflate -> stub（v2.0 起）
python manager\build_manager.py --no-stub    # 调试用：直接构建未压缩的 inner.exe
# 可选：--csc <csc.exe>  --out <输出路径>
```

- 默认用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`；v2.0 起是**两段构建**（先 `inner.exe` 再 deflate 再 `stub`，见 §17）：输出 `dist\SteamLAN-Manager-v2.1.exe` = **119,296 字节**（stub）。csc 产物非确定性：同一份源码每次 sha256 不同（重建后要同步 `manager/latest.json` 的 `size`/`sha256`，见 §11.3）。
- 源码：`manager/ManagerGui.cs`、`manager/GameAnalyzer.cs`、`manager/TryFlow.cs`（C# 5）、`manager/Loader.cs`（v2.0 加载壳 stub）、`manager/mirrors.json`、`manager/app.manifest`（version 1.4.0.0）、`manager/assets/steamlan.ico`、`manager/latest.json`（更新信息）。

### 7.2 组件 zip（Defilade）

```powershell
python manager\build_components.py --update-presets
# 可选：--only lan,zh,defiladese,cheatmenu  --se-zip/SE_ZIP  --cheat-zip/CHEAT_ZIP
#       --proxy-dll --gbe-dll/GBE_DLL --zh-zip/ZH_ZIP --out-dir --release-tag --release-base --preset
```

- 输入：`src\proxy\gen\steam_api64.dll`（先 `cmd /c src\proxy\build.cmd`）、gbe_fork DLL（默认 `D:\SteamLANTest\gbefork_raw\release\regular\x64\steam_api64.dll`）、`Defilade_zh` 的 zip（默认 `D:\SteamLANTest\dl\Defilade_zh-win64-v0.5.2.zip`）、`installer\assets\steam_settings\{steam_appid.txt,steam_interfaces.txt}`、`installer\SteamLAN_卸载.cmd`、`installer\uninstall.ps1`；v1.3 另加 `DefiladeSE_v1.3.0.zip`（默认 `D:\SteamLANTest\dl\DefiladeSE_v1.3.0.zip`）与 `defilade-cheatmenu-v1.1.4.zip`（默认 `D:\SteamLANTest\dl\defilade-cheatmenu-v1.1.4.zip`）。本机没有 proxy dll 时用 `--only defiladese,cheatmenu` 只打这两个 mod zip（lan/zh 不动）。
- 输出：`dist\defilade-lan-v1.zip`、`dist\defilade-zh-v0.5.2.zip`、`dist\defilade-defiladese-v1.3.0.zip`、`dist\defilade-cheatmenu-v1.1.4.zip`、`dist\components-info.json`；`--update-presets` 把 size/sha256/url 写回 `presets\defilade.json`（url 按 `--release-base` + `--release-tag` 拼，默认 GitHub `components-v1`）。`kind/author/page/details/requires` 在 preset 里手写。
- zip 条目时间戳固定（2026-12-28 00:00:00）→ 同样输入字节一致。

## 8. Radmin VPN（v1.2 新增；v1.3 加运行状态 / 运行按钮）

v1.2 在管理器底部加了一条 **Radmin VPN** 状态条（窗口因此从 800×540 加高到 800×600；v1.3 再随 MOD 区块加高到 690）：

- 启动时（以及点「刷新」/「重新扫描」/F5）后台检测本机 Radmin VPN（是否安装 + 是否运行）；
- 已装且运行中：`已安装 · 运行中 · 2.1.2（2.1.4952.2）`（绿）+ 小字 `位置：… · 服务 RvControlSvc 已注册 · 虚拟网卡已存在` + 「刷新」；
- 已装但未运行（v1.3）：`已安装 · 未运行 · 2.1.2（2.1.4952.2）` + 金色 **「运行」** 按钮 + 「刷新」；点「运行」→ 启动 `RvRvpnGui.exe` → 轮询进程，变成运行中并显示绿字 `✓ Radmin VPN 已启动（运行中）`；启动失败（找不到 exe / 进程起不来）红字中文提示；
- 未装：`未安装` + `异地好友组虚拟局域网 · 版本 2.1.2（2.1.4952.2） · 52.8 MB · 官网下载（失败回退 GitHub 镜像）` + 「安装 Radmin VPN…」（金色）+「刷新」。

### 8.1 数据：`presets/tools.json`（不内嵌安装包）

安装包信息放在仓库数据文件 `presets/tools.json`（与 presets 同一个拉取通道：raw.githubusercontent → jsDelivr → github.com raw；设了 `STEAMLAN_PRESETS_BASE` 就只读它，本地目录 / URL 都行；本地 `<repo>\presets` 也走已有的 `presets/` 前缀回退）。

```json
{
  "schema": 1,
  "updated": "2026-12-28",
  "tools": [
    {
      "id": "radmin-vpn",
      "name": "Radmin VPN",
      "version": "2.1.2",
      "build": "2.1.4952.2",
      "homepage": "https://www.radmin-vpn.com/",
      "download_page": "https://www.radmin-vpn.com/",
      "url": "https://download.radmin-vpn.com/download/files/Radmin_VPN_2.1.4952.2.exe",
      "mirror_url": "https://github.com/fdvecbtwdh/SteamLAN/releases/download/radmin-vpn/Radmin_VPN_2.1.4952.2.exe",
      "size": 55371080,
      "sha256": "717a87141fd703bb58bb730d3282e31055bf4ea9c319177ade9b793974a7d5a4",
      "installer": "inno"
    }
  ]
}
```

| 字段 | 说明 |
| --- | --- |
| `id` | 工具 id（管理器找 `radmin-vpn`；以后加别的工具就再添一项） |
| `name` / `version` / `build` | 展示用（`2.1.2` / `2.1.4952.2`） |
| `homepage` / `download_page` | 官网 / 手动安装下载失败时打开的页面（`https://www.radmin-vpn.com/`） |
| `url` | **官方下载地址**（`download.radmin-vpn.com`，`download.radmin-vpn.com/download/files/Radmin_VPN_2.1.4952.2.exe`） |
| `mirror_url` | **回退镜像**：GitHub Release `radmin-vpn` 的附件（官方原包未修改，`--latest=false`，不动 Latest） |
| `size` / `sha256` | 55,371,080 字节 / `717a8714…`；下载后先校验 size 再校验 sha256，不符即当作该来源失败 |
| `installer` | `inno`（当前只支持 Inno Setup 安装包；参数见 8.3） |

EXE 里没有安装包（v1.2 EXE 115,712 字节）：**运行时下载**，官方慢/失败/文件校验不符 → 自动改下镜像。镜像上传：`$env:HTTPS_PROXY='http://127.0.0.1:7890'; gh release create radmin-vpn <Radmin_VPN_2.1.4952.2.exe> --repo fdvecbtwdh/SteamLAN --latest=false ...`（release: `https://github.com/fdvecbtwdh/SteamLAN/releases/tag/radmin-vpn`，附件 `Radmin_VPN_2.1.4952.2.exe` 55,371,080 B）。

### 8.2 检测（`Core.DetectRadmin()`，后台线程）

四路证据、`installed = 卸载注册表项存在 OR 安装目录含 Radmin 的 exe`（服务/网卡只做附加证据，避免卸载残留误判）：

1. **卸载注册表项**：`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall`、`HKLM\SOFTWARE\WOW6432Node\...\Uninstall`、`HKCU\...\Uninstall` 逐个看 `DisplayName`，匹配 `^Radmin VPN(\s|$)` → 取短版本（`Radmin VPN 2.1.2` → `2.1.2`）、`DisplayVersion`（`2.1.4952.2`）、`InstallLocation`；多个命中按「有 InstallLocation、有版本、HKLM 优先」打分取最高。
2. **安装目录**：`InstallLocation`、`%ProgramFiles%\Radmin VPN`、`%ProgramFiles(x86)%\Radmin VPN`、`%LOCALAPPDATA%\Programs\Radmin VPN` 里任一含 `RvRvpnGui.exe` / `Radmin.exe` / `RvControlSvc.exe`；没有注册表项时用 `RvRvpnGui.exe` 的文件版本号补版本。
3. **服务**：`HKLM\SYSTEM\CurrentControlSet\Services\RvControlSvc`（Radmin VPN Control Service）。注意这个服务开机就运行，**不算**「Radmin VPN 正在运行」（那是 VPN 后端服务）。
4. **网卡**：`HKLM\SYSTEM\CurrentControlSet\Control\Class\{4d36e972-e325-11ce-bfc1-08002be10318}` 子键 `DriverDesc` 含 `Radmin VPN`（本机 `Famatech Radmin VPN Ethernet Adapter`）。
5. **运行状态 / 主程序**（v1.3）：`ExePath` = 安装目录里的 `RvRvpnGui.exe`（FileDescription `Radmin VPN`；其次 `Radmin VPN.exe` / `RadminVPN.exe` / `RvGuiStarter.exe`；`Radmin.exe` 是 Radmin Viewer 3，只作最后候选；再退回 `%ProgramFiles%`、`%ProgramFiles(x86)%` 约定目录）；`Running` = 进程名 `RvRvpnGui` / `Radmin VPN` / `RadminVPN` 存在（`Process.GetProcessesByName`；本机装的是 `C:\Program Files (x86)\Radmin VPN\RvRvpnGui.exe`，开机自启项 `HKLM\...\Run\RadminVPN = "...\RvRvpnGui.exe" /minimized`）。

本机（已装、运行中）输出（v1.3 起多了 `running=` 与 `exe=`）：
`[radmin] installed=1 running=1 version=2.1.2 build=2.1.4952.2 dir=C:\Program Files (x86)\Radmin VPN exe=C:\Program Files (x86)\Radmin VPN\RvRvpnGui.exe from_registry=1 dir_ok=1 service=1 adapter=1`。
（关闭 Radmin VPN 客户端后 `running=0`。）

### 8.3 安装包取证：它是什么打包器、支持什么参数

对官方 `Radmin_VPN_2.1.4952.2.exe`（55,371,080 B）的取证：

- `FileVersionInfo`：`FileDescription = Radmin VPN Setup`、`ProductName = Radmin VPN`、`ProductVersion = 2.1.4952.2`、`CompanyName = Famatech Corp.`；PE 注释 `This installation was built with Inno Setup`，数据头 `Inno Setup Setup Data (6.5.2)`。
- `innoextract 1.13.0 --info`：`setup data version 6.5.2 (unicode)`（多语言，含 `zh_cn`）；提取内容：`tmp\RadminVPN_2.1.4952.2.msi`（52,797,440 B）、`tmp\Rvis_install_dll.dll`（143,224 B）、`tmp\eula_en_us.rtf`。`Rvis_install_dll.dll` 的字符串显示它调 `MsiInstallProduct(path, cmd)`（用外部 UI 进度）。
- 内层 MSI（WiX Toolset 4.0.6.0 生成，多语言 ProductCode；UpgradeCode `{EF2028CD-09C7-417E-8976-B1F86EBB90E2}`；本机装的是 zh_CN ProductCode `{AEE72C67-3113-4A14-A7CB-26712DDC4F41}`，装在 `C:\Program Files (x86)\Radmin VPN`）。用 `WindowsInstaller.Installer` 读 MSI 表：
  - `Property.SecureCustomProperties` 含 `APPLICATIONFOLDER`；
  - `Directory.ACTUAL_APPFOLDER`（根目录下的应用目录）；
  - `CustomAction.SetAppFolderOnInstallCmd`（Type 35）= `ACTUAL_APPFOLDER = [APPLICATIONFOLDER]`，`InstallExecuteSequence` 第 1006 条条件 `APPLICATIONFOLDER AND (NOT Installed OR UPGRADE_MODE = "1")`；
  - 没传 `APPLICATIONFOLDER` 时 `SetAppFolderOnInstall`（第 1005 条）= `[ProgramFilesFolder]Radmin VPN`；
  - `ServiceInstall` = `RvControlSvc`（Radmin VPN Control Service，自动启动），驱动 `NetMP60_1_2_64.inf` 由 MSI 自定义动作安装。
- Inno Setup 命令行（官方文档 `jrsoftware.org/ishelp/topic_setupcmdline.htm`）：`/VERYSILENT`、`/SUPPRESSMSGBOXES`、`/NORESTART`、`/SP-`、`/DIR="x:\dirname"`（覆盖安装目录；`{app}`）、`/LOG="filename"`；退出码（`topic_setupexitcodes.htm`）：0 成功、1 初始化失败、2/5 用户取消、3/4 致命错误、7/8 无法继续（需重启）。
- **结论**：静默安装用
  `Radmin_VPN_2.1.4952.2.exe /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR="<所选目录>" /LOG="<log>"`
  生效 —— Inno 把 `/DIR=` 设为 `{app}` 并作为 `APPLICATIONFOLDER` 传给内层 MSI，MSI 的 `ACTUAL_APPFOLDER = [APPLICATIONFOLDER]` 把它当作安装目录（不需要解包/改 MSI）。管理器实际传给安装器的参数见 8.6 的替身安装器记录（完全相同的串）。
- 外层的 exe manifest 是 `requestedExecutionLevel level="asInvoker"`（安装器自己提权），所以管理器用 `ShellExecute + Verb=runas` 启动它：会弹 UAC（程序 `Radmin VPN Setup`，发布者 Famatech；安装到 Program Files、装服务/驱动都需要管理员），取消 UAC 会得到 Win32 1223 → 提示「已取消管理员授权（UAC）」。

### 8.4 流程 / 权限 / 错误处理

1. 未装时状态条上有「安装 Radmin VPN…」。点击 → 自绘暗色模态对话框 `RadminInstallDialog`：
   - 显示版本 `2.1.2（build 2.1.4952.2）`、大小 `52.8 MB`、`Inno Setup（/VERYSILENT /DIR）`、下载来源 `官网 download.radmin-vpn.com（失败回退 GitHub 镜像；校验 sha256）`、sha256 前缀；
   - 「安装位置」输入框默认 `Core.DefaultRadminDir()` = `C:\Program Files\Radmin VPN`，可改；「浏览…」= FolderBrowserDialog；
   - 确认时校验：非空、绝对路径、非磁盘根、无非法字符（否则红字提示留在对话框里）；
   - 按钮：「开始静默安装」（金）/「手动安装…」/「取消」；Esc 取消、Enter 确认；底部说明 UAC 与手动安装。可拖动。
2. 「开始静默安装」→ 关闭对话框 → 后台线程 `Core.InstallRadmin(tool, dir, silent=true, report)`（状态条显示进度，其它按钮禁用）：
   - 下载到 `%TEMP%\SteamLAN_radmin_<8位随机>\<文件名>`；进度映射到状态条（下载 2–70%、校验 72–74%、安装 76%、重检 92%、完成 100%）；
   - **官网优先**：失败（网络/超时/size/sha256 不符）→ 删除残留 → 状态 `官网下载失败，改用 GitHub 镜像重试…` → 下镜像；两边都失败 → 红字 `下载 Radmin VPN 安装包失败（官网与镜像都失败）：官网：…；GitHub 镜像：…`；
   - 校验通过后才运行：`ShellExecute`、`Verb=runas`、参数 `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR="<dir>" /LOG="<tmp>\radmin-install.log"`，`WaitForExit()`；
   - 退出码非 0 → 中文错误（1 初始化失败；2/5 安装被取消；3 准备阶段致命错误；4 安装过程致命错误；6 强制终止；7/8 无法继续；1603 MSI 1603）+ 日志路径；0 → `DetectRadminRaw()` 重检；没检测到 → `安装器已结束（退出码 0），但没有检测到 Radmin VPN；安装日志：…`；
   - 成功 → 删掉临时目录（省 52.8 MB）；失败 → 保留 `%TEMP%\SteamLAN_radmin_*`（安装包 + `radmin-install.log`），错误信息里带日志路径，方便排查；
   - 成功 → 状态条 `已安装 · 2.1.2（2.1.4952.2）` + 绿字 `✓ Radmin VPN 已安装 2.1.2（2.1.4952.2）（<目录>）`，安装按钮隐藏。
3. 「手动安装…」→ 后台 `Core.ManualInstallRadmin(tool)`：同样下载+校验 → 只带 `/LOG=<log>` 用 `runas` 打开官方交互向导（不带 `/VERYSILENT`、不带 `/DIR=`）并等它关闭 → `DetectRadminRaw()` 重检：装好 → 绿字成功；取消（退出码 2/5）→ `已取消手动安装。`；否则黄字 `手动安装未完成（退出码 N）；装好后点「刷新」。`；如果下载阶段失败 → 用默认浏览器打开 `download_page`（`https://www.radmin-vpn.com/`）并红字提示 `下载失败（…）；已打开官方下载页，装好后点「刷新」。`。
4. **「运行」按钮（v1.3）**：已装未运行时显示；点击 `OnRadminRunClick`：取 `_radmin.ExePath`（或 `Core.FindRadminExe(InstallDir)`）→ `ShellExecute` 启动（工作目录 = exe 所在目录）→ 后台每 400ms `DetectRadminRaw()` 轮询最多 ~6.4s，检测到 `RvRvpnGui` 进程 → 状态变 `运行中` + 绿字 `✓ Radmin VPN 已启动（运行中）`；启动抛异常 → 红字 `✗ 启动失败：<原因>`；找不到主程序 → 红字 `✗ 启动失败：找不到 Radmin VPN 主程序（RvRvpnGui.exe）。安装位置：…`；轮询结束还没看到进程 → 红字 `✗ 启动失败：已尝试运行 Radmin VPN，但没有检测到它的进程（RvRvpnGui）；请稍后点「刷新」。`。启动期间 `_radminBusy` 锁定按钮。
5. 已装 / 正在装：已装时「安装 Radmin VPN…」隐藏；已装且运行中时只留「刷新」；已装未运行时「运行」+「刷新」；安装/检测/启动期间相关按钮、关闭/重新扫描、游戏安装/卸载按钮全部禁用（`_busy || _radminBusy || _radminChecking`）。「刷新」/「重新扫描」/F5 都会重新检测（手动装完回来点刷新）。
6. 工具数据拉不到：状态条红字 `✗ 读取工具列表失败：…`，安装按钮禁用；点「刷新」/F5 重试（不影响游戏列表与 presets）。

### 8.5 CLI

```
SteamLAN-Manager-v1.3.exe --radmin-status
SteamLAN-Manager-v1.3.exe --radmin-download [--out <file>]
SteamLAN-Manager-v1.3.exe --radmin-install  [--dir <installDir>]
```

- `--radmin-status`：`[radmin] installed=1 running=1 version=2.1.2 build=2.1.4952.2 dir=… exe=…\RvRvpnGui.exe from_registry=1 dir_ok=1 service=1 adapter=1`（v1.2 时没有 `running=`/`exe=`）；未装 `installed=0 running=0 …`（被测试钩子强制时带 `note=forced by STEAMLAN_RADMIN_STATE=notinstalled`）；rc=0。
- `--radmin-download [--out <file>]`：拉 `tools.json` → 官网/镜像下载 → 校验；打印 `[tools] source=…` 与 `[radmin] downloaded=<file> size=… sha256=… source=official|mirror url=…`；rc=0/1。
- `--radmin-install [--dir <installDir>]`：已装 → `[radmin] ERROR: Radmin VPN 已经安装（版本 …），不再重复安装。` rc=1；否则下载+校验+静默安装到 `--dir`（省略 = `%ProgramFiles%\Radmin VPN`）+ `DetectRadminRaw()` 重检 → `[radmin] OK` rc=0；任何失败 rc=1 并带中文 `[radmin] ERROR: …`。
- 输出行前缀：`[tools]` / `[radmin]`。测试钩子见 §2.1（`STEAMLAN_RADMIN_STATE`、`STEAMLAN_RADMIN_OFFICIAL_URL`、`STEAMLAN_RADMIN_MIRROR_URL`、`STEAMLAN_RADMIN_NO_ELEVATE`）。

### 8.6 验证记录（2026-12-28，v1.2）

构建：`python manager\build_manager.py` →
`[done] …\dist\SteamLAN-Manager-v1.2.exe` / `total = 115712 bytes  sha256=b9f13cbb74ec82a099690a01954b85bab937d3c0a4d650e28d424a9c91dde2c9`。

本机状态：**已装 Radmin VPN 2.1.2（2.1.4952.2）**，`C:\Program Files (x86)\Radmin VPN`，卸载项 `{AEE72C67-3113-4A14-A7CB-26712DDC4F41}`，服务 `RvControlSvc`，网卡 `Famatech Radmin VPN Ethernet Adapter`（IP 26.193.232.204）。**全程没有卸载/重装/改动真实 Radmin**；验证后 `--radmin-status` 仍是 `installed=1 … service=1 adapter=1`、网卡 IP 仍在、网卡/服务正常。

（1）检测（真实，跑的是最终 EXE）：

```
> SteamLAN-Manager-v1.2.exe --radmin-status
[radmin] installed=1 version=2.1.2 build=2.1.4952.2 dir=C:\Program Files (x86)\Radmin VPN from_registry=1 dir_ok=1 service=1 adapter=1

> $env:STEAMLAN_RADMIN_STATE='notinstalled'; SteamLAN-Manager-v1.2.exe --radmin-status
[radmin] installed=0 version= build= dir= from_registry=0 dir_ok=0 service=0 adapter=0 note=forced by STEAMLAN_RADMIN_STATE=notinstalled
```

（2）真实 GitHub `presets/tools.json` + 官方下载（最终 EXE，不设任何 env）：

```
> SteamLAN-Manager-v1.2.exe --radmin-download --out …\final2-official.exe
[tools] source=https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main count=1 tool=radmin-vpn version=2.1.2 build=2.1.4952.2 size=55371080
[radmin] 正在从官网下载 Radmin VPN（52.8 MB）…
[radmin] 正在从官网下载 Radmin VPN 0% … 100%   （按百分比节流输出）
[radmin] 校验安装包大小与 sha256…
[radmin] 安装包校验通过（来源：官网）
[radmin] downloaded=C:\Users\gusiy\AppData\Local\Temp\opencode\radmin\final2-official.exe size=55371080 sha256=717A87141FD703BB58BB730D3282E31055BF4EA9C319177ADE9B793974A7D5A4 source=official url=https://download.radmin-vpn.com/download/files/Radmin_VPN_2.1.4952.2.exe
[radmin] OK                                                          rc=0（约 30 s；.NET 走系统代理）
```

（3）官网失败 → GitHub 镜像回退（最终 EXE；`STEAMLAN_RADMIN_OFFICIAL_URL=http://127.0.0.1:1/missing.exe`）：

```
[tools] source=https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main count=1 tool=radmin-vpn version=2.1.2 build=2.1.4952.2 size=55371080
[radmin] 正在从官网下载 Radmin VPN（52.8 MB）…
[radmin] 官网下载失败，改用 GitHub 镜像重试…
[radmin] 正在从 GitHub 镜像下载 Radmin VPN（52.8 MB）…
[radmin] 安装包校验通过（来源：GitHub 镜像）
[radmin] downloaded=…\final2-mirror.exe size=55371080 sha256=717A87141FD703BB58BB730D3282E31055BF4EA9C319177ADE9B793974A7D5A4 source=mirror url=https://github.com/fdvecbtwdh/SteamLAN/releases/download/radmin-vpn/Radmin_VPN_2.1.4952.2.exe
[radmin] OK                                                          rc=0
```

镜像 release：`gh release view radmin-vpn` → `Radmin_VPN_2.1.4952.2.exe 55371080`；`gh release list`：`v1.1` 仍是 Latest，新增 `radmin-vpn`（非 Latest）。`curl -x http://127.0.0.1:7890 -I -L …/radmin-vpn/Radmin_VPN_2.1.4952.2.exe` → 200，`Content-Length: 55371080`。

（4）已装拒绝安装（最终 EXE，真实环境）：`--radmin-install` →
`[radmin] ERROR: Radmin VPN 已经安装（版本 2.1.2（2.1.4952.2） · C:\Program Files (x86)\Radmin VPN），不再重复安装。` rc=1。

（5）静默安装流程端到端（**替身安装器**，不碰真 Radmin）：用一个 5.6 KB 的 C# 替身 `fakeinstaller.exe` 模拟 Inno Setup 安装器的契约（读 `/VERYSILENT /DIR= /LOG=`，写日志、在 `<dir>` 放 `RvRvpnGui.exe`、在 `HKCU\...\Uninstall\SteamLAN_RadminFake` 写 `Radmin VPN 2.1.2 / 2.1.4952.2 / InstallLocation`），测试用本地 `presets/tools.json` 指向它，加 `STEAMLAN_RADMIN_STATE=notinstalled`、`STEAMLAN_RADMIN_NO_ELEVATE=1`：

| 场景 | 结果 |
| --- | --- |
| `--radmin-install --dir …\flowtest\CliInst` | rc=0；`[radmin] 安装器完成，正在重新检测 Radmin VPN…` / `Radmin VPN 已安装：2.1.2（2.1.4952.2）…` / `[radmin] OK`；替身日志里 `CommandLine: "…\fakeinstaller.exe" /VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR="…\flowtest\CliInst" /LOG="…\SteamLAN_radmin_cb38b465\radmin-install.log"`；`CliInst\RvRvpnGui.exe` 存在；HKCU 假卸载项存在；成功临时目录已删除 |
| 同上但 `FAKE_RADMIN_EXIT=4` | rc=1；`[radmin] ERROR: Radmin VPN 安装过程中出现致命错误（退出码 4）；安装日志：C:\Users\…\SteamLAN_radmin_04f2b319\radmin-install.log`（残留临时目录保留 exe+log） |
| `--radmin-download`，两个地址都指向 `hello.exe`（size 不符） | rc=1；`[radmin] ERROR: 下载 Radmin VPN 安装包失败（官网与镜像都失败）：官网：大小不符（期望 5632，实际 3584）` |
| GUI：未装 →「安装 Radmin VPN…」→ 对话框 →「开始静默安装」（默认 `C:\Program Files\Radmin VPN`） | 对话框出现；替身被拉起，命令行 `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP- /DIR="C:\Program Files\Radmin VPN" /LOG="…"`；状态条曾显示 `下载并校验完成，正在静默安装到 C:\Program Files\Radmin VPN（如弹出 UAC 确认请点「是」）…` + 进度条；完成后 `✓ Radmin VPN 已安装 …`（`docs/ui-manager-v1.2-radmin-success.png`） |
| GUI：对话框里把安装位置改成 `…\flowtest\Custom Dir` → 安装 | 替身日志 `/DIR="C:\Users\gusiy\AppData\Local\Temp\opencode\radmin\flowtest\Custom Dir"`；`Custom Dir\RvRvpnGui.exe` 生成；假卸载项 `InstallLocation = …\Custom Dir\`（截图 `docs/ui-manager-v1.2-radmin-customdir.png`） |
| GUI：「手动安装…」 | 替身只收到 `/LOG="…\radmin-install.log"`（无 `/VERYSILENT`、无 `/DIR=`）；关闭后重新检测 → 绿字 `✓ Radmin VPN 已安装 …`（截图 `docs/ui-manager-v1.2-radmin-manual.png`） |

（6）GUI（真实 GitHub，125% DPI，1000×750；对话框 700×450）：截图见 §1 —— `docs/ui-manager-v1.2.png`（真实已装）、`docs/ui-manager-v1.2-radmin-notinstalled.png`（`STEAMLAN_RADMIN_STATE=notinstalled`）、`docs/ui-manager-v1.2-radmin-dialog.png`（真实工具数据：2.1.2 / 52.8 MB / download.radmin-vpn.com / sha256 717a8714…）、`docs/ui-manager-v1.2-radmin-customdir.png`、`docs/ui-manager-v1.2-radmin-success.png`。界面按钮用真实鼠标事件点击（窗口临时置顶后 `SetCursorPos`+`mouse_event`），不是 `SendMessage`。`/` 对话框输入用 `WM_SETTEXT` 写入。

（7）**没验证**：
- 没在本机用真实 `Radmin_VPN_2.1.4952.2.exe` 跑 `/VERYSILENT /DIR=…`（本机已装同版本，重装/换目录有风险，会动到现有 Radmin 的 26.193.232.204 网卡与服务）；只做了打包器/MSI 取证（8.3）+ 同一参数契约的替身安装器端到端（8.5）+ 真实下载/校验/回退。干净机器上可用 `SteamLAN-Manager-v1.2.exe --radmin-install --dir <dir>` 实测（会弹 UAC）。
- UAC 交互（`Verb=runas`）与「取消 UAC（1223）」路径只看过代码：自动化里不能点 UAC 安全桌面确认框；替身测试用 `STEAMLAN_RADMIN_NO_ELEVATE=1` 绕过提权。
- 真实安装器退出码 1/2/3/5/7/8 的分支只看 Inno 文档 + 代码；实测了 0 与 4。
- 手动安装「下载失败 → 打开官方下载页」的浏览器打开分支没实测（避免弹浏览器）；代码路径简单。
- 「浏览…」FolderBrowserDialog 没有自动化点击；它只改输入框文本，之后的校验/安装与手改输入框走同一段（手改已实测）。

### 8.7 v1.3 运行状态 /「运行」按钮验证（本机真实）

本机 Radmin VPN 已装（`C:\Program Files (x86)\Radmin VPN\RvRvpnGui.exe`，2.1.2 / 2.1.4952.2）；验证前 `RvRvpnGui` 在运行（用户开机自启，窗口标题 `Radmin VPN`）。

1. 关掉客户端：`Stop-Process -Name RvRvpnGui -Force` → `--radmin-status`：
   `[radmin] installed=1 running=0 version=2.1.2 build=2.1.4952.2 dir=C:\Program Files (x86)\Radmin VPN exe=C:\Program Files (x86)\Radmin VPN\RvRvpnGui.exe from_registry=1 dir_ok=1 service=1 adapter=1`
2. GUI（正常扫描、不设 env，选中 Defilade）：状态条 `Radmin VPN 已安装 · 未运行 · 2.1.2（2.1.4952.2）` + 金色「运行」+「刷新」；`docs/ui-manager-v1.3-radmin-notrunning.png`。
3. 真实鼠标点「运行」（逻辑坐标 656,557）→ 进程 `RvRvpnGui` 起来（PID 55160，窗口标题 `Radmin VPN`）→ 状态条 `已安装 · 运行中 · 2.1.2（2.1.4952.2）`（绿）+ `✓ Radmin VPN 已启动（运行中）`，「运行」按钮隐藏；`docs/ui-manager-v1.3-radmin-running.png`。
4. 再 `--radmin-status` → `installed=1 running=1 …`。
5. 没验证：启动失败分支（找不到 `RvRvpnGui.exe` / 进程起不来）只看代码——本机 exe 存在且能启动，没有为了测失败去破坏现有安装。

## 9. DefiladeSE / CheatMenu、依赖与组件详情（v1.3 新增）

### 9.1 两个新组件（`presets/defilade.json`，`kind: "mod"`）

| id | 名字 | 版本 | 作者 / 来源 | 大小 | 依赖 | 卸载 |
| --- | --- | --- | --- | --- | --- | --- |
| `defiladese` | DefiladeSE — Script Extender（F9 Mod 菜单 / Mod 加载器） | 1.3.2 | P3LAY（P3LAYModding）；<https://github.com/P3LAYModding/DefiladeSE>（MIT） | 90,763 B zip | 无 | 还原 `libsentry.windows.release.x86_64.dll`（`libsentry_orig.dll` 备份），删 `mods/DefiladeSE`、`mods/example_tactical_tweaks`、`docs/MODDER_SDK_GUIDE.md`、`README.md`、`LICENSE` |
| `cheatmenu` | Defilade Cheat & Sandbox Menu（F10 作弊 / 沙盒面板） | 1.2.5 | DefiladeSE Team；<https://www.nexusmods.com/defilade/mods/1>（第三方 mod，如作者要求可下架） | 84,943 B zip | `["defiladese"]` | 删 `mods/defilade_cheat_menu` |
| `lowtide` | Low Tide — Zombie Evacuation Mode（退潮：殭屍模式） | 0.60.0 | WEIK3；<https://www.nexusmods.com/defilade/mods/338> | 33,542,376 B zip | `["defiladese"]` | 删 `mods/zombie_mode` |
| `mayodefense` | Mayo Defense Pack — HESCO, TOW, HMG & AA Defences | 0.16.5 | Mayo；<https://www.nexusmods.com/defilade/mods/216> | 78,869,363 B zip | `["defiladese"]` | 删 `mods/hesco_guard_tower` |
| `megacity` | Urban Warfare — Mega City Generator | 1.8.0 | Nexus Mods（Urban warfare）；<https://www.nexusmods.com/defilade/mods/167> | 33,611 B zip | `["defiladese"]` | 删 `mods/mega_city_generator` |
| `smoothcam` | Smooth Camera Rotation（平滑相机旋转） | 1.3.3 | Nexus Mods（Smooth Camera Rotation）；<https://www.nexusmods.com/defilade/mods/119> | 33,099 B zip | `["defiladese"]` | 删 `mods/smooth_camera_rotation` |

- 当前资产在 Release `components-v1`：`defilade-defiladese-v1.3.2.zip`、`defilade-cheatmenu-v1.2.5.zip`、`defilade-lowtide-v0.60.0.zip`、`defilade-mayodefense-v0.16.5.zip`、`defilade-megacity-v1.8.0.zip`、`defilade-smoothcam-v1.3.3.zip`（旧 `v1.3.0` / `v1.1.4` 资产保留不删）；由 `manager/build_components.py --only defiladese,cheatmenu,lowtide,mayodefense,megacity,smoothcam --update-presets` 重打包（见 §5、§20）。
- `defiladese`：替换根目录 `libsentry.windows.release.x86_64.dll`（v1.3.2 为 44,544 B；原版 1,666,561 B 自动备份为 `libsentry_orig.dll`；DefiladeSE 原生引导会加载并链回原版 Sentry）；装 `mods/DefiladeSE/{core,ui}` 与示例 mod `mods/example_tactical_tweaks`；`installed_if = ["libsentry_orig.dll", "mods/DefiladeSE/core/DefiladeSE.gd"]`。
- `cheatmenu`：`mods/defilade_cheat_menu/{main.gd,i18n.gd,mod.json,README.md}`（上游 zip 根目录 `README.md` 放进了 mod 目录；v1.2.5 新增 `i18n.gd`）；`installed_if = ["mods/defilade_cheat_menu/main.gd", "mods/defilade_cheat_menu/mod.json"]`。仅单人 / 沙盒 / 私人合作主持人生效；在线 / LAN 多人会自动锁定禁用（写进卡片说明与详情）。
- 4 个新 mod 均为 `kind: "mod"`、`requires: ["defiladese"]`，Nexus 块见 §20；`lowtide` 装 `mods/zombie_mode/**`（244 文件），`mayodefense` 装 `mods/hesco_guard_tower/**`（54 文件，Nexus 原包根目录 `hesco_guard_tower/` 经 `nexus.remap` 精确映射），`megacity` 装 `mods/mega_city_generator/**`（3 文件），`smoothcam` 装 `mods/smooth_camera_rotation/**`（3 文件）。
- 原有 `lan` / `zh` 的 `id`/`name`/`version`/`url`/`size`/`sha256`/`installed_if` 不变，只补了 `author`/`page`/`details` 展示字段；`defilade.json` 里两者 `description` 缩短为一行卡片文案，完整说明在 `details`。

### 9.2 界面：核心组件区 + 可折叠 MOD 区块 + 组件详情

右栏（选中受支持的游戏后）自上而下：

1. 游戏标题 / AppID / 目录 / 一句 summary（不变）。
2. **核心组件卡片**：`kind` 不是 `"mod"` 的组件（Defilade 的 联机补丁、完整汉化）→ 卡片：左侧复选框 + 名字 + 小字元信息行（`已安装/未安装 · v版本 · 大小 · 作者 · 需要 <前置简称>`）+ 一行说明 + 右侧 `详情`（已装时还有 `卸载`）按钮。点击卡片任意非按钮处 = 勾选/取消。
3. **`MOD（n）▾` 可折叠区块**（v1.3）：`kind: "mod"` 的组件（DefiladeSE、Cheat & Sandbox Menu）列在区块里，卡片样式/勾选/`详情`/`卸载` 与核心组件一致。点标题行（整行热区，`_rModHeader`）折叠/展开；折叠时只显示 `MOD（2）▸` 标题和数量，不显示 mod 卡片；勾选状态与「安装所选」计数不受折叠影响（折叠后照样会安装已勾的 mod）。默认展开。
4. 底部进度条 + 状态文字（安装进度 / 依赖提示 / 错误）。
5. 窗口底部 Radmin VPN 状态条 + 操作按钮（见 §8）。

**组件详情弹窗**（`ComponentDetailDialog`，点卡片右侧「详情」）：暗色 560×470 模态框（125% → 700×588）：
- 标题 = 组件全名；
- 六行信息：`状态`（已安装/未安装 + 游戏目录）、`版本`、`大小`（如 `83 KB（85,170 字节）`）、`作者`、`依赖`（`需要前置：DefiladeSE` / `无（独立组件）`）、`来源`（页面 URL）；
- `详细说明`：只读多行文本框（可滚动、可选择复制；读 `details`，为空退回 `description`；打开时不自动全选）；
- 按钮：`打开来源页`（有 `page` 时显示，默认浏览器打开）、`关闭`；Esc / Enter 关闭；可拖动。

### 9.3 依赖规则（`requires`）

见 §3.4。实际行为：勾 Cheat & Sandbox Menu 时若 DefiladeSE 未装未勾 → 自动勾上 + 黄字 `「Defilade Cheat & Sandbox Menu」需要前置：DefiladeSE（已自动勾选）。`；取消 DefiladeSE 时连带取消 Cheat & Sandbox Menu（黄字）；安装时按拓扑序先装 DefiladeSE（`--components cheatmenu` 会自动加入前置并打印提示）；卸载 DefiladeSE 在 cheatmenu 还装着时被阻止（红字/rc=1）；「全部卸载」按依赖逆序（先 cheatmenu 再 defiladese 再 lan/zh）。

### 9.4 验证记录（2026-12-28，v1.3）

构建：`python manager\build_manager.py` →
`[done] …\dist\SteamLAN-Manager-v1.3.exe` / `total = 130560 bytes  sha256=6a0b7c380281bb50c1d6d3960da91b3391c1868a48057e3e82091198fd7d4b3c`。

资产：`python manager\build_components.py --only defiladese,cheatmenu --update-presets` →
```
[defiladese] …\dist\defilade-defiladese-v1.3.0.zip  85170 bytes  sha256=3735b10d77a6f9aa0a869912e3ff55e6236d3e70e2a1aa28f06eb7851eb6ca80  (10 files)
[cheatmenu] …\dist\defilade-cheatmenu-v1.1.4.zip  45595 bytes  sha256=fc3bf62fa20a46372fc1650caf8619081b9e490ce3ebdeafcb6868b45e83bdfa  (3 files)
[presets] updated …\presets\defilade.json
```
`gh release upload components-v1 … --clobber`（`HTTPS_PROXY=http://127.0.0.1:7890`）：`gh release view components-v1` 现在 6 个资产（新增 `defilade-defiladese-v1.3.0.zip 85170`、`defilade-cheatmenu-v1.1.4.zip 45595`）；`presets/defilade.json` 已 push 到 `main`（`curl raw.githubusercontent.com/.../main/presets/defilade.json` 可见 4 个组件与 `requires`/`kind`）。

**硬链测试副本**：`D:\SteamLANTest\defilade_mods` = 从正版目录 `D:\SteamLibrary\steamapps\common\Defilade` 新建（`Defilade.exe`、`Defilade.pck` 用 `mklink /H` 硬链，其余复制；8 项；原版 `libsentry.windows.release.x86_64.dll` 1,666,560 B sha256 `ffe77c03e570968b34f0302503927bad00912e9fe2ce52b46b8c65080199d7c8`）。**没在正版目录上安装/卸载**（验证后正版目录仍是原版 8 项）。

**CLI**（`SteamLAN-Manager-v1.3.exe`）：

| 操作 | 结果 |
| --- | --- |
| 本地 base：`--install --dir …\defilade_mods --components cheatmenu` | rc=0；`[install] 组件「Defilade Cheat & Sandbox Menu（F10 作弊 / 沙盒面板）」需要前置「DefiladeSE — Script Extender（F9 Mod 菜单 / Mod 加载器）」，已自动加入安装。` → 先装 defiladese 再装 cheatmenu；`mods\DefiladeSE\core\{DefiladeAPI,DefiladeSE,UnitKit}.gd`、`mods\DefiladeSE\ui\ModMenu.gd`、`mods\example_tactical_tweaks\`、`mods\defilade_cheat_menu\{main.gd,mod.json,README.md}`、`docs\MODDER_SDK_GUIDE.md`、`README.md`、`LICENSE` 都在；`libsentry.windows.release.x86_64.dll` 39,424 B（sha256 `e519d0664683f7910437640171b244103ee2a04eb008e3681f6f9bb1d7848541`）、`libsentry_orig.dll` = 原版（sha256 `ffe77c03…`）；`SteamLAN_cheatmenu.json` 里 `"requires":["defiladese"]`，`SteamLAN_defiladese.json` 里 `"requires":[]` |
| `--uninstall --dir …\defilade_mods --components defiladese`（cheatmenu 还装着） | rc=1；`[uninstall] ERROR: 不能卸载「DefiladeSE — Script Extender（F9 Mod 菜单 / Mod 加载器）」：「Defilade Cheat & Sandbox Menu（F10 作弊 / 沙盒面板）」还依赖它，请先卸载依赖它的组件。` |
| `--uninstall --components cheatmenu` → `--uninstall --components defiladese` | rc=0 / rc=0；目录回到 8 项；`libsentry.windows.release.x86_64.dll` 还原为原版（sha `ffe77c03…`）；`mods`、`docs` 空目录也一并清掉；无 `SteamLAN_*.json` / `SteamLAN_安装信息.txt` |
| 真实 GitHub（不设 env）`--install --dir …\defilade_mods --components lan,zh,defiladese,cheatmenu` | rc=0，26 s；4 个组件全装上（`SteamLAN_安装信息.txt` `components=lan,zh,defiladese,cheatmenu`，`version=1.3`）；`steam_api64.dll` 427,008 B（proxy）、`libsentry` 被替换、`libsentry_orig.dll` 备份在、`hid.dll` + `defilade_zh\` 也在（和 lan/zh 共存） |
| `--uninstall --dir …\defilade_mods`（全部卸载） | rc=0；顺序 `cheatmenu → defiladese → lan → zh`（依赖方先卸）；目录回到 8 项，`libsentry…dll` sha `ffe77c03…`、`steam_api64.dll` sha `8de54d32508e216c9135b8bf025749243d44e404c1c22a8e5fe35acecabe7a9c` |

**GUI**（真实 GitHub，125% DPI，1000×862；按钮用真实鼠标事件，弹窗输入用 `WM_SETTEXT`）：
- 正常扫描（不设 `STEAMLAN_GAME_DIR`，左侧 51 个游戏）选中 Defilade：核心组件 2 张卡片 + `MOD（2）▾` 展开显示 2 张 mod 卡片；点标题折叠只剩 `MOD（2）▸`；再点展开。截图：`docs/ui-manager-v1.3.png`（展开）、`docs/ui-manager-v1.3-mods-collapsed.png`（折叠）。
- `详情`：`docs/ui-manager-v1.3-details-cheatmenu.png`、`docs/ui-manager-v1.3-details-defiladese.png`（内容见 §9.2）。
- 依赖提示：取消 DefiladeSE → `docs/ui-manager-v1.3-dependency-off.png`；勾 Cheat & Sandbox Menu → 自动勾上 DefiladeSE + 黄字提示 `docs/ui-manager-v1.3-dependency-hint.png`。
- 测试副本（`STEAMLAN_GAME_DIR=D:\SteamLANTest\defilade_mods`）里只勾 Cheat & Sandbox Menu 点「安装所选（2）」：自动带 DefiladeSE、先装；两张 mod 卡片变 `已安装` + `详情`/`卸载`；绿字 `✓ 安装完成：DefiladeSE …、Defilade Cheat & Sandbox Menu …`（`docs/ui-manager-v1.3-installed.png`）。
- 在测试副本点 DefiladeSE 的「卸载」：被拦截，红字 `✗ 卸载失败：不能卸载「DefiladeSE …」：「Defilade Cheat & Sandbox Menu …」还依赖它，请先卸载依赖它的组件。`（`docs/ui-manager-v1.3-uninstall-blocked.png`）。
- 点「全部卸载」两次：卸载成功，目录回到 8 项（原版 sha）。

**启动游戏验证（测试副本，真实 GitHub 装的 lan+zh+defiladese+cheatmenu）**：

- `mods\DefiladeSE\defiladese_native.log`：
  ```
  [DefiladeSE] DefiladeSE Native Bootstrap v1.1.2 (Zero-CRT / UTF-16 / Native Plugin ABI v1) initializing...
  [DefiladeSE] Original libsentry_orig.dll initialized and chained cleanly.
  [DefiladeSE] Bootstrapping DefiladeSE (frame) from: D:\SteamLANTest\defilade_mods\mods\DefiladeSE\core\DefiladeSE.gd (62544 bytes)
  [DefiladeSE] SUCCESS: Mounted /root/DefiladeSE into live SceneTree!
  ```
- `mods\DefiladeSE\defiladese_runtime.log`：
  ```
  [INFO] [DefiladeSE] Initialized v1.3.0 on Godot 4.7.1-stable (defilade_mt9g)
  [INFO] [example_tactical_tweaks] Initializing Tactical Camera & Battlefield HUD example mod...
  [INFO] [DefiladeSE] Loaded mod: Tactical Camera & Battlefield HUD (Example Mod) v1.1.0 by DefiladeSE Team
  [INFO] [defilade_cheat_menu] Defilade Tactical Cheat & Sandbox Menu v1.1.4 initializing...
  [INFO] [DefiladeSE] Loaded mod: Defilade Tactical Cheat & Sandbox Menu v1.1.4 by DefiladeSE Team
  [INFO] [DefiladeSE] In-Game Mod Menu mounted (Press F9 to toggle).
  ```
- Godot 日志（`%APPDATA%\Godot\app_userdata\Defilade\logs\godot2026-12-28T19.40.43.log`）：
  ```
  [Defilade_zh] 腳本自檢 95 檔，失敗 0，22336 ms
  [steam] on: gusiy (76561198327211618), app 5246700
  ```（lan + zh + DefiladeSE + CheatMenu 共存，Defilade_zh 自检 0 失败、gbe_fork Steam 身份正常）
- 面板热键：向游戏窗口 `PostMessage` `WM_KEYDOWN/WM_KEYUP` VK_F9 (0x78) / VK_F10 (0x79)，`PrintWindow` 截图：`docs/ui-game-v1.3-defiladese-f9.png`（`DEFILADE 脚本扩展器 // DefiladeSE v1.3.0`，已安装模组 2 个：Tactical Camera & Battlefield HUD、Defilade Tactical Cheat & Sandbox Menu；F9 Mod 菜单打开）、`docs/ui-game-v1.3-cheatmenu-f10.png`（`DEFILADE TACTICAL CHEAT & SANDBOX MENU v1.1.4`，SP ACTIVE，F10 面板打开）。

**没验证 / 说明**：
- 没在正版目录 `D:\SteamLibrary\steamapps\common\Defilade` 上安装/卸载（只在 hardlink 副本 `defilade_mods` 上做；正版目录未改动）。
- F9/F10 是用 `PostMessage` 发按键到游戏窗口触发的（不是物理键盘/前台焦点）；面板截图能证明热键处理与两个面板都生效。
- 详情弹窗的「打开来源页」没点（避免弹浏览器）；只验证了按钮显示与 URL 文本。
- cheatmenu 固定用 v1.1.4（第三方镜像的版本，Nexus 上的更新版没跟进）；上游更新不自动跟随，需要改 `presets/defilade.json` + 重传 zip。
- 组件卡片列表的说明文字按 1 行排版（超出省略），完整说明在「详情」里；`presets/defilade.json` 的 `details` 是多行长文本。

## 10. 组件下载：Nexus 优先，失败回退 GitHub 仓库（v1.4）

### 10.1 动机与顺序

DefiladeSE / Cheat & Sandbox Menu 这类第三方 mod 的「第一来源」是 Nexus Mods（N 网），我们的 GitHub Release `components-v1` 作为稳定回退（带我们的 `manifest.json` + `size`/`sha256` 校验）。顺序：

1. 组件在预设里有 `nexus` 配置，且能拿到 API Key（`NEXUS_API_KEY` 或「设置」里保存的）→ **先试 Nexus**：
   - 查 `files.json`（没有指定 `file_id` 时）→ 选最新 `MAIN` 文件（`category_name = "MAIN"` / `category_id = 1`；忽略 `OLD_VERSION` / `ARCHIVED`；同类别按 `uploaded_timestamp`、`file_id` 倒序）；
   - 查 `files/{file_id}/download_link.json` → 取第一个 http(s) 镜像 `URI`；
   - 下载上游原包 zip（带进度）→ 解压 → 按预设 `nexus` 规则校验（`expect`）/重映射（`remap`）/写 manifest / 备份替换 → 安装。
2. Nexus 任一环节失败（未配 Key、超时、HTTP 错误、403 Premium 限制、下载失败、zip 损坏/缺 `expect` 文件）→ **回退** 组件原来的 `url`（GitHub Release zip；`STEAMLAN_ASSETS_BASE` 可覆盖），流程和 v1.3 完全一样（校验 `size`/`sha256` → 解压 → 读 zip 里的 `manifest.json` → 安装）。
3. 两个来源的安装结果都写同样的 `SteamLAN_<id>.json`（含 `requires`、`source`、`installed_files`、卸载规则）；`installed_if` 判定/卸载/依赖逻辑不分来源。

日志/状态行会标明来源与失败原因（GUI 底部状态文字、CLI `[install]` 行）：

```
[install] 下载：DefiladeSE — Script Extender（…）（Nexus 优先：mod 3…）
[install] Nexus：mod 3 · file 222 v1.3.0 · DefiladeSE_v1.3.0.zip
[install] Nexus 下载：DefiladeSE — Script Extender（…） 100%
[install] 已安装：DefiladeSE — Script Extender（…）（来源：Nexus mod 3，file 222）
# 回退时：
[install] Nexus 未配置 API Key → 使用 GitHub 仓库：DefiladeSE — Script Extender（…）
[install] 下载：DefiladeSE — Script Extender（…）（83 KB）…
[install] 已安装：DefiladeSE — Script Extender（…）（来源：GitHub 仓库）
# Nexus 报错回退（例）：
[install] Nexus 失败（Nexus API 401：API Key 无效或未生效（Please provide a valid API Key））→ 回退 GitHub 仓库…
[install] Nexus 失败（Nexus 请求超时（800 ms））→ 回退 GitHub 仓库…
[install] Nexus 失败（Nexus API 403：没有下载权限（…premium users only.）；免费账号不能用 API 取下载链接，需要 Nexus Premium）→ 回退 GitHub 仓库…
[install] Nexus 失败（Nexus 包缺少预期文件（校验不过）：libsentry.windows.release.x86_64.dll）→ 回退 GitHub 仓库…
```

### 10.2 预设里的 `nexus` 字段（通用，可复用）

`components[]` 可选对象（`defilade.json` 里 `defiladese` / `cheatmenu` 已配置）：

```json
"nexus": {
  "game": "defilade",          // Nexus game domain（Defilade gameId 11349）
  "mod_id": 3,                 // Nexus mod id（DefiladeSE = 3；CheatMenu = 1）
  "file_id": 0,                // 可选；0/省略 = 自动选最新 MAIN 文件
  "expect": ["libsentry.windows.release.x86_64.dll", "mods/DefiladeSE/core/DefiladeSE.gd"],
  "remap": [{"from": "README.md", "to": "mods/defilade_cheat_menu/README.md"}],
  "backup": [{"file": "libsentry.windows.release.x86_64.dll", "to": "libsentry_orig.dll"}],
  "uninstall": {
    "restore": [{"from": "libsentry_orig.dll", "to": "libsentry.windows.release.x86_64.dll"}],
    "remove": ["mods/DefiladeSE", "mods/example_tactical_tweaks"]
  }
}
```

| 字段 | 说明 |
| --- | --- |
| `game` | Nexus game domain（`defilade`） |
| `mod_id` | Nexus mod id（正整数） |
| `file_id` | 可选；指定文件 id 时不查 `files.json`，直接取该文件；0/省略 = 最新 MAIN 文件 |
| `expect` | 上游 zip 解压后必须存在的相对路径（文件或目录，`/` 分隔）；缺任一 → 视为校验不过 → 回退。空压缩包也失败 |
| `remap` | `[{"from": "zip 内相对路径", "to": "安装到的相对路径"}]`（如上游 zip 根目录的 `README.md` 放进 mod 目录，避免和 DefiladeSE 的 README 冲突） |
| `backup` / `uninstall.restore` / `uninstall.remove` | 与组件 `manifest.json` 同形：替换前备份原版、卸载时还原/删除（DefiladeSE 的 `libsentry…dll` → `libsentry_orig.dll`；CheatMenu 直接删 `mods/defilade_cheat_menu`） |
| （可选）`strip_root` | 预留：上游 zip 若多一层包装目录，`ResolveNexusRoot` 会自动容忍**唯一**顶层目录（`expect` 在该目录下即可），不需要额外字段 |

**上游原包安装（无我们的 manifest.json）的做法**（`Core.BuildNexusManifest` / `ResolveNexusRoot`）：

- 解压到 `%TEMP%\SteamLAN_<随机>\nx_<id>\`；
- `expect` 校验（找不到则报「Nexus 包缺少预期文件（校验不过）：…」→ 回退 GitHub）；
- 枚举解压出的全部文件（跳过根下 `manifest.json`），`remap` 改名（大小写不敏感），生成 `files[].from → to`；
- `Backup`/`Restore`/`Remove` 取自 `nexus` 字段，`Requires` 取预设组件 `requires`，`Version` 记为 **Nexus 文件版本**（`files.json` 的 `version`/`mod_version`；如 mock 里的 `1.2.0`），`Source = "nexus"`；
- 交给现有的 `Core.ApplyInstall`（备份、覆盖文件、写 `SteamLAN_<id>.json`）。
- **版本差异**：Nexus 上的版本可能比我们 `components-v1` 里的 zip 新（例如 cheatmenu 我们打包的是 v1.1.4，Nexus 最新可能是更新版）。从 Nexus 装的就是那个版本；预设里的 `version` 只是展示值（详情弹窗/卡片仍显示预设版本），`SteamLAN_<id>.json` 的 `version` 记录实际装的 Nexus 文件版本。`installed_if` 按路径判断，不分来源；重复安装会覆盖（卸载按保存的 manifest 还原/删除）。
- **DefiladeSE 的 `libsentry_orig.dll`**：Nexus 原包根目录就是 `libsentry.windows.release.x86_64.dll` + `mods\DefiladeSE\...` + 示例 mod + `docs/`、`README.md`、`LICENSE`，和我们的 zip 布局一致，所以 `expect`/`backup`/`uninstall` 与 GitHub 包相同；安装后 DefiladeSE 原生日志会加载并链回原版 Sentry。
- **CheatMenu 的 README**：Nexus 原包根目录有 `README.md`（与 DefiladeSE 同名），`remap` 把它放到 `mods/defilade_cheat_menu/README.md`（与我们的 GitHub zip 布局一致）。

### 10.3 可复用 Nexus 客户端（`NexusClient`，C#）

- **认证**：请求头 `apikey: <key>` + `User-Agent: SteamLAN-Manager/1.4 (...)` + `Accept: application/json`。Key 来源优先级：
  1. 环境变量 `NEXUS_API_KEY`；
  2. `%APPDATA%\SteamLAN\settings.json` 的 `nexus_api_key`（GUI 标题栏「设置」对话框填写；密码框只显示圆点，界面只显示「已保存（长度 N，不回显）」，不写日志）。
- **API v1 端点**（base 默认 `https://api.nexusmods.com/v1`，可用 `STEAMLAN_NEXUS_API_BASE` 覆盖跑本地 mock）：
  - `GET /games/{game}/mods/{mod_id}/files.json` → `{"files":[{file_id,name,version,mod_version,file_name,category_id,category_name,uploaded_timestamp,is_primary,…}]}`：**免费账号的 API Key 也能调**（拿元数据/选最新 MAIN 文件）。
  - `GET /games/{game}/mods/{mod_id}/files/{file_id}.json`：文件元数据（指定 `file_id` 时用来补版本/文件名，失败不致命）。
  - `GET /games/{game}/mods/{mod_id}/files/{file_id}/download_link.json` → `[{"name","short_name","URI":"https://…"}]`（解析大小写不敏感：`URI`/`url` 都试）：**仅 Premium 账号可用**；免费账号返回 **HTTP 403** `{"code":403,"message":"You don't have permission to get download links from the API without visting nexusmods.com - this is for premium users only."}`。客户端把 403 转成中文原因并回退。
  - 客户端不会把 `apikey` 发给下载 CDN（拿到 `URI` 后只带 UA 下载）。
  - **重定向**：API 请求不自动跟随重定向，而是手动最多跟 3 跳；**跨 origin（协议/主机/端口不同）重定向时丢掉 `apikey` 头**，同 origin 才保留。这样即使 API 或 `STEAMLAN_NEXUS_API_BASE` 返回 302 到别的服务/CDN，Key 也不会被带过去。
  - **只选 MAIN**：`category_name = OLD_VERSION / ARCHIVED` 一律忽略（即使它同时 `category_id = 1`）；没有 MAIN 文件时报 `Nexus mod N 没有可用文件` → 回退 GitHub。
  - `files.json` 解析 `MaxJsonLength` 调到 16 MB；HTTP 错误响应体在 `using` 里读取并释放；下载链接/安装后的相对路径校验见 §4 与下面的路径安全说明。
  - **路径安全（zip-slip / 路径越界）**：组件 zip 不再用 `ZipFile.ExtractToDirectory`，而是 `Core.ExtractZipSafe` 逐条校验 entry 相对路径（`..`、绝对路径、盘符 → 抛 `组件路径越界（拒绝访问）：…`）；`ApplyInstall` / `ApplyUninstall` 的 `from`/`to`/`remove`/`restore`/`backup` 全部经 `Core.SafePath(baseDir, rel)`（`Path.GetFullPath` 后必须落在 base 目录内），并且在写入游戏目录之前先整体校验一遍（坏 manifest 不会留下半装状态；Nexus 侧越界/坏包会被 catch 后回退 GitHub）。
- **超时/错误**：API 请求超时默认 **10 秒**（`STEAMLAN_NEXUS_TIMEOUT_MS` 可改，下限 200ms）；HTTP 401/403/404/429/其他/超时/连接失败分别给出中文 `Nexus API …` / `Nexus 请求超时（N ms）` / `Nexus 连接失败：…`，并作为回退原因显示。
- **可复用**：任何组件只要在预设里加 `nexus` 块（`game`/`mod_id`/`expect`/`remap`/`backup`/`uninstall`）就走同一套客户端与安装逻辑，C# 里没有写死某个 mod 名；对应 GitHub 回退 zip 仍由 `url`/`size`/`sha256` 描述。
- **测试钩子**：`STEAMLAN_NEXUS_API_BASE`（本地 mock server）、`STEAMLAN_NEXUS_TIMEOUT_MS`、`NEXUS_API_KEY`；`%APPDATA%` 固定由 Windows 获取（测试时注意会读写真实 `%APPDATA%\SteamLAN\settings.json`，测完应清空）。
- **设置对话框**（标题栏「设置」按钮，`SettingsDialog` 560×330 → 700×412）：说明文字（免费/Premium 限制、回退规则）、当前状态、密码输入框、「保存」/「清除已保存的 Key」/「取消」。保存写 `%APPDATA%\SteamLAN\settings.json`；清除只删保存的 key（环境变量仍生效会提示）。详情弹窗多一行 `下载`：`Nexus 优先（mod X，失败回退 GitHub 仓库）`。

### 10.4 验证记录（2026-12-28，v1.4）

前提：`presets/defilade.json` 的 `defiladese`(`nexus.mod_id=3`) / `cheatmenu`(`nexus.mod_id=1`) 已 push 到 `main`（`c4aab28`）；`components-v1` 的回退资产仍用 v1.3 上传的两个 zip（未改）；测试副本 `D:\SteamLANTest\defilade_mods` 每次测前是 8 项原版状态、测后卸载回 8 项（原版 `libsentry` sha `ffe77c03…`）。

| 场景 | 命令 / 环境 | 结果 |
| --- | --- | --- |
| 无 Key（现状） | 本地 base `--install --components cheatmenu`，不设 `NEXUS_API_KEY` | rc=0；`Nexus 未配置 API Key → 使用 GitHub 仓库：…`；两个组件都从 GitHub 装（`SteamLAN_*.json` `"source":"github"`）；免依赖/自动加前置照旧 |
| 真实 Nexus API + 假 Key | `curl -H "apikey: fake-key-test" …/v1/games/defilade/mods/1/files.json` → `HTTP 401 {"message":"Please provide a valid API Key"}`；管理器 `NEXUS_API_KEY=fake-key-test` 安装 | rc=0，约 2s；`Nexus 失败（Nexus API 401：API Key 无效或未生效（Please provide a valid API Key））→ 回退 GitHub 仓库…`；回退安装成功 `source=github` |
| 保存的 Key（无 env） | `%APPDATA%\SteamLAN\settings.json` 写 `{"nexus_api_key":"saved-fake-key"}`，不设 env 安装 | 走 Nexus（日志 `Nexus 优先：mod 3…`）→ 401 → 回退 GitHub；说明保存的 Key 被读取并使用（测后清空 settings） |
| mock Nexus 成功 | 本地 Python mock（`STEAMLAN_NEXUS_API_BASE=http://127.0.0.1:18765`、`NEXUS_API_KEY=testpremiumkey`）；`files.json` 同时返回更新的 `OLD_VERSION`（999/888，时间戳更大）与 `MAIN`（111/222）；zip 用上游原包 `DefiladeSE_v1.3.0.zip` / `defilade-cheatmenu-v1.1.4.zip` | rc=0；日志选中 `MAIN`：`Nexus：mod 3 · file 222 v1.3.0 · DefiladeSE_v1.3.0.zip`、`Nexus：mod 1 · file 111 v1.2.0 · defilade-cheatmenu-mock.zip`，`已安装：…（来源：Nexus mod 3，file 222）` / `（来源：Nexus mod 1，file 111）`；mock 记录：`/games/defilade/mods/3/files.json testpremiumkey` → `…/files/222/download_link.json testpremiumkey` → `/files/DefiladeSE_v1.3.0.zip -`（下载不带 apikey），mod 1 同；装后：`libsentry…dll` 39,424 B（`e519d066…`）、`libsentry_orig.dll` 原版（`ffe77c03…`）、`mods\DefiladeSE\…`、`mods\example_tactical_tweaks\…`、`mods\defilade_cheat_menu\{main.gd,mod.json,README.md}`（根 `README.md` 被 remap 进 mod 目录）、`docs\MODDER_SDK_GUIDE.md`、`LICENSE`、根 `README.md`；`SteamLAN_cheatmenu.json` `"source":"nexus","version":"1.2.0","requires":["defiladese"]`（version 来自 Nexus 文件而非预设 1.1.4）；卸载全部 → 回到 8 项、`libsentry` 原版 sha |
| mock 403（Premium 限制） | mock `download_link` 返回 403 + 官方文案 | rc=0；`Nexus 失败（Nexus API 403：没有下载权限（…for premium users only.）；免费账号不能用 API 取下载链接，需要 Nexus Premium）→ 回退 GitHub 仓库…`；`source=github`；卸载回 8 项 |
| mock 超时 | mock 响应 sleep 5s，`STEAMLAN_NEXUS_TIMEOUT_MS=800` | rc=0，约 2s；`Nexus 失败（Nexus 请求超时（800 ms））→ 回退 GitHub 仓库…`；`source=github` |
| mock 坏包（校验不过） | `download_link` 指向缺预期文件的 zip | rc=0；`Nexus 失败（Nexus 包缺少预期文件（校验不过）：libsentry.windows.release.x86_64.dll / mods/defilade_cheat_menu/main.gd）→ 回退 GitHub 仓库…`；`source=github` |
| mock HTTP 500 | `files.json` 返回 500 `{"code":500,"message":"mock internal error"}` | rc=0；`Nexus 失败（Nexus API HTTP 500（mock internal error））→ 回退 GitHub 仓库…`；`source=github` |
| GUI 设置对话框 | 打开「设置」→ 输入 `abcd1234efgh5678`（显示为圆点）→ 保存；重开显示 `当前：已保存 API Key（长度 16，不回显）`；点「清除已保存的 Key」 | `%APPDATA%\SteamLAN\settings.json` 写入 `{"nexus_api_key":"abcd1234efgh5678"}` → 清除后 `{}`；截图 `docs/ui-manager-v1.4-settings.png` / `-settings-key.png` / `-settings-saved.png` |
| GUI 详情 | CheatMenu 详情弹窗（已安装状态） | 多出 `下载` 行 `Nexus 优先（mod 1，失败回退 GitHub 仓库）`；`docs/ui-manager-v1.4-details-cheatmenu.png` |
| 最终构建回归 · 无 Key | 最终 EXE（`a2beaba5…`），`STEAMLAN_PRESETS_BASE=<repo>\presets`，不设 `NEXUS_API_KEY`，`--install --dir D:\SteamLANTest\defilade_mods --components cheatmenu` | rc=0；`Nexus 未配置 API Key → 使用 GitHub 仓库：Defilade Cheat & Sandbox Menu…`；自动加前置 defiladese，两个都是 `来源：GitHub 仓库`、`SteamLAN_*.json` `"source":"github"`；`--uninstall` rc=0 → 副本回到 8 项、`libsentry` 原版 sha `ffe77c03…`；`%APPDATA%\SteamLAN\settings.json` 仍 `{}` |
| 最终构建回归 · mock Nexus 成功 | 同上 mock，`--install --components cheatmenu` | rc=0；mod 3 选 `file 222`、mod 1 选 `file 111`（`OLD_VERSION` 999/888 被忽略），`来源：Nexus mod 3，file 222` / `Nexus mod 1，file 111`；下载请求记录 `apikey=-`（只带 UA）；装后 16 项、`libsentry` `e519d066…`；卸载 → 8 项、`ffe77c03…` |
| 最终构建回归 · mock 403 | `download_link.json` 返回 403 + 官方文案 | rc=0；`Nexus 失败（Nexus API 403：没有下载权限（…premium users only.）；免费账号不能用 API 取下载链接，需要 Nexus Premium）→ 回退 GitHub 仓库…`；卸载回 8 项 |
| 最终构建回归 · 只有 OLD_VERSION/ARCHIVED（noMain） | mod 1 的 `files.json` 只含 `OLD_VERSION`（`category_id=1`）与 `ARCHIVED`（时间戳更大） | rc=0；mod 1：`Nexus 失败（Nexus mod 1 没有可用文件）→ 回退 GitHub 仓库…`（不会误选 OLD_VERSION/ARCHIVED）；mod 3 正常走 Nexus；卸载回 8 项 |
| 最终构建回归 · 302 跨域重定向（redir） | mock 对 `files.json` / `download_link.json` 回 `302 Location: http://localhost:18774/redirected/...`（不同主机名） | rc=0，Nexus 成功装两个 mod；mock 记录：原请求 `apikey=testpremiumkey host=127.0.0.1:18774`，跳转后 `/redirected/... apikey=- host=localhost:18774`（**Key 未随跨域重定向泄露**）；卸载回 8 项 |
| 最终构建回归 · zip-slip（zipslip） | mock `download_link` 指向的 zip 含 entry `../../evil_zip.txt` | rc=0；`Nexus 失败（组件路径越界（拒绝访问）：../../evil_zip.txt）→ 回退 GitHub 仓库…`；检查 `D:\SteamLANTest\evil_zip.txt`、`%TEMP%\evil_zip.txt`、`%TEMP%\opencode\v14\evil_zip.txt` 都不存在；卸载回 8 项 |
| 最终构建回归 · 预设 remap 越界（trav） | 临时 preset 副本把 cheatmenu `remap` 改 `to: ..\..\evil_readme.txt`、defiladese `remap` 改 `to: D:\evil_abs.txt`，mock Nexus 成功 | rc=0；两个组件都是 `Nexus 失败（组件路径越界（拒绝访问）：…）→ 回退 GitHub 仓库…` 后 `来源：GitHub 仓库`（越界目标没有写入；`D:\evil_abs.txt`、`D:\SteamLANTest\evil_readme.txt` 不存在）；卸载回 8 项 |

**没验证 / 说明**：没有真实 Premium API Key，所以真实 Nexus 成功下载（download_link → CDN）没跑；真实 API 只验证了 401（假 Key）。免费 Key 调 `files.json` 可用的结论来自 Nexus API 文档/社区（本机没有真实 Key；逻辑上即使 `files.json` 成功，`download_link` 403 也会回退）。mock 成功路径验证了完整安装/卸载/remap/备份；Nexus 上真实更新版本（如 cheatmenu 更新版）没实际下载（mock 用了 v1.1.4 原包但把版本号标为 1.2.0 验证记录）。

## 11. 管理器 EXE 自动更新（v1.4）

### 11.1 版本信息源：`manager/latest.json`

仓库根下 `manager/latest.json`（与 presets 同一组镜像：raw.githubusercontent → cdn.jsdelivr.net → github.com raw；`STEAMLAN_UPDATE_BASE` 可指向本地目录/URL 做离线/测试）：

```json
{
  "schema": 1,
  "version": "1.6",
  "url": "https://github.com/fdvecbtwdh/SteamLAN/releases/download/v1.6/SteamLAN-Manager-v1.6.exe",
  "mirror_url": "",
  "size": 170496,
  "sha256": "7c331e2b0f637017b1bb1b74ba054cea32e3bf532ba5fb3ecc532011ab66ac76",
  "notes": "v1.6：GitHub 镜像站兜底（国内直连不了也能拉 presets/组件/更新；镜像列表 manager/mirrors.json 可更新；设置里可切换 自动/关闭/自定义前缀）",
  "page": "https://github.com/fdvecbtwdh/SteamLAN/releases/latest"
}
```

| 字段 | 说明 |
| --- | --- |
| `version` | 最新版本号（数字点分，`1.4` / `1.4.1`；按数字逐段比较，`1.10 > 1.9`）；大于当前 `Core.Version` 才提示更新 |
| `url` | 新 EXE 主下载地址（GitHub Release 资产；也支持本地路径/URL 供测试） |
| `mirror_url` | 可选回退地址（`url` 失败/校验不符时再试）；可为空 |
| `size` / `sha256` | **必填**：新 EXE 的字节数（>0）/ sha256（64 位十六进制）。`Load()` 里校验格式（缺失/非法 → `[update] ERROR: manager/latest.json 缺少有效的 size` 或 `…sha256…`，rc=1，GUI 静默不提示）；下载后必须与实际文件完全一致，不符删掉临时文件并试下一个地址/报错，**绝不替换** |
| `notes` / `page` | 备注 / 发布页（CLI `--check-update` 打印 notes；GUI 暂只显示版本号） |

检查时机与行为：GUI 启动后 `Shown` 里异步拉取（不卡界面；失败静默）；有新版 → 标题栏右上角出现金色按钮 `发现新版本 vX.Y · 立即更新`（`_btnUpdate`，位置 566,49,210,23 逻辑像素）。`--check-update` CLI 打印结果；`--version` 打印 `SteamLAN Manager v1.6`。`STEAMLAN_UPDATE_DISABLE=1` 可关闭启动检查。`old exe` 清理：每次启动 `Core.CleanupOldExe()` 在命名互斥量（`SteamLAN_Manager_SelfUpdate`）保护下删除同目录 `<exe>.old` / `<exe>.old-*` / `<exe>.new`（上次自更新留下的）；如果另一个实例正在更新中（拿不到锁）就跳过清理；如果当前 EXE 缺失但 `.old` 在（替换中途崩溃），把 `.old` 改回原名。

### 11.2 更新流程（下载 → 校验 → 替换自身 → 重启）

1. 点「发现新版本 vX.Y · 立即更新」（`OnUpdateClick`）：锁定界面；后台创建 `%TEMP%\SteamLAN_update_<8位>\SteamLAN-Manager-vX.Y.exe`。
2. `UpdateClient.DownloadVerified`：先确认 `size > 0` 且 `sha256` 是 64 位十六进制（否则直接拒绝），再按 `url` → `mirror_url` 下载（带进度，标题按钮显示 `正在下载更新 vX.Y NN%`）；下载后必须 `实际字节数 == size` 且 `sha256` 一致；任一不符删掉临时文件并尝试下一个地址；都失败 → 错误。
3. `ApplySelfUpdate(staged)`（先拿命名互斥量 `SteamLAN_Manager_SelfUpdate`，最多等 5 秒；拿不到 → `另一个管理器实例正在更新，请稍后重试`，避免两个实例同时替换/清理）：
   - 当前 EXE 同目录先放一个 `<exe>.new`：`File.Copy(staged, <exe>.new, true)`（`%TEMP%` 和 EXE 可能不在同一个盘，`File.Move` 不能跨卷，所以先复制过去；这一步失败 = 没有目录写入权限，直接报错，旧 EXE 未动）；
   - 当前 EXE 路径（`Core.ExePath()`）改名为 `<exe>.old`（Windows 允许重命名正在运行的 exe）；
   - `<exe>.new` `File.Move` 到原路径（同目录同卷）；
   - `Process.Start` 拉起新 EXE（工作目录 = EXE 所在目录）；**启动失败**时把新 EXE 删掉、把 `.old` 改回原名再报 `启动新版本失败（已尝试还原当前版本）：…`，保证「当前版本不受影响」的说法成立；
   - 当前进程 `Environment.Exit(0)`；新进程启动时 `CleanupOldExe()` 删掉 `.old` / `.old-*` / `.new`（上次自更新残留）。
   - 任一步失败：如果旧 EXE 已改名且新 EXE 没写进去 → 立刻把 `.old` 改回原名（回滚）、删掉 `.new`；如果写新失败/启动失败 → 状态行红字 `✗ 更新失败：…（当前版本不受影响）`，按钮变 `重试更新 vX.Y`，当前进程继续运行、原 EXE 保持可用（`.old` 若残留会在下次启动被清理）。
4. 失败/断网：下载/校验失败只删临时文件，不会动当前 EXE；已验证 `exe` 哈希不变、无 `.old`、进程存活。
5. 跨卷：已验证 EXE 在 `D:`、`%TEMP%` 在 `C:` 时更新成功（`D:\SteamLANTest\v14app\SteamLAN-Manager-v1.4.exe` → v9.9）。

### 11.3 发版时怎么改（协调者发布 Release 时同步）

1. `python manager\build_manager.py` → `dist\SteamLAN-Manager-v1.4.exe`，记下 `total` 字节数与 `sha256`（csc 非确定性：**每次重建都不同**；如果重新构建，请用新 EXE 的实际值）。
2. 把该 EXE 上传为 GitHub Release 资产：`gh release create v1.4 dist\SteamLAN-Manager-v1.4.exe --title "v1.4 ..." --notes "..."`（URL 形如 `https://github.com/fdvecbtwdh/SteamLAN/releases/download/v1.4/SteamLAN-Manager-v1.4.exe`）。
3. 更新 `manager/latest.json`：`version`、`url`、`size`、`sha256`、`notes`（可选 `mirror_url` 指向备用下载），提交并 push 到 `main`（数据文件在 main 上管理器才拉得到）。
4. 已发布的旧版本管理器下次启动拉到 `latest.json` 版本号更大 → 按钮提示 → 自动更新。

### 11.4 验证记录（2026-12-28，v1.4）

构建：`python manager\build_manager.py` → `[done] …\dist\SteamLAN-Manager-v1.5.exe` / `total = 159744 bytes  sha256=25dd78aa79f128620991a729eec5f91da0d07023da40c8b82e46c2ac2b8dd6c1`（v1.5 窗口按钮改动）。

- `--version` → `SteamLAN Manager v1.6`。
- 真实 GitHub：`--check-update` → `[update] source=https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main current=1.4 latest=1.4 newer=0` / `[update] OK` rc=0（`manager/latest.json` 已 push main；最终构建 hash 的提交）。
- 本地假源：`STEAMLAN_UPDATE_BASE=<dir with manager/latest.json version=9.9 url=<fake exe> size sha256>` → `--check-update`：`[update] source=… current=1.4 latest=9.9 newer=1` + `url=… size=157696 sha256=84826a92… notes=本地测试用假版本 v9.9（自更新验证）` rc=0；不存在目录 → `[update] ERROR: 本地找不到文件：C:\no_such_dir_update\manager\latest.json` rc=1。
- 假源缺 `size`/`sha256`：`latest.json` 写 `"size": 0, "sha256": ""` → `[update] ERROR: manager/latest.json 缺少有效的 size` rc=1（`Load()` 拒绝不合规的更新信息）。
- **完整 GUI 自更新**（假版本 v9.9：把最终 `ManagerGui.cs` 复制到临时目录只把 `Core.Version` 从 `1.4` 改成 `9.9` 编译出 `SteamLAN-Manager-v9.9.exe`；当前 v1.4 EXE 复制到临时目录再启动，不碰 dist）：
  1. `STEAMLAN_UPDATE_BASE=<upd base>` 启动 → 标题栏出现 `发现新版本 v9.9 · 立即更新`（`docs/ui-manager-v1.4-update-available.png`）；
  2. 真实鼠标点该按钮 → 约 1–2s（本地文件复制）后：旧进程退出、新进程启动（新 PID，窗口标题 `SteamLAN 管理器`）、目录里只剩 `SteamLAN-Manager-v1.4.exe`（`.old` 已被新进程启动清理）、该文件已是 v9.9（`--version` → `SteamLAN Manager v9.9`）；新窗口副标题显示 `v9.9`、不再显示更新按钮（`docs/ui-manager-v1.4-updated.png`）。
- **跨卷自更新**（最终构建，EXE 在 `D:\SteamLANTest\v14app\`，`%TEMP%` 在 `C:`）：同上的假 v9.9 流程 → 旧进程 32452 退出、新进程 43668 启动、`D:\SteamLANTest\v14app` 只剩 `SteamLAN-Manager-v1.4.exe`（157,696 B，`.new`/`.old` 都无残留）、`--version` → `SteamLAN Manager v9.9`（验证 `File.Copy` 到同目录 `.new` 再替换，避免跨卷 `File.Move` 失败）。
- **镜像回退**：`latest.json` 的 `url` 指向不存在的文件、`mirror_url` 指向假 v9.9 → 同样更新成功（`--version` → v9.9），说明 `url` 失败后走 `mirror_url`。
- **失败/断网**：`url` 指向不存在文件 → 点更新后：状态行红字 `✗ 更新失败：下载更新失败：主地址：本地找不到组件文件：C:\no_such_dir_update\missing.exe（当前版本不受影响）`，按钮 `重试更新 v9.9`，旧进程存活；`app2\SteamLAN-Manager-v1.4.exe` 哈希不变（同 dist 最终构建 `a2beaba5…`）、目录里没有 `.old`；`docs/ui-manager-v1.4-update-failed.png`。
- **sha256 不符**：`latest.json` 的 `size` 正确但 `sha256` 写 64 个 0 → 点更新后：红字 `✗ 更新失败：下载更新失败：主地址：sha256 不一致（期望 0000…，实际 a2beaba5…）`，按钮 `重试更新 v9.9`，旧进程存活、EXE 哈希不变、无 `.old`。
- Big Walk（无 MOD 的预设）卡片高度修复也在这轮验证：`GetCompRect` 在 `nM == 0` 时让组件卡片占满右栏下方（最高 112 逻辑像素），长描述完整显示（`ui-manager-v1.4-update-available.png` 里 Big Walk 两张卡片）。

**没验证 / 说明**：真实 v1.4 GitHub Release 资产还没发（Release 由协调者发布；`latest.json` 里的 `url` 是约定地址，发布后即可用；当前 `--check-update` 因版本相同不会下载）。写入 Program Files 等只读目录的权限失败路径只看过代码（本机在临时可写目录测试）；`Process.Start` 失败的回滚分支与多实例互斥只做了代码审查，没有在真机上分别制造这两种失败；更新过程中关闭窗口没测。

## 12. GitHub 加速镜像（v1.6）

### 12.1 机制

国内直连不了 GitHub 时，所有走 GitHub 的访问（拉 `presets/index.json` + `presets/<id>.json` + `presets/tools.json`、拉 `manager/latest.json`、下载组件 zip（预设 `url` / `mirror_url`）、下载管理器更新 exe、Radmin VPN 的 GitHub 镜像）都自动按顺序尝试：

1. **直连**（`raw.githubusercontent.com` / `github.com` / `githubusercontent` 等）；
2. **GitLab 镜像（v2.5，直连之后第一备选源）**：仓库 raw 文件 → `https://gitlab.com/steamlan/SteamLAN/-/raw/main/<path>`；Release 附件 → `https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/<tag>/<file>`；`mirrors.json` 拉取候选同理（GitHub 直连 → GitLab → 前缀镜像 → raw CDN，另把 GitLab raw 作为兜底候选）；
3. 上次成功的镜像（同一会话记住上次成功的源，下次优先；但不会抢到直连/GitLab 前面）；
4. **前缀式镜像**（`prefix_mirrors`）：把原始 GitHub URL 整个接在前缀后面，例如 `https://gh-proxy.com/https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/defilade-lan-v1.zip`；raw 与 release 附件都适用；
5. **raw CDN 模板**（`raw_cdns`，只用于仓库 raw 文件，不能下 release 附件）：模板 + 仓库内路径，例如 `https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/presets/defilade.json`（另有 fastly / gcore）。

每个源带短超时（文本 6 秒、下载连接 8 秒、直连 12/30 秒）；失败、超时、返回错误页都换下一个源。**校验不变**：下载组件/安装包/更新 exe 时每个候选下载完都过 `size` + `sha256`，不符就删文件换下一个源；都失败时报错里列出每个源的结果（简短，如 `直连：…；gh-proxy.com 镜像：…`）。文本请求失败时 `presets`/`tools`/`latest` 的错误也会列每条源的结果；成功时界面/日志显示实际来源（GUI 顶部 `· 来自 gh-proxy.com 镜像`；安装日志 `来源：gh-proxy.com 镜像（下载：…）`；CLI `[presets] mirror=gh-proxy.com 镜像` / `[update] mirror=…`）。

### 12.2 `manager/mirrors.json`（可随时在仓库里更新，不用重发 EXE）

```json
{
  "schema": 1,
  "updated": "2026-12-31",
  "gitlab": {
    "raw_base": "https://gitlab.com/steamlan/SteamLAN/-/raw/main/",
    "package_url": "https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/{tag}/{file}"
  },
  "prefix_mirrors": [
    "https://gh-proxy.com/", "https://gh-proxy.org/", "https://fastgit.cc/",
    "https://ghproxy.imciel.com/", "https://github.ednovas.xyz/",
    "https://tvv.tw/", "https://xsadwsd.kdns.fr/", "https://gh.gh-proxy.cn/github/"
  ],
  "raw_cdns": [
    "https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/",
    "https://fastly.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/",
    "https://gcore.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/"
  ]
}
```

| 字段 | 说明 |
| --- | --- |
| `gitlab` | v2.5：`raw_base`（仓库 raw 模板，路径直接拼在后面；空路径=仓库根）与 `package_url`（Generic Package 模板，`{tag}` / `{file}` 替换）；直连之后最先尝试。缺省/非法时用 exe 内置同值 |
| `prefix_mirrors` | 前缀式镜像（`前缀 + 原始 GitHub URL`）；列表顺序 = 尝试顺序。只接受 http(s) |
| `raw_cdns` | 仓库 raw 文件的 CDN 模板（`模板 + 仓库内相对路径`，如 `presets/defilade.json`、`manager/latest.json`）；只用于仓库 raw 文件，不用于 release 附件 |
| `schema` / `updated` | 记录用 |

管理器内置一份与文件相同的默认列表（`GitHubMirror.DefaultPrefixes` / `DefaultRawCdns`）。首次需要走镜像的会话会尝试从各源拉 `manager/mirrors.json`（直连 → 前缀镜像 → raw CDN，5 秒/个），拿到就用最新列表，拿不到就用内置默认（不会因列表拉不到而失败）。已知失效的旧镜像（ghproxy.net、ghfast.top、ghproxy.cc、mirror.ghproxy.com、gitclone.com、moeyy.xyz、hub.gitmirror.com 等）不放进列表。

### 12.3 设置：GitHub 加速镜像

标题栏「设置」里新增三项（与 Nexus API Key 同对话框，`%APPDATA%\SteamLAN\settings.json`）：

| 选项 | settings.json | 行为 |
| --- | --- | --- |
| 自动（默认） | （不写 key） | 直连优先，失败自动走镜像 |
| 关闭（只直连） | `"github_mirror":"off"` | 只直连 GitHub，不走镜像 |
| 自定义前缀 | `"github_mirror":"custom"` + `"github_mirror_custom":"https://.../"` | 只走这个前缀（失败再试直连） |

设置对话框里还显示当前生效方式与镜像列表来源（内置默认 / mirrors.json）。测试钩子（环境变量）：`STEAMLAN_MIRROR_MODE`（auto/off/custom，覆盖设置）、`STEAMLAN_MIRROR_CUSTOM`、`STEAMLAN_GH_DIRECT_BLOCK=1`（模拟直连被墙，跳过所有直连候选）、`STEAMLAN_MIRROR_PREFIXES`（逗号分隔的前缀列表覆盖）、`STEAMLAN_GITLAB_RAW_BASE` / `STEAMLAN_GITLAB_PACKAGE_URL`（v2.5：覆盖 GitLab 地址，可指向不可用 host 验证旧兜底）、`STEAMLAN_UPDATE_ONLY_MIRROR=1`（v2.5：自更新下载跳过 `url` 只走 `mirror_url`）。

### 12.4 验证记录（2026-12-28，v1.6，最终构建 `7c331e2b…`，本机走系统代理）

| 场景 | 命令 / 环境 | 结果 |
| --- | --- | --- |
| 直连不可达 · presets | `STEAMLAN_GH_DIRECT_BLOCK=1 --scan`（不设 `STEAMLAN_PRESETS_BASE`） | rc=0；`[presets] source=https://gh-proxy.com/https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main count=2`、`[presets] mirror=gh-proxy.com 镜像`；2 个预设 + 51 个游戏正常列出（真实走 gh-proxy.com） |
| 直连不可达 · latest.json | `STEAMLAN_GH_DIRECT_BLOCK=1 --check-update` | rc=0；`[update] source=https://gh-proxy.com/…/main current=1.6 latest=1.5 newer=0`、`[update] mirror=gh-proxy.com 镜像` |
| 直连不可达 · 组件 zip | `STEAMLAN_GH_DIRECT_BLOCK=1 STEAMLAN_PRESETS_BASE=<repo>\presets --install --dir D:\SteamLANTest\defilade_mods --components lan`（lan zip 是 `github.com/…/releases/download/components-v1/…`） | rc=0，33s；日志 `来源：gh-proxy.com 镜像（下载：联机补丁（SteamLAN））`、`已安装…`；8→15 项；`--uninstall` rc=0 → 8 项；cheatmenu/defiladese 同样 `来源：gh-proxy.com 镜像`（两组件各出现一次） |
| 直连不可达 · 更新 exe（完整 GUI 自更新） | 本地假 `latest.json`：version=9.9、url=`https://github.com/fdvecbtwdh/SteamLAN/releases/download/v1.4/SteamLAN-Manager-v1.4.exe`（真实 release 资产，size 157696 / sha256 `a2beaba5…`），`STEAMLAN_UPDATE_BASE=<本地>` + `STEAMLAN_GH_DIRECT_BLOCK=1`，v1.6 复制到临时目录启动，点 `发现新版本 v9.9 · 立即更新` | 标题栏出现更新提示；点后经 gh-proxy.com 镜像下载并校验 size+sha256 → 替换并重启：旧 PID 33012 退出、新 PID 32248，目录只剩 `SteamLAN-Manager-v1.6.exe`（157,696 B，即下载到的 v1.4），`--version` → `SteamLAN Manager v1.4` |
| GUI 设置 | 「设置」对话框（`docs/ui-manager-v1.6-settings.png`） | 显示「GitHub 加速镜像」3 个选项（自动/关闭/自定义前缀）+ 说明 + 当前方式；点「自定义前缀」出现前缀输入框（默认 `https://gh-proxy.com/`）；取消后 `settings.json` 仍 `{}` |

**没验证 / 说明**：只在「直连被模拟禁用（`STEAMLAN_GH_DIRECT_BLOCK=1`）+ 真实 gh-proxy.com（本机经系统代理）」下验证了镜像路径；没有在真正被墙的网络上测，也**没有逐一测其它前缀镜像（gh-proxy.org / fastgit.cc / tvv.tw 等）是否仍可用**（它们来自 2026-12 的公开列表，失效的在 `manager/mirrors.json` 里删掉即可，不用重发 EXE）；raw CDN（jsDelivr）路径在直连可用时不会触发（`mirrors.json` 的读取顺序里它是前缀镜像之后的候选）；`presets/tools.json`（Radmin）与前缀镜像组合同理走 `RepoBases`/`DownloadToFile`，未单独跑 `--radmin-download`。
## 13. 验证记录（v1.1，2026-12-28）

测试副本 `D:\SteamLANTest\defilade_inst` = 原版目录 hardlink 拷贝（`Defilade.exe` / `.pck` 硬链，其余拷贝；`steam_api64.dll` = Valve 原版 319,128 B，sha256 `8de54d32508e216c…`）。**全程没碰正版目录** `D:\SteamLibrary\steamapps\common\Defilade`（验证后仍是 8 项、原版 sha `8de54d32…`）。

### 13.1 构建

```
[done] C:\Users\gusiy\orca\workspaces\SteamLAN\cowfish\dist\SteamLAN-Manager-v1.1.exe
       total = 88064 bytes  sha256=f6b8cecc90ab30377b7e11b09f950804d68b8533cd7daf5bc6cb1978c14a1e57

[lan] …\dist\defilade-lan-v1.zip     3730702 bytes  sha256=9fa31b8b91aed6ad70e33f66048632bfb83bc528c1b4bf3fe98c0eea5ada1da5  (6 files)
[zh]  …\dist\defilade-zh-v0.5.2.zip 23933236 bytes  sha256=2a5a9cf90bc34fa50f971df38d853eff2e80307d252c59e4c44daf7642972cf0  (22 files)
[presets] updated …\presets\defilade.json
```

### 13.2 GitHub 侧

- `gh release create components-v1 dist\defilade-lan-v1.zip dist\defilade-zh-v0.5.2.zip --latest=false` → `https://github.com/fdvecbtwdh/SteamLAN/releases/tag/components-v1`；`gh release list`：`components-v1`（非 Latest）、`v1.0`（Latest，保留）。
- `gh release view components-v1`：`defilade-lan-v1.zip 3730702`、`defilade-zh-v0.5.2.zip 23933236`。
- `curl -L …/components-v1/defilade-lan-v1.zip` → `200 3730702`，落盘 sha256 = `9fa31b8b…`（与预设一致）；zh → `HTTP/1.1 200 OK`、`Content-Length: 23933236`。
- `curl https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main/presets/index.json` / `presets/defilade.json` → 200，内容与仓库一致。

### 13.3 CLI（真实 GitHub，不设任何 env）

```
> SteamLAN-Manager-v1.1.exe --scan
[presets] source=https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main count=1
[preset] defilade appid=5246700 status=supported components=lan,zh
[scan] 5246700 | Defilade | supported:defilade | D:\SteamLibrary\steamapps\common\Defilade
[scan] 1478500 | Big Walk | unsupported | F:\SteamLibrary\steamapps\common\Big Walk
…（共 51 个游戏；库 C:\Program Files (x86)\Steam、D:\SteamLibrary、F:\SteamLibrary）

> SteamLAN-Manager-v1.1.exe --install --dir D:\SteamLANTest\defilade_inst --components lan,zh
（下载 lan 3.6 MB → 校验 → 解压 → 写入；下载 zh 22.8 MB → 校验 → 解压 → 写入）
[install] 安装完成
[install] OK                                                             rc=0，约 9 s
```

装完：18 项 = 8 个原文件（`steam_api64.dll` 换成 proxy）+ lan 新增 7 个（`steam_api64_orig.dll`、`steam_api64_valve_backup.dll`、`steam_settings\`、`SteamLAN_卸载.cmd`、`SteamLAN_uninstall.ps1`、`SteamLAN_lan.json`、`SteamLAN_安装信息.txt`）+ zh 新增 3 个（`hid.dll`、`defilade_zh\`、`SteamLAN_zh.json`）；`steam_settings\configs.user.ini` = `account_name=gusiy` / `account_steamid=76561198327211618` / `language=schinese`；`steam_api64.dll` sha `ca0cb9de…`（proxy）、`steam_api64_valve_backup.dll` = 原版 `8de54d32…`。

### 13.4 CLI（本地 base：`STEAMLAN_PRESETS_BASE=<repo>\presets` + `STEAMLAN_ASSETS_BASE=<repo>\dist`）

| 操作 | 结果 |
| --- | --- |
| `--scan` | rc=0；`[presets] source=<repo>\presets count=1` |
| `--install --components lan` | rc=0；15 项 = 8 个原文件（`steam_api64.dll` 换成 proxy `ca0cb9de…`）+ 7 个新增（`steam_api64_orig.dll`、`steam_api64_valve_backup.dll`、`steam_settings\`、`SteamLAN_lan.json`、`SteamLAN_卸载.cmd`、`SteamLAN_uninstall.ps1`、`SteamLAN_安装信息.txt`） |
| `--uninstall` | rc=0；回到 8 项，`steam_api64.dll` sha `8de54d32…` |
| `--install --components zh` | rc=0；12 项（8 + `hid.dll` + `defilade_zh\` + `SteamLAN_zh.json` + `SteamLAN_安装信息.txt`）；`steam_api64.dll` 未变 |
| `--uninstall` | rc=0；回到 8 项 |
| `--install`（不带 `--components`） | rc=0；装全部（lan+zh）→ 18 项；`SteamLAN_安装信息.txt` `components=lan,zh` |
| `--silent --components lan`（`--install` 别名） | rc=0；15 项，同 lan |
| `--install` + 预设 sha256 改成全 0 | rc=1；`[install] ERROR: 组件校验失败（sha256 不一致）：联机补丁（SteamLAN）`；目录保持 8 项 |
| `--install` 时 `Defilade.exe` 在跑 | rc=1；`[install] ERROR: Defilade 正在运行，请先关闭游戏再安装。` |
| `STEAMLAN_PRESETS_BASE=C:\no_such_dir` + `--scan` | rc=0；`[presets] ERROR: 本地找不到文件：C:\no_such_dir\presets\index.json`，51 个游戏全部 `unsupported` |
| 同上 + `--install` | rc=1；`[install] ERROR: 读取兼容列表失败：本地找不到文件：C:\no_such_dir\presets\index.json` |
| 全部卸载后 | 8 项，`steam_api64.dll` `8de54d32…`，无 `SteamLAN_*.json` / `SteamLAN_安装信息.txt` |

### 13.5 GUI（真实 GitHub，150% DPI，1200×810 截图）

1. 不设 env 启动（本机 51 个游戏）：Defilade 置顶「已支持」，右栏两张组件卡片默认勾选（`v1 · 3.6 MB`、`v0.5.2 · 22.8 MB`），右上 `预设 1 个 · 来自 GitHub`；`docs/ui-manager.png`。
2. `STEAMLAN_GAME_DIR=D:\SteamLANTest\defilade_inst` 启动 → 列表首项 `defilade_inst`（自定义目录）+ 原 `Defilade` 行（52 个游戏，其中已支持 2 个）→ 点「安装所选（2）」→ 约 20 s 后绿字 `✓ 安装完成：联机补丁（SteamLAN）、完整汉化 + 字体加粗（Defilade_zh v0.5.2）· Steam 切离线模式 → 启动游戏 → 多人游戏。`，两卡片显示「已安装」+「卸载」；目录 18 项、`SteamLAN_lan.json` + `SteamLAN_zh.json`、`steam_api64.dll` `ca0cb9de…`；`docs/ui-manager-installed.png`。
3. 点「全部卸载」→ 按钮变红「确认全部卸载」+ 黄字 `再点一次「确认全部卸载」：将卸载全部组件并还原原版文件。`（`docs/ui-manager-confirm.png`）→ 再点一次 → 目录回到 8 项、`steam_api64.dll` `8de54d32…`。
4. `STEAMLAN_PRESETS_BASE=C:\no_such_dir` 启动：右栏黄字提示 + 状态行红字 + 「安装所选」禁用（`docs/ui-manager-nopresets.png`）。

### 13.6 装好的测试副本启动游戏（真实 GitHub 装的 lan+zh）

带 `STEAMLAN_TRACE_FILE` 启动 `D:\SteamLANTest\defilade_inst\Defilade.exe`：

```
[Defilade_zh] 腳本自檢 95 檔，失敗 0，31272 ms
[steam] on: gusiy (76561198327211618), app 5246700
[gate] open: Steam has this account's copy (app 5246700)
[lobby] opened 109775241471893798
```

proxy trace：

```
=== steamlan proxy init pid=57520 orig_loaded=1 resolved=1064/1064
mm  CreateLobby(type=2, maxMembers=4) -> call …
nu  ConvertPingLocationToString(…, buf=…, size=1024) -> "fra=10+2" (len=8, …)
mm  SetLobbyMemberData(109775241471893798, "hplace", "fra=10+2")
```

## 14. 注意 / 没验证

- 所有安装/卸载测试都用 hardlink 测试副本 `D:\SteamLANTest\defilade_mods`（v1.3/v1.4 的测试命令从未把正版目录 `D:\SteamLibrary\steamapps\common\Defilade` 当 `--dir` 或 `STEAMLAN_GAME_DIR`）。注意：v1.4 截图时观察到正版 Defilade 目录里已有一套 v1.3 装的 4 个组件（`SteamLAN_安装信息.txt` `version=1.3 installed=2026-12-28 20:41:23 components=lan,zh,defiladese,cheatmenu`，不是本 worker 的测试命令写的——可能是协调者/主人验收时点的）；如不想保留，用管理器「全部卸载」即可还原 8 项原版文件。
- 「选择目录…」（FolderBrowserDialog）没有自动化点击；它和 `STEAMLAN_GAME_DIR` 走同一段「自定义目录」逻辑，后者已验证。
- 镜像回退：raw.githubusercontent 正常时不会走 jsDelivr / github.com；只观察到过一次 raw 失败时回退到 jsDelivr 的日志（`[presets] source=https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main count=1`）。没有模拟「三个镜像全挂」的界面状态（本地目录不存在的失败态已验证，提示文案一致）。
- `--uninstall` 时游戏在跑的拒绝逻辑（读 `SteamLAN_安装信息.txt` 的 `game_exe`）只看过代码，没有单独跑一次「装好后启动游戏再 `--uninstall`」。
- 一次装多个组件时，中途失败不回滚已装组件（重跑即可）。
- 管理器 EXE 的 v1.1 / v1.2 / v1.3 / v1.4 GitHub Release 由协调者发布；本分支只上传了组件 release `components-v1`（含 v1.3 的 defiladese / cheatmenu 资产）和 Radmin 镜像 release `radmin-vpn`（`presets/tools.json`、`presets/defilade.json` 的 nexus 字段、`manager/latest.json` 已 push 到 main）。
- v1.2 / v1.3 Radmin VPN 的没验证项见 §8.6（7）与 §8.7（5）：真机没跑真实安装器的静默安装/UAC；用打包器+MSI 取证与替身安装器端到端替代；「运行」按钮/运行状态已在本机真测（未运行→点运行→运行中）；本机现有 Radmin VPN（C:\Program Files (x86)\Radmin VPN，网卡 26.193.232.204）未被卸载或重装。
- v1.3 的没验证项见 §9.4 末尾：F9/F10 用 `PostMessage` 发键触发；详情弹窗「打开来源页」未点（避免弹浏览器）；cheatmenu 固定 v1.1.4（v1.4 起 Nexus 来源可装更新版本，但没真实 Premium Key 实测）。
- v1.4 的没验证项见 §10.4 末尾与 §11.4 末尾：真实 Nexus Premium 下载链接没实跑（真实 API 只测了 401；成功路径用本地 mock）；真实 v1.4 Release 资产未发布（`latest.json` 的 url 待协调者发版后生效）；只读目录（Program Files）更新失败路径只看代码（在临时可写目录测试）。
- v1.4 独立审查（reviewer）后补的加固：Nexus API 重定向改手动跟随、跨域丢 `apikey`（mock 302 验证）；`SafePath` 拒绝 `..`/绝对路径（remap 越界、zip-slip 两个 mock 验证）；自更新强制校验 `size > 0` 且 `sha256` 为 64 位十六进制（缺字段、sha 不符均验证）；`ApplyInstall` 先整体校验路径/文件再写入（Nexus 回退不会留半装文件）；`Process.Start` 失败时还原旧 EXE、多实例互斥量（这两个分支仅代码审查）；MAIN 选择严格忽略 OLD_VERSION/ARCHIVED（`noMain` mock 验证）；`files.json` 的 `MaxJsonLength` 调到 16 MB。
- MOD 区块折叠状态只存在内存里（每次启动默认展开），不写入配置；左侧游戏列表没有改动（`STEAMLAN_GAME_DIR` 仍只作为测试用的「自定义目录」条目，正常启动不会出现）。
- Big Walk 已支持：`presets/bigwalk.json`（组件 `eos`、`steam`）与 `bigwalk-eos-v1.zip` / `bigwalk-steam-v1.zip`，说明见 [`docs/bigwalk-eos.md`](bigwalk-eos.md)；管理器 CLI 装/卸和双开联机已在测试副本验证。
- Scam With Your Friends 已支持：`presets/scamwithfriends.json`（组件 `b1`（B1 门禁绕过补丁，`scamwithfriends-b1-v1.zip`）+ `lan`（通用 `steam-base-v1.zip`，`target_dir=Scam With Your Friends_Data/Plugins/x86_64`）+ `byok`（OpenRouter BYOK 开关，`scamwithfriends-byok-v1.zip`：根级组件，改 `ScriptsAssDef.dll` 的 `HostAiSettings.get_OpenRouterByokEnabled` → `true`，并补 `StreamingAssets\kolkata-json\core-prompts\system-prompt.schema.json`；备份原版为 `ScriptsAssDef_orig.dll`，卸载还原）），说明与运行时记录见 [`docs/scamwithfriends-kolkataapi.md`](scamwithfriends-kolkataapi.md) §9 与 [`docs/scamwithfriends-ai-service.md`](scamwithfriends-ai-service.md) §7；管理器 CLI 装/卸 + 同机双开联机（大厅/P2P/开局/移动同步）已在测试副本验证；`byok` 只做了静态验证 + 正版目录装/卸（未启动游戏做运行时验证）。
- GUI 里不能改昵称（用 `STEAMLAN_NICK` 或 Windows 用户名）；装好后要改就改 `steam_settings\configs.user.ini`。
- 旧版 `installer/install.ps1` / `stub.cmd` 仍是 v1.0 原样（legacy，不再参与构建）；`installer/uninstall.ps1` 仍被 lan 组件打包成 `SteamLAN_uninstall.ps1` 拷进游戏目录。

## 15. v1.7：静态侦察器 + 通用基座 + 预设 schema 扩展（2026-12-29）

> 对应 `docs/universal-method.md` 阶段 A/B/E。代码：`manager/GameAnalyzer.cs`（新增）+ `manager/ManagerGui.cs`（CLI `--analyse`、`${APPID}`/`${DLC}`、UI「分析这个游戏」）+ `manager/build_components.py`（`--only base`）+ `tools/fetch_dlc_list.py`。产物：`SteamLAN-Manager-v1.8.exe`（215,552 B，sha256 `322036d07a6ae45507ed43a6821c77432035c8593fbe1c07c2edf4a2d8cf80aa`，已发 Release `v1.8` 并更新 `manager/latest.json`；v1.7 为 215,040 B / `62389ba6…`）、`components-v1/steam-base-v1.zip`（3,734,627 B，sha256 `372218c7a1f91cd8f5c33d5248d9a180e7e703910eff59de09383df4eb626656`）。

### 15.1 静态侦察器（`--analyse`，只读）

```
SteamLAN-Manager-v1.7.exe --analyse --dir <游戏目录> [--appid <id>] [--json]
SteamLAN-Manager-v1.7.exe --analyse --appid <id>        # 从本机 Steam 库解析目录
```

- 输入：任意游戏目录；`--dir` 省略时用 `--appid`（找本机 Steam 库）或 `STEAMLAN_GAME_DIR`；appid 缺省时从 `steam_appid.txt` / Steam 库目录反查。
- 输出：文本报告（每行 `[analyse] …`，末行 `[analyse] OK`，退出码 0；失败 `[analyse] ERROR: …` rc=1）或 `--json`（纯 JSON：`ok/dir/appid/engine/engines/anticheat/libs/steam_api/eos/nosteam/imports/steam_interfaces/markers/store_name/store_categories/store_genres/store_note/method/confidence/reason/candidates/flags/evidence`）。
- 侦察内容：
  - **引擎**（`engine`/`engines`）：Unity（`UnityPlayer.dll`、`GameAssembly.dll` → Unity IL2CPP、`*_Data/`）、Unreal（`*-Win64-Shipping.exe`、`*.pak`、`UnrealEngine` 串）、Godot（`*.pck`、`"Godot Engine"` 串——大 exe 用分块流式扫描，不落盘）、Java（`jre*` + `*.jar`）、GameMaker（`data.win`）、Source（`gameinfo.txt` + `*.vpk`）、Ren'Py（`*.rpa`）、LÖVE（`*.love`）、.NET（`Assembly-CSharp.dll` / `mscoree.dll` / CLR 头）、Native。
  - **PE 导入表**（自实现 PE32/PE32+ 解析，跳过系统 DLL）：谁导入了 `steam_api64.dll` / `steam_api.dll` / `EOSSDK*` / `Photon*` / `RakNet*` / `ENet*` / `Lidgren*` 等，列出了哪些 Steam 接口函数（`SteamAPI_ISteamMatchmaking_*`、`SteamAPI_ISteamNetworkingSockets_*` …）；`.bind` 节 → `flags` 记 SteamStub DRM。
  - **字符串扫描**（exe/dll，>20 MB 的读头+尾，根 exe 再流式扫引擎串；**不扫 Valve 的 `steam_api64.dll` 本体**，避免它自带的全部导出名污染判断）：Steam 接口版本名（`SteamMatchMaking009`、`SteamNetworkingSockets013`、`SteamAPI_ISteamNetworkingSockets_ConnectP2P`; 接口族 `Matchmaking / MatchmakingServers / NetworkingSockets / NetworkingMessages / Networking (legacy) / NetworkingUtils / GameServer / Friends / UGC / UserStats / RemoteStorage / Apps`）、P2P/IP 标记（`ConnectP2P`、`CreateListenSocketP2P`、`ConnectByIPAddress`、`CreateListenSocketIP`）、`-nosteam` / `*NoSteam*`、EOS 标记（`EOS_Lobby/Sessions/P2P/Connect/Platform_Create/AntiCheat`）、第三方库（Photon / Mirror / FishNet / Netcode for GameObjects / Facepunch.Steamworks / Lidgren / RakNet / ENet / LiteNetLib / KCP / Telepathy）。
  - **反作弊**：文件名/字符串（`EasyAntiCheat*`、`EOS_AntiCheat`、`BattlEye*`/`BEService`/`BEDaisy`、`start_protected_game.exe`、`GameGuard`/`nProtect`/`XignCode`、`Vanguard`/`vgk.sys`、`FACEIT`、`PunkBuster` …）→ 进 `anticheat` 并直接判 **S7**。
  - **Steam 商店 API（可选）**：`https://store.steampowered.com/api/appdetails?appids=<id>&l=english&cc=us`（超时 6s；走 `STEAMLAN_PROXY`/系统代理；成功缓存 7 天到 `%LOCALAPPDATA%\SteamLAN\store_cache\<appid>.json`；失败只写 `store_note` 不卡住；`STEAMLAN_ANALYSE_NO_STORE=1` 可关闭）。取 `name/categories/genres`（LAN 标签、Multi-player、Online Co-op 等参与判型）。appdetails 不提供用户 tags。
  - **额外**：报告 `steam_api64.dll` 自身字符串/导出是否含 Matchmaking/NetworkingSockets/Networking/GameServer（仅作存在性参考，不计入游戏调用）。
- **判型规则**（`method` = S1–S7、`confidence` 0–100、`reason` 一句话、`candidates` 备选）：
  1. 有反作弊 → **S7**（92）。
  2. `EOSSDK` 在位（DLL/导入/字符串）→ **S4**（82 有 EOS Lobby/Sessions/P2P 标记；62 仅 DLL）。
  3. Photon → **S5**（84）。
  4. Steam 系（有 steam_api）：
     - `NetworkingSockets` + `ConnectP2P`/`CreateListenSocketP2P` → **S1**（86；同时有 IP 标记给 S2 候选）；
     - `NetworkingSockets` + `ConnectByIPAddress`/`CreateListenSocketIP` → **S2**（80）；
     - 有 Matchmaking/MatchmakingServers（或 SNS 字符串）**且**有游戏自有传输库（RakNet/ENet/Lidgren/Mirror/Facepunch/FishNet/NGO/LiteNetLib/KCP/Telepathy）：若有 `-nosteam`/NoSteam 模块或商店 LAN 标签 → **S6**（72，候选 S3）；否则 → **S3**（74）；
     - 有 Steam 联机接口但无自有传输库 → S1（66，有 SNS/legacy 网络接口）或 S3（62）；
     - 有自有传输库但无 Steam 联机接口 → **S6**（64）；
     - 什么都没有：商店仅单人 → **S7**（60）；商店有在线多人/合作 → S3（42，需动态侦察）；否则 S7（42）。
  5. 无 Steam/EOS/Photon：有自有传输库 → **S6**（60，有在线标签时 S5 候选）；有在线多人标签无库 → S5（45）；否则 S7（52）。
- **UI**：主窗口底部新增按钮 **「分析这个游戏」**（`FlatButton _btnAnalyse`，位于「全部卸载」与「关闭」之间；分析中显示「正在分析…」并锁住其它操作）→ 后台线程跑 `GameAnalyzer.Analyse`（带商店查询）→ 弹窗 `AnalyseDialog`（标题 + 引擎、类型徽章 `S6 · 72%`、判型理由、可滚动只读报告全文；Esc/Enter/关闭按钮关闭）。
- 反误报处理（2026-12-29 批量扫本机后加固）：① 不扫 `steam_api64.dll` 本体；② 识别「Steam API 实现/模拟器 DLL」（导出表里 `SteamAPI_*`/`SteamInternal_*` ≥ 20 个，或文件名是 `version.dll`/`winmm.dll`/`dinput8.dll`/`Juij_Steam.dll`/`*steam_api*`/`*goldberg*` 等代理名）→ 跳过它的字符串（这类 DLL 导出表天然含所有 Steam 接口名，本机 ETS2 目录里就有 `Juij_Steam.dll`/`version.dll`/`winmm.dll`）；③ Unity 托管 DLL（`Assembly-CSharp.dll`、`*/managed/*`）不做接口/标记/反作弊字符串判定（Steamworks.NET 的 NativeMethods 全表会让所有 Unity+Steam 游戏看起来都调了 Matchmaking）；④ 大文件全量分块扫描（16 MB/块，根 exe/`*-Win64-Shipping.exe` 上限 450 MB）——DRG 的 `FSD-Win64-Shipping.exe`（110 MB）里的 `SteamMatchMaking009`/`SteamNetworking006` 在文件中间，旧的头+尾窗口会漏；⑤ 反作弊文件名模式收紧（`nprotect` 误中 `spawnprotectionbuff.zip`、`vanguard` 误中 `ENG_vanguard_*.txt`）；⑥ `.pak` 只在 `Content/Paks/` 下才算 Unreal（`cef.pak` 不再把 HOI4 判成 Unreal）。
- 实测（2026-12-29）：PZ → `Java / S6 72%`（S3 候选 72%）；Defilade → `Godot / S1 86%`；DRG → `Unreal Engine / S1 66%`；Barotrauma → `Native / S6 64%`（Facepunch.Steamworks + Lidgren）；Ready Or Not / Subnautica2 / Big Walk → `S4`（EOS）；Draw & Guess / Worst Class Ever → `Unity / S6 64%`（Mirror + Telepathy；实际 Draw & Guess 依赖官方服务器登录 → 实测定性 S5）；完整表见 `docs/universal-rollout.md`。

### 15.2 通用基座组件 `steam-base-v1.zip`（`components-v1`）

- 构建：`python manager\build_components.py --only base`（输入 `src/proxy/gen/steam_api64.dll` + gbe_fork + `installer/assets/steam_settings/steam_interfaces.txt`；zip 条目时间戳固定，字节可复现）。
- 内容（3 个 payload + manifest）：`steam_api64.dll`（SteamLAN proxy，470,528 B——导出补齐到 1282 个：原 1064 个新版 Valve 导出 + gbe_fork 里额外的 218 个旧导出如 `SteamAPI_Init`，DST 这类老 Steamworks 游戏需要）、`steam_api64_orig.dll`（gbe_fork，11,235,240 B）、`steam_settings/steam_interfaces.txt`。
- `manifest.json`：`id: "lan"`、`game: "*"`；`generate` 模板：`steam_settings/steam_appid.txt` = `${APPID}`、`steam_settings/configs.user.ini` = `account_name=${NICK}` / `account_steamid=${STEAMID}` / `language=schinese`、`steam_settings/configs.app.ini` = `[app::dlcs]` + `unlock_all=${DLC_UNLOCK_ALL}` + `${DLC}`（v1.8，见 §15.5）；`backup`：`steam_api64.dll` → `steam_api64_valve_backup.dll`；`uninstall.restore` 还原；`uninstall.remove`：`steam_api64_orig.dll`、`steam_settings`（不含 Defilade 专属卸载脚本）。
- 管理器新模板变量：`generate[].template` 里的 **`${APPID}`** 替换为当前预设的 `appid`（`ApplyInstall(..., preset.AppId)`）。
- 任何 Steam 游戏预设的组件：`id: "lan"`、`url: https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/steam-base-v1.zip`、`size: 3734627`、`sha256: 372218c7a1f91cd8f5c33d5248d9a180e7e703910eff59de09383df4eb626656`、`installed_if: ["steam_api64_orig.dll", "steam_settings/steam_appid.txt"]`。
- **组件 `target_dir`（v1.7）**：如果游戏的 `steam_api64.dll` 不在根目录（Unreal: `Engine/Binaries/ThirdParty/Steamworks/Steamv151/Win64`；ETS2: `bin/win_x64`；Cosmoteer: `Bin`；Unity 插件目录 `*_Data/Plugins/x86_64`…），在预设组件里写 `"target_dir": "<相对游戏根目录>"`。安装时 manifest 的所有落点（`files[].to`、`generate[].to`、`backup`/`restore`/`remove`）都自动加这个前缀，并**以带前缀的路径写进 `SteamLAN_<id>.json`**（卸载不需要知道 target_dir）；`installed_if` 也要自己带前缀（如 `Engine/.../Win64/steam_api64_orig.dll`）。`target_dir` 同样经 `SafePath` 校验不能越界。
- 旧的 `defilade-lan-v1.zip` 不动（Defilade 仍用它）；新游戏一律用基座。

### 15.3 预设 schema 扩展（`presets/<id>.json`，可选字段，管理器当前不解析但保留给侦察器/生成器/文档）

| 字段 | 说明 |
| --- | --- |
| `match` | 对象：`files`（特征文件）/ `imports`（被导入的联网 DLL）/ `tags`（商店类别）——给「未知游戏 → 自动匹配预设」用 |
| `method` | 判型 `S1`…`S7`（可写 `S6` 主类型；备注写 `notes`） |
| `engine` | 引擎描述，如 `Unity（IL2CPP）`、`Godot`、`Java (LibGDX)` |
| `tested_version` | 实测的游戏版本（含日期 / 原版 dll 大小），失效后重新侦察 |
| `verified` | 实测日期 `YYYY-MM-DD`（空/省略 = 未实测） |
| `notes` | 特殊处理（如 `-nosteam`、`offline.txt`、卸载注意） |

组件（`components[]`）v1.7 新增可选字段：

| 字段 | 说明 |
| --- | --- |
| `target_dir` | 组件文件/生成的子目录前缀（相对游戏根目录；基座装在非根目录的游戏用，见 §15.2）。`installed_if` 仍按带前缀的相对路径写；已用 DRG（`Engine/Binaries/ThirdParty/Steamworks/Steamv151/Win64`）验证装/卸（`--install --game drg` → 文件落点/备份/`steam_appid.txt=548430` 正确；`--uninstall` 还原原版 sha256 `CA1FA9A7…`） |
| `verified`（preset 级） | 只有真正做完联机实测才写日期；只验证了离线启动的留空并在 `notes` 说明 |

preset 顶层 v1.8 新增可选字段：

| 字段 | 说明 |
| --- | --- |
| `dlc` | DLC 列表（数组）：每项 `"<appid>"` 或 `"<appid>=<Name>"`（见 §15.5）；生成 `steam_settings/configs.app.ini` 的 `ID=Name` 行 |
| `dlc_unlock_all` | 布尔（可选）：`[app::dlcs] unlock_all`。省略时：无 `dlc` 列表 = `1`（gbe 默认，所有 DLC 都算拥有，保持旧行为）；有 `dlc` 列表 = `0`（只报列表里的 DLC） |

- 示例：`presets/_template.json`（新游戏复制改字段；**不要**登记到 `presets/index.json`）。
- `presets/pz.json` 为第一个按此 schema 写的新预设（PZ 试点，见 `docs/pilot-projectzomboid.md`）；`presets/index.json` 已加入 `pz`（`defilade`、`bigwalk`、`pz`）。

### 15.4 验证记录（2026-12-29）

- `python manager\build_manager.py` → `dist\SteamLAN-Manager-v1.7.exe`（csc 退出码 0）。
- `SteamLAN-Manager-v1.7.exe --version` → `SteamLAN Manager v1.7`。
- `--analyse --dir … --json`：`python -m json.tool` 可解析（Defilade → `S1 86%`、engine `Godot`；PZ → `S6 72%`、engine `Java`、`nosteam=true`）。
- `--analyse --appid 108600`（不给 `--dir`，从 Steam 库解析）→ 与 `--dir` 结果一致。
- 基座：`python manager\build_components.py --only base` → 3,734,577 B / sha256 `ddc4acfc…`；上传 `components-v1`（新资产，不覆盖已有 6 个组件；初版 3,727,707 B / 7399… 后因 DST 旧导出缺失重建并 `--clobber` 覆盖自己这一份）；`gh release view components-v1` 列出 7 个资产。
- 管理器 Release：`gh release create v1.7 dist\SteamLAN-Manager-v1.7.exe`（215,040 B，sha256 `62389ba6…`）；v1.8 复测 DLC 时再发 `gh release create v1.8 dist\SteamLAN-Manager-v1.8.exe`（Latest，215,552 B，sha256 `322036d0…`），`manager/latest.json` 指到 `v1.8/SteamLAN-Manager-v1.8.exe`。
- v1.8 基座 `steam-base-v1.zip`：新增 generate `steam_settings/configs.app.ini`（模板 `[app::dlcs]\r\nunlock_all=${DLC_UNLOCK_ALL}\r\n${DLC}\r\n`）；重新上传 `components-v1`（`--clobber` 只覆盖 `steam-base-v1.zip` 自己，其他 6 个资产没动）。
- 管理器装/卸（本地 `STEAMLAN_PRESETS_BASE` + `STEAMLAN_ASSETS_BASE=dist`，作用于 `D:\SteamLANTest\pz_test` / `pz_test2` 轻量副本）：`--install --game pz --components lan --nick PZHost` → `OK`；`steam_settings/steam_appid.txt` 内容 `108600`（`${APPID}` 生效）；`--uninstall` → `OK` 且 `steam_api64.dll` sha256 还原为原版 `E082BF5C…`。
- 未验证：UI「分析这个游戏」按钮/弹窗和 `AnalyseDialog` 只编译通过（合成鼠标点击在本机被拦截，GUI 自动化没跑）；`--analyse` 对未安装 / 无 appid 目录的表现只看代码；商店 API 失败分支未逐条模拟（`STEAMLAN_ANALYSE_NO_STORE=1` 可跳过）。

### 15.5 v1.8：gbe_fork DLC 列表（preset `dlc` → `steam_settings/configs.app.ini`）

> 试点记录：[`docs/pilot-hoi4.md`](pilot-hoi4.md)。代码：`ManagerGui.cs`（`Preset.Dlc`/`DlcUnlockAll`/`DlcLines()`/`DlcUnlockAllText()`、`ApplyInstall` 的 `${DLC}`/`${DLC_UNLOCK_ALL}`）、`build_components.py`（基座新增 generate）、`tools/fetch_dlc_list.py`、`presets/hoi4.json`。

- **gbe_fork 文件与格式（release-2026_09_27，查证 + 实测）**：DLC 列表在 `steam_settings/configs.app.ini` 的 `[app::dlcs]` 段（**不存在** `DLC.txt` 支持；DLL 字符串含 `configs.app.ini`/`app::dlcs`/`unlock_all`，release 的 `steam_settings.EXAMPLE/configs.app.EXAMPLE.ini` 写明格式）：

  ```ini
  [app::dlcs]
  unlock_all=0            ; 1=所有 DLC 都报已拥有（gbe 默认）；0=只报下面列出的
  1234=DLCNAME            ; 每行 ID=name
  ```

  gbe 源码：`BIsDlcInstalled` → `settings->hasDLC()`（`unlock_all` 或列表里该项 `available`）；`GetDLCCount` = 列表条数；`BGetDLCDataByIndex` 返回 `ID`/`available`/`name`；`BIsSubscribedApp`/`BIsAppInstalled`/`GetEarliestPurchaseUnixTime` 也认列表里的 DLC。实测 probe：`GetDLCCount=65`、`BGetDLCDataByIndex` ok、`BIsDlcInstalled(460550/4758580)=True`、未列出的 id=False；只写 `unlock_all=0` 无列表时 `GetDLCCount=0` 且 HOI4 订阅文案变化。
- **模板变量（`generate[].template`）**：`${DLC}` = preset `dlc` 拼成的 `ID=Name\r\n…`（Name 缺省 `DLC <id>`）；`${DLC_UNLOCK_ALL}` = `0`/`1`（规则见 §15.3）。管理器在 `ApplyInstall` 里按当前 preset 替换后再写入。
- **基座**：`steam-base-v1.zip` 新 generate：`steam_settings/configs.app.ini` 模板 `[app::dlcs]\r\nunlock_all=${DLC_UNLOCK_ALL}\r\n${DLC}\r\n`。没有 `dlc` 字段的预设 → `unlock_all=1` + 空列表（= gbe 默认，行为与 v1.7 前一致）。
- **DLC id 从哪来**：`python tools/fetch_dlc_list.py <appid>` → 调 Steam 商店 `appdetails?appids=<appid>&l=english` 取 `data.dlc` 数组，再逐个 `filters=basic` 取名字，输出 `["<id>=<Name>", …]`（7 天缓存，尊重 `HTTPS_PROXY`/`STEAMLAN_PROXY`；`--no-names` 只输出 id）。HOI4 的 store `dlc` 只有 29 个，游戏目录 `dlc/*/*.dlc` 里还有 `steam_id` 40 个（老 unit pack / preorder bonus），与已知 id 并集 → `presets/hoi4.json` 的 65 个。
- **HOI4 复测（2026-12-29）**：副本 `hoi4_dlc_test` → `--install --game hoi4` → `configs.app.ini` 67 行（unlock_all=0 + 65 个）→ `Active DLC Count: 40`（原版 Juij 破解只有 8）、`error.log` 23 条 `Could not find DLC … in store backend` 消失；红色警告框仍在（原版破解上也有，根因是本地 DLC 文件 checksum 不符，见 pilot-hoi4.md）；`--uninstall` 还原原版 sha256 `F1EB58…`。
- **未验证**：其它游戏用 `dlc` 的效果；`dlc_unlock_all=true` 分支（只测了默认与显式列表）；HOI4 联机（S1 大厅）未测。

## 16. v1.9：管理器里的「未知游戏」流程（分析 → 推荐 → 自动/手动尝试 → 还原/草稿）

> 2026-12-29。代码：`manager/TryFlow.cs`（新增，通用基座/临时预设/草稿/启动）、`manager/ManagerGui.cs`（AnalyseDialog 改成可交互面板 + 新增 ManualTryDialog + CLI `--try`）、`manager/GameAnalyzer.cs`（新增 `steam_api_dir` / `eos_dir` / `main_exe` / `recommend` / `recommend_text`）、`manager/build_components.py`（`--only eosbase` 生成 `eos-base-v1.zip`）。产物：`SteamLAN-Manager-v1.9.exe`（242,688 B，sha256 `edef01096901df25f6d6a7c55d6e880e2ffeba4aebab97d232462940748468d9`，Release `v1.9` + `manager/latest.json`）、`components-v1/eos-base-v1.zip`（704,220 B，sha256 `5d48c1117e6b4aaeba542328509a67ea60353b46f6ef9f83d05620eb10f14dc3`）。

### 16.1 UI 入口与流程

1. **左侧列表**：所有 Steam 库游戏一直都在列表里（已支持在前、带「已支持」徽章；没有预设的标「未支持」，也可用「选择目录…」/ `STEAMLAN_GAME_DIR` 加非 Steam 目录）。
2. 选中**未知游戏** → 右栏提示「这个游戏还没有 SteamLAN 预设（未知 / 未支持）…点下方「分析这个游戏」…」→ 点底部 **「分析这个游戏」**（或对已支持游戏看只读报告）。
3. **`AnalyseDialog`（v1.9 起是「分析 / 尝试」面板）**：
   - 顶部：`分析 / 尝试未知游戏 — <名称> · <引擎>`、判型徽章（`S6 · 64%`）、一句话理由、绿色/黄色**推荐方法**行（`res.recommend_text`）；
   - 中部：只读报告（文本分析全文，含 `steam_api_dir` / `eos_dir` / `main_exe` / `recommend`）；
   - 按钮：**自动尝试（推荐）**、**手动尝试…**、**卸载 / 还原**（有已装 SteamLAN 组件时才出现）、**启动游戏**、**保存为预设草稿**、**关闭**；底部状态行显示进度/结果。
   - 判型 → 推荐（`GameAnalyzer.Recommend`）：S1/S2/S3 → `steam`（通用基座 steam-base：离线 + gbe 局域网）；S4 → `eos`（EOS 基座）；S6 → `offline`（仅离线 steam-base；原生 LAN/IP 直连直接用）；S5/S7 → `none`（不建议，「自动尝试」置灰/提示原因）。
4. **自动尝试（推荐）**：按推荐方法调用 `TryFlow.Install` —— 用静态侦察结果构造一个**临时 `Preset`**（`id=sanitize(目录名)`、`appid=Steam AppID`、`game_exe=main_exe`、单个组件 `lan`/`eos`、`target_dir = steam_api_dir`/`eos_dir`），然后走**现有** `Core.InstallComponents`（下载/校验 size+sha256 → 解压 → 读 manifest → backup 原文件 → 写文件/`generate` `${APPID}` `${DLC}` → 写 `SteamLAN_<id>.json`）。因此和正常安装一样：`steam_api64.dll` 自动备份为 `steam_api64_valve_backup.dll`、EOS 原版 `EOSSDK-Win64-Shipping.dll` 备份为 `EOSSDK-Win64-Shipping_valve_backup.dll`，可一键还原。
   - 直接对**已安装的游戏目录**安装（用户要求：空间不足就在已下载文件上直接测）；未检测到 Steam AppID（自定义目录且无 `steam_appid.txt`）时自动尝试会提示改用「手动尝试…」填 AppID。
   - 成功状态：`✓ 已安装基座（可一键「卸载 / 还原」回原版）。点「启动游戏」试试，成功后「保存为预设草稿」。`
5. **手动尝试…（`ManualTryDialog`）**：单选 5 种：
   - ① 仅离线（steam-base 离线身份；原生 LAN/IP 直连可直接用）
   - ② 离线 + 局域网（steam-base：gbe_fork 离线身份 + 局域网大厅/P2P）
   - ③ EOS 基座（EOS-Reimagined 分叉，替换 EOSSDK-Win64-Shipping.dll）
   - ④ 不装，只看分析结论
   - ⑤ 自行选择组件文件（带 `manifest.json` 的组件 zip，`浏览…`）
   另可编辑 **组件落点 `target_dir`**（相对游戏目录，默认按方法填 `steam_api_dir`/`eos_dir`，可空=根目录）和 **Steam AppID**（写入 `steam_settings/steam_appid.txt`）。`安装 / 确定` → 与自动尝试同一安装/卸载机制。
6. **卸载 / 还原**：`TryFlow.UninstallAll` → `Core.UninstallComponents`（恢复备份原文件、删 `steam_settings`/`eosr-version.txt`/`SteamLAN_*.json`）。**启动游戏**：`TryFlow.LaunchGame(dir, main_exe)`（`Process.Start`，工作目录=exe 目录）。
7. **保存为预设草稿**：`TryFlow.SaveDraft` 写 `%APPDATA%\SteamLAN\presets\<id>.json`（v1.7 schema：`match.files/imports/tags`、`method`、`engine`、`tested_version`、`verified` 留空、`notes` 说明来自未知游戏流程、`components[0]` 指向 `steam-base-v1.zip`/`eos-base-v1.zip` + `target_dir` + `installed_if`）；下次启动 `PresetClient.Load` 会把本地草稿合并进预设列表（`TryFlow.MergeDrafts`，按 id 覆盖远程），列表里就显示为已支持（可直接用「安装所选 / 全部卸载」）。状态行提示把文件放到仓库 `presets/` + 登记 `presets/index.json` 即可贡献。
8. 已支持游戏不受影响：安装/卸载/卡片/详情/Radix 等流程不变；`AnalyseDialog` 对已支持游戏只显示报告 + 关闭/启动（不显示尝试按钮）。

### 16.2 通用 EOS 基座 `eos-base-v1.zip`

- `python manager\build_components.py --only eosbase`（输入 `--eos-zip`，默认 `D:\SteamLANTest\dl\bigwalk-eos-v1.zip` 里的 EOS-Reimagined 分叉 DLL + `eosr-version.txt`）→ `eos-base-v1.zip`（704,220 B，sha256 `5d48c111…`，2 个 payload + manifest）。
- manifest：`id: "eos"`、`game: "*"`；`files`: `EOSSDK-Win64-Shipping.dll` + `eosr-version.txt`；`backup`: `EOSSDK-Win64-Shipping.dll` → `EOSSDK-Win64-Shipping_valve_backup.dll`；`uninstall.restore` 还原；`remove`: `eosr-version.txt`；`installed_if`: `eosr-version.txt`。目标目录由临时预设/手动对话框的 `target_dir` 决定（检测到的 `eos_dir`）。已上传 `components-v1`（新资产，不动其它 7 个）。

### 16.3 CLI `--try`

```
SteamLAN-Manager-v1.9.exe --try --dir <游戏目录> [--appid <id>] [--name <名称>]
    --method recommended|s1|s2|s3|steam|s4|eos|offline|s6|manual|none
    [--target-dir <相对目录>] [--component-zip <zip>] [--nick N]
    [--dry-run] [--save-preset]
```

- 先跑静态侦察并打印 `[try] dir=… / method=… / recommend=… / steam_api_dir=… eos_dir=… main_exe=…`，再按 `--method` 执行：`recommended`（默认）= 分析器的推荐；`s1/s2/s3/steam` → steam-base；`s4/eos` → EOS 基座；`offline/s6` → steam-base（仅离线）；`manual` + `--component-zip <zip>` → 把任意带 `manifest.json` 的组件 zip 当临时预设安装；`none` → 不装；`--dry-run` 只打印 `[try] plan:`（`--save-preset` 也可只写草稿）；`--save-preset` 安装后写本地草稿（`[try] draft=<path>`）。
- 退出码：0 成功（含 dry-run）；1 失败（`[try] ERROR: …`）；2 不建议（S5/S7，`[try] SKIPPED: …`）。
- 资产来源：`STEAMLAN_ASSETS_BASE` 可指向本地 `dist`（离线测试）；否则从 GitHub Release `components-v1` 下载并校验 size/sha256。

### 16.4 验证记录（2026-12-29）

- 构建：`python manager\build_manager.py` rc=0 → `SteamLAN-Manager-v1.9.exe` 242,688 B / `edef01…`；`python manager\build_components.py --only eosbase` rc=0 → `eos-base-v1.zip` 704,220 B / `5d48c1…`；`--analyse` rc=0（新字段 `steam_api_dir=Worst Class Ever_Data/Plugins/x86_64`、`main_exe=Worst Class Ever.exe`、`recommend=offline`）。
- CLI（Worst Class Ever 轻量副本 `F:\SteamLANTest\try_wce_test`，原版 `steam_api64.dll` sha256 `A44E5537…`）：`--try --method recommended --dry-run` rc=0（plan 仅离线 → target_dir=…/x86_64）；`--try --method recommended --appid 5175310` rc=0 → 装好 proxy 470,528 B / gbe 11,235,240 B / 备份原版 298,856 B / `steam_settings/steam_appid.txt=5175310` / `configs.app.ini`（`[app::dlcs] unlock_all=1`）；`--uninstall` rc=0 → sha256 回到 `A44E5537…`。
- CLI 假 S4 目录（`fake_s4/Game.exe` + `Bin/EOSSDK-Win64-Shipping.dll` 17 字节哑文件）：`--try --method s4 --appid 999001` rc=0 → `Bin/` 里 `EOSSDK-Win64-Shipping.dll`=1,573,376 B + `eosr-version.txt` + 备份 17 B；`--uninstall` rc=0 → 哑文件 sha256 `D9AEE502…` 还原一致。
- CLI 手动：`--try --method manual --component-zip dist\steam-base-v1.zip` rc=0（装到根目录，`SteamLAN_lan.json` 写入）→ `--uninstall` rc=0 清理干净。
- GUI（`STEAMLAN_GAME_DIR=F:\SteamLANTest\try_wce_test` + 本地 presets/dist）：主窗口列出未支持的自定义目录 → 点「分析这个游戏」→ 弹窗显示 `S6 · 64%` / 推荐「仅离线」/ 证据（`docs/unknown-game-flow-analyse.png`）→ 点「自动尝试（推荐）」→ 8 s 内装好（proxy 470,528 / appid 5175310 / `SteamLAN_lan.json`，状态绿字，`docs/unknown-game-flow-installed.png`）→ 点「卸载 / 还原」→ `steam_api64.dll` sha256 回到 `A44E5537…`、`SteamLAN_lan.json` 删除 → 点「保存为预设草稿」→ `%APPDATA%\SteamLAN\presets\try-wce-test.json` 生成（`appid=5175310, method=S6, engine=Unity, target_dir=Worst Class Ever_Data/Plugins/x86_64`，`docs/unknown-game-flow-draft.png`）；「手动尝试…」弹窗打开正常（5 个选项 + `target_dir` + AppID + zip 浏览，`docs/unknown-game-flow-manual.png`）。
- 截图：`docs/unknown-game-flow-analyse.png`、`unknown-game-flow-installed.png`、`unknown-game-flow-draft.png`、`unknown-game-flow-manual.png`（测试用副本与草稿已删；正版目录未动）。
- **未验证**：`启动游戏` 按钮真启动（代码走 `Process.Start`，未点）；本地草稿合并后列表显示/用卡片安装（`--scan` 未单独看，`PresetClient.Load` 逻辑同远程 preset）；`EOS 基座` 在真实 S4 游戏上的效果（仅哑目录验证装/卸）；手动选 zip 安装的 GUI 路径（CLI 验证过同一 `TryFlow.InstallZip`）；`AnalyseDialog` 的 `ProcessCount/IsGameDir` 对无 root exe 的未知游戏会失败（提示 `找不到游戏主 exe`，属预期）。

## 17. v2.0：构建 = 压缩加载壳（stub）

> 2026-12-29。体积 **242,688 B（v1.9）→ 118,272 B（v2.0，约 115.5 KB，-51%）**，功能不减。代码：`manager/Loader.cs`（新增）、`manager/build_manager.py`（两段构建 + `--no-stub`）；版本串 `Core.Version = "1.10"`。

### 17.1 结构

```
dist\SteamLAN-Manager-v2.0.exe  = stub（118,272 B）
├─ .text   Loader.Main：读自己的 manifest resource "payload.bin"
│           → DeflateStream 解压 → Assembly.Load(byte[]) → invoke 内层 EntryPoint(string[] args) → 返回 int 退出码
├─ .rsrc   win32icon = manager/assets/steamlan.ico（原 7 个尺寸不变）
│          win32manifest = manager/app.manifest（DPI / UAC 清单）
│          resource "payload.bin" = raw deflate（zlib wbits=-15, level 9）压缩的 inner.exe
```

`python manager\build_manager.py` 两步（中间文件在临时目录，构建完清理）：

1. **inner.exe**：`csc /target:winexe /platform:x64 /optimize+ /codepage:65001 /out:<tmp>\inner.exe` 编译 `ManagerGui.cs + GameAnalyzer.cs + TryFlow.cs`（**不带** `/win32icon`、`/win32manifest`）→ 219,136 B。
2. **payload.bin**：Python 标准库 `zlib.compressobj(9, zlib.DEFLATED, -15)`（raw deflate，和 .NET `DeflateStream` 匹配）压缩 inner.exe → 90,545 B。
3. **stub**：`csc /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32icon:manager\assets\steamlan.ico /win32manifest:manager\app.manifest /out:dist\SteamLAN-Manager-v2.0.exe /resource:<tmp>\payload.bin,payload.bin` 编译 `manager/Loader.cs`。

`--no-stub`：跳过压缩/stub，直接产出未压缩 inner.exe（带图标/清单，~242 KB，仅供调试；发布不用）。

### 17.2 为什么这样仍然正常

- **图标放 stub**：资源管理器文件图标、窗口/对话框图标（`Icon.ExtractAssociatedIcon(Core.ExePath())`，`Core.ExePath()` = `Process.GetCurrentProcess().MainModule.FileName` → stub 路径）都从 stub 取；实测 `ExtractAssociatedIcon` 取出的 32×32 图标像素与 v1.9 完全一致。inner 里不重复放图标省 ~22 KB。
- **清单在 stub**：DPI 感知 / UAC `asInvoker` 清单也在 stub 上（进程级，内层同样生效）。
- **自更新仍可用**：`ApplySelfUpdate` 用 `Core.ExePath()`（stub 路径）改名 `.old` → 写入新 exe（下载的下一版也是 stub）→ 拉起 → 退出；`CleanupOldExe` 同理。代码里没有用 `Assembly.GetExecutingAssembly().Location` / `GetEntryAssembly()` / `Application.ExecutablePath`（已 grep 确认；`Core.ExePath()` 用 MainModule）。
- **CLI 参数/退出码**：Loader 把 `args` 原样传给内层 `Main(string[] args)`，并把返回值作为进程退出码；`[STAThread]` 在 Loader.Main 上，WinForms 消息循环 / `Application.EnableVisualStyles()` 正常。
- **风险**：单文件「压缩 + 内存加载 .NET 程序集」的形态更容易被杀软 / SmartScreen 误报（尤其未签名）；如被拦，可用 `--no-stub` 构建未压缩版临时替代，或加签名/白名单。功能逻辑与 v1.9 相同（同一份内层源码）。

### 17.3 验证记录（2026-12-29，v2.0 = 118,272 B / sha256 `6a5c3d870bd301b80041c83047c859abe34be05518b7abaac67f1f261f8d25a1`）

- 构建：`python manager\build_manager.py` rc=0（inner 219,136 B → payload 90,569 B → stub 118,272 B）；`--no-stub --out dist\nostub_test.exe` rc=0（242,688 B），`--version` → v2.0（临时文件已删）。
- `dist\SteamLAN-Manager-v2.0.exe --version` rc=0 → `SteamLAN Manager v2.0`。
- `--analyse --appid 322330 --json` rc=0，与 v1.9 的 JSON **逐字节相同**（`S1 66% / recommend=steam`）；`STEAMLAN_ANALYSE_NO_STORE=1` 下对比。
- `--scan`（本地 `STEAMLAN_PRESETS_BASE=presets`）rc=0：5 个 preset + 全部游戏照常列出。
- GUI：启动后窗口存活（`SteamLAN 管理器`，标题 `… · v2.0`，图标/组件卡片正常，截图 `docs/v2.0-gui.png`）。
- 安装类 CLI：假 PZ 目录（dummy `ProjectZomboid64.exe`/`projectzomboid.jar`/`steam_api64.dll` 19 B，sha256 `4243FC56…`）：`--install --game pz --components lan --nick T110` rc=0（proxy 470,528 B / gbe / 备份 19 B / `steam_appid.txt=108600` / `configs.app.ini`）；`--uninstall` rc=0 → `steam_api64.dll` sha256 回到 `4243FC56…`、目录干净。
- `--try --dir <Ready Or Not> --method recommended --dry-run` rc=0 → `S4 / recommend=eos / target_dir=ReadyOrNot/Binaries/Win64/RedpointEOS`（只读，不装）。
- 未验证：SmartScreen/杀软对压缩 stub 的实际拦截情况；真实自更新从 v1.9 → v2.0（格式自洽，`latest.json` 已指到 v2.0）。


## 18. v2.1：组件「可更新」检测 + 一键更新

> 2026-12-29。装的组件比预设旧时提示并一键更新（先还原/卸载旧版再装新版）；上游 Defilade_zh 从 0.5.2 更到 0.5.3，并在仓库端加了自动跟进工具与每日 CI。代码：`manager/ManagerGui.cs`（`Core.NormalizeVer` / `IsNewerVersion` / `InstalledVersion` / `HasUpdate` / `PrepareUpdate` + UI）；仓库端：`tools/sync_defilade_zh.py`、`.github/workflows/sync-defilade-zh.yml`、`docs/zh-update.md`。`Core.Version = "2.1"`、`build_manager.py VERSION = '2.1'`。

### 18.1 检测：装的版本 vs 预设版本

- **装的版本** = 游戏目录里 `SteamLAN_<id>.json`（`ComponentManifest`）的 `version` 字段（安装组件时写进去）。文件不存在 / 字段为空 → 当作不知道，不提示。
- **预设版本** = `presets/<id>.json` 里组件的 `version`（`ComponentDef.Version`）。
- `Core.IsNewerVersion(a, b)`：去前导 `v`/`V`，按 `.` 分段做**数字比较**（`0.5.10 > 0.5.9`，缺的段按 0）；任一段非数字时回退为「两串不相等」（不看大小）。**不用字符串比较**。
- `Core.InstalledVersion(dir, id)` 读 manifest 的 version；`Core.HasUpdate(dir, c)` = `IsInstalled(dir, c)` 且 `IsNewerVersion(c.Version, installed)`。
- 对**所有组件**通用（lan / zh / defiladese / cheatmenu / 以后新加的游戏组件），不针对 zh 写死。组件 manifest 的 `version` 由打包脚本写（`build_components.py` / `tools/sync_defilade_zh.py`）。**更新后 `SteamLAN_<id>.json` 的 `version` 来自新 zip 里的 manifest**，所以发新组件时 zip manifest 的 `version` 必须和 preset 的 `version` 一致（sync 工具两者同源）。

### 18.2 UI

- 卡片状态：已装且可更新 → 金色 `可更新 v<已装> → v<预设>`（其余情况还是 `已安装` / `未安装`）；
- 组件「详情」弹窗：状态行 `已安装 · 可更新 vX → vY · <游戏目录>`（金色）；
- 选中游戏（或重新扫描）时 `ResetChecked()` 把可更新的组件**自动勾选**；底部状态行 `有 N 个组件可更新（已自动勾选）：点「更新所选」一键更新（先还原旧版再装新版）。`；
- 主按钮：勾选里含可更新组件时文案变 `更新所选（n）`（否则还是 `安装所选（n）`）；点它 = 同一套 `StartInstallSelected`，所以依赖（如 cheatmenu → defiladese）照常按拓扑序处理。
- 截图：`docs/v2.1-update.png`（Defilade 副本：zh 已装 0.5.2、预设 0.5.3 → 卡片「可更新 v0.5.2 → v0.5.3」，按钮「更新所选（4）」）。

### 18.3 执行：先卸载/还原旧版，再装新版

`Core.InstallComponents` 在**每个组件写入前**调 `PrepareUpdate(gameDir, c, …)`：如果游戏目录里已有 `SteamLAN_<c.Id>.json`，按旧 manifest 跑 `ApplyUninstall(gameDir, old)`（restore 备份 → remove 文件 → 删 manifest），然后再走原来的下载 → size+sha256 校验 → 解压 → `ApplyInstall`（新 manifest 写新 `SteamLAN_<id>.json`、`installed_files`）。Nexus 与 GitHub 两个分支都插了这次调用。

- zh（覆盖式：`hid.dll` + `defilade_zh/`）：旧 `remove` 删干净 → 新包解压 → 不会留旧版多出来的文件；
- lan / defiladese（备份还原式）：旧 `restore` 先把原版 DLL 还原（`steam_api64_valve_backup.dll` → `steam_api64.dll`、`libsentry_orig.dll` → `libsentry…dll`）→ 新的 `ApplyInstall` 再备份+替换（备份文件保留）；
- 卸载/还原逻辑本身没改（复用 `ApplyUninstall`）；普通「卸载」按钮 / `--uninstall` 行为同前。
- 旧 manifest 卸载失败时只报一条日志（`旧版本卸载失败（…）→ 继续覆盖安装`）不中断安装。

### 18.4 仓库端：上游 Defilade_zh 自动跟进

- `tools/sync_defilade_zh.py`：查 `Minidoracat/Defilade_zh` 最新 release（`gh api …/releases/latest` 或 `--tag vX`）→ 下 `Defilade_zh-win64-<tag>.zip` + `SHA256SUMS.txt` → **校验 sha256** → 检查 zip 有 `hid.dll` + `defilade_zh/VERSION` → 按 `build_zh` 同样规则重打包 `dist/defilade-zh-v<ver>.zip`（manifest `version=<ver>`、name 带 ver、固定时间戳）→ `gh release upload components-v1 …`（新文件名，旧 zip 保留）→ 改 `presets/defilade.json` 的 zh 组件（name/version/url/size/sha256/details 版本号，其它字段不动）。`--dry-run` / `--no-upload` / `--force`；preset 已是最新或更新时直接退出 0。
- `.github/workflows/sync-defilade-zh.yml`：每天 03:23 UTC（11:23 CST）+ `workflow_dispatch`（可填 tag / dry_run）；`permissions: contents: write`；跑脚本 → 只有 `presets/defilade.json` 变了才 commit `chore(zh): auto-sync Defilade_zh v<ver>` 并 push main（`github-actions[bot]`）。没更新就无操作。
- 详见 `docs/zh-update.md`。

### 18.5 验证记录（2026-12-29，v2.1 = 119,296 B / sha256 `84ecbd0891fa74ebe8b2b8d130109fe285f59310cb3031056a5a8119119bbe32`）

- 构建：`python manager\build_manager.py` rc=0（inner 221,184 B → payload 91,456 B → stub 119,296 B / `84ecbd08…`）→ `dist\SteamLAN-Manager-v2.1.exe`。
- `--version` rc=0 → `SteamLAN Manager v2.1`；`--analyse --appid 322330 --json` rc=0，JSON 与 v1.9 基线相同。
- 更新（Defilade 轻量副本 `D:\SteamLANTest\def_zh_test`：`Defilade.exe`/`Defilade.pck` hardlink + 从正版复制的 zh 0.5.2 状态 `SteamLAN_zh.json` / `hid.dll` / `defilade_zh/`；正版目录未改）：GUI（`STEAMLAN_GAME_DIR` 指向副本 + 本地 presets/dist）→ 卡片金色 `可更新 v0.5.2 → v0.5.3`、底部 `有 1 个组件可更新（已自动勾选）：点「更新所选」一键更新…`、按钮 `更新所选（n）`（`docs/v2.1-update.png`）→ 只勾 zh → 点「更新所选（1）」→ `✓ 安装完成：完整汉化 + 字体加粗（Defilade_zh v0.5.3）…`，`defilade_zh\VERSION` = `v0.5.3`，`SteamLAN_zh.json` `version=0.5.3`（22 files），卡片回到 `已安装 v0.5.3`。
- 卸载：`--uninstall --dir <副本> --components zh` rc=0 → `hid.dll`、`defilade_zh/`、`SteamLAN_zh.json` 全部删除（副本只剩 exe/pck）；副本、临时 presets/资产目录已删。
- 数字版本比较：副本里放伪 manifest `version=0.5.9` + 预设 zh `0.5.10` → 卡片显示 `可更新 v0.5.9 → v0.5.10`（字符串比较会判反）；fake lan v1 → 预设 v2 显示 `可更新 v1 → v2`。
- 备份还原式组件的更新路径（lan，临时把预设 lan version 改 2 触发 `PrepareUpdate`）：第 1 次装 lan rc=0（`SteamLAN_lan.json` version=1，`steam_api64_valve_backup.dll` = 原版），第 2 次 rc=0 → 日志 `更新：联机补丁（SteamLAN）（已装 v1 → 新版 v2），先卸载旧版本并还原…` → 装完 `steam_api64_orig.dll` / `steam_settings\` 在，`steam_api64_valve_backup.dll` 仍是原版 DLL（sha256 一致）。
- 仓库端：`python tools\sync_defilade_zh.py --dry-run` rc=0（上游 v0.5.3 `Defilade_zh-win64-v0.5.3.zip` 23,784,266 B sha256 `ef1b51ef…` 校验通过；zip 内 `defilade_zh/VERSION` = `v0.5.3`；重打包 `defilade-zh-v0.5.3.zip`；本机 Windows 打的 23,923,091 B sha256 `72ca695a…`，Linux CI 打的 23,784,898 B sha256 `fd518f50…`——**同一上游 zip 的打包字节随平台 zlib 不同**）；正式跑 rc=0 → 上传 components-v1（资产 8 → 9，旧 `defilade-zh-v0.5.2.zip` 保留）+ `presets/defilade.json` zh 0.5.2 → 0.5.3（diff 只动 zh 6 行）。
- GitHub Actions：`gh workflow run sync-defilade-zh.yml` rc=0 → run 52526430577 success（Checkout / Python / Sync / Commit 全 success）：脚本发现 preset 已 0.5.3（旧版脚本 `mode=same` 仍重打了一次，Linux 打的 zip 23,784,898 B sha256 `fd518f50…` 上传覆盖 components-v1 的 `defilade-zh-v0.5.3.zip`），CI 以 `github-actions[bot]` 提交 `a3f7511 chore(zh): auto-sync Defilade_zh v0.5.3`（只改 `presets/defilade.json` 的 size/sha256 2 行）并 push main；随后修了脚本的 `same` 分支（同版本默认 no-op，`--force` 才重传），再 `gh workflow run` 一次验证无操作。
- 未验证：Nexus 分支的更新（`PrepareUpdate` 在 Nexus 分支同样插入，逻辑相同，未跑真实 Nexus Premium 下载）；旧 manifest 卸载失败时的降级分支（代码有 try/catch，未造故障）。
- 截图：`docs/v2.1-update.png`。

## 19. v2.2：优先上游直连（失败回退仓库）+ 显眼「↻ 刷新」

> 2026-12-30。Defilade_zh 更新频繁，管理器改成**直接跟随上游 GitHub Release**，我们仓库的 `components-v1` zip 退居兜底；同时标题栏加显眼的「↻ 刷新」按钮（F5 同效）重做启动时所有网络/刷新流程。代码：`manager/ManagerGui.cs`（新增 `UpstreamConfig` / `UpstreamClient` / `Core.TargetVersion` / `TargetVersion` 接入 `HasUpdate` / `BuildRawManifest` / `ResolveExpectRoot` / 标题栏刷新与上游检测）；`presets/defilade.json` 的 `zh` 新增 `upstream`；`tools/sync_defilade_zh.py` 保留 `upstream`；版本 2.2。`Core.Version = "2.2"`、`build_manager.py VERSION = '2.2'`。

### 19.1 preset schema：组件级 `upstream`（通用，不只 zh）

```json
"upstream": {
  "type": "github-release",                         // 目前唯一支持的类型
  "repo": "Minidoracat/Defilade_zh",                // owner/name
  "asset": "Defilade_zh-win64-${TAG}.zip",          // ${TAG}=v0.5.4，${VERSION}=0.5.4（也认 {TAG}/{VERSION}）
  "sums": "SHA256SUMS.txt",                         // 可选；默认 SHA256SUMS.txt，空串关闭
  "expect": ["hid.dll", "defilade_zh/VERSION"],     // 无 manifest zip 的文件校验（复用 nexus 那套）
  "remap": [],                                      // 可选：同 nexus
  "backup": [],                                     // 可选：同 nexus（{file,to}）
  "uninstall": { "restore": [], "remove": ["hid.dll", "defilade_zh"] }
}
```

- 形状与 `nexus` 一致：`expect` 校验解压后的文件（允许一层包装目录），`remap`/`backup`/`uninstall restore/remove` 写进安装时生成的 manifest（`SteamLAN_<id>.json` 的 `source="upstream"`、`version`=去 v 的 tag 版本）；
- `presets/defilade.json` 的 `zh` 仍保留原有 `url`/`size`/`sha256`/`version`（兜底 zip，`components-v1`，CI 继续每 2 小时同步）；`installed_if`/`details` 等原样保留，`details` 加了一行说明；
- 组件级通用：以后任何游戏的组件加 `upstream` 就生效；没有 `upstream` 的组件行为完全不变（Nexus → GitHub 仓库）。

### 19.2 查上游最新版本（`UpstreamClient.LatestTag`）

- **主途径 `releases.atom`**：`https://github.com/<repo>/releases.atom` → 第一个 `<entry>` 的 `/releases/tag/<tag>`（兜底 `<id>…/Repository/<n>/<tag>`、标题里的版本号）。走 `GitHubMirror.Expand`：**直连 → 上次成功 → 前缀镜像（gh-proxy.com 等）**，直连 12s / 镜像 7s 超时，带 no-cache。
  - 2026-12-30 实测：直连 `https://github.com/Minidoracat/Defilade_zh/releases.atom` → **200（47,843 B）**，第一个 entry 是 `v0.5.4`；`https://gh-proxy.com/https://github.com/Minidoracat/Defilade_zh/releases.atom` → **200（47,843 B）**。选定它作为主途径。
- **兜底 `api.github.com`**：`https://api.github.com/repos/<repo>/releases/latest` → `tag_name`（atom 全部失败才试）。实测：`curl --proxy http://127.0.0.1:7890 https://api.github.com/...` → **403 rate limit**（共享代理出口 IP 不含鉴权配额，60/h 不够稳）；但 **`https://gh-proxy.com/https://api.github.com/repos/Minidoracat/Defilade_zh/releases/latest` → 200（9,547 B）**，说明前缀镜像对 `api.github.com` 也有效，所以直连失败会自动走镜像。
- **缓存**：`%LOCALAPPDATA%\SteamLAN\upstream_cache.json`，按 repo 存 `{tag, ts}`，TTL 10 分钟（600000 ms，`STEAMLAN_UPSTREAM_TTL_MS` 可改；`0` 立即过期）。启动/重绘/卡片重画不重复打 API；**刷新按钮 / F5** 用 `force=true` 跳过缓存并覆盖写入。
- 查不到（断网 / 404 / 解析失败 / `STEAMLAN_UPSTREAM_OFFLINE=1`）→ 静默回退 preset 的 `version`；卡片元信息 `上游不可用 · 仓库 vX`，详情「下载」行写原因；更新/安装逻辑照 v2.1。
- `Core.TargetVersion(c)`：`upstream` 且已解析到上游版本（且不旧于 preset `version`）→ 用上游版本；否则用 preset `Version`。`HasUpdate`、卡片、详情、底部状态行都用它。

### 19.3 安装/更新：上游优先，失败回退仓库（`Core.InstallComponents`）

顺序：`upstream` → `nexus` → 仓库 zip（无 `upstream` 的组件跳过第一步，行为不变）。

1. 解析 tag（`LatestTag(force=false)`，可吃 10 分钟缓存）；若 preset `version` 比上游 tag 新则改用仓库组件；
2. `https://github.com/<repo>/releases/download/<tag>/<asset>` 经 `PresetClient.DownloadToFile`（直连 30s / 镜像 8s 短超时、带进度、逐个镜像重试）；`LastDownloadSource` 显示直连/镜像；
3. 可选 `SHA256SUMS.txt`：拿得到且有条目就校验 sha256（不一致 → 上游失败）；拿不到/无条目 → 跳过（不阻断）；
4. 解压（防 zip-slip）→ `expect` 校验 → `BuildUpstreamManifest`（`source="upstream"`、`version`=去 v、`remap`/`backup`/`restore`/`remove`）→ `PrepareUpdate`（按旧 `SteamLAN_<id>.json` 卸载/还原旧版）→ `ApplyInstall`（写 `SteamLAN_<id>.json` + `installed_files`）；
5. 成功日志/状态：`来源：上游 Minidoracat/Defilade_zh v0.5.4（直连） · 已安装：…`（镜像时 `（镜像 gh-proxy.com）`，本地假上游 `（本地）`）；
6. 任何一步失败：`上游不可用（<原因>）→ 回退仓库组件…`，然后走原路径（`preset.url` + `size`/`sha256` + zip 内 `manifest.json`，`source="github"`），日志 `已安装：…（来源：GitHub 仓库）`。
7. 卸载仍用保存的 manifest：上游装的 `uninstall.remove = ["hid.dll","defilade_zh"]` 能卸干净。

### 19.4 UI

- 卡片：`可更新 v0.5.3 → v0.5.4`（金色）+ 元信息 `上游 v0.5.4`（仓库版本不同时显示 `仓库 vX`；上游失败 `上游不可用 · 仓库 vX`）；未装时元信息同样显示 `上游 vX`；
- 详情弹窗：状态 `已安装 · 可更新 v0.5.3 → v0.5.4`，版本行 `v0.5.4（上游）` / `v0.5.4（仓库回退）`，新增「下载：上游优先（Minidoracat/Defilade_zh v0.5.4，失败回退 GitHub 仓库）」或上游不可用原因；
- 底部状态行：`有 1 个组件可更新（完整汉化 + 字体加粗 → 上游 v0.5.4，已自动勾选）：点「更新所选」一键更新（先还原旧版再装新版）。`
- 截图：`docs/v2.2-upstream-update.png`（0.5.3 已装、上游 v0.5.4 可更新）、`docs/v2.2-upstream-updated.png`（一键更新完成：`已安装 · 上游 v0.5.4` + 绿色安装完成提示）。

### 19.5 显眼「↻ 刷新」按钮 / F5

- 位置：标题栏「设置」右边，金色高亮按钮 **`↻ 刷新`**（原「重新扫描」）；`F5`、`OnRefresh()` 同效；`AnalyseDialog` 草稿保存后的刷新也走它。
- 一键重做：① 重拉 `presets/index.json` + 各预设 + `presets/tools.json`（`HttpGetText`/`DownloadOne` 加 `CachePolicy=NoCacheNoStore`，本地 base 直接读文件；**不读缓存**）；② 重扫本机 Steam 库（`Core.ScanGames`）；③ 重查管理器更新 `manager/latest.json`（`force=true`：有新版显示「发现新版本」pill，无新版清掉旧 pill）；④ 强制重查上游最新版本（忽略 10 分钟 TTL 缓存）；⑤ 重查 Radmin VPN 状态（工具列表也重拉）；⑥ 状态行反馈：成功 `✓ 已刷新 · presets 更新于 HH:mm · 来源：GitHub / gh-proxy.com 镜像 / 本地/自定义`；部分失败 `已刷新（部分失败：…）`；presets 加载失败 `✗ 刷新失败：presets 加载失败（…），已保留旧数据`（保留旧 presets/列表）。
- 勾选状态：刷新时按组件 id **保留已勾选**（`CaptureChecked` + `ResetChecked(keep)`）；新出现/新变为可更新的组件自动勾选；用户手动取消勾选的记在 `_explicitUnchecked`，刷新后仍保持取消。
- 截图：`docs/v2.2-refresh.png`（不重开软件，改本地 preset 版本 0.5.4→0.5.5 + 上游 atom 0.5.4→v0.5.6 后按 F5：卡片立刻变 `可更新 v0.5.3 → v0.5.6 · 上游 v0.5.6 · 仓库 v0.5.5`，状态行 `✓ 已刷新 · presets 更新于 19:08 · 来源：本地/自定义`）。

### 19.6 测试钩子（v2.2 新增；配合 §2.1）

| 变量 | 作用 |
| --- | --- |
| `STEAMLAN_UPSTREAM_OFFLINE=1` | 上游版本查询 + 下载强制失败 → 回退 `preset.url` |
| `STEAMLAN_UPSTREAM_BASE=<本地目录\|http(s) URL>` | 替换 `https://github.com`：读取 `<base>/<repo>/releases.atom`、下载 `<base>/<repo>/releases/download/<tag>/<asset>`（`sums` 同目录）；设了它不吃缓存 |
| `STEAMLAN_UPSTREAM_TTL_MS` | 上游版本缓存 TTL（默认 600000） |
| `STEAMLAN_GH_DIRECT_BLOCK=1` | 已有：模拟直连被墙 → 上游查询/下载走镜像 |

### 19.7 验证记录（2026-12-30，v2.2 = 125,440 B / sha256 `5a23044725c54d13b59b1f8b8eb84fa11a5a3f044b09beccb51cda8fc7c822e0`）

- 构建：`python manager\build_manager.py` rc=0（inner 236,544 B → payload 97,792 B → stub 125,440 B / `1e8ee1a7…`）→ `dist\SteamLAN-Manager-v2.2.exe`；`--version` rc=0 → `SteamLAN Manager v2.2`；`--analyse --appid 322330 --json` rc=0（输出 2,671 字符）。
- 上游查版本 URL 实测（curl --proxy http://127.0.0.1:7890）：`api.github.com/.../releases/latest` 直连 403 rate limit；`gh-proxy.com/https://api.github.com/...` 200（9,547 B）；`github.com/.../releases.atom` 直连 200（47,843 B，首 entry `v0.5.4`）；`gh-proxy.com/https://github.com/.../releases.atom` 200（47,843 B）→ 选 atom 为主途径 + api 镜像兜底。
- 上游包：`gh release download v0.5.4 --repo Minidoracat/Defilade_zh` → `Defilade_zh-win64-v0.5.4.zip` 23,794,444 B sha256 `14991d2411d8b75848f720d3ae42b83853a380de2f4ce63e672071dc53710162`（SHA256SUMS.txt 一致）。
- 测试副本 `D:\SteamLANTest\def_zh_v22`（`DefiladeTest.exe` / `Defilade.pck` 硬链到正版；因正版 `Defilade.exe` 进程在运行，测试预设副本的 `game_exe` 改成同名硬链 `DefiladeTest.exe`，不改仓库 preset 的 `Defilade.exe`）：
  - 装旧版 0.5.3：`STEAMLAN_PRESETS_BASE=<旧预设 v0.5.3> STEAMLAN_ASSETS_BASE=<dl>` `--install --components zh` rc=0 → `defilade_zh/VERSION = v0.5.3`，`SteamLAN_zh.json` `version=0.5.3, source=github`。
  - **GUI 一键更新（真上游）**：`STEAMLAN_GAME_DIR=<副本> STEAMLAN_PRESETS_BASE=<presets_new>` 启动 exe（不设 upstream 钩子）→ 卡片金色 `可更新 v0.5.3 → v0.5.4 · 上游 v0.5.4`、底部 `有 1 个组件可更新（完整汉化 + 字体加粗 → 上游 v0.5.4，已自动勾选）…`、按钮 `更新所选（1）`（`docs/v2.2-upstream-update.png`）→ 回车/点更新 → 约 20s 完成，绿色 `✓ 安装完成：完整汉化 + 字体加粗（Defilade_zh v0.5.4）…`（`docs/v2.2-upstream-updated.png`）；`defilade_zh/VERSION = v0.5.4`，`SteamLAN_zh.json` `version=0.5.4, source=upstream, files=22`，只有 zh 被装（其它组件仍 未安装）；`--uninstall --components zh` rc=0 → `hid.dll` / `defilade_zh/` / `SteamLAN_zh.json` 全删，副本只剩 exe/pck。
  - **回退**：`STEAMLAN_UPSTREAM_OFFLINE=1`（preset 为 v0.5.4、资产本地 `D:\SteamLANTest\dl`）从 0.5.3 更新 rc=0，日志 `上游不可用（上游离线（STEAMLAN_UPSTREAM_OFFLINE=1））→ 回退仓库组件…` → `已安装：…（来源：GitHub 仓库）`；`SteamLAN_zh.json` `version=0.5.4, source=github`。
  - **校验失败回退**：假上游 `STEAMLAN_UPSTREAM_BASE=<up_fake_bad>`（SHA256SUMS 改坏）→ `上游不可用（上游 SHA256SUMS 校验失败（Defilade_zh-win64-v0.5.4.zip 期望 0000000011d8… 实际 14991D2411D8…））→ 回退仓库组件…`，最终 `version=0.5.4, source=github` rc=0。
  - **假上游成功**：`STEAMLAN_UPSTREAM_BASE=<up_fake>`（本地目录：`Minidoracat/Defilade_zh/releases.atom` + `releases/download/v0.5.4/…`）rc=0 → `校验（上游 v0.5.4）：SHA256SUMS 校验通过`、`来源：上游 Minidoracat/Defilade_zh v0.5.4（本地） · 已安装：…`、`version=0.5.4, source=upstream`。
  - **直连被墙（`STEAMLAN_GH_DIRECT_BLOCK=1`）**：GUI 不设 upstream base，仍显示 `可更新 v0.5.3 → v0.5.4 · 上游 v0.5.4`（atom 走 gh-proxy.com 镜像）；CLI `--install --components zh` rc=0 → `来源：上游 Minidoracat/Defilade_zh v0.5.4（镜像 gh-proxy.com） · 已安装：…`，`version=0.5.4, source=upstream`（23.8 MB 经镜像下载成功）。
  - **刷新 / F5**：本地 preset 副本 zh `version` 0.5.4→0.5.5、假上游 atom v0.5.4→v0.5.6 后不重开软件按 F5 → 卡片变 `可更新 v0.5.3 → v0.5.6 · 上游 v0.5.6 · 仓库 v0.5.5`，状态行 `✓ 已刷新 · presets 更新于 19:08 · 来源：本地/自定义`（`docs/v2.2-refresh.png`）；`%LOCALAPPDATA%\SteamLAN\upstream_cache.json` 从 `v0.5.4` 更新为 `v0.5.6`（TTL 缓存被 force 重查覆盖）；勾选状态不变。点标题栏「↻ 刷新」按钮同样触发（首轮测试点按钮后缓存从 v0.5.4 更新到 v0.5.6）。
  - **sync 工具**：对 preset 副本调用 `update_preset(..., '0.5.99', 123, 'a'*64)` → 只改 name/version/url/size/sha256(+details)，`upstream` 块完全相等（`upstream_equal: True`，`expect: ['hid.dll','defilade_zh/VERSION']`）。
  - 正版目录 `D:\SteamLibrary\steamapps\common\Defilade` 未做任何写入（只从它硬链 exe/pck 到测试副本；测试副本及临时文件测后删除）。
- 未验证：真实上游发布一个 >0.5.4 的新 tag 后的自动更新（用假上游 atom v0.5.6 验证了查询/刷新路径，未下载不存在的新包）；上游 zip 结构变化（缺 `hid.dll`/`VERSION`）时 `expect` 失败回退（逻辑与 Nexus 的 `expect` 相同，未造真包）；`STEAMLAN_UPSTREAM_BASE` 用 HTTP URL（只测了本地目录）；管理器更新 pill 在刷新后出现（`StartUpdateCheck(force=true)` 代码路径已接，未用假 `latest.json` 9.9 截图）；真实 `api.github.com` 直连兜底成功（本机直连 403、镜像 200，未在有配额的 IP 上直连成功）；`mirror_url` 之外的其它镜像前缀对 api.github.com 未逐个实测（只测 gh-proxy.com/gh-proxy.org 200）。

## 20. v2.2 数据更新：DefiladeSE 1.3.2 / CheatMenu 1.2.5 + 4 个新 mod（2026-12-30）

> 不涉及 C# / EXE / `manager/latest.json`（版本仍 2.2）；只改 `presets/defilade.json`、`manager/build_components.py`、`components-v1` 资产、文档。6 个 Nexus 官方原包（登录后 Manual 下载，未改动）在 `D:\SteamLANTest\dl\nexus\`；重打包后的组件 zip 在 `dist/` 并上传到 `components-v1`（旧 `v1.3.0`/`v1.1.4` 资产保留）。

### 20.1 新/更新组件与资产

| id | 版本 | Nexus | Nexus 原包 | components-v1 资产 | 大小 | sha256 |
| --- | --- | --- | --- | --- | --- | --- |
| `defiladese` | 1.3.2 | mods/3 | `mods_003_defiladese_latest.zip` (88,694 B) | `defilade-defiladese-v1.3.2.zip` | 90,763 | `312838f6f687e25f0005d7f59451d5150aa02aa234b683b27e446274e69824fb` |
| `cheatmenu` | 1.2.5 | mods/1 | `mods_001_cheatmenu_latest.zip` (83,958 B) | `defilade-cheatmenu-v1.2.5.zip` | 84,943 | `e9e4e9d3193ed00855fd456c6466ca85840b304cfbb9c586e523593a095de190` |
| `lowtide` | 0.60.0 | mods/338 | `mods_338_low_tide.zip` (33,008,716 B) | `defilade-lowtide-v0.60.0.zip` | 33,542,376 | `8191ff16a157ad2c4366c86acecfc39643a7c23cdf881ab1fdd0674a5b725f2b` |
| `mayodefense` | 0.16.5 | mods/216 | `mods_216_mayo_defense_pack.zip` (77,259,594 B) | `defilade-mayodefense-v0.16.5.zip` | 78,869,363 | `9975f0b9666e7a03c95677534340f4e89d119e3a1d1141fe18f8d12687162c14` |
| `megacity` | 1.8.0 | mods/167 | `mods_167_urban_warfare.zip` (32,949 B) | `defilade-megacity-v1.8.0.zip` | 33,611 | `f459eedb4f9d8855f05b88dafa12529a867d4b05f4485bd24960bd07dbe53375` |
| `smoothcam` | 1.3.3 | mods/119 | `mods_119_smooth_camera_rotation.zip` (32,461 B) | `defilade-smoothcam-v1.3.3.zip` | 33,099 | `a25002851831a602285ee57d76cc9681b0cbe105a23c1cef6835137e22122932` |

- 构建命令：`python manager\build_components.py --only defiladese,cheatmenu,lowtide,mayodefense,megacity,smoothcam --update-presets`（rc=0）；新增参数 `--se-zip/--cheat-zip/--lowtide-zip/--mayo-zip/--megacity-zip/--smoothcam-zip`（默认 `D:\SteamLANTest\dl\nexus\*`）；`--update-presets` 回填每个 built 组件的 `size`/`sha256`/`url`/`version`（`VERSIONS` 表）。
- `defiladese` 1.3.2：`libsentry.windows.release.x86_64.dll` 44,544 B（旧 1.3.0 为 39,424 B）；manifest 的 backup/uninstall/installed_if 同前（`libsentry_orig.dll` 备份/还原、`mods/DefiladeSE`、`mods/example_tactical_tweaks`、`docs/MODDER_SDK_GUIDE.md`、`README.md`、`LICENSE`）。
- `cheatmenu` 1.2.5：`mods/defilade_cheat_menu/{main.gd,i18n.gd,mod.json,README.md}`（根 `README.md` remap 进 mod 目录；新增 `i18n.gd` 40,393 B）。
- 4 个新 mod 均 `kind:"mod"`、`requires:["defiladese"]`；`installed_if` 为 `mods/<dir>/mod.json`；`nexus.expect` 是**解压后的原始 zip 路径**（管理器先 `ResolveNexusRoot` 校验 expect，再 `BuildRawManifest` 按 `remap` 精确改路径）：
  - `lowtide`（mod 338）：`mods/zombie_mode/**`（244 文件，boot.gd 入口）；expect `mods/zombie_mode/{mod.json,boot.gd,main.gd}`；无 remap；uninstall 删 `mods/zombie_mode`。
  - `mayodefense`（mod 216）：Nexus 原包根 `hesco_guard_tower/**`（54 文件）；expect `hesco_guard_tower/{mod.json,main.gd}`；`nexus.remap` 54 条逐文件映射 `hesco_guard_tower/<rel>` → `mods/hesco_guard_tower/<rel>`；GitHub 兜底 zip 里 payload 已直接在 `mods/hesco_guard_tower/**`；uninstall 删 `mods/hesco_guard_tower`。
  - `megacity`（mod 167）：`mods/mega_city_generator/**`（mod.json/main.gd/README.txt）；expect `mods/mega_city_generator/{mod.json,main.gd}`。
  - `smoothcam`（mod 119）：`mods/smooth_camera_rotation/**`（mod.json/main.gd/README.txt）；expect `mods/smooth_camera_rotation/{mod.json,main.gd}`。
- 4 个新 mod 的 `name`/`description`/`details` 从 zip 内 `mod.json`/`README` 写清玩法、热键（Low Tide 主菜单「退潮」/撤离规则；Mayo DEFENCES 标签、F7 HESCO、TOW 放置 R 旋转；Mega City Dense/Packed、RTS 大厅 APPLY TO LOBBY；Smooth Camera Q/E、Left Alt+Q/E 90°、F7 Freecam、F9 设置），并保留「需 DefiladeSE / 下载优先 Nexus 失败回退仓库 zip」说明。

### 20.2 装进正版 Defilade 目录（2026-12-30）

命令（本地 presets + 本地 dist 资产，避免拉远端；`STEAMLAN_PRESETS_BASE=D:\Code\SteamLAN\presets`、`STEAMLAN_ASSETS_BASE=D:\Code\SteamLAN\dist`）：

```
dist\SteamLAN-Manager-v2.2.exe --install --dir D:\SteamLibrary\steamapps\common\Defilade --components defiladese,cheatmenu,lowtide,mayodefense,megacity,smoothcam
```

- 结果 rc=0（约 2.6 s）：旧 `defiladese 1.3.0` / `cheatmenu 1.1.4` 走 `PrepareUpdate` 先卸载/还原旧版再装新版；4 个新 mod 自动按 `requires` 排在 `defiladese` 之后；日志每条 `Nexus 未配置 API Key → 使用 GitHub 仓库：…` → `已安装：…（来源：GitHub 仓库）` → `安装完成` / `OK`。
- 装后核对：`SteamLAN_{defiladese,cheatmenu,lowtide,mayodefense,megacity,smoothcam}.json` 的 `version` = `1.3.2 / 1.2.5 / 0.60.0 / 0.16.5 / 1.8.0 / 1.3.3`（`source=github`，`requires` 后 4 个为 `["defiladese"]`）；`mods/` 下 `DefiladeSE`(4 文件)、`defilade_cheat_menu`(4，含 `i18n.gd`)、`example_tactical_tweaks`(2)、`zombie_mode`(244)、`hesco_guard_tower`(54)、`mega_city_generator`(3)、`smooth_camera_rotation`(3)，游戏根目录**没有**误落 `hesco_guard_tower/`；`libsentry.windows.release.x86_64.dll` 44,544 B（sha256 `4dcc402795f83e68e78d444374bbd26c5b4e13b5010fe1314adbe0cadffe422a`）、`libsentry_orig.dll` 仍为原版 1,666,560 B（sha256 `ffe77c03e570968b34f0302503927bad00912e9fe2ce52b46b8c65080199d7c8`）；`SteamLAN_安装信息.txt` `version=2.2`、`components=lan,zh,defiladese,cheatmenu,lowtide,mayodefense,megacity,smoothcam`；`SteamLAN_lan.json` / `SteamLAN_zh.json` 字节未变（sha256 仍 `b46e00de…` / `918e4682…`）。
- 未做/未验证：没有启动游戏做运行时验证（按主人要求）；没有真实 Nexus Premium API Key，所以 6 个 mod 的 Nexus 下载路径（`files.json → download_link.json` + `expect`/`remap`）未实跑（本机安装走本地 GitHub zip 回退路径；216 的 `remap` 54 条按管理器 `BuildRawManifest` 的精确匹配规则生成/核对，`expect` 在 remap 前校验原包 `hesco_guard_tower/` 路径）。

## 21. v2.3：右侧组件 / MOD 列表滚动（修复溢出压到底部按钮）

> 2026-12-30。加完 6 个 mod 后 Defilade 为 2 张核心卡 + 6 张 mod 卡，旧 `GetCompRect` 把卡片最小高度 clamp 到 40 又把 6 张硬塞进 `_rModArea`（128 px）且 `OnPaint` 不裁剪 → 卡片画到状态行 / 进度条 / 底部按钮上；另外 `_btnCardDetail/_btnCardUn` 数组只有 6 格，索引 6/7 的 megacity/smoothcam 根本没有 详情/卸载 按钮。仅改 UI 布局与按钮槽位，不动 presets / 组件资产 / 版本数据。

### 21.1 改动（`manager/ManagerGui.cs`）

- 右侧统一滚动内容区：`_rRightView = (356,186,404,300)`（到进度条 `S(488)` / 状态行 `S(494)` 上方）；`RightMetrics(preset)` 统一算核心卡（`_rCompArea` 名义 136 px；无 MOD 时沿用满高，卡片高 clamp 52..112）、MOD 标题头（`S(26)`，前后间距 6/4 px，保持老版 2 mod 时总高恰好 300 不出现滚动条）、MOD 卡（名义 128 px，高 clamp 52..112；6 张需要 6*52+5*8=352 px）。`contentH` 超出 300 才有滚动。
- 垂直裁剪：`OnPaint` 用 `g.Save()/g.SetClip(_rRightView, Intersect)` 包住核心卡 + MOD 头 + MOD 卡绘制，只画与可视区相交的卡片；滚动条 `DrawRightScrollbar` 画在视图右侧（5 px 宽，颜色同左栏 `GameList`，thumb 高 = `viewH*viewH/contentH` 最小 22 px）；`g.Restore` 后再画进度条与状态文字。
- 滚轮：`WheelMessageFilter`（`Application.AddMessageFilter`）拦截 `WM_MOUSEWHEEL`，指针在 `_rRightView` 内就滚右侧（每格 72 逻辑 px），不再要求右侧有焦点（左栏 GameList 聚焦时滚轮优先给右侧；指针在左栏仍滚左栏）；`OnMouseWheel` 与卡片按钮的 `MouseWheel` 也接上 `ScrollRightByWheel` 兜底。
- 滚动条拖动：`OnMouseDown` 命中 `InRightScrollbar` 开始拖，`OnMouseMove` 按拖动距离换算 `_rScroll`，`OnMouseUp` 结束。
- 命中测试随滚动：`GetCompRect` / `GetModHeaderRect` 返回屏幕坐标（`view.Y + contentY - _rScroll`）；`OnMouseDown/OnMouseMove` 只在 `_rRightView.Contains(point)` 时命中卡片勾选 / MOD 标题折叠 / hover，被裁掉的区域点不到。`OnSelectionChanged`、`ApplyManualDir` 重置 `_rScroll=0`；折叠 MOD 标题时 `_rScroll=0`；`RefreshLocal`/`UpdateUi`/`ApplyLayout` 都 `ClampRightScroll`（切游戏/刷新/缩放后不越界）。
- 卡片按钮：`UpdateUi` 里按滚动后的卡片矩形算 详情/卸载 bounds，只有整颗按钮都在 `_rRightView` 内才 `Visible=true`（子控件不会被 GDI 裁剪，避免残留在状态行/进度条上）；`FlatButton[6]` → `[16]`，修复第 7/8 个组件（megacity/smoothcam）没有 详情/卸载 按钮。
- 无溢出时（如 Big Walk 2 个组件 / MOD 折叠后）保持原样，不画滚动条。

### 21.2 验证记录（2026-12-30，v2.3 = 127,488 B / sha256 `7519ac67f4f56045d4ce7f2326dd72ff650b775e79c60b1324f084b2c627675a`）

- 构建：`python manager\build_manager.py` rc=0（inner 240,640 B → payload 99,625 B → stub 127,488 B / `7519ac67…`）→ `dist\SteamLAN-Manager-v2.3.exe`；`--version` rc=0 → `SteamLAN Manager v2.3`；`--analyse --appid 322330 --json` rc=0。
- GUI 测试副本 `D:\SteamLANTest\def_ui_v23`（`D:\SteamLibrary\steamapps\common\Defilade` 的 exe/pck 硬链 + 其余复制，含已装的 lan/zh + 6 个 mod 状态；本地 presets + dist）；`STEAMLAN_GAME_DIR=<副本>`、`STEAMLAN_PRESETS_BASE=<repo>\presets`、`STEAMLAN_UPDATE_DISABLE=1` 启动：
  - 顶部：2 张核心卡 + `MOD（6）` 展开，第 3 张 mod 卡在 y≈486 处被**垂直裁剪**（像素检查 y≤608 物理是卡片、y≥609 恢复右栏面板底色），状态行 / 进度条 / 底部按钮区域干净；右侧出现细滚动条（截图 `docs/v2.3-modlist-scroll.png`）。
  - 滚轮：把 `WM_MOUSEWHEEL` 发到左栏 GameList 窗口（lParam 指向右栏）也能滚右侧（`WheelMessageFilter` 生效，左栏列表不动）；滚 4 格到底 `_rScroll` clamp 到 max，看到 CheatMenu → Smooth Camera Rotation（6 张 mod 全部），Smooth Camera 卡片 详情/卸载 按钮出现（修复数组槽位后；截图 `docs/v2.3-modlist-bottom.png`）。
  - 点击命中：滚到底后点 Smooth Camera Rotation 卡片（逻辑 430,460）→ 勾选响应（卡片高亮 `✓`、主按钮从 `安装所选` 变 `安装所选（1）`；截图 `docs/v2.3-modlist-toggled.png`）；卡片 详情/卸载 子按钮 bounds 与滚后卡片对齐（详情按钮 rect 逻辑 x706..750 y436..459；`ChildAt` 命中，子按钮点击自动化受锁屏/最小化影响未触发弹窗，但可见性与位置已核对）。
  - MOD 折叠：滚回顶部点 `MOD（6）` 标题头（逻辑 500,341）→ 折叠为 `MOD（6）▸`，总高 168 < 300，滚动条消失、`_rScroll=0`，状态行正常（截图 `docs/v2.3-modlist-collapsed.png`）；再点展开恢复 6 张卡 + 滚动条。
  - 无溢出回归：MOD 折叠态（相当于少量组件）无滚动条、卡片按原布局；`--analyse` 正常；未改 presets/组件数据/其他游戏面板代码路径。
- 未验证：真实鼠标在物理屏幕上的滚轮/拖动（自动化环境桌面锁屏，用 `PostMessage` + 消息过滤器验证）；详情弹窗按钮真实点击（子控件 `PostMessage` 在锁屏下不触发 Click，但滚动后按钮 rect/可见性与截图已核对，勾选点击已验证命中）；触摸板惯性滚动。
- 截图：`docs/v2.3-modlist-scroll.png`、`docs/v2.3-modlist-bottom.png`、`docs/v2.3-modlist-toggled.png`、`docs/v2.3-modlist-collapsed.png`。

## 22. v2.4：修复右侧列表文字未裁剪（TextRenderer/GDI vs GDI+ SetClip）

> 2026-12-30。v2.3 的 `g.SetClip(_rRightView, Intersect)` 只能裁 GDI+ 画出来的卡片底色/边框；`.NET Framework` 的 `TextRenderer.DrawText` 走 GDI，**不遵守 Graphics.SetClip**，卡片标题 / meta / 描述 / 勾选对号仍画到状态行上（像素证据：v2.3 截图 y=600–606 底色被裁成 (18,18,23)，但 y=612–640 还有 (240,240,244)/(168,168,180) 文字像素，且与状态行文字重叠）。

### 22.1 改动（`manager/ManagerGui.cs`，仅 `OnPaint` 右侧内容）

- 弃用 `SetClip` 画右侧内容：每帧建一块 `Bitmap(_rRightView.Width, _rRightView.Height)`，用 `Graphics.FromImage` 设 `SmoothingMode=AntiAlias` + `TextRenderingHint=ClearTypeGridFit`，先用 `P.Panel` 填底，再把核心卡 / MOD 标题头 / MOD 卡按 `localRect = screenRect - _rRightView.Location`（保留同一套 S() 物理像素坐标，未做 DPI 缩放，避免 125%/150% 模糊）画到位图上；`Graphics.DrawImageUnscaled(vbuf, _rRightView.X, _rRightView.Y)` 1:1 贴回主 Graphics。位图边界天然裁掉 GDI 文字，卡片文字/底色/对号都不会越过 `_rRightView` 下边界（y=608 物理）。
- 滚动条 `DrawRightScrollbar` / 进度条 / 状态行仍在主 Graphics 上画（不在位图内）；命中测试、`_rScroll` clamp、MOD 折叠归零、子按钮可见性/位置全部沿用 v2.3。
- 版本 2.3 → 2.4（`build_manager.py VERSION`、`Core.Version`、`manager/latest.json`）。

### 22.2 验证记录（2026-12-30，v2.4 = 127,488 B / sha256 `496887cd03f39f5003a8034b326d52c83550f7b4c4ae8801fa0813d32375fadb`）

- 构建：`python manager\build_manager.py` rc=0（inner 240,640 B → payload 99,781 B → stub 127,488 B / `496887cd…`）→ `dist\SteamLAN-Manager-v2.4.exe`；`--version` rc=0 → `SteamLAN Manager v2.4`；`--analyse --appid 322330 --json` rc=0。
- GUI（测试副本 `D:\SteamLANTest\def_ui_v24` = 正版 exe/pck 硬链 + 已装 lan/zh/6 mod 状态复制；本地 presets/dist；DPI 125% → 1000×862 物理，`_rRightView` 物理 x=445..949、y=233..607）：
  - 顶部截图 `docs/v2.4-modlist-scroll.png`：卡片底/文字都被裁在 y≤607；像素检查（PIL/numpy）y≥608 区域 x445..949：**bright>210 像素 = 0**（旧 v2.3 截图为 1,665）、titleish（近白 240）像素 = 0（旧 825）、y=609..616 纯面板底色 (18,18,23)（旧 y=608–640 有一条 608..640 的溢出文字带，gap 区非背景像素 1,699）；新图 y≥608 的非背景像素只剩 `(621..636)` 状态行文字 + `(694..699)` 右栏底边框，状态行完整独立，不再与卡片重叠。
  - 滚到底截图 `docs/v2.4-modlist-bottom.png`：Smooth Camera Rotation 完整可见（详情/卸载按钮在），y≥608 像素检查同上（bright>210=0，gap=0，bands 621..636 状态行 + 694..699 边框）。
  - 滚轮（发到左栏 GameList 窗口，lParam 指右栏 → `WheelMessageFilter` 转到右栏）生效；点 Smooth Camera 卡片（逻辑 430,460）勾选响应（`docs/v2.4-modlist-toggled.png`）；点 `MOD（6）` 标题折叠/展开、折叠时无滚动条并归零（`docs/v2.4-modlist-collapsed.png`）。
  - 回归：无溢出（折叠态）无滚动条；`--analyse` 正常；未改 presets/组件资产。
- 未验证：真实物理鼠标滚轮/拖动（锁屏环境用 PostMessage 验证）；详情子按钮真实弹窗点击（同 v2.3，仅核对滚动后梯形按钮 rect/可见性 + 截图）；150% DPI 下离屏位图逐像素外观（按物理像素 1:1 贴回，逻辑同 125%）。
- 截图：`docs/v2.4-modlist-scroll.png`、`docs/v2.4-modlist-bottom.png`、`docs/v2.4-modlist-toggled.png`、`docs/v2.4-modlist-collapsed.png`。

## 23. v2.5：GitLab 成为直连之后的第一备选源（镜像仓库 + Generic Package Registry）

> 2026-12-31。GitHub 直连失败/超时后**先走 GitLab**，仍失败才走原来的 `gh-proxy.com` 等前缀镜像 / jsDelivr raw CDN；旧兜底顺序保持可用。

### 23.1 GitLab 资源

- 公开镜像仓库：`https://gitlab.com/steamlan/SteamLAN`（GitLab project id `90940117`，匿名 raw 可读，UTF-8）
  - 仓库 raw 模板：`https://gitlab.com/steamlan/SteamLAN/-/raw/main/<path>`（例如 `presets/index.json`、`manager/latest.json`、`manager/mirrors.json`）
- 公开组件包（Generic Package Registry，匿名 GET 可下）：`https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/<tag>/<file>`
  - `pkg = steamlan`；`ver/tag` = GitHub Release tag（`components-v1` 的 16 个组件资产；管理器 exe 用 `v2.5` / `v2.4` / `v2.3`）
  - 上传格式：`PUT` 同一 URL + `PRIVATE-TOKEN`；token 来自 env `GITLAB_TOKEN` 或 `D:\SteamLANTest\gitlab_token.txt`（**不提交仓库/文档/报告**，脚本/管理器也不打印 token）
- `manager/latest.json` 的 `mirror_url` = `https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/v2.5/SteamLAN-Manager-v2.5.exe`；`url` 仍是 GitHub Release。

### 23.2 管理器改动（`manager/ManagerGui.cs`）

- `GitHubMirror` 新增内置默认（与 `manager/mirrors.json` 的 `gitlab` 块一致；拉不到 mirrors.json 时用内置，`EnsureLoaded()` 也把 GitLab raw 加入拉 mirrors.json 的候选：GitHub 直连 → GitLab → 前缀镜像 → raw CDN）：
  - `gitlab.raw_base = https://gitlab.com/steamlan/SteamLAN/-/raw/main/`
  - `gitlab.package_url = https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/{tag}/{file}`
- URL 映射（`Expand()`）：
  - 仓库 raw（`raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main/<path>`、`github.com/fdvecbtwdh/SteamLAN/raw/main/<path>`，含仓库根）→ `raw_base + path`；
  - Release 附件（`github.com/fdvecbtwdh/SteamLAN/releases/download/<tag>/<file>`）→ `package_url` 替换 `{tag}` / `{file}`；
  - 其它 GitHub URL（如上游 Minidoracat 仓库）不生成 GitLab 候选，行为不变。
- 展开顺序（`auto`）：**直连 → GitLab → 上次成功的其它镜像 → 前缀镜像 → raw CDN**；`lastGood` 不会再抢到直连/GitLab 前面（GitLab 成功时它本来就在直连后第一项）。`custom`：自定义前缀 → 直连 → GitLab；`off`：只直连（不走 GitLab/镜像）。
- 标签：`SourceLabel()` 对 `gitlab.com` 返回 `GitLab 直连`（安装日志 `来源：GitLab 直连（下载：…）`；CLI `[presets] mirror=GitLab 直连`、`[update] mirror=GitLab 直连`）。
- 自更新：`UpdateClient.DownloadVerified` 仍走 `PresetClient.DownloadToFile`（同一套逐候选下载 + `size`/`sha256` 校验 + 替换），`url` 为 GitHub Release 时 GitHub 不可达会自动落到 GitLab 候选；`mirror_url` 直接是 GitLab Generic Package。新增 CLI `--download-update [--out <file>]`（验证用，输出 `[update-download] source=… used=… last=… mirror=… size=… sha256=…`）与测试钩子 `STEAMLAN_UPDATE_ONLY_MIRROR=1`（跳过 `url` 只用 `mirror_url`）。
- 测试钩子：`STEAMLAN_GITLAB_RAW_BASE` / `STEAMLAN_GITLAB_PACKAGE_URL`（覆盖 GitLab 地址，可指向不可用 host 验证旧兜底）。
- 版本 2.4 → 2.5：`build_manager.py VERSION`、`Core.Version`、`manager/latest.json`（v2.5 url/size/sha256/notes/mirror_url）、`manager/mirrors.json`、README / `manager/README.md` / 本节。

### 23.3 `tools/mirror_to_gitlab.py`（幂等同步 GitHub → GitLab）

```powershell
# 默认 --what all、--tags components-v1,v2.5,v2.4,v2.3（token：env GITLAB_TOKEN 或 D:\SteamLANTest\gitlab_token.txt）
python tools\mirror_to_gitlab.py --what all
python tools\mirror_to_gitlab.py --what packages --tags components-v1,v2.5
python tools\mirror_to_gitlab.py --what git
python tools\mirror_to_gitlab.py --dry-run
```

- packages：`gh release view` 取 GitHub 资产列表（失败回退 GitHub API）→ 逐个 `HEAD`/`Range GET` 检查 GitLab 是否已有（已有跳过，幂等）→ 缺的下载（HTTPS + Range 断点续传，`--gh-proxy` / `STEAMLAN_GH_PROXY` / `HTTPS_PROXY` 仅用于 GitHub 下载；GitLab 上传直连）→ `PUT` 到 Generic Package Registry；校验下载 size；`--force` 可重传。
- git：`git push https://oauth2:<token>@gitlab.com/steamlan/SteamLAN.git HEAD:refs/heads/main --tags`（token 只在命令行 URL 中，不写入 `.git/config`，输出里脱敏）；`--source-ref` 可指定推送 ref。
- `--what packages` 上传了：`components-v1` 全部 16 个资产 + `v2.5` / `v2.4` / `v2.3` 管理器 exe。`--what git` 推了 main + 全部 tags。

### 23.4 验证记录（2026-12-31，v2.5 = 128,512 B / sha256 `0cb3124be5d09ef3d9df97d574c23330f331885d379ecb4ca6f297f60054437b`）

- 构建：`python manager\build_manager.py` rc=0（inner 243,712 B → payload 100,866 B → stub 128,512 B / `0cb3124b…`）→ `dist\SteamLAN-Manager-v2.5.exe`；`--version` rc=0 → `SteamLAN Manager v2.5`；`--analyse --dir D:\SteamLANTest\defilade_gl_v25 --json` rc=0（`ok: true`）。
- 匿名 curl（无 token，`--noproxy '*'`）：
  - `GET https://gitlab.com/steamlan/SteamLAN/-/raw/main/presets/index.json` → HTTP 200，128 B，`text/plain; charset=utf-8`；
  - `GET .../manager/latest.json` → 200，803 B（version 2.5 / size 128512 / sha256 `0cb3124b…` / mirror_url GitLab v2.5）；`GET .../manager/mirrors.json` → 200，1362 B；
  - `GET https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/components-v1/defilade-lan-v1.zip` → 200，3,730,702 B，sha256 `9fa31b8b91aed6ad70e33f66048632bfb83bc528c1b4bf3fe98c0eea5ada1da5`（与 `presets/defilade.json` 一致）；lowtide/mayodefense 匿名 HEAD 也是 200 且 Content-Length 与预设一致（33,542,376 / 78,869,363）；
  - `GET …/packages/generic/steamlan/v2.5/SteamLAN-Manager-v2.5.exe` → 200，128,512 B，sha256 `0cb3124be5d09ef3d9df97d574c23330f331885d379ecb4ca6f297f60054437b`。
- 管理器（`STEAMLAN_GH_DIRECT_BLOCK=1`，不设 `STEAMLAN_PROXY`）：
  - `--scan` rc=0：`[presets] source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/ count=5`、`[presets] mirror=GitLab 直连`（5 个预设：defilade/bigwalk/pz/drg/hoi4；旧游戏扫描正常）；
  - `--check-update` rc=0：`[update] source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/ current=2.5 latest=2.5 newer=0`、`[update] mirror=GitLab 直连`、`[update] OK`；
  - 组件安装（副本 `D:\SteamLANTest\defilade_gl_v25`，`--install --dir … --components lan --game defilade`）rc=0：下载 3.6 MB（sha256/size 校验通过，zip 来自 GitLab Generic Package），日志 `来源：GitLab 直连（下载：联机补丁（SteamLAN））`、`已安装…`、`[install] OK`；
- 自更新路径（`--download-update`）：
  - GitHub `url`（`STEAMLAN_PROXY=http://127.0.0.1:7890`，无 block）rc=0：`source=https://raw.githubusercontent.com/…/main`、`used=https://github.com/…/releases/download/v2.5/SteamLAN-Manager-v2.5.exe`、`last=直连`、`mirror=0`、128512 B / sha256 `0cb3124b…`、`OK`；
  - 模拟 GitHub 不可达（`STEAMLAN_GH_DIRECT_BLOCK=1`，不设代理）`--download-update` rc=0：`source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/`、`used=https://github.com/…/releases/download/v2.5/SteamLAN-Manager-v2.5.exe`、`last=GitLab 直连`、`mirror=1`、128512 B / sha256 `0cb3124b…`、`OK`（`url` 的 GitHub Release 地址经 GitLab Generic Package 候选实际下载）；
  - 只用 `mirror_url`（`STEAMLAN_GH_DIRECT_BLOCK=1 STEAMLAN_UPDATE_ONLY_MIRROR=1`）`--download-update` rc=0：`source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/`、`used=https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/v2.5/SteamLAN-Manager-v2.5.exe`、`mirror=1`、128512 B / sha256 `0cb3124b…`、`OK`；
- 反方向（GitLab 不可达 → 旧兜底）：
  - `STEAMLAN_GH_DIRECT_BLOCK=1 STEAMLAN_GITLAB_RAW_BASE=https://127.0.0.1:1/raw/ --scan` rc=0：`[presets] source=https://gh-proxy.com/https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main count=5`、`[presets] mirror=gh-proxy.com 镜像`；
  - `STEAMLAN_GH_DIRECT_BLOCK=1 STEAMLAN_GITLAB_PACKAGE_URL=https://127.0.0.1:1/pkg/{tag}/{file} --install … --components lan`（副本 `defilade_gl_rev`）rc=0：`来源：gh-proxy.com 镜像（下载：联机补丁（SteamLAN））`、`[install] OK`；
- 镜像设置模式照常：`STEAMLAN_MIRROR_MODE=off`（+代理）`--check-update` rc=0 → 只用 GitHub 直连（`source=https://raw.githubusercontent.com/…`，无 mirror 行）；`STEAMLAN_MIRROR_MODE=custom STEAMLAN_MIRROR_CUSTOM=https://gh-proxy.com/ STEAMLAN_GH_DIRECT_BLOCK=1 --check-update` rc=0 → `source=https://gh-proxy.com/…`、`mirror=gh-proxy.com 镜像`。
- GitHub / GitLab 同步：`git -c http.proxy=http://127.0.0.1:7890 push origin HEAD:main` rc=0（`a973fe2..a47e38c` → `…6188670` → 本节 docs 提交）；`gh release create v2.5 dist\SteamLAN-Manager-v2.5.exe` rc=0（asset 128,512 B / `0cb3124b…`，`gh release upload --clobber` 更新为最终构建）；`python tools\mirror_to_gitlab.py --what git` rc=0（GitLab main `6188670` + 全部 tags，`refs/heads/main` 新建）；`--what packages` rc=0：`components-v1` 16/16（首轮 7 跳过 + 9 上传，failed=0）、`v2.5/v2.4/v2.3` 3/3 上传；再跑一次 `--tags components-v1,v2.5,v2.4,v2.3` → `total=19 uploaded=0 skipped=19 failed=0`（幂等）。
- 未验证：真实被墙网络下的端到端体验（本机用 `STEAMLAN_GH_DIRECT_BLOCK=1` + 直连 GitLab 验证）；GitLab 不可达时的超时行为只验证了连接被拒（`127.0.0.1:1`），没模拟 GitLab 慢速/半途断流；管理器 GUI 自更新点击流程未重跑（用同一 `UpdateClient.DownloadVerified` 逻辑的 `--download-update` CLI 验证下载+校验，替换/重启路径与 v1.4-v2.4 相同，未改）；历史管理器 exe `v2.1`-`v1.x` 未上传 GitLab（只传了 v2.3/v2.4/v2.5）；`radmin-vpn` 与用户输入等其它资产不在 GitLab（Release 附件映射只覆盖本仓库 tag 资产；Radmin 官网/镜像路径保持原样）。

## 24. v2.6：手动选择下载节点（下载源）

> 2026-12-31。设置里的「GitHub 加速镜像」三态扩成「**下载节点 / 下载源**」列表：16 个选项（自动 / 关闭只直连 / GitHub 直连 / GitLab / 8 个前缀镜像 / 3 个 jsDelivr raw CDN / 自定义前缀），数据驱动（`manager/mirrors.json` + 内置默认），改列表不用重发 EXE。

### 24.1 节点、展开顺序与回退

- 新增 `GitHubMirror.NodeOption{Key,Label,Kind,Url}` 与 `GitHubMirror.Nodes()`：`EnsureLoaded()` 拉到的 `mirrors.json`（`prefix_mirrors` / `raw_cdns` / `gitlab`）优先，失败用内置默认（与文件一致）；当前已保存但已不在列表里的节点也会追加显示，不会"丢选择"。
- 节点 key（也是 `settings.json` 的 `download_node` 取值）：`auto`（默认）/ `off`（只直连，旧「关闭」）/ `direct`（GitHub 直连）/ `gitlab` / `prefix:<url>` / `cdn:<url>` / `custom`。
- 短标签：`GitHub 直连`、`GitLab`、前缀取 host（`gh-proxy.com`、`gh-proxy.org`、`fastgit.cc`、`ghproxy.imciel.com`、`github.ednovas.xyz`、`tvv.tw`、`xsadwsd.kdns.fr`、`gh.gh-proxy.cn`）、raw CDN 取 `jsDelivr (cdn)` / `jsDelivr (fastly)` / `jsDelivr (gcore)`、`自定义前缀`。
- `GitHubMirror.Expand(url)` 顺序（v2.6）：

| download_node | 候选顺序 |
| --- | --- |
| `auto` | 直连 → GitLab → 上次成功源 → 前缀镜像（`mirrors.json` 顺序）→ raw CDN（仅仓库 raw 文件） |
| `off` | 只直连（与旧 `github_mirror=off` 相同） |
| `direct` | 直连 → GitLab → 上次成功源 → 前缀 → CDN（直连被 `STEAMLAN_GH_DIRECT_BLOCK=1` 屏蔽时自动从 GitLab 开始） |
| `gitlab` | GitLab（raw + Generic Package）→ 直连 → 上次成功源 → 前缀 → CDN |
| `prefix:<url>` | 所选前缀 → 直连 → GitLab → 上次成功源 → 其它前缀 → CDN（重复项去重） |
| `cdn:<url>` | 所选 raw CDN（**仅仓库 raw 文件**）→ 直连 → GitLab → 上次成功源 → 前缀 → 其它 CDN |
| `custom` | 自定义前缀 → 直连 → GitLab → 上次成功源 → 前缀 → CDN |

- 选中节点一律**只排第一、失败自动回退**（没有「只用所选节点不回退」开关）；`raw CDN` 选中时非仓库 raw 文件（Release 资产 / 其它 GitHub 仓库 URL）自动跳过该节点、直接走默认顺序，不会因此失败（已用 `--download-update` 验证：`cdn:` 节点下 release 资产落到 GitLab）。
- 选中节点同样作用于拉 `mirrors.json` 本身（`EnsureLoaded()` 改为复用 `Expand(RepoRootUrl)`，再补 `github.com/.../raw/main` 直连）；`RepoBases()`（presets / tools / latest）走同一套。`presets/tools.json` 走 `RepoBases()`；Radmin 的 `url` 是官网（非 GitHub，不受节点影响），`mirror_url`（GitHub Release）走 `Expand`。
- `SourceLabel()` 对 jsDelivr 改为 `jsDelivr (cdn|fastly|gcore) 镜像`（原来是 host），CLI `[presets] mirror=` / `[update] mirror=` 与安装日志 `来源：…` 都显示实际用的源；`LastDownloadSource` 不变。

### 24.2 设置持久化与兼容

- `%APPDATA%\SteamLAN\settings.json` 新键 `download_node`（值见 24.1）；`custom` 复用现有 `github_mirror_custom` 存前缀。
- `SaveNode(node, custom)`：`auto` 删 `download_node` 与 `github_mirror`；`off`/`custom` 同步写旧 `github_mirror`（`custom` 还写 `github_mirror_custom`）；`prefix:`/`cdn:`/`gitlab`/`direct` 写 `download_node` 并删 `github_mirror`（旧版 exe 读会按 auto）。保留旧签名 `SaveSettings(mode, custom)` 转发到 `SaveNode`。
- 读取优先级 `GitHubMirror.Node()`：`STEAMLAN_MIRROR_NODE` 环境变量 → `STEAMLAN_MIRROR_MODE` 环境变量（旧钩子）→ settings `download_node` → settings `github_mirror`（旧三态）→ `auto`。旧设置无需迁移即可读；非法 `download_node` 回落到旧 `github_mirror`。
- 旧三态语义保持：`github_mirror=off` 只直连；`github_mirror=custom` + `github_mirror_custom=…` 先自定义前缀；`auto`/缺省 = 默认顺序。
- 测试钩子：`STEAMLAN_MIRROR_NODE`（`auto` / `off` / `direct` / `gitlab` / `prefix:<url>` / `cdn:<url>` / `custom`，接受裸 http(s) URL 当作 prefix）；旧 `STEAMLAN_MIRROR_MODE` / `STEAMLAN_MIRROR_CUSTOM` / `STEAMLAN_MIRROR_PREFIXES` / `STEAMLAN_GH_DIRECT_BLOCK` / `STEAMLAN_GITLAB_RAW_BASE` / `STEAMLAN_GITLAB_PACKAGE_URL` 全部保留。
- 版本 2.5 → 2.6：`manager/build_manager.py VERSION`、`Core.Version`、`manager/latest.json`（v2.6 / size / sha256 / mirror_url = GitLab Generic Package v2.6）、`manager/mirrors.json`（note 更新）。

### 24.3 设置对话框（`SettingsDialog`）

- 标题改为「设置 · Nexus API Key / 下载节点（下载源）」；对话框 560×640 逻辑像素（原 560×470），Nexus Key 区不变。
- 节点列表 2 列 × 8 行（每项 250×24，`FlatButton`，选中 = 金色 Accent），行按 `Nodes()` 顺序：自动（推荐）/ 关闭（只直连）/ GitHub 直连 / GitLab / 8 个前缀镜像 / jsDelivr (cdn) / jsDelivr (fastly) / jsDelivr (gcore) / 自定义前缀。超过 16 项时列表可滚轮滚动（`OnMouseWheel` + 每个按钮的 `MouseWheel`），滚动到当前选中行。
- 底部 `当前：…` 说明由 `GitHubMirror.DescribeNode(key)` 生成（选 `自定义前缀` 时显示输入框，默认 `https://gh-proxy.com/`；保存前校验非空并补 `https://` / 尾部 `/`）。
- 保存写 `download_node` +（`custom` 时）自定义前缀，提示「设置已保存（Nexus API Key + 下载节点）」/「设置已保存（下载节点；Nexus API Key 未修改）」。
- 截图：`docs/v2.6-settings-download-node.png`（节点列表，选中 `gh-proxy.com`）。

### 24.4 验证记录（2026-12-31，v2.6）

- 构建：`python manager\build_manager.py` rc=0（inner 247,808 B → payload 102,718 B → stub 130,560 B / sha256 `410e69d949331edc78e2c8e637c978f0d8ff16cfa8bc1c738309e92d166a14e1`）→ `dist\SteamLAN-Manager-v2.6.exe`；`--version` rc=0 → `SteamLAN Manager v2.6`；`--analyse --dir D:\SteamLANTest\defilade_gl_v25 --json` rc=0（`"ok": true`）。
- 设置界面/持久化（临时 harness 编译 `ManagerGui.cs` 打开真实 `SettingsDialog`，点选 `gh-proxy.com` → 保存）：`settings={"download_node":"prefix:https://gh-proxy.com/"}`；截图 `docs/v2.6-settings-download-node.png`（700×800，125% DPI，16 个节点 2 列 8 行，`gh-proxy.com` 高亮）。
- 选节点 → `--check-update` / `--scan`（`STEAMLAN_GH_DIRECT_BLOCK=1`，不设代理）：
  - `download_node=prefix:https://gh-proxy.com/`：`[update] source=https://gh-proxy.com/https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main …`、`[update] mirror=gh-proxy.com 镜像`、rc=0；
  - `STEAMLAN_MIRROR_NODE=prefix:https://gh-proxy.org/`：`[presets] source=https://gh-proxy.org/… count=5`、`[presets] mirror=gh-proxy.org 镜像`、rc=0；
  - `STEAMLAN_MIRROR_NODE=gitlab`：`[presets] source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/ count=5`、`[presets] mirror=GitLab 直连`、rc=0；
  - `STEAMLAN_MIRROR_NODE=cdn:https://fastly.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/`：`[presets] source=https://fastly.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/ count=5`、`[presets] mirror=jsDelivr (fastly) 镜像`、rc=0。
- 旧设置/旧钩子兼容：
  - `{"github_mirror":"off"}`（不 block）`--check-update` rc=0 → `source=https://raw.githubusercontent.com/…`，无 mirror 行（只直连）；
  - `{"github_mirror":"custom","github_mirror_custom":"https://gh-proxy.com/"}` + block `--scan` rc=0 → `source=https://gh-proxy.com/…`、`mirror=gh-proxy.com 镜像`；
  - 迁移优先级：`{"download_node":"gitlab","github_mirror":"off"}` + block `--check-update` rc=0 → GitLab；`{"download_node":"bogus","github_mirror":"off"}` → 落到旧 `off` 只直连；`{}` + block → GitLab；
  - `STEAMLAN_MIRROR_MODE=off`（不 block）`--check-update` rc=0 → 只用直连（无 mirror 行）；`STEAMLAN_MIRROR_MODE=custom STEAMLAN_MIRROR_CUSTOM=https://gh-proxy.org/` + block `--scan` rc=0 → `source=https://gh-proxy.org/…`；`STEAMLAN_MIRROR_MODE=off` + `STEAMLAN_MIRROR_NODE=gitlab` + block → 节点钩子优先，走 GitLab。
- 组件 zip（`D:\SteamLANTest\defilade_gl_v25`，block=1）：`--uninstall --components lan` rc=0 → `--install --components lan`：
  - `STEAMLAN_MIRROR_NODE=prefix:https://gh-proxy.org/` rc=0，日志 `来源：gh-proxy.org 镜像（下载：联机补丁（SteamLAN））`、`[install] OK`；
  - `STEAMLAN_MIRROR_NODE=gitlab` rc=0，日志 `来源：GitLab 直连（下载：联机补丁（SteamLAN））`、`[install] OK`。
- 自更新下载（`--download-update --out …`，block=1）：
  - `prefix:https://gh-proxy.com/` rc=0：`source=https://gh-proxy.com/…`、`last=gh-proxy.com 镜像`、`mirror=1`、128512 B / sha256 `0cb3124b…`（当时 latest 仍 v2.5）；
  - `cdn:https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main/` rc=0：`source=https://cdn.jsdelivr.net/…`（raw 走所选 CDN），Release 资产自动跳过 CDN → `last=GitLab 直连`、`mirror=1`、128512 B / `0cb3124b…`；
  - `gitlab` rc=0：`source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/`、`last=GitLab 直连`、`mirror=1`、128512 B / `0cb3124b…`。
- tools / Radmin（block=1，`STEAMLAN_MIRROR_NODE=gitlab`）：`--radmin-download --out …` rc=0：`[tools] source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/ count=1 tool=radmin-vpn …`，官网下载 55,371,080 B / sha256 `717A8714…` 校验通过、`[radmin] OK`（Radmin 官网非 GitHub 不走节点；`mirror_url` 走 `Expand`）。
- 发版后实测（main `51e8a53`，v2.6）：`--version` rc=0 → `SteamLAN Manager v2.6`；`--check-update`（不 block）rc=0 → `source=https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main current=2.6 latest=2.6 newer=0`；`STEAMLAN_GH_DIRECT_BLOCK=1`（auto）rc=0 → `source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/ current=2.6 latest=2.6 newer=0`、`mirror=GitLab 直连`；`STEAMLAN_GH_DIRECT_BLOCK=1 STEAMLAN_MIRROR_NODE=prefix:https://gh-proxy.com/ --check-update` rc=0 → `source=https://gh-proxy.com/… current=2.6 latest=2.6 newer=0`；`STEAMLAN_GH_DIRECT_BLOCK=1 STEAMLAN_MIRROR_NODE=gitlab --download-update --out …` rc=0 → `source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/`、`last=GitLab 直连`、`mirror=1`、`size=130560`、`sha256=410E69D9…`（与 dist 一致）。
- GitHub / GitLab 同步：`git -c http.proxy=http://127.0.0.1:7890 push origin HEAD:main` rc=0（`c4e6133..51e8a53`）；`gh release create v2.6 dist\SteamLAN-Manager-v2.6.exe --title "v2.6 — 手动选择下载节点（下载源）" --notes-file … --latest` rc=0 → `https://github.com/fdvecbtwdh/SteamLAN/releases/tag/v2.6`（GitHub raw `manager/latest.json` 200 / 774 B，`version 2.6`；Release 附件 130,560 B / sha256 `410e69d9…`）。`python tools\mirror_to_gitlab.py --what all` rc=0：packages `total=20 uploaded=1 skipped=19 failed=0`（新增 v2.6 exe），git push main `c4e6133..51e8a53` + tags（`v2.5`、`v2.6` 新推送）；再跑一次 `--what all` rc=0 → `total=20 uploaded=0 skipped=20 failed=0`（幂等）。GitLab raw（匿名、无代理）`manager/latest.json` 200 / 774 B、`manager/mirrors.json` 200 / 1590 B、`presets/index.json` 200 / 128 B、`presets/tools.json` 200 / 627 B，均与 main（`git show HEAD:<path>`）逐字节一致；`GET …/packages/generic/steamlan/v2.6/SteamLAN-Manager-v2.6.exe` 200 / 130,560 B / sha256 `410e69d949331edc78e2c8e637c978f0d8ff16cfa8bc1c738309e92d166a14e1`（与 dist 相同）。
- 未验证：真实被墙网络下的端到端体验（用 `STEAMLAN_GH_DIRECT_BLOCK=1` + 真实镜像/GitLab 验证）；节点列表滚动（>16 项）只用代码审查（当前 mirrors.json 正好 16 项 = 8 行）；「只用所选节点不回退」未实现（按任务说明会回退）；GitLab 节点在 GitLab 自身不可达时的表现沿用 v2.5（会回退直连/前缀/CDN）。

## 25. v2.7：致谢 / 第三方许可 页面

> 2027-01-02。管理器新增「致谢 / 第三方许可」对话框（`CreditsDialog`），入口在设置对话框底部；内容内置在 EXE 里（离线也能看），与仓库 `THIRD_PARTY_NOTICES.md` 对齐。

### 25.1 入口与交互

- 设置对话框（标题栏「设置」，`SettingsDialog`）底部按钮行：`保存` / `清除已保存的 Key` / **`致谢 / 第三方许可…`**（新，在「取消」左边）/ `取消`。
- 对话框 `CreditsDialog` 660×660 逻辑像素（125% DPI 下 825×825），暗色圆角卡片风格同 `SettingsDialog` / `ComponentDetailDialog`；Esc / Enter 关闭；点内容区外可拖动窗口（内容区内不拖）；底部金色「关闭」。
- 内容区（`Field` 圆角框，612×464 逻辑像素）可**滚轮 / ↑ ↓ / PgUp PgDn / Home End** 滚动；内部先画到离屏位图再贴（同 v2.4 右栏做法，TextRenderer 不吃 `SetClip`）；右侧细滚动条。
- 每条条目 5 行：**名称**（粗体）、**作者**、**许可证**（GPL / LGPL / MIT = 绿色，未声明 / 专有 = 橙色，其它 = 灰色）、**用途**、**链接**（金色；悬停变下划线 + 手型；点击 `Process.Start(UseShellExecute=true)` 用浏览器打开，与组件详情「打开来源页」同一逻辑）。
- 底部三个链接按钮打开仓库里的文件（`https://github.com/fdvecbtwdh/SteamLAN/blob/main/...`）：`第三方声明 THIRD_PARTY_NOTICES.md`、`LICENSE（GPL-3.0）`、`LGPL-3.0 全文`（`LICENSES/LGPL-3.0.txt`）。
- 底部提示：`共 12 项 · 滚轮 / ↑ ↓ / PgUp PgDn 滚动 · 点击链接用浏览器打开`。

### 25.2 内容（`CreditsDialog.Entries`，12 条 + 1 段不分发说明）

| # | 名称 | 作者 | 许可证 | 链接 | 用途 |
| --- | --- | --- | --- | --- | --- |
| 1 | SteamLAN（本程序） | SteamLAN 贡献者（fdvecbtwdh） | GPL-3.0 | github.com/fdvecbtwdh/SteamLAN | 管理器、安装器、预设（presets）、文档与联机代理源码本体 |
| 2 | gbe_fork（Goldberg Steam Emulator 活跃分叉） | Detanup01 及 gbe_fork 贡献者 | LGPL-3.0 | github.com/Detanup01/gbe_fork | `steam_api64_orig.dll`（Defilade 联机补丁）/ `bigwalk-steam` 组件 |
| 3 | EOS-Reimagined（本仓库分叉） | anishgoyal1108 及贡献者 | GPL-3.0 | github.com/anishgoyal1108/EOS-Reimagined | `bigwalk-eos` 组件（`EOSSDK-Win64-Shipping.dll`），分叉源码在 `third_party/eos-reimagined/` |
| 4 | Defilade_zh | Minidoracat | MIT | github.com/Minidoracat/Defilade_zh | Defilade 完整汉化 + 字体 |
| 5 | DefiladeSE | P3LAYModding / DefiladeSE Team | MIT | github.com/P3LAYModding/DefiladeSE | Mod 加载器 / Script Extender，全部 mod 的前置（Nexus mods/3） |
| 6 | Defilade Cheat & Sandbox Menu | P3LAY / DefiladeSE Team | 未声明（按原样打包，作者要求可下架） | nexusmods.com/defilade/mods/1 | 作弊 / 沙盒菜单，F10 |
| 7 | Low Tide — Zombie Evacuation Mode | WEIK3 | 未声明（按原样打包，作者要求可下架） | nexusmods.com/defilade/mods/338 | 僵尸撤离模式 |
| 8 | Mayo Defense Pack — HESCO, TOW, HMG & AA Defences | Mayo / MayoShnaise | 未声明（按原样打包，作者要求可下架） | nexusmods.com/defilade/mods/216 | 防御工事包 |
| 9 | Urban Warfare — Mega City Generator | Emp3rorKronk | 未声明（按原样打包，作者要求可下架） | nexusmods.com/defilade/mods/167 | 城市地图生成器 |
| 10 | Smooth Camera Rotation | Emp3rorKronk | 未声明（按原样打包，作者要求可下架） | nexusmods.com/defilade/mods/119 | 平滑相机旋转 |
| 11 | Radmin VPN | Famatech Corp. | 专有（仅提供官方安装包链接，不随仓库分发） | radmin-vpn.com | 虚拟局域网联机工具 |
| 12 | .NET Framework 4.x | Microsoft | Windows 自带（Microsoft .NET Framework 许可） | dotnet.microsoft.com/download/dotnet-framework | 管理器运行环境 |

- 末尾一段灰字：`不随仓库分发：Valve 的 steam_api64.dll（…）与 Defilade 游戏本体文件（Defilade.exe、Defilade.pck 等）。完整声明见仓库 THIRD_PARTY_NOTICES.md / LICENSE / LICENSES/LGPL-3.0.txt。`
- 数据全部硬编码在 `ManagerGui.cs`（C# 静态数组），**不联网**也能显示；没有从仓库拉 `THIRD_PARTY_NOTICES.md`（避免离线打不开）。

### 25.3 与 `THIRD_PARTY_NOTICES.md` 对齐（本次同时补的）

- 顶部加上本仓库链接，并注明 v2.7 起管理器「设置 → 致谢 / 第三方许可…」内置同一份清单。
- 补作者：Mayo Defense Pack → `Mayo / MayoShnaise`；Mega City Generator、Smooth Camera Rotation → `Emp3rorKronk`。
- 新增「运行环境 — .NET Framework 4.x」一节；Radmin VPN 补官网链接 `https://www.radmin-vpn.com/`。

### 25.4 验证记录（2027-01-02，v2.7）

- 构建：`python manager\build_manager.py` rc=0（inner 259,584 B → payload 107,124 B → stub 134,656 B / sha256 `c69ae27f139ee750d42788f935a08868e3880564a3d9c4e52d6ec2356c7cb89a`）→ `dist\SteamLAN-Manager-v2.7.exe`。
- CLI：`--version` rc=0 → `SteamLAN Manager v2.7`；`--analyse --dir D:\SteamLANTest\defilade_gl_v25 --json` rc=0（`"ok": true`，`"method": "S1"`，`"confidence": 86`）。
- GUI（临时 harness 编译 `ManagerGui.cs` + `app.manifest`，125% DPI，打开真实对话框）：
  - `CreditsDialog` 直接打开：截图 825×825 → `docs/v2.7-credits.png`（显示 SteamLAN / GPL-3.0、gbe_fork / LGPL-3.0、EOS-Reimagined / GPL-3.0、Defilade_zh / MIT、DefiladeSE 与底部三个链接按钮）；
  - 链接命中框：绘制后 `_links` 共 12 项；`HitLink(第 1 条链接中心)` → `0`（`https://github.com/fdvecbtwdh/SteamLAN`，rect 328×20 @125%）；悬停 / 点击分支走 `OpenUrl` = `Process.Start(UseShellExecute=true)`；
  - 滚到底部（反射调 `SetScroll(int.MaxValue)`，与 End 等价）：显示 Smooth Camera Rotation / Radmin VPN / .NET Framework 4.x 与不分发说明（临时图未入库）；
  - `SettingsDialog`：底部找到按钮「致谢 / 第三方许可…」（bounds 182×48 @125%），触发 Click 后 `Application.OpenForms` 出现标题「致谢 / 第三方许可」的窗口（harness rc=0）→ 设置 → 致谢页入口通。
- 发版后实测：GitHub Release v2.7 附件 `SteamLAN-Manager-v2.7.exe` 134,656 B / sha256 `c69ae27f…`（`gh release view v2.7` digest 一致）；`--check-update`（`STEAMLAN_PROXY=http://127.0.0.1:7890`）rc=0 → `source=https://raw.githubusercontent.com/… current=2.7 latest=2.7 newer=0`、`[update] OK`；`STEAMLAN_GH_DIRECT_BLOCK=1 --check-update` rc=0 → `source=https://gitlab.com/steamlan/SteamLAN/-/raw/main/ current=2.7 latest=2.7 newer=0`、`mirror=GitLab 直连`。
- GitHub / GitLab 同步：`git -c http.proxy=http://127.0.0.1:7890 push origin HEAD:main` rc=0（`bcb1aeb..61f2494`）、`push origin v2.7` rc=0；`gh release create v2.7 dist\SteamLAN-Manager-v2.7.exe --title "v2.7 — 致谢 / 第三方许可页面" --notes-file … --latest` rc=0 → `https://github.com/fdvecbtwdh/SteamLAN/releases/tag/v2.7`；`python tools\mirror_to_gitlab.py --what all --tags v2.7 --gh-proxy http://127.0.0.1:7890` rc=0（GitLab main `bcb1aeb..61f2494`、新 tag `v2.7`；packages 新增 `v2.7/SteamLAN-Manager-v2.7.exe`，`failed=0`；再跑 `--what packages --tags v2.7` rc=0 → `total=1 uploaded=0 skipped=1 failed=0` 幂等）；GitLab raw（匿名、无代理）`manager/latest.json` 200 / 832 B、`THIRD_PARTY_NOTICES.md` 200 / 7,457 B、`docs/v2.7-credits.png` 200 / 58,812 B 均与 main 一致；`GET …/packages/generic/steamlan/v2.7/SteamLAN-Manager-v2.7.exe` 200 / 134,656 B / sha256 `c69ae27f139ee750d42788f935a08868e3880564a3d9c4e52d6ec2356c7cb89a`。
- token 检查：`git grep -nE "glpat-[A-Za-z0-9_-]{10,}"` 0 命中（未把 GitLab token 写进仓库/日志；仓库里 `git grep -n "glpat-"` 只有 `tools/mirror_to_gitlab.py` 原有的 2 处前缀校验字样，无真实 token）。
- 未验证：点链接真的拉起默认浏览器（只验了命中框 + `OpenUrl` 与组件详情「打开来源页」同一行代码，未在会话里实点弹浏览器）；Esc / Enter 关闭与鼠标滚轮只做了代码审查 + 反射 `SetScroll` 等价验证（未发真实键盘/滚轮消息）；窗口拖动、125% 以外 DPI 下排版未测。
