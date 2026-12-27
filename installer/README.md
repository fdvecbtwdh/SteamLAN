# SteamLAN 管理器（v1.1）

一个**单文件 EXE** 的多游戏「Steam 局域网联机」管理器：每次打开扫描本机 Steam 库 → 列出全部游戏（标出哪些有 SteamLAN 预设）→ 选中受支持的游戏 → 勾选组件 → 安装 / 卸载。
产物：`dist\SteamLAN-Manager-v1.1.exe`（约 27.7 MB，脚本生成，不提交到 git）。
详细设计、预设 schema、验证记录见 [`docs/manager.md`](../docs/manager.md)；v1.0 旧版记录见 [`docs/installer.md`](../docs/installer.md)。

## 怎么用

1. 双击 `SteamLAN-Manager-v1.1.exe`（免安装，.NET Framework 4.x 系统自带）。
2. 左边是 Steam 库里的游戏：**已支持**（金色，如 Defilade）、**即将支持**（蓝色，如 Big Walk）、**未支持**（灰色，只是让你看到以后会扩）。
   扫不到/非 Steam 目录可以点左下的「选择目录…」；测试时可用环境变量 `STEAMLAN_GAME_DIR=<目录>` 指定（会作为「自定义目录」排在最前）。
3. 选中游戏 → 右边勾选要装的组件：
   - `联机补丁（SteamLAN）`：SteamLAN 代理 `steam_api64.dll` + gbe_fork `steam_api64_orig.dll` + `steam_settings\`（昵称/机器 SteamID/语言）+ 自动备份原版 `steam_api64.dll` → `steam_api64_valve_backup.dll` + 卸载入口。
   - `完整汉化 + 字体加粗（Defilade_zh v0.5.2）`：`hid.dll` + `defilade_zh\`。
4. 点「安装所选（N）」→ 进度/状态行 → `✓ 安装完成 · Steam 切离线模式 → 启动游戏 → 多人游戏。`
   已安装的组件右侧有「卸载」（只卸该组件，lan 会还原原版 `steam_api64.dll`）；「全部卸载」需点两次确认。
5. 装好后直接运行游戏目录里的游戏 exe：`多人游戏` → 一人`创建房间`，同局域网（或 Radmin VPN / ZeroTier）的其他人列表里看到后加入。防火墙首次弹窗请点允许。

窗口：`800×540` 逻辑像素，PerMonitorV2 DPI 感知（125%/150% 下清晰）、暗色 + 金色强调、可拖动、Esc 关闭、Enter 安装、F5 重新扫描。

截图：`docs/ui-manager.png`（扫描结果）、`docs/ui-manager-installed.png`（只装 lan）、`docs/ui-manager-confirm.png`（全部卸载确认）。

## 命令行（测试/自动化）

```powershell
# 扫描（列预设 + 全部游戏）
.\dist\SteamLAN-Manager-v1.1.exe --scan

# 只装 lan / 只装 zh / 两个都装
.\dist\SteamLAN-Manager-v1.1.exe --install --dir 'D:\...\Defilade' --components lan
.\dist\SteamLAN-Manager-v1.1.exe --install --dir 'D:\...\Defilade' --components zh
.\dist\SteamLAN-Manager-v1.1.exe --install --dir 'D:\...\Defilade' --components lan,zh

# 卸载（--components 省略 = 该游戏已装的全部组件）
.\dist\SteamLAN-Manager-v1.1.exe --uninstall --dir 'D:\...\Defilade' --components lan

# 测试覆盖：环境变量指定目录（--dir 省略时用它；也用于 GUI）
$env:STEAMLAN_GAME_DIR = 'D:\SteamLANTest\defilade_inst'
.\dist\SteamLAN-Manager-v1.1.exe
```
环境变量 `STEAMLAN_NICK` 可覆盖写入 `steam_settings\configs.user.ini` 的昵称（默认 Windows 用户名）。

## 加游戏 = 加 preset + payload（不用改代码）

`installer/presets/*.json`（打包进 zip 的 `presets/`）+ 对应 `payloads/<preset>/<component>/` 目录。schema 与字段语义见 `docs/manager.md` §2。
当前预设：`defilade.json`（appid 5246700，组件 `lan`、`zh`）、`bigwalk.json`（appid 1478500，`status: planned` 占位——Big Walk 走 EOS，二期）。

## 卸载入口

* 管理器窗口里逐个「卸载」或「全部卸载」；
* 游戏目录里的 `SteamLAN_卸载.cmd`（→ `SteamLAN_uninstall.ps1`，由 lan 组件装入）：还原原版 `steam_api64.dll` 并删掉 SteamLAN / 中文化文件（不含管理器本身，管理器是单文件）。

## 把 .exe 当 zip 打开

`SteamLAN-Manager-v1.1.exe` 末尾追加了 zip（`presets/*.json`、`payloads/...`），中央目录偏移已改为含 exe 的绝对偏移 —— 改名成 `.zip` 后 7-Zip / WinRAR / 资源管理器 / Expand-Archive 都能直接列/读（7-Zip 提示 "The archive is open with offset" 属正常）。

## 自己重新构建

```powershell
# 可选：先编 proxy
cmd /c src\proxy\build.cmd
# 打包（需要 .NET Framework 4.x csc: C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe；
#       默认取 gbe_fork 与 Defilade_zh 的本地路径，可 --gbe-dll / --zh-zip / GBE_DLL / ZH_ZIP 覆盖）
python installer\build_installer.py
# → dist\SteamLAN-Manager-v1.1.exe
```

`installer/` 里有什么：

| 文件 | 说明 |
| --- | --- |
| `ManagerGui.cs` | 管理器本体（C# 5，WinForms 自绘；preset 解析 [JavaScriptSerializer]、扫描、组件安装/卸载、CLI） |
| `app.manifest` | `PerMonitorV2` DPI 感知 + `asInvoker` |
| `assets/steamlan.ico` | 应用图标（amber 圆角方块 + SL） |
| `presets/defilade.json`, `presets/bigwalk.json` | 游戏预设 |
| `assets/steam_settings/{steam_appid.txt,steam_interfaces.txt,configs.user.ini.in}` | lan payload 的模板素材 |
| `uninstall.ps1` + `SteamLAN_卸载.cmd` | 独立卸载脚本（进 payload `lan/`，也复制到游戏目录） |
| `build_installer.py` | 组装 zip → csc 编译 → 修正 zip 绝对偏移 → `dist\SteamLAN-Manager-v1.1.exe` |
| `install.ps1`, `stub.cmd` | **v1.0 旧版**（PowerShell 安装器 / cmd 引导），保留参考、不再参与构建 |
