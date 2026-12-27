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

## 不在本仓库分发的东西

- Valve 的 `steam_api64.dll`：来自玩家自己已安装的 Steam 游戏，由安装器备份成 `steam_api64_valve_backup.dll`，不随本仓库/安装包分发。
- Defilade 游戏本体文件（`Defilade.exe`、`Defilade.pck` 等）：不随本仓库分发。

## 使用范围

只面向已购买 / Steam 家庭库共享的自用游戏、好友之间的局域网联机；不用于绕过 DRM 或商业分发。
