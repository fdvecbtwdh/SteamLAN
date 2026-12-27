# Defilade LAN 懒人包安装器（v1.0，旧版记录 —— 已被管理器取代）

> **已被取代**：v1.1 起改为「SteamLAN 管理器」（薄客户端：单文件 EXE 从 GitHub 拉多游戏预设 `presets/`、组件从 Release 附件下载）：见 `docs/manager.md`，使用说明见 `manager/README.md`。
> 这篇保留为 v1.0 的「stub.cmd + zip + PowerShell GUI」安装器记录；对应的 `stub.cmd` / `install.ps1` 仍在 `installer/` 里作参考。
> 下面 `dist\SteamLAN-Defilade-懒人包.cmd` 的构建输出已不再由 `build_installer.py` 生成（现在产出 `dist\SteamLAN-Manager-v1.1.exe`）。

> 日期：2026-12-28。代码在 `installer/`（v1.1 起管理器在 `manager/`，见 `manager/README.md`）。
> 产物：`dist\SteamLAN-Defilade-懒人包.cmd`（27,674,296 字节，sha256 `d227056b2e5cb657b3819c9415ec0df2f3f78f7dddcafb2509f6c00d5b6f51c9`；`dist/` 不进 git，构建脚本可重建）。
> 内容 = 已验证的 SteamLAN 方案（`src/proxy` proxy + gbe_fork `release-2026_09_27` + `steam_settings`）+ Defilade_zh v0.5.2（`hid.dll` + `defilade_zh\`）+ 安装/卸载脚本。

## 1. 结构

```
installer/
  stub.cmd              ASCII 批处理引导（拼在 zip 前面）；解包 → 起 GUI（或把参数转给 install.ps1）
  install.ps1           中文 WinForms 安装器（自动扫描 / 浏览选目录 / 昵称 / 下一步→安装→完成 / 卸载按钮；-Silent、-ScanOnly）
  uninstall.ps1         卸载还原（-Gui 弹框 / 控制台；会被复制成游戏目录里的 SteamLAN_uninstall.ps1）
  SteamLAN_卸载.cmd      游戏目录里的卸载入口
  build_installer.py    收集 payload → 打 zip → 修正 zip 偏移 → 拼 stub+zip
  assets/steam_settings/steam_appid.txt, steam_interfaces.txt
```

产物布局：`[stub.cmd（ASCII，约 1.6 KB）][zip：install.ps1, uninstall.ps1, payload\...]`

### 1.1 自解压 / 可改名 .zip 的做法（polyglot）

- 普通「stub + zip 直接拼接」的 zip，7-Zip 打不开（EOCD 里的中央目录偏移没算 stub）。实测 `7z l` 报 "Is not archive"。
- 这里在打包时把 zip 的**中央目录条目（local header offset）和 EOCD 的 cdOffset 全部 += stub 长度**，变成以整个 `.cmd` 文件头为基准的绝对偏移。
  于是：
  - `7z l` / `7z t`：能列出/测试全部 30 个文件（提示 "The archive is open with offset / Embedded Stub Size = 1659"，属正常）；
  - Windows 资源管理器壳（`Shell.Application.NameSpace('x.zip')`）：能枚举 `install.ps1`、`uninstall.ps1`、`payload`；
  - `.NET ZipArchive` / `Expand-Archive`：直接读整个 `.cmd` 文件即可枚举/解压（stub 里就是这样解包的：`[IO.Compression.ZipFile]::ExtractToDirectory($env:SL_SELF, $env:SL_TMP)`，不用切片段）。
- stub 末尾用 `exit /b` 结束，cmd 不会去解析后面的二进制。

### 1.2 自动扫描游戏目录

顺序（`install.ps1` / `uninstall.ps1` 里各有一份相同逻辑，互不依赖）：
1. 环境变量 `STEAMLAN_GAME_DIR`（测试/覆盖用）；
2. 注册表 `HKLM:\SOFTWARE\WOW6432Node\Valve\Steam` / `HKLM:\SOFTWARE\Valve\Steam` 的 `InstallPath`、`HKCU:\Software\Valve\Steam` 的 `SteamPath` → 由此读 `<steam>\steamapps\libraryfolders.vdf` 里所有 `"path"`（兼容旧式 `"1" "D:\\..."`）；
3. 每个库里读 `steamapps\appmanifest_5246700.acf` 的 `installdir` → `<lib>\steamapps\common\<installdir>`；并兜底 `<lib>\steamapps\common\Defilade`；
4. 候选目录必须同时有 `Defilade.exe` + `Defilade.pck`。

### 1.3 安装/卸载做了什么

- 备份：`steam_api64.dll`（Valve 原版）→ `steam_api64_valve_backup.dll`（已存在不覆盖；若当前 dll 已是 proxy 哈希则跳过备份）。
- 写入：proxy → `steam_api64.dll`；gbe_fork dll → `steam_api64_orig.dll`；`steam_settings\{steam_appid.txt,steam_interfaces.txt,configs.user.ini}`；`hid.dll` + `defilade_zh\`；`SteamLAN_卸载.cmd`、`SteamLAN_uninstall.ps1`、`SteamLAN_安装信息.txt`。
- 身份：`account_name=<昵称>`（默认 `%USERNAME%`，可改）；`account_steamid=76561197960265728 + (FNV-1a(COMPUTERNAME|"steamlan") % 2^31)`（同机固定、异机不同；本机算出 `76561198327211618`）；`language=schinese`；**不写** `local_save_path`（正常单机单实例用全局 `%APPDATA%\GSE Saves`）。
- 卸载：有备份 → 还原并删备份；无备份但 `SteamLAN_安装信息.txt` 的 `proxy_sha256` 与当前 `steam_api64.dll` 一致 → 删掉并提示用 Steam 验证完整性；否则不动。删除上面新增的文件/目录（`steam_api64_orig.dll`、`steam_settings\`、`hid.dll`、`defilade_zh\`、卸载脚本、安装信息）。
- 检测到 `Defilade` 进程在跑就拒绝安装/卸载并提示先关游戏。
- 编码：`install.ps1` / `uninstall.ps1` 以 UTF-8 **带 BOM** 保存/打包（Windows PowerShell 5.1 才能正确读中文）；`stub.cmd`、`SteamLAN_卸载.cmd` 纯 ASCII；`configs.user.ini`、安装信息写 UTF-8 无 BOM。

## 2. 验证（命令 + 结果）

环境：Windows，Windows PowerShell 5.1，7-Zip 26.02。

### 2.1 构建

```
> python installer\build_installer.py
[stage] Defilade_zh files: 22
[done] ...\dist\SteamLAN-Defilade-懒人包.cmd
       stub  = 1659 bytes
       zip   = 27672637 bytes (30 entries) at offset 1659
       total = 27674296 bytes  sha256=d227056b...
       proxy sha256=ca0cb9de... (427008 bytes)
       gbe   sha256=4946d19c... (11235240 bytes)
```
zip 条目：`install.ps1`、`uninstall.ps1`、`payload\{steam_api64.dll, steam_api64_orig.dll, hid.dll, SteamLAN_卸载.cmd, SteamLAN_uninstall.ps1, steam_settings\{steam_appid.txt, steam_interfaces.txt}, defilade_zh\...(22 个)}`。

### 2.2 改名 .zip 能被压缩软件/Explorer 读

```
> copy dist\SteamLAN-Defilade-懒人包.cmd %TEMP%\sl7z\final.zip
> 7z l %TEMP%\sl7z\final.zip
Warning: The archive is open with offset ; Type = zip ; Embedded Stub Size = 1659
... install.ps1 / uninstall.ps1 / payload\... 共 30 files, 52153240 字节
> 7z t %TEMP%\sl7z\final.zip
Everything is Ok
> Shell.Application.NameSpace('final.zip') 的 Items：3 个（install.ps1, uninstall.ps1, payload）
> Expand-Archive / .NET ZipArchive 读取：OK（30 个条目）
```

### 2.3 自动扫描（本机）

```
> powershell -NoProfile -File installer\install.ps1 -ScanOnly
[scan] D:\SteamLibrary\steamapps\common\Defilade    <- Steam 库 D:\SteamLibrary (appmanifest_5246700.acf)
```
（加了 `STEAMLAN_GAME_DIR=D:\SteamLANTest\defilade_inst` 时优先返回该目录，来源=环境变量。）

### 2.4 测试目录安装（不碰正版目录）

测试副本 `D:\SteamLANTest\defilade_inst`：从 `D:\SteamLibrary\steamapps\common\Defilade` 做 `Defilade.exe/.pck` 硬链接 + 其余小文件拷贝（8 个文件，`steam_api64.dll`=Valve 原版 319128 字节 sha256 `8de54d32…`）。

```
> .\dist\SteamLAN-Defilade-懒人包.cmd -Silent -GameDir "D:\SteamLANTest\defilade_inst" -Nick "测试玩家"
[SteamLAN] unpacking payload ...
[install] 目标目录：D:\SteamLANTest\defilade_inst
[install] 已备份原版 steam_api64.dll → steam_api64_valve_backup.dll
[install] 已安装 steam_api64.dll（SteamLAN 代理）
[install] 已安装 steam_api64_orig.dll（gbe_fork 局域网模拟）
[install] 已写入 steam_settings\configs.user.ini（昵称 测试玩家，SteamID 76561198327211618）
[install] 已安装中文化补丁（hid.dll + defilade_zh\）
[install] 已安装卸载脚本 SteamLAN_卸载.cmd
[install] 安装完成
[install] OK     (rc=0)
```
安装后核对：
- `steam_api64.dll` 427008 字节 sha256 `ca0cb9de…`（= proxy）
- `steam_api64_orig.dll` 11235240 字节 sha256 `4946d19c…`（= gbe_fork）
- `steam_api64_valve_backup.dll` 319128 字节 sha256 `8de54d32…`（= 原版备份）
- `hid.dll` 115200 字节；`defilade_zh\` 22 个文件；`steam_settings\` 三个文件（configs.user.ini 内容：`account_name=测试玩家 / account_steamid=76561198327211618 / language=schinese`）
- `SteamLAN_卸载.cmd`、`SteamLAN_uninstall.ps1`、`SteamLAN_安装信息.txt` 存在

### 2.5 启动安装后的测试目录 → 进主菜单 + 建房（含中文化）

`launch_lobby.ps1`（等 `[boot] tester menu up` → PostMessage 点 多人游戏 (186,512) → 创建房间 (172,464)），trace `D:\SteamLANTest\trace_inst1.log`：

```
[Defilade_zh] 腳本自檢 95 檔，失敗 0，23603 ms
[steam] on: 测试玩家 (76561198327211618), app 5246700
[gate] open: Steam has this account's copy (app 5246700)
[lobby] opened 109775242056816715
```
trace：
```
=== steamlan proxy init pid=42692 orig_loaded=1 resolved=1064/1064
nu  ConvertPingLocationToString(...) -> "fra=10+2" (len=8, no NUL padding)
mm  SetLobbyMemberData(109775242056816715, "hplace", "fra=10+2")
mm  SetLobbyMemberData(109775242056816715, "ready", "1")
mm  SetLobbyMemberData(109775242056816715, "hspd", "1:8707")
```
截图 `D:\SteamLANTest\inst_lobby.png`：大厅页为中文（「前线战役 / 测试玩家 蓝方 房主 你 / …」），房间创建成功、无崩溃。

### 2.6 GUI（真实双击路径）

1. 无环境变量运行 `dist\SteamLAN-Defilade-懒人包.cmd`（`Start-Process` 等价双击）：
   7 秒后出现 WinForms 窗口「SteamLAN · Defilade 局域网联机安装器」，游戏目录框自动填 `D:\SteamLibrary\steamapps\common\Defilade`，
   下方绿色字「已自动检测到游戏目录（来源：Steam 库 D:\SteamLibrary (appmanifest_5246700.acf)）」；昵称=`gusiy`。（截图 `gui1.png`；点「退出」关闭，没安装。）
2. 设 `STEAMLAN_GAME_DIR=D:\SteamLANTest\defilade_inst` 后再启动：目录框为测试目录（`gui3.png`）。
   依次点击（真实鼠标，窗口取前台）：`下一步 ›` → 摘要页（按钮变「安装」，`gui4.png`）→ `安装` → 弹出「安装完成！」对话框（`gui5_dlg.png`）→ 回车 → 主窗口状态「✓ 安装完成！」按钮「完成」（`gui6.png`）→ 点「完成」关闭、临时目录自动删除。
   之后核对测试目录文件与 2.4 一致（proxy 哈希 `ca0cb9de…`，configs `account_name=gusiy`）。
3. GUI 的「卸载（还原原版）」按钮也测了：确认框（YesNo）→ 回车 → 提示「卸载完成」→ 主窗口「✓ 已卸载并还原原版」（`gui7.png`），目录恢复 8 个文件、`steam_api64.dll` 回到原版哈希 `8de54d32…`。

### 2.7 卸载入口（游戏目录里的 SteamLAN_卸载.cmd）

```
> Start-Process "D:\SteamLANTest\defilade_inst\SteamLAN_卸载.cmd"
→ 弹出「SteamLAN 卸载」窗口：
   卸载完成，已还原原版：
   已还原原版 steam_api64.dll（来自 steam_api64_valve_backup.dll）
   已删除 steam_api64_orig.dll / hid.dll / SteamLAN_安装信息.txt / SteamLAN_卸载.cmd / SteamLAN_uninstall.ps1
   已删除 steam_settings\ / defilade_zh\
   目录：D:\SteamLANTest\defilade_inst          （截图 uninst_dlg.png）
```
之后目录只剩原来 8 个文件，`steam_api64.dll`=319128 字节 sha256 `8de54d32…`。
控制台方式（`powershell -File SteamLAN_uninstall.ps1 [-GameDir ...]`）也验证了 rc=0 同样结果。

### 2.8 路径带空格/中文

测试目录 `D:\SteamLANTest\defilade inst 中文 测试`：
- 从上面那次核对起一直用这个目录：stub 解包（`%TEMP%` 为 ASCII）→ install.ps1 `目标目录：D:\SteamLANTest\defilade inst 中文 测试`，昵称 `Player Two`（带空格）→ 安装成功（config：`account_name=Player Two`、`account_steamid=76561198327211618`、`game_dir=...`）；
- 从该目录直接跑 `SteamLAN_uninstall.ps1`（不带 -GameDir，默认用脚本所在目录）→ 卸载成功、还原原版哈希。
- 踩过并修掉的坑：stub 里原来用 `if "%SL_ARGS%"==""` 判断有无参数，参数带引号时 cmd 解析出错（"此时不应有 inst"）→ 改成 `if "%~1"=="" goto gui`。

### 2.9 临时目录清理

安装器结束（GUI 关闭 / 静默返回）后删除 `%TEMP%\SteamLAN_*`：验证 `Get-ChildItem $env:TEMP -Directory -Filter 'SteamLAN_*'` 数量为 0。（条件：目录名形如 `SteamLAN_*` 且脚本带 `-Cleanup`，stub 启动时传。）

## 3. 没验证 / 已知限制

- **只在本机验证**：没在两台真机 / Radmin 上跑安装器 + 联机（联机本身在同一台双开验证过，见 `docs/gbe-fork-fix.md`）。
- **zip 改名后的「资源管理器」**：用 `Shell.Application.NameSpace`（资源管理器用的同一套 zip 壳）能枚举到条目，但没有真的在资源管理器窗口里双击打开看；7-Zip 测试通过，推荐用 7-Zip/WinRAR。
- **未在全新 Windows（无中文语言包/非 125% DPI）上测过界面排版**；界面按 660x530 逻辑像素固定布局。
- 游戏装在受保护目录（Program Files）时没有自动提权：只会报写入失败，需要用户右键以管理员身份运行。
- 本机 `%TEMP%` 是纯 ASCII 路径；`%TEMP%` 含中文/空格时 stub 的 `-PayloadDir "%SL_TMP%"` 有引号应该没事，但没有实测。
- 杀软对「自解压 cmd + 注入游戏的 dll」可能误报，未做签名。
- 卸载会连同 `steam_settings\`、`hid.dll`、`defilade_zh\` 一起删；若用户安装前自己放过同名文件会被覆盖/删除（未做合并）。
