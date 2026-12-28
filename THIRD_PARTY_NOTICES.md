# Third-party notices / 第三方组件许可

本仓库（SteamLAN）自己的代码按 **GNU General Public License v3.0**（[LICENSE](LICENSE)）发布。发布物（懒人包安装包）里还包含以下第三方组件，各自保留原许可：

## gbe_fork — LGPL-3.0

- 项目：https://github.com/Detanup01/gbe_fork （Goldberg Steam Emulator 的活跃分叉）
- 版本：release-2026_09_27（`emu-win-release-vs26.7z` 里的 `release/regular/x64/steam_api64.dll`，11235240 字节）
- 许可：GNU Lesser General Public License v3.0，全文见 [LICENSES/LGPL-3.0.txt](LICENSES/LGPL-3.0.txt)
- 使用方式：以独立 DLL 形式随安装包分发（Defilade：安装为游戏目录的 `steam_api64_orig.dll`，由我们的 `steam_api64.dll` 在运行时通过 `LoadLibrary` 动态加载、调用其导出；Big Walk：直接替换 `Big Walk_Data\Plugins\x86_64\steam_api64.dll`，组件 `bigwalk-steam-v1.zip`）；未改动其二进制。
- 源码：见上方上游仓库（同一 release 标签）。LGPL-3.0 允许这种动态链接的分发方式；需要 gbe_fork 的源码可到上游取。本仓库整体按 GPL-3.0 发布，与 LGPL-3.0 兼容。

## EOS-Reimagined — GPL-3.0（本仓库分叉）

- 项目：https://github.com/anishgoyal1108/EOS-Reimagined （tag `v0.1.0-alpha.2`，commit `82f0af9fe789f8c4b630a71f465356980de5b6be`）
- 许可：GNU General Public License v3.0（`third_party/eos-reimagined/LICENSE`）
- 使用方式：分叉源码在本仓库 [`third_party/eos-reimagined/`](third_party/eos-reimagined/)（改动见 `FORK-NOTES.md` 与 `bigwalk/eos-reimagined-bigwalk-fork.patch`）；编出的 `EOSSDK-Win64-Shipping.dll` 以组件 `bigwalk-eos-v1.zip` 分发（Big Walk 用，替换游戏目录的 `EOSSDK-Win64-Shipping.dll`）。对应源码与二进制在同一仓库/同一 tag，符合 GPL-3.0。

## Defilade_zh — MIT

- 项目：https://github.com/Minidoracat/Defilade_zh
- 版本：v0.5.2（`Defilade_zh-win64-v0.5.2.zip` 里的 `hid.dll` + `defilade_zh/`）
- 许可：MIT（其 `defilade_zh\licenses\LICENSE`，随安装包一并安装到游戏目录）
- 其余随附资源（字体 Noto Sans SC/TC、ICU 数据等）按其 `defilade_zh\licenses\` 下的 OFL / CC-BY-NC / ICU 许可分发。

## DefiladeSE — MIT

- 项目：https://github.com/P3LAYModding/DefiladeSE （v1.3.0，MIT，作者 P3LAYModding / DefiladeSE Team）
- 来源：`DefiladeSE_v1.3.0.zip`（83,241 字节，sha256 `2841d69eafc69d91e4e8c3dbd653df424516831a587272ea4ec5a0402e70284a`）
- 使用方式：原样重打包为组件 `defilade-defiladese-v1.3.0.zip`（只加 `manifest.json`，payload 10 个文件未改：`libsentry.windows.release.x86_64.dll`（39,424 B）、`mods/DefiladeSE/...`、`mods/example_tactical_tweaks/...`、`docs/MODDER_SDK_GUIDE.md`、`README.md`、`LICENSE`），安装到游戏目录；其 `LICENSE`（MIT）随包安装。

## Defilade Cheat & Sandbox Menu — 第三方 mod（Nexus Mods）

- 来源：https://www.nexusmods.com/defilade/mods/1 （Defilade Tactical Cheat & Sandbox Menu v1.1.4；`mod.json` 作者 DefiladeSE Team；本地副本来自第三方镜像，`defilade-cheatmenu-v1.1.4.zip` 44,840 字节，sha256 `ff6bb894fcb7cb54ab67f95aefb0aad60750166e8e0c644c19475e44d19e057b`）
- 使用方式：原样重打包为组件 `defilade-cheatmenu-v1.1.4.zip`（只加 `manifest.json`，上游根目录 `README.md` 放进 `mods/defilade_cheat_menu/README.md`；payload `mods/defilade_cheat_menu/{main.gd,mod.json}` 未改），安装到游戏目录 `mods/defilade_cheat_menu/`；依赖 DefiladeSE。仅单人/沙盒生效，在线/LAN 多人自动禁用。
- 该 mod 未声明明确的开源许可（Nexus 页面/包内 README 为准）；如作者要求可下架对应 Release 资产与预设条目。

## Nexus Mods（v1.4 可选下载源）

- v1.4 起管理器可在用户自行配置 Nexus Mods API Key（`%APPDATA%\SteamLAN\settings.json` 或环境变量 `NEXUS_API_KEY`）后，通过 Nexus Mods 官方 API v1 优先下载 DefiladeSE（mod 3）/ Cheat & Sandbox Menu（mod 1）等带 `nexus` 配置的组件；下载内容来自 Nexus Mods，不随本仓库分发；Nexus API 取下载链接仅 Premium 账号可用（免费 Key / 无 Key / 失败会自动回退本仓库 Release 里的对应 zip）。用户需遵守 Nexus Mods 的服务条款与各 mod 的许可。

## 不在本仓库分发的东西

- Valve 的 `steam_api64.dll`：来自玩家自己已安装的 Steam 游戏，由安装器备份成 `steam_api64_valve_backup.dll`，不随本仓库/安装包分发。
- Defilade 游戏本体文件（`Defilade.exe`、`Defilade.pck` 等）：不随本仓库分发。
- Radmin VPN 安装包（Famatech Corp.）：不随本仓库分发；管理器运行时从官网下载，GitHub Release `radmin-vpn` 里的未修改官方原包仅作下载回退镜像。

## 使用范围

只面向已购买 / Steam 家庭库共享的自用游戏、好友之间的局域网联机；不用于绕过 DRM 或商业分发。
