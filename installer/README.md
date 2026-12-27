# SteamLAN · Defilade 懒人包（单文件安装器）

一个双击就能装好的单文件安装器：给 Defilade 装上「SteamLAN（gbe_fork 局域网大厅 + P2P）」和「Defilade_zh 简体中文化 v0.5.2」。
产物：`dist\SteamLAN-Defilade-懒人包.cmd`（约 27.7 MB，脚本生成，不提交到 git）。

## 怎么用

1. 双击 `SteamLAN-Defilade-懒人包.cmd`（会解压到 `%TEMP%` 并弹出中文窗口，等几秒）。
2. 窗口里已经自动填好游戏目录（扫注册表 → `steam.config`/`libraryfolders.vdf` → `appmanifest_5246700.acf` → `steamapps\common\Defilade`）。
   扫不到就点「浏览…」手动选（文件夹里应有 `Defilade.exe` 和 `Defilade.pck`）。
3. 昵称默认是 Windows 用户名（别人在房间里看到的名字），可改。
4. 点「下一步」→ 确认摘要 → 点「安装」→ 几秒后弹「安装完成」→ 点「完成」。
5. 直接运行游戏目录里的 `Defilade.exe`：`多人游戏` → 一人点`创建房间`，其他人在列表里看到房间后点`加入房间`。

> 游戏装在 `C:\Program Files (x86)` 这类受保护目录时，需要**右键 → 以管理员身份运行**（或把游戏装到普通目录）。
> 安装前请先关掉正在运行的 Defilade。

## 它装了什么

| 文件 | 说明 |
| --- | --- |
| `steam_api64.dll` | SteamLAN 代理（`src/proxy` 构建：日志/追踪 + 修复 gbe_fork 崩溃 + 关键 hook） |
| `steam_api64_orig.dll` | gbe_fork `release-2026_09_27` regular x64（局域网大厅广播、P2P、假 Steam 身份） |
| `steam_settings\steam_appid.txt` | `5246700` |
| `steam_settings\steam_interfaces.txt` | 与这版游戏/GodotSteam 匹配的接口版本表 |
| `steam_settings\configs.user.ini` | `account_name=<你的昵称>`、`language=schinese`、`account_steamid=<按计算机名生成的 7656119…>`（每台机不同、固定） |
| `hid.dll` + `defilade_zh\` | Defilade_zh 简体中文化 v0.5.2（官方 zip 原样解出） |
| `steam_api64_valve_backup.dll` | **原版** `steam_api64.dll` 的备份（安装时自动创建；已存在不覆盖） |
| `SteamLAN_卸载.cmd` + `SteamLAN_uninstall.ps1` | 一键还原（双击 `SteamLAN_卸载.cmd`，或在安装窗口点「卸载（还原原版）」） |
| `SteamLAN_安装信息.txt` | 安装时间/昵称/steamid/proxy 校验值/目录（卸载时用来判断） |

卸载：双击游戏目录里的 `SteamLAN_卸载.cmd`（或在安装窗口点「卸载（还原原版）」）→ 还原原版 `steam_api64.dll`，删除 `steam_api64_orig.dll`、`steam_settings\`、`hid.dll`、`defilade_zh\`、卸载脚本和安装信息。
（`steam_settings\`、`hid.dll`、`defilade_zh\` 是 SteamLAN/中文化新增的；如果之前你自己装过 Defilade_zh 会被覆盖。）

## 联机须知

- **同一局域网**（或 Radmin VPN / ZeroTier 等虚拟局域网）内的所有玩家都要装（各自双击装一次，昵称/SteamID 各自不同）。
- gbe_fork 用局域网广播发现大厅（UDP），Windows 防火墙第一次可能弹窗 → 点**允许**（专用/公用网络都建议允许）。
- 不依赖 Steam 在线：Steam 开着/离线都行（用的是 gbe 的假账号）；**Steam 家庭库各自离线模式**也能用（这正是本方案的场景）。
- 大厅里：房主在「西」，加入者在「东」要手动点空位的「入座」；双方点「就绪」/房主点「开战」。
- 同机双开测试（仅调试用）：第二个实例的 `steam_settings\configs.user.ini` 里另给一个 `account_steamid=` 并加 `[user::saves]` `local_save_path=./saves`（避开全局 `%APPDATA%\GSE Saves` 的 steamid）。

## 把安装器当 zip 打开

`SteamLAN-Defilade-懒人包.cmd` 末尾追加了一个 zip（`install.ps1`、`uninstall.ps1`、`payload\...`），并把 zip 中央目录偏移改成了含 stub 的绝对偏移：
把文件**改名成 `.zip`** 后，7-Zip / WinRAR 可以直接打开查看（7-Zip 会提示 "The archive is open with offset"，属正常）；Windows 资源管理器/`.NET ZipArchive`/`Expand-Archive` 也能读到里面的 `install.ps1`、`uninstall.ps1`、`payload`。

## 命令行/自动化

```powershell
# 图形界面（和双击一样；可用环境变量覆盖扫到的目录）
$env:STEAMLAN_GAME_DIR = 'D:\SteamLANTest\defilade_inst'
.\dist\SteamLAN-Defilade-懒人包.cmd

# 静默安装（解包 stub + install.ps1 -Silent）
.\dist\SteamLAN-Defilade-懒人包.cmd -Silent -GameDir 'D:\...\Defilade' -Nick '小明'

# 只看自动扫描结果
powershell -NoProfile -File installer\install.ps1 -ScanOnly

# 卸载（静默）
powershell -NoProfile -File 'D:\...\Defilade\SteamLAN_uninstall.ps1' -GameDir 'D:\...\Defilade'
```

## 自己重新构建

```powershell
# 1) 先编 proxy（可选：build_installer.py 加 -BuildProxy 会自动跑）
cmd /c src\proxy\build.cmd

# 2) 打包（默认取：
#    proxy  : src\proxy\gen\steam_api64.dll
#    gbe    : D:\SteamLANTest\gbefork_raw\release\regular\x64\steam_api64.dll（或用 --gbe-dll / 环境变量 GBE_DLL）
#    zh zip : D:\SteamLANTest\dl\Defilade_zh-win64-v0.5.2.zip（或用 --zh-zip / ZH_ZIP）
python installer\build_installer.py
# → dist\SteamLAN-Defilade-懒人包.cmd
```

源文件：
- `installer/stub.cmd`：自解压引导（纯 ASCII；解压 zip 到 `%TEMP%`，无参数时隐藏窗口起 GUI，有参数时把参数转给 `install.ps1`）。
- `installer/install.ps1`：WinForms 中文界面 + 检测/安装逻辑（`-Silent`、`-ScanOnly`、`-Uninstall`）。
- `installer/uninstall.ps1`：卸载/还原（GUI/控制台两用；会被复制进游戏目录）。
- `installer/SteamLAN_卸载.cmd`：游戏目录里的卸载入口。
- `installer/build_installer.py`：收集 payload → 打 zip → 修正 zip 偏移 → `stub + zip` 拼成 `.cmd`。
- `installer/assets/steam_settings/`：`steam_appid.txt`、`steam_interfaces.txt`。
