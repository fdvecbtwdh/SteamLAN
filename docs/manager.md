# SteamLAN 管理器（v1.3，薄客户端）

> 日期：2026-12-28。代码在 `manager/`；产物 `dist\SteamLAN-Manager-v1.3.exe`（130,560 字节，sha256 `6a0b7c38…`；`dist/` 不进 git，用 `manager/build_manager.py` 重建；csc 编译非确定性，每次构建 sha256 不同，大小固定 130,560 B）。
> 数据：`presets/`（从 GitHub 拉取：哪些游戏受支持、各有哪些组件、组件包的 URL + size + sha256；`presets/tools.json` 放非游戏工具/网络工具的下载信息，如 Radmin VPN）；组件本体 = GitHub Release `components-v1` 的附件；Radmin VPN 安装包 = 官网下载（失败回退 GitHub Release `radmin-vpn` 镜像），**不内嵌**。
> 取代 v1.0「懒人包 .cmd」和上一版内嵌 payload 的多游戏管理器（v1.0 记录见 `docs/installer.md`）。
> v1.1 → v1.2：底部 **Radmin VPN** 状态条（检测已装/未装 → 官网下载+镜像回退 → 静默 `/DIR` 安装 / 手动向导）。详见 §8。
> v1.2 → v1.3：Defilade 新增 **DefiladeSE**（前置）与 **Cheat & Sandbox Menu**（依赖 DefiladeSE）两个 mod：组件卡片下方新增**可折叠 MOD 区块**（`MOD（2）▾`）、组件 **详情** 弹窗（作者/版本/大小/依赖/来源页/完整说明）、`requires` 依赖（自动勾选/先装/卸载拦截、全部卸载按依赖逆序）。详见 §9。Radmin VPN 状态区分 **运行中 / 未运行**，已装未运行时多一个「运行」按钮。详见 §8。
> 面向玩家的使用说明：[`manager/README.md`](../manager/README.md)。

## 1. 它是什么（薄客户端）

一个 **约 128 KB 的单文件 EXE**（C# WinForms，.NET Framework 4.x csc 编译，免装运行时），**不内嵌任何 payload**（Radmin VPN 安装包也是运行时从官网/GitHub 镜像下载）。每次启动：

1. **扫本机 Steam 库**：注册表 `Valve\Steam`（InstallPath / SteamPath）→ 各库 `steamapps\libraryfolders.vdf` → 各库 `appmanifest_*.acf`（appid / name / installdir）→ `<lib>\steamapps\common\<installdir>` 存在才算。`STEAMLAN_GAME_DIR` 额外作为一个「自定义目录」项排在最前（可以点窗口里的「选择目录…」手动加目录）。
2. **拉兼容列表（presets）**：`presets/index.json` → 逐个 `presets/<id>.json`。默认按顺序回退：
   1. `https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main`
   2. `https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main`
   3. `https://github.com/fdvecbtwdh/SteamLAN/raw/main`

   每个来源先试 `<base>/presets/index.json`，失败再试 `<base>/index.json`（兼容 base 直接指向 `presets/` 目录）。设了 `STEAMLAN_PRESETS_BASE`（本地目录或 URL）就只用它，不走镜像。
3. **匹配游戏**：Steam 库里的游戏按 `appid` 匹配预设；自定义目录/没有 appid 时按预设的 `game_exe` + `game_files` 都在目录里来匹配。`status: supported` 显示「已支持」，`planned` 显示「即将支持」（不可安装），其余显示「未支持」。
4. **组件卡片 + 可折叠 MOD 区块**（右栏）：受支持的游戏，右栏上方是游戏标题 + 核心组件卡片（联机补丁 / 汉化：复选框、名字、`已安装/未安装`、`v版本 · 大小 · 作者 · 需要前置` 小字元信息、一行简述、`详情` 按钮）；`kind: "mod"` 的第三方 mod 放在下方 **`MOD（2）▾`** 可折叠区块里（点标题行折叠/展开；折叠时只显示标题和数量；展开后卡片样式、勾选、`详情`/`卸载` 与组件卡片一致）。点 `详情` 弹窗看完整信息（状态/版本/大小/作者/依赖/来源链接 + 可滚动的完整说明）。`installed_if` 里的路径都在 = 已安装。
5. **安装**：下载组件 zip（URL 来自预设；`STEAMLAN_ASSETS_BASE` 可覆盖）→ 校验 `size` 和 `sha256` → 解压 → 读 zip 里的 `manifest.json` → 按 manifest 执行（`backup` / `files` / `generate`）→ 把「本次安装的 manifest + 各文件 sha256」写进游戏目录 `SteamLAN_<组件id>.json`（同时记录 `requires` 依赖），并更新 `SteamLAN_安装信息.txt`。带 `requires` 的组件会**自动带上并先装前置**。
6. **卸载**：用游戏目录里保存的 `SteamLAN_<组件id>.json` 执行 `uninstall.restore` / `uninstall.remove`（删空的父目录），删掉该 manifest 并更新 `SteamLAN_安装信息.txt`（全部卸完就删掉它）。还在被别的组件 `requires` 的前置**不能单独卸载**（提示先卸依赖它的组件）；一次卸多个/「全部卸载」按依赖逆序（先卸依赖方）。
7. **Radmin VPN**（`presets/tools.json`）：检测本机是否已装 + 是否运行（`RvRvpnGui` 进程），底部状态条显示 `未安装` / `已安装 · 未运行 · 2.1.2（2.1.4952.2）` / `已安装 · 运行中 · 2.1.2（2.1.4952.2）`。未装时可点「安装 Radmin VPN…」→ 选安装位置 → 从官网下载（失败回退 GitHub 镜像）→ 校验 size+sha256 → Inno Setup `/VERYSILENT /DIR=…` 静默安装（`runas` 触发 UAC）→ 重新检测；也可在对话框里选「手动安装…」走官方交互向导。已装未运行时显示「运行」按钮 → 启动 `RvRvpnGui.exe` → 刷新为「运行中」。详见 §8。

没有任何 Defilade 专属逻辑写死在 C# 里：游戏/组件全部由 `presets/*.json` + 组件 zip 里的 `manifest.json` 描述（见 §3、§4、§6）。

其他：

- 不常驻、不写全局配置；只读写选中的游戏目录（以及 `%TEMP%\SteamLAN_<随机>` 临时目录，结束即删）。
- `Program.Main` 里把 `ServicePointManager.SecurityProtocol` 打开 TLS 1.2/1.1（.NET Framework 4.x 默认旧协议，连 GitHub 会报「未能为 SSL/TLS 安全通道建立信任关系」）。
- 控制台输出（CLI）强制 UTF-8（重定向/管道里中文不会变 `?`）。
- 界面：PerMonitorV2 DPI 感知（`manager/app.manifest`）、`Microsoft YaHei UI`、暗色卡片 + 金 `#E8B33A`、自绘圆角控件（`FormBorderStyle=None` 可拖动，Esc 关闭，Enter 触发「安装所选」，F5 重新扫描）。窗口 800×690 逻辑像素（v1.1 800×540；v1.2 为 Radmin 状态条加高到 600；v1.3 为右栏组件区 + MOD 区块 + 状态文字加高到 690；125% → 1000×862，150% → 1200×1035）。
- 截图（v1.3，125% DPI = 1000×862；对话框 700×588；**主界面用正常扫描（不设 `STEAMLAN_GAME_DIR`）、选中 Steam 库里的 Defilade**）：
  - `docs/ui-manager-v1.3.png` —— 左侧还是游戏列表（51 个游戏，Big Walk / Defilade 已支持）；右栏选中 Defilade：上面 2 张核心组件卡片（联机补丁、完整汉化），下面 **`MOD（2）▾`** 区块展开，列 DefiladeSE 与 Cheat & Sandbox Menu（小字元信息 + `详情` 按钮），底部 Radmin VPN `已安装 · 运行中`。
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
| `STEAMLAN_RADMIN_STATE` | **测试钩子**：`notinstalled` 时检测一律返回未安装（用来在已装机器上看「未安装」界面 / 测安装流程）。 |
| `STEAMLAN_RADMIN_OFFICIAL_URL` / `STEAMLAN_RADMIN_MIRROR_URL` | **测试钩子**：覆盖 `presets/tools.json` 里的官方 / 镜像下载地址（本地路径或 URL；可用来模拟官网失败→镜像回退、校验失败）。 |
| `STEAMLAN_RADMIN_NO_ELEVATE` | **测试钩子**：`1` 时启动 Radmin 安装器不加 `runas`（不弹 UAC，自动化测试用；正常使用不要设）。 |

### 2.2 命令行（脚本/测试用）

```
SteamLAN-Manager-v1.3.exe                                                   # 不给参数 = GUI
SteamLAN-Manager-v1.3.exe --scan                                            # 列预设 + 全部游戏（--list-games 同义）
SteamLAN-Manager-v1.3.exe --install   [--dir <gameDir>] [--game <presetId>] [--components a,b] [--nick N]
SteamLAN-Manager-v1.3.exe --uninstall [--dir <gameDir>] [--components a,b]
SteamLAN-Manager-v1.3.exe --radmin-status                                  # 检测本机 Radmin VPN（含 running / exe）
SteamLAN-Manager-v1.3.exe --radmin-download [--out <file>]                 # 只下载+校验安装包（不安装）
SteamLAN-Manager-v1.3.exe --radmin-install  [--dir <installDir>]           # 下载+校验+静默安装（会弹 UAC）
（--silent 是 --install 的别名）
```

- 退出码：0 成功；1 失败（`[install] ERROR: …` / `[uninstall] ERROR: …` / `[radmin] ERROR: …`）。
- `--radmin-*` 输出行前缀：`[tools]` / `[radmin]`（详见 §8.5）。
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
| `files` | `[{"from": "<zip 内路径>", "to": "<游戏目录相对路径>"}]`：覆盖拷贝；zip 里缺 `from` 报「组件包缺少文件」 |
| `generate` | `[{"to": "<相对路径>", "template": "<文本>"}]`：写文本文件（UTF-8 无 BOM）。模板替换 `${NICK}`、`${ACCOUNT_NAME}`（都 = 昵称）和 `${STEAMID}`（机器 SteamID，见下） |
| `backup` | `[{"file": "<游戏目录相对路径>", "to": "<备份相对路径>"}]`：安装时若 `to` 不存在、`file` 存在、且 `file` 的 sha256 ≠ zip 里同名 `from` 文件的 sha256 → 复制 `file` → `to`（`to` 已存在则不覆盖：重复安装不会毁掉原始备份） |
| `uninstall.restore` | `[{"from": "<备份相对路径>", "to": "<还原目标>"}]`：`from` 存在 → 拷回 `to` 并删备份；否则若 `to` 存在且其 sha256 == 安装时记录的 sha → 删掉（并提示可在 Steam 里验证文件完整性）；否则不动 |
| `uninstall.remove` | 相对路径数组：文件删除；目录递归删除（重试 5 次） |

（manifest 里的 `installed_if` 字段不参与判断——「是否已安装」只看预设里的 `installed_if`。）

### 4.1 安装时写到游戏目录的东西

- 组件文件：`files[].to`、`generate[].to`。
- `SteamLAN_<组件id>.json`：zip 里的 manifest + `requires`（来自预设）+ `installed_files`（`{相对路径: sha256}`，本次写入的全部文件），以后卸载就靠它。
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
- **校验顺序**：先下载 → 校验 size → 校验 sha256 → 解压 → 读 manifest → 校验 `manifest.id` → 才写游戏目录。
- **临时目录**：`%TEMP%\SteamLAN_<10位随机>`，`finally` 里删（重试）。
- **不回滚**：一次装多个组件时，如果第 2 个失败，第 1 个已装好的不回滚（修好后重跑即可；已装组件重复安装是幂等的）。

## 5. 组件资产（GitHub Release `components-v1`）

| Release | 资产 | 大小（字节） | sha256 | 对应 |
| --- | --- | --- | --- | --- |
| `components-v1` | `defilade-lan-v1.zip` | 3,730,702 | `9fa31b8b91aed6ad70e33f66048632bfb83bc528c1b4bf3fe98c0eea5ada1da5` | defilade / `lan` |
| `components-v1` | `defilade-zh-v0.5.2.zip` | 23,933,236 | `2a5a9cf90bc34fa50f971df38d853eff2e80307d252c59e4c44daf7642972cf0` | defilade / `zh` |
| `components-v1` | `defilade-defiladese-v1.3.0.zip` | 85,170 | `3735b10d77a6f9aa0a869912e3ff55e6236d3e70e2a1aa28f06eb7851eb6ca80` | defilade / `defiladese` |
| `components-v1` | `defilade-cheatmenu-v1.1.4.zip` | 45,595 | `fc3bf62fa20a46372fc1650caf8619081b9e490ce3ebdeafcb6868b45e83bdfa` | defilade / `cheatmenu` |
| `components-v1` | `bigwalk-eos-v1.zip` | 716,891 | `e0585854154bb781ebf59c461e48f3656f900812763320efd55cf0f3c7d018c2` | bigwalk / `eos` |
| `components-v1` | `bigwalk-steam-v1.zip` | 3,586,163 | `15e77c45d9679391a9365cc7912abef63ac26c043cd8a7cde57e1ded040b38bc` | bigwalk / `steam` |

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
- `defilade-cheatmenu-v1.1.4.zip`（3 个 payload 文件 + manifest，由 `build_components.py --only cheatmenu` 从 `defilade-cheatmenu-v1.1.4.zip` 重打包）：
  - `mods/defilade_cheat_menu/{main.gd,mod.json,README.md}`（上游包根目录的 README.md 移进 mod 目录）
  - `uninstall.remove`: `mods/defilade_cheat_menu`；`requires`: `["defiladese"]`
  - 来源：Nexus Mods <https://www.nexusmods.com/defilade/mods/1>（Defilade Tactical Cheat & Sandbox Menu v1.1.4，作者 P3LAY / DefiladeSE Team；第三方 mod，**如作者要求可下架**）。仅单人/沙盒生效，在线/LAN 多人自动禁用。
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
python manager\build_manager.py
# 可选：--csc <csc.exe>  --out <输出路径>
```

- 默认用 `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`；参数 `/target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:manager\app.manifest /win32icon:manager\assets\steamlan.ico`，引用 `System`、`System.Core`、`System.Drawing`、`System.Windows.Forms`、`System.IO.Compression`、`System.IO.Compression.FileSystem`、`System.Web.Extensions`。
- 输出 `dist\SteamLAN-Manager-v1.3.exe`（130,560 字节）。csc 产物非确定性：同一份源码每次 sha256 不同（本次记录 `6a0b7c380281bb50c1d6d3960da91b3391c1868a48057e3e82091198fd7d4b3c`）。
- 源码：`manager/ManagerGui.cs`（约 4,170 行，C# 5）、`manager/app.manifest`（version 1.3.0.0）、`manager/assets/steamlan.ico`。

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
| `defiladese` | DefiladeSE — Script Extender（F9 Mod 菜单 / Mod 加载器） | 1.3.0 | P3LAY（P3LAYModding）；<https://github.com/P3LAYModding/DefiladeSE>（MIT） | 85,170 B zip | 无 | 还原 `libsentry.windows.release.x86_64.dll`（`libsentry_orig.dll` 备份），删 `mods/DefiladeSE`、`mods/example_tactical_tweaks`、`docs/MODDER_SDK_GUIDE.md`、`README.md`、`LICENSE` |
| `cheatmenu` | Defilade Cheat & Sandbox Menu（F10 作弊 / 沙盒面板） | 1.1.4 | P3LAY / DefiladeSE Team；<https://www.nexusmods.com/defilade/mods/1>（第三方 mod，如作者要求可下架） | 45,595 B zip | `["defiladese"]` | 删 `mods/defilade_cheat_menu` |

- 资产在 Release `components-v1`：`defilade-defiladese-v1.3.0.zip`（85,170 B，sha256 `3735b10d…`）、`defilade-cheatmenu-v1.1.4.zip`（45,595 B，sha256 `fc3bf62f…`）；由 `manager/build_components.py --only defiladese,cheatmenu --update-presets` 重打包（见 §5）。
- `defiladese`：替换根目录 `libsentry.windows.release.x86_64.dll`（原版 1,666,561 B 自动备份为 `libsentry_orig.dll`；DefiladeSE 原生引导会加载并链回原版 Sentry）；装 `mods/DefiladeSE/{core,ui}` 与示例 mod `mods/example_tactical_tweaks`；`installed_if = ["libsentry_orig.dll", "mods/DefiladeSE/core/DefiladeSE.gd"]`。
- `cheatmenu`：`mods/defilade_cheat_menu/{main.gd,mod.json,README.md}`（上游 zip 根目录 `README.md` 放进了 mod 目录）；`installed_if = ["mods/defilade_cheat_menu/main.gd", "mods/defilade_cheat_menu/mod.json"]`。仅单人 / 沙盒生效；在线 / LAN 多人会自动锁定禁用（写进卡片说明与详情）。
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

## 10. 验证记录（v1.1，2026-12-28）

测试副本 `D:\SteamLANTest\defilade_inst` = 原版目录 hardlink 拷贝（`Defilade.exe` / `.pck` 硬链，其余拷贝；`steam_api64.dll` = Valve 原版 319,128 B，sha256 `8de54d32508e216c…`）。**全程没碰正版目录** `D:\SteamLibrary\steamapps\common\Defilade`（验证后仍是 8 项、原版 sha `8de54d32…`）。

### 10.1 构建

```
[done] C:\Users\gusiy\orca\workspaces\SteamLAN\cowfish\dist\SteamLAN-Manager-v1.1.exe
       total = 88064 bytes  sha256=f6b8cecc90ab30377b7e11b09f950804d68b8533cd7daf5bc6cb1978c14a1e57

[lan] …\dist\defilade-lan-v1.zip     3730702 bytes  sha256=9fa31b8b91aed6ad70e33f66048632bfb83bc528c1b4bf3fe98c0eea5ada1da5  (6 files)
[zh]  …\dist\defilade-zh-v0.5.2.zip 23933236 bytes  sha256=2a5a9cf90bc34fa50f971df38d853eff2e80307d252c59e4c44daf7642972cf0  (22 files)
[presets] updated …\presets\defilade.json
```

### 10.2 GitHub 侧

- `gh release create components-v1 dist\defilade-lan-v1.zip dist\defilade-zh-v0.5.2.zip --latest=false` → `https://github.com/fdvecbtwdh/SteamLAN/releases/tag/components-v1`；`gh release list`：`components-v1`（非 Latest）、`v1.0`（Latest，保留）。
- `gh release view components-v1`：`defilade-lan-v1.zip 3730702`、`defilade-zh-v0.5.2.zip 23933236`。
- `curl -L …/components-v1/defilade-lan-v1.zip` → `200 3730702`，落盘 sha256 = `9fa31b8b…`（与预设一致）；zh → `HTTP/1.1 200 OK`、`Content-Length: 23933236`。
- `curl https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main/presets/index.json` / `presets/defilade.json` → 200，内容与仓库一致。

### 10.3 CLI（真实 GitHub，不设任何 env）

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

### 10.4 CLI（本地 base：`STEAMLAN_PRESETS_BASE=<repo>\presets` + `STEAMLAN_ASSETS_BASE=<repo>\dist`）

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

### 10.5 GUI（真实 GitHub，150% DPI，1200×810 截图）

1. 不设 env 启动（本机 51 个游戏）：Defilade 置顶「已支持」，右栏两张组件卡片默认勾选（`v1 · 3.6 MB`、`v0.5.2 · 22.8 MB`），右上 `预设 1 个 · 来自 GitHub`；`docs/ui-manager.png`。
2. `STEAMLAN_GAME_DIR=D:\SteamLANTest\defilade_inst` 启动 → 列表首项 `defilade_inst`（自定义目录）+ 原 `Defilade` 行（52 个游戏，其中已支持 2 个）→ 点「安装所选（2）」→ 约 20 s 后绿字 `✓ 安装完成：联机补丁（SteamLAN）、完整汉化 + 字体加粗（Defilade_zh v0.5.2）· Steam 切离线模式 → 启动游戏 → 多人游戏。`，两卡片显示「已安装」+「卸载」；目录 18 项、`SteamLAN_lan.json` + `SteamLAN_zh.json`、`steam_api64.dll` `ca0cb9de…`；`docs/ui-manager-installed.png`。
3. 点「全部卸载」→ 按钮变红「确认全部卸载」+ 黄字 `再点一次「确认全部卸载」：将卸载全部组件并还原原版文件。`（`docs/ui-manager-confirm.png`）→ 再点一次 → 目录回到 8 项、`steam_api64.dll` `8de54d32…`。
4. `STEAMLAN_PRESETS_BASE=C:\no_such_dir` 启动：右栏黄字提示 + 状态行红字 + 「安装所选」禁用（`docs/ui-manager-nopresets.png`）。

### 10.6 装好的测试副本启动游戏（真实 GitHub 装的 lan+zh）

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

## 11. 注意 / 没验证

- 没在正版目录 `D:\SteamLibrary\steamapps\common\Defilade` 上实际点过安装/卸载（只在 hardlink 副本上做；正版目录验证后仍是原版 8 项、原版 `steam_api64.dll`）。
- 「选择目录…」（FolderBrowserDialog）没有自动化点击；它和 `STEAMLAN_GAME_DIR` 走同一段「自定义目录」逻辑，后者已验证。
- 镜像回退：raw.githubusercontent 正常时不会走 jsDelivr / github.com；只观察到过一次 raw 失败时回退到 jsDelivr 的日志（`[presets] source=https://cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main count=1`）。没有模拟「三个镜像全挂」的界面状态（本地目录不存在的失败态已验证，提示文案一致）。
- `--uninstall` 时游戏在跑的拒绝逻辑（读 `SteamLAN_安装信息.txt` 的 `game_exe`）只看过代码，没有单独跑一次「装好后启动游戏再 `--uninstall`」。
- 一次装多个组件时，中途失败不回滚已装组件（重跑即可）。
- 管理器 EXE 的 v1.1 / v1.2 / v1.3 GitHub Release 由协调者发布；本分支只上传了组件 release `components-v1`（含 v1.3 的 defiladese / cheatmenu 资产）和 Radmin 镜像 release `radmin-vpn`（`presets/tools.json` 已 push 到 main）。
- v1.2 / v1.3 Radmin VPN 的没验证项见 §8.6（7）与 §8.7（5）：真机没跑真实安装器的静默安装/UAC；用打包器+MSI 取证与替身安装器端到端替代；「运行」按钮/运行状态已在本机真测（未运行→点运行→运行中）；本机现有 Radmin VPN（C:\Program Files (x86)\Radmin VPN，网卡 26.193.232.204）未被卸载或重装。
- v1.3 的没验证项见 §9.4 末尾：正版 Defilade 目录未安装/卸载（只在 hardlink 副本 `D:\SteamLANTest\defilade_mods` 上做）；F9/F10 用 `PostMessage` 发键触发；详情弹窗「打开来源页」未点（避免弹浏览器）；cheatmenu 固定 v1.1.4。
- MOD 区块折叠状态只存在内存里（每次启动默认展开），不写入配置；左侧游戏列表没有改动（`STEAMLAN_GAME_DIR` 仍只作为测试用的「自定义目录」条目，正常启动不会出现）。
- Big Walk 已支持：`presets/bigwalk.json`（组件 `eos`、`steam`）与 `bigwalk-eos-v1.zip` / `bigwalk-steam-v1.zip`，说明见 [`docs/bigwalk-eos.md`](bigwalk-eos.md)；管理器 CLI 装/卸和双开联机已在测试副本验证。
- GUI 里不能改昵称（用 `STEAMLAN_NICK` 或 Windows 用户名）；装好后要改就改 `steam_settings\configs.user.ini`。
- 旧版 `installer/install.ps1` / `stub.cmd` 仍是 v1.0 原样（legacy，不再参与构建）；`installer/uninstall.ps1` 仍被 lan 组件打包成 `SteamLAN_uninstall.ps1` 拷进游戏目录。
