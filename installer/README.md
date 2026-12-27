# installer/（v1.1 起：旧版脚本的存放处）

> **管理器已移到 [`manager/`](../manager/README.md)**（薄客户端源码 + 构建脚本 + 使用说明）；
> 兼容列表在 [`presets/`](../presets/)；技术文档在 [`docs/manager.md`](../docs/manager.md)。
> 旧的「单文件 EXE 内嵌 payload」方案已废弃。

| 文件 | 状态 |
| --- | --- |
| `uninstall.ps1` + `SteamLAN_卸载.cmd` | **仍在用**：被 `manager/build_components.py` 打进 lan 组件（`SteamLAN_uninstall.ps1` + `SteamLAN_卸载.cmd` 拷进游戏目录），管理器/游戏目录里的一键卸载都用它。 |
| `assets/steam_settings/steam_appid.txt`、`steam_interfaces.txt` | **仍在用**：lan 组件的素材（`build_components.py` 读它们）。 |
| `install.ps1`、`stub.cmd`、`build_installer.py` | v1.0「懒人包 `.cmd`」的旧脚本，保留参考，已不参与构建（记录见 [`docs/installer.md`](../docs/installer.md)）。 |

v1.0 的懒人包 release 仍在 GitHub Releases 里保留（已被管理器取代）。
