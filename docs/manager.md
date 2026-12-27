# SteamLAN 管理器（v1.1）——多游戏预设 + 组件勾选

> 日期：2026-12-28。代码在 `installer/`；产物 `dist\SteamLAN-Manager-v1.1.exe`（27,742,203 字节，sha256 `a2bee116…`，`dist/` 不进 git，用构建脚本重建）。
> 取代上一版「单游戏 Defilade 安装器 / 懒人包 cmd」（旧记录见 `docs/installer.md`）。

## 1. 它是什么

一个**单文件 EXE**（C# WinForms，.NET Framework 4.x csc 编译，免装运行时）：每次打开都重新扫描本机 Steam 库，列出全部已安装的 Steam 游戏，标出哪些已有 SteamLAN 预设；选中受支持的游戏 → 勾选组件 → 安装 / 卸载（组件级）。

* 启动时扫：注册表 `Valve\Steam` InstallPath / SteamPath → 各库 `steamapps\libraryfolders.vdf` → 各库 `appmanifest_*.acf`（appid / name / installdir）→ `<lib>\steamapps\common\<installdir>` 存在才算。
* 另有环境变量 `STEAMLAN_GAME_DIR=<目录>`：把任意目录（测试副本/非 Steam 目录）作为「自定义目录」项排在最前并默认选中（也可以点窗口里的「选择目录…」）。
* 不常驻、不写全局配置；只对选中的游戏目录读写。
* 界面：PerMonitorV2 DPI 感知（`app.manifest`）、`Microsoft YaHei UI`、暗色卡片 + 金 `#E8B33A` 强调色、自绘圆角控件（`FormBorderStyle=None` 可拖动，Esc 关闭，Enter 触发「安装所选」，F5 重新扫描）。窗口 800×540 逻辑像素（125% → 1000×675，150% → 1200×810，实测截图见 §5）。

截图：`docs/ui-manager.png`（扫描结果 + Defilade 组件）、`docs/ui-manager-installed.png`（只装了 lan 后）、`docs/ui-manager-confirm.png`（全部卸载确认态）。

## 2. 预设（数据驱动）——加游戏 = 加 preset + payload

预设是 zip 包里的 `presets/*.json`（源文件 `installer/presets/*.json`），管理器启动时直接从自身 zip 读出；**加游戏不用改 C#**。

### 2.1 Schema（`schema: 1`）

```jsonc
{
  "schema": 1,
  "id": "defilade",                 // 预设 id（小写，唯一）
  "name": "Defilade",               // 显示名
  "appid": "5246700",               // Steam AppID（字符串；用于和 appmanifest 匹配）
  "status": "supported",            // "supported" | "planned"（planned = 占位「即将支持」）
  "game_exe": "Defilade.exe",       // 选目录/自定义目录时按这个认游戏
  "game_files": ["Defilade.pck"],   // 除 game_exe 外必须存在的文件（可选）
  "version": "v0.1.277",            // 适配的游戏版本说明（仅展示）
  "summary": "……",                  // 一句话介绍（右栏显示）
  "components": [                   // 组件列表（顺序即 UI 顺序）
    {
      "id": "lan",                  // 组件 id（唯一；CLI --components 用）
      "name": "联机补丁（SteamLAN）",
      "description": "……",           // 卡片上的一句说明
      "payload": "payloads/defilade/lan",   // zip 里的目录，整个目录树按相对路径拷进游戏目录
      "backup": [                   // 覆盖前备份（已存在就不覆盖）
        { "file": "steam_api64.dll", "to": "steam_api64_valve_backup.dll" }
      ],
      "installed_if": [             // 这些路径（文件或目录）都存在 = 已安装（UI/CLI 判定用）
        "steam_api64_orig.dll", "steam_settings/steam_appid.txt"
      ],
      "uninstall": {
        "restore": [                // 卸载时先还原
          { "from": "steam_api64_valve_backup.dll", "to": "steam_api64.dll", "hash_key": "proxy_sha256" }
        ],
        "remove": [                 // 再删（文件或目录；目录递归）
          "steam_api64_orig.dll", "steam_settings", "SteamLAN_卸载.cmd", "SteamLAN_uninstall.ps1"
        ]
      }
    }
  ]
}
```

约定/语义：

* **payload 目录整树拷贝**：`payloads/<preset>/<component>/**` → 游戏目录同名相对路径；目录自动创建、同名覆盖。
* **模板文件**：payload 里以 `.in` 结尾的文件不直接拷，而是按 `目标名 = 去掉 .in` 生成文本，替换 `${NICK}`、`${STEAMID}`、`${ACCOUNT_NAME}`。
  Defilade 的 `steam_settings/configs.user.ini.in` → `configs.user.ini`（`account_name=${NICK}`、`account_steamid=${STEAMID}`、`language=schinese`）。
  `${NICK}` 取 `STEAMLAN_NICK` 环境变量 → 否则 Windows 用户名；`${STEAMID}` = `76561197960265728 + (FNV-1a(COMPUTERNAME|"steamlan") % 2^31)`，同机固定、异机不同（本机 `76561198327211618`）。
* **backup**：安装该组件时，若 `to` 不存在且 `file` 存在且内容 ≠ payload 里的同名文件 → 拷一份 `to`。已存在则不覆盖（重复安装不会毁掉原始备份）。
* **installed_if**：全部存在 → 组件视为「已安装」（不看 manifest；所以 v1.0 旧安装器装过的目录也能识别）。
* **restore**：卸载时若 `from`（备份）存在 → 拷回 `to` 并删备份；否则若 `to` 存在且 manifest 里 `hash_key` 值（安装时写入的 payload 哈希）等于当前 `to` 的 sha256 → 删掉 `to`（并提示用 Steam「验证文件完整性」）；否则不动。
* **remove**：文件删除；目录递归删除。
* 安装/卸载后重写游戏目录的 `SteamLAN_安装信息.txt`（`version / installed / nick / account_steamid / game / components=<逗号列表> / <hash_key>=…`）；所有组件都不在了就删掉 manifest。
* 运行中检查：游戏 exe 进程在跑 → 拒绝安装/卸载（报错「…正在运行，请先关闭游戏」）。

### 2.2 现有预设

| 文件 | appid | 状态 | 组件 |
| --- | --- | --- | --- |
| `presets/defilade.json` | 5246700 | supported | `lan`（联机补丁：proxy `steam_api64.dll` + gbe_fork `steam_api64_orig.dll` + `steam_settings\` + 备份 + 卸载入口）、`zh`（Defilade_zh v0.5.2：`hid.dll` + `defilade_zh\`） |
| `presets/bigwalk.json` | 1478500 | planned | 无（占位说明：联机走 EOS，计划 EOS LAN 模拟器，二期） |

### 2.3 zip 布局（= 改后缀 .zip 后 7-Zip 里看到的）

```
presets/defilade.json
presets/bigwalk.json
payloads/defilade/lan/steam_api64.dll                     (SteamLAN proxy, 427008 B)
payloads/defilade/lan/steam_api64_orig.dll                (gbe_fork regular x64, 11235240 B)
payloads/defilade/lan/steam_settings/steam_appid.txt
payloads/defilade/lan/steam_settings/steam_interfaces.txt
payloads/defilade/lan/steam_settings/configs.user.ini.in
payloads/defilade/lan/SteamLAN_卸载.cmd
payloads/defilade/lan/SteamLAN_uninstall.ps1              (独立卸载脚本，PS 5.1 也能跑)
payloads/defilade/zh/hid.dll
payloads/defilade/zh/defilade_zh/…                        (21 个文件)
```
共 31 个 zip 条目。exe 前缀（csc 产物 76800 B）+ zip（绝对偏移修正）= 27,742,203 B。

## 3. 交互

* 左列：游戏列表（`自定义目录` 优先，然后 `已支持`，再 `即将支持`，其余 `未支持` 按名字排序）；每行：名字、`AppID xxxx` / `自定义目录`、右侧徽章（已支持=金 / 即将支持=蓝 / 未支持=灰）；装了任一组件的行名字前有绿点。滚轮 / 拖动滚动条 / ↑↓。
* 右栏：选中游戏 → 标题 + AppID + 目录 + 简介 → 组件卡片（复选框、名字、`已安装/未安装`、说明；已安装的右侧有 `卸载` 小按钮，点了只卸这个组件）。
* 底部：`安装所选（N）`（只装勾选的组件；已安装的也可再勾上重装；无勾选禁用）、`全部卸载`（出现于有组件已安装时；第一次点变红色「确认全部卸载」+ 状态提示，再点一次才执行，点别处/Esc 取消）、`关闭`。
* 顶部：`重新扫描`（F5）、`×`；拖动空白处移动窗口；Esc 关闭（busy 时忽略）。
* 状态行：默认提示 / 进度文案（解包→备份/拷贝→配置→安装信息）/ 结果（`✓ 安装完成：… · Steam 切离线模式 → 启动游戏 → 多人游戏。`、`✓ 已卸载：…`、`✗ 安装失败：…`、`✗ 卸载失败：…`）。安装/卸载在后台线程跑，带 4px 进度条。

## 4. 命令行（脚本/测试用）

```
SteamLAN-Manager-v1.1.exe --scan
SteamLAN-Manager-v1.1.exe --install    [--dir <gameDir>] [--components lan,zh] [--nick N]
SteamLAN-Manager-v1.1.exe --uninstall  [--dir <gameDir>] [--components lan,zh]
（--silent 是 --install 的别名；--dir 省略时用 STEAMLAN_GAME_DIR 或自动挑第一个已支持游戏）
```

## 5. 构建与验证（2026-12-28）

### 5.1 构建

`python installer/build_installer.py`（`--build-proxy` 可先跑 `src/proxy/build.cmd`；`--gbe-dll/--zh-zip/--csc/--out` 可覆盖路径）：

```
[stage] presets: presets/bigwalk.json, presets/defilade.json
[stage] Defilade_zh files: 22
[stage] zip: 27665403 bytes, 31 entries
[csc] .../csc.exe /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001
      /win32manifest:...\app.manifest /win32icon:...\steamlan.ico /out:... /r:System.dll ...
      /r:System.Web.Extensions.dll ...\ManagerGui.cs
[csc] ok: ...\SteamLAN-Manager-v1.1.exe (76800 bytes)
[done] ...\dist\SteamLAN-Manager-v1.1.exe
       exe-prefix = 76800 bytes, zip = 27665403 bytes
       total = 27742203 bytes  sha256=a2bee11638db048642c445a04f11f9b4b3604195a4c8589942e68a15be053e94
       proxy sha256=ca0cb9deaf0fff53c2ea3a6a9ac0dc8015bb3a46370f1b9adc61598419cd882f (427008 bytes)
       gbe   sha256=4946d19c986aa9634c3be802a946c4e0739bcfe56669779abdc4d17a077ac273 (11235240 bytes)
```

### 5.2 改名 .zip → 7-Zip 能列（含 presets）

```
> copy dist\SteamLAN-Manager-v1.1.exe %TEMP%\sl7z\manager.zip
> 7z l %TEMP%\sl7z\manager.zip
Warning: The archive is open with offset ; Type = zip ; Embedded Stub Size = 76800
... presets\bigwalk.json / presets\defilade.json / payloads\defilade\lan\… / payloads\defilade\zh\…
Files: 31
> 7z t %TEMP%\sl7z\manager.zip  →  Everything is Ok
```
（Explorer 的 zip 壳同样能枚举，上一版验证方法 `Shell.Application.NameSpace` 同结构。）

### 5.3 扫描（`--scan`，本机）

```
[preset] defilade appid=5246700 status=supported components=lan,zh
[preset] bigwalk appid=1478500 status=planned components=
[scan] 5246700 | Defilade | supported:defilade | D:\SteamLibrary\steamapps\common\Defilade
[scan] 1478500 | Big Walk | planned:bigwalk | F:\SteamLibrary\steamapps\common\Big Walk
[scan] 5734740 | ALL PASSENGERS BUCKLE UP Demo | unsupported | F:\...
[scan] 1874880 | Arma Reforger | unsupported | ...
...（共 51 个游戏；库 C:\Program Files (x86)\Steam、D:\SteamLibrary、F:\SteamLibrary）
```
（带 `STEAMLAN_GAME_DIR` 时在最前面多一行自定义目录，如 `[scan] - | defilade_inst | supported:defilade | D:\SteamLANTest\defilade_inst`。）

### 5.4 组件级安装/卸载（CLI，测试副本 `D:\SteamLANTest\defilade_inst`）

测试副本 = 原版目录 hardlink 拷贝（`Defilade.exe/.pck` 硬链，其余拷贝；`steam_api64.dll` = Valve 原版 319128 B，sha256 `8de54d32…`）。全程不碰正版目录。

| 操作 | 结果 |
| --- | --- |
| `--install --dir … --components lan` | rc=0；目录出现 `steam_api64.dll`(427008, sha `ca0cb9de…`)、`steam_api64_orig.dll`(11235240, sha `4946d19c…`)、`steam_api64_valve_backup.dll`(319128, sha `8de54d32…`)、`steam_settings\{steam_appid.txt,steam_interfaces.txt,configs.user.ini}`（`account_name=gusiy / account_steamid=76561198327211618 / language=schinese`）、`SteamLAN_卸载.cmd`、`SteamLAN_uninstall.ps1`、`SteamLAN_安装信息.txt`（`components=lan`、`proxy_sha256=CA0CB9DE…`）；**无** `hid.dll` / `defilade_zh` |
| `--uninstall --dir … --components lan` | rc=0；回到 8 个文件，`steam_api64.dll` 回到原版 sha `8de54d32…`，manifest 删除 |
| `--install --components zh` | rc=0；只有 `hid.dll`(115200) + `defilade_zh\`(23 项=目录+22 文件)；`steam_api64.dll` 仍是原版 sha；manifest `components=zh`（无 `proxy_sha256`） |
| `--uninstall --components zh` | rc=0；回到 8 个文件，manifest 删除 |
| `--install --components lan,zh` | rc=0；16 项；manifest `components=lan,zh` + `proxy_sha256` |
| `--uninstall`（默认全部组件） | rc=0；回到 8 个文件、原版哈希 |

### 5.5 管理器 GUI（真实点击，150% DPI 下 1200×810 物理像素）

1. 无环境变量启动：左列 51 个 Steam 游戏，`Defilade` 置顶并高亮（金色「已支持」、右侧两组件卡片、默认都勾选、安装所选（2））；`Big Walk` 蓝「即将支持」；其余灰「未支持」；顶部「Steam 里共 51 个游戏，其中已支持 1 个 · 预设 1 个」。截图 `docs/ui-manager.png`。点未支持项（Arma Reforger）→ 右栏「这个游戏还没有 SteamLAN 预设（未支持）…」；点 Big Walk → 右栏「即将支持」+ EOS 说明。**没有**点安装（不碰正版目录）。
2. `STEAMLAN_GAME_DIR=D:\SteamLANTest\defilade_inst` 启动：列表首项 `defilade_inst`（自定义目录，金「已支持」）自动选中、目录步显示 `D:\SteamLANTest\defilade_inst`。
3. 只勾 lan（点掉 zh 卡片）→「安装所选（1）」→ 装完：lan 卡片「已安装」+「卸载」小按钮，状态 `✓ 安装完成：联机补丁（SteamLAN）· Steam 切离线模式 → 启动游戏 → 多人游戏。`，目录里只有 lan 组件（无 hid.dll/defilade_zh），manifest `components=lan`。截图 `docs/ui-manager-installed.png`。
4. 再勾 zh →「安装所选（1）」→ 两个都「已安装」，`defilade_zh`+`hid.dll` 出现，manifest `components=lan,zh`。
5. 点 lan 卡片上的「卸载」→ 仅 lan 被卸：`steam_api64.dll` 回到原版 sha、`steam_api64_orig.dll`/`steam_settings`/卸载脚本/备份都删；`hid.dll`+`defilade_zh` 保留；manifest `components=zh`；状态 `✓ 已卸载：联机补丁（SteamLAN）。`（另：游戏还在跑时点卸载 → 红色 `✗ 卸载失败：Defilade 正在运行，请先关闭游戏再卸载。`）
6. 「全部卸载」→ 按钮变红「确认全部卸载」+ 状态提示（`docs/ui-manager-confirm.png`）→ 再点一次 → 目录回到 8 个文件原版哈希。

### 5.6 由管理器装好的测试副本启动游戏（lan+zh）

`D:\SteamLANTest\defilade_inst`（lan+zh，GUI 装的）启动 `Defilade.exe`（带 `STEAMLAN_TRACE_FILE`）：

```
[Defilade_zh] 腳本自檢 95 檔，失敗 0，20288 ms
[steam] on: gusiy (76561198327211618), app 5246700
[gate] open: Steam has this account's copy (app 5246700)
[lobby] opened 109775242947695297
```
proxy trace：`=== steamlan proxy init pid=9384 orig_loaded=1 resolved=1064/1064`、`CreateLobby(type=2, maxMembers=4) -> call …`、`SetLobbyMemberData(109775242947695297, "hplace", "fra=10+2")`（ConvertPingLocationToString 修复生效）。
操作路径：主菜单用键盘 ↓↓ + Enter 进「多人游戏」（中文界面：快速匹配/创建游戏/按昵称搜索房主…），真实鼠标点「创建游戏」→ 进大厅 `[lobby] opened …`。

## 6. 没验证 / 注意

* 「选择目录…」（FolderBrowserDialog）没有自动化测试；代码路径 = 加入 `_manualDirs` + `ApplyManualDir` 按 `game_exe` 匹配预设（与 `STEAMLAN_GAME_DIR` 的自定义目录走同一段逻辑，后者已验证）。
* 「重新扫描」按钮、滚轮/滚动条拖动、↑↓ 列表键盘导航：代码在，但没逐项截图验证。
* 150% DPI 下的点击：游戏（Godot，DPI 感知）窗口是 2560×1602 物理，界面画在左上 1:1 物理像素区，`pwshot` 的 1707×1068 图是左上角 1:1 裁切；真鼠标点击要用物理坐标（本机屏幕上「创建游戏」在 (186,640)）。这只是测试自动化的事，与管理器无关。
* 只在 `Defilade` 上走通端到端；`Big Walk` 只有占位 preset（无 payload）。
* 管理器里昵称取 Windows 用户名（或 `STEAMLAN_NICK`），没在 UI 上给输入框；要改就改 `steam_settings\configs.user.ini`。
* 旧版 `installer/install.ps1` / `stub.cmd`（v1.0 的 PowerShell 安装器）保留作参考，不再是构建产物的一部分；`uninstall.ps1` 仍被 lan 组件拷进游戏目录（`SteamLAN_卸载.cmd` 一键还原，独立于管理器 EXE）。
