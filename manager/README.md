# SteamLAN 管理器 v1.2（使用说明）

一个 **约 113 KB 的单文件 EXE**（薄客户端，免安装，.NET Framework 4.x 系统自带）：打开时扫本机 Steam 库 → 从 GitHub 拉兼容列表（`presets/`）与工具数据（`presets/tools.json`）→ 列出所有已装游戏并标出哪些受支持 → 勾选组件 → 安装 / 卸载；窗口底部还会检测本机 **Radmin VPN**，未装时可一键下载安装。组件本体从 GitHub Release 附件下载（校验 size / sha256）；Radmin VPN 安装包运行时从官网下载（失败回退 GitHub 镜像），**不内嵌**。

产物：`dist\SteamLAN-Manager-v1.2.exe`（脚本生成，不提交到 git）。
技术细节（presets schema、组件 manifest、怎么加新游戏、验证记录）见 [`docs/manager.md`](../docs/manager.md)；v1.0 旧版记录见 [`docs/installer.md`](../docs/installer.md)。

## 怎么用

1. 双击 `SteamLAN-Manager-v1.2.exe`（免安装）。
2. 左边是 Steam 库里的游戏：**已支持**（金色，如 Defilade）、**即将支持**（蓝色）、**未支持**（灰色，只是让你看到以后会扩）。
   扫不到 / 非 Steam 目录可以点左下的「选择目录…」；测试时可用环境变量 `STEAMLAN_GAME_DIR=<目录>` 指定（会作为「自定义目录」排在最前）。
   每次打开都会联网拉最新兼容列表；拉不到时右栏黄字会提示原因，离线可设 `STEAMLAN_PRESETS_BASE` 指向本地 `presets` 目录。
3. 选中游戏 → 右边勾选要装的组件：
   - `联机补丁（SteamLAN）`：SteamLAN 代理 `steam_api64.dll` + gbe_fork `steam_api64_orig.dll` + `steam_settings\`（昵称 / 机器 SteamID / 语言）+ 自动备份原版 `steam_api64.dll` → `steam_api64_valve_backup.dll` + 卸载入口。
   - `完整汉化 + 字体加粗（Defilade_zh v0.5.2）`：`hid.dll` + `defilade_zh\`。
4. 点「安装所选（N）」→ 下载（带进度）→ 校验 → 安装 → `✓ 安装完成：… · Steam 切离线模式 → 启动游戏 → 多人游戏。`
   已安装的组件右侧有「卸载」（只卸该组件，lan 会还原原版 `steam_api64.dll`）；「全部卸载」需点两次确认（第一次变红「确认全部卸载」）。
5. 装好后直接运行游戏目录里的游戏 exe：`多人游戏` → 一人「创建房间」，同局域网（或 Radmin VPN / ZeroTier）的其他人列表里看到后加入。防火墙首次弹窗请点允许。**所有人 Steam 切离线模式**。
6. **Radmin VPN（状态条在窗口底部）**：启动时自动检测本机是否已装，显示 `已安装 · 2.1.2（2.1.4952.2）`（+ 安装位置 / 服务 / 网卡）或 `未安装`；已装时只有「刷新」。
   - 未装时点「安装 Radmin VPN…」→ 在对话框里确认安装位置（默认 `C:\Program Files\Radmin VPN`，可改，「浏览…」选文件夹）→「开始静默安装」：从官网下载（带进度，失败自动回退 GitHub 镜像）→ 校验 size + sha256 → 弹 **UAC** 管理员确认（Radmin VPN Setup，发布者 Famatech；装到 Program Files、装服务/驱动需要管理员）→ 静默安装（Inno Setup `/VERYSILENT /DIR=…`）→ 自动重新检测，状态变「已安装」。
   - 想自己点安装向导：对话框里点「手动安装…」——同样下载后打开官方安装包（交互式向导）；下载失败会打开官方下载页 https://www.radmin-vpn.com/ 。装完回管理器点「刷新」（或 F5 /「重新扫描」）即可看到「已安装」。
   - 安装失败会给中文原因（下载失败 / sha256 不符 / UAC 被取消 / 安装器退出码 + 日志路径）。

窗口：`800×600` 逻辑像素（v1.1 是 800×540，为底部 Radmin 状态条加高），PerMonitorV2 DPI 感知（125%/150% 下清晰）、暗色 + 金色强调、可拖动、Esc 关闭、Enter 安装、F5 重新扫描。

截图：`docs/ui-manager-v1.2.png`（v1.2 已装 Radmin 状态条）、`docs/ui-manager-v1.2-radmin-notinstalled.png`（未装 + 安装按钮）、`docs/ui-manager-v1.2-radmin-dialog.png`（选安装位置对话框）、`docs/ui-manager-v1.2-radmin-customdir.png`（改自定义目录）、`docs/ui-manager-v1.2-radmin-success.png`（模拟安装完成）、`docs/ui-manager-v1.2-radmin-manual.png`（手动安装后重新检测）；v1.1 旧图：`docs/ui-manager.png`、`docs/ui-manager-installed.png`、`docs/ui-manager-confirm.png`、`docs/ui-manager-nopresets.png`。

## 命令行（测试 / 自动化）

```powershell
# 扫描（列预设 + 全部游戏）
.\dist\SteamLAN-Manager-v1.2.exe --scan

# 只装 lan / 只装 zh / 两个都装（--components 省略 = 预设里全部组件）
.\dist\SteamLAN-Manager-v1.2.exe --install --dir 'D:\...\Defilade' --components lan
.\dist\SteamLAN-Manager-v1.2.exe --install --dir 'D:\...\Defilade' --components zh
.\dist\SteamLAN-Manager-v1.2.exe --install --dir 'D:\...\Defilade' --components lan,zh

# 卸载（--components 省略 = 该目录已装的全部组件）
.\dist\SteamLAN-Manager-v1.2.exe --uninstall --dir 'D:\...\Defilade' --components lan

# Radmin VPN：检测 / 只下载校验 / 下载+校验+静默安装（安装会弹 UAC）
.\dist\SteamLAN-Manager-v1.2.exe --radmin-status
.\dist\SteamLAN-Manager-v1.2.exe --radmin-download --out .\Radmin_VPN_2.1.4952.2.exe
.\dist\SteamLAN-Manager-v1.2.exe --radmin-install --dir 'C:\Program Files\Radmin VPN'

# 测试覆盖：STEAMLAN_GAME_DIR 指定目录（--dir 省略时用它；也用于 GUI）
$env:STEAMLAN_GAME_DIR = 'D:\SteamLANTest\defilade_inst'
.\dist\SteamLAN-Manager-v1.2.exe
```

`--silent` 是 `--install` 的别名；安装/卸载要求游戏进程没在跑，否则报错。`--radmin-*` 的输出前缀是 `[tools]` / `[radmin]`。

环境变量：

| 变量 | 作用 |
| --- | --- |
| `STEAMLAN_GAME_DIR` | 自定义游戏目录（最前、默认选中） |
| `STEAMLAN_PRESETS_BASE` | presets 的 base：本地目录（如 `<repo>\presets`）或 http(s) URL；设了就不走默认镜像（`presets/tools.json` 也用它） |
| `STEAMLAN_ASSETS_BASE` | 组件下载 base：保留文件名替换目录（本地目录或 URL） |
| `STEAMLAN_NICK` | 写进 `steam_settings\configs.user.ini` 的昵称（默认 Windows 用户名） |
| `STEAMLAN_PROXY` | 下载用的 HTTP 代理，如 `http://127.0.0.1:7890`（不设时用系统代理） |
| `STEAMLAN_RADMIN_STATE` | 测试钩子：`notinstalled` = 强制按「未安装」显示/判断（在已装机器上看未装界面、测安装流程） |
| `STEAMLAN_RADMIN_OFFICIAL_URL` / `STEAMLAN_RADMIN_MIRROR_URL` | 测试钩子：覆盖官网 / 镜像下载地址（本地路径或 URL） |
| `STEAMLAN_RADMIN_NO_ELEVATE` | 测试钩子：`1` = 启动 Radmin 安装器不加 `runas`（自动化测试；正常使用别设） |

## 数据从哪来（薄客户端）

- 兼容列表：`https://raw.githubusercontent.com/fdvecbtwdh/SteamLAN/main/presets/index.json` → `presets/<id>.json`
  （失败时依次回退 `cdn.jsdelivr.net/gh/fdvecbtwdh/SteamLAN@main` → `github.com/fdvecbtwdh/SteamLAN/raw/main`）。
- 工具数据：`presets/tools.json`（同一组镜像）→ `radmin-vpn` 的 `url`（官网 `download.radmin-vpn.com`）/ `mirror_url`（GitHub Release `radmin-vpn`）/ `size` / `sha256` / `version` / `build`。
- 组件 zip：预设里 `url` 指向的 GitHub Release 附件（当前 tag：`components-v1`）→ 下载后校验 `size` + `sha256`，用 zip 里的 `manifest.json` 安装/卸载。
- 加游戏 = 加 `presets/<id>.json` + 在 `presets/index.json` 登记 + 组件 zip 传 Release；**不用改 EXE、不用重发 EXE**（步骤见 `docs/manager.md` §6）。

## 卸载入口

- 管理器窗口里逐个「卸载」或「全部卸载」（点两次确认）；
- 游戏目录里的 `SteamLAN_卸载.cmd`（→ `SteamLAN_uninstall.ps1`，由 lan 组件装入）：还原原版 `steam_api64.dll` 并删掉 SteamLAN 文件（不含管理器本身）。

## 自己重新构建

```powershell
# 管理器 EXE（需要 .NET Framework 4.x csc：C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe）
python manager\build_manager.py
# → dist\SteamLAN-Manager-v1.2.exe

# 组件 zip（可选：先编 proxy）
cmd /c src\proxy\build.cmd
python manager\build_components.py --update-presets
# → dist\defilade-lan-v1.zip、dist\defilade-zh-v0.5.2.zip、dist\components-info.json；自动回填 presets\defilade.json
#   默认取本机 gbe_fork / Defilade_zh 路径，可 --gbe-dll / --zh-zip / GBE_DLL / ZH_ZIP 覆盖
```

上传组件资产：`gh release create components-v1 dist\defilade-lan-v1.zip dist\defilade-zh-v0.5.2.zip --latest=false`（已存在则 `gh release upload components-v1 <zip> --clobber`）。

`manager/` 里有什么：

| 文件 | 说明 |
| --- | --- |
| `ManagerGui.cs` | 管理器本体（C# 5，WinForms 自绘：扫描、拉 presets/tools、下载/校验、manifest 安装/卸载、Radmin VPN 检测/安装、CLI） |
| `app.manifest` | `PerMonitorV2` DPI 感知 + `asInvoker` |
| `assets/steamlan.ico` | 应用图标（amber 圆角方块 + SL） |
| `build_manager.py` | csc 编译 → `dist\SteamLAN-Manager-v1.2.exe` |
| `build_components.py` | 打 defilade 组件 zip + 回填 `presets/defilade.json` |
| `README.md` | 本文件 |

`presets/`（仓库根）：`index.json` + `<id>.json` + `tools.json`（Radmin VPN 下载信息；GitHub 上管理器拉取的就是这里）。`installer/` 里是 v1.0 旧脚本（见 `installer/README.md`）。
