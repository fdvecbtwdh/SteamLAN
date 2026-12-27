# SteamLAN

把 Steam 联机游戏的「大厅发现 + 联机服务」改造成**局域网 / 自建网络**联机，做成**覆盖安装式 DLL 外挂**（替换 `steam_api64.dll` 及配套注入器），不改游戏本体、不打 exe/pck 补丁，游戏更新后依旧可用。

目标游戏（同一套 shim 框架，各自一个 profile）：

| 游戏 | AppID | 引擎 / Steam 接入 | 状态 |
| --- | --- | --- | --- |
| **Defilade** | 5246700 | Godot 4.7.1 自定义构建 + GodotSteam GDExtension（静态导入 `steam_api64.dll`） | 已可用：gbe_fork 局域网大厅/P2P + Defilade_zh 中文化，SteamLAN 管理器 v1.1 安装 |
| **Big Walk** | 1478500 | Unity IL2CPP（`GameAssembly.dll` + `UnityPlayer.dll`） | 二期 |

## 文档

- [调研：Steam 联机改局域网的既有方案](docs/research.md)
- [Defilade 实现方案](docs/design-defilade.md)
- [Defilade 静态分析（本机取证）](docs/defilade-static-analysis.md)
- [gbe_fork 崩溃根因与修复（Defilade 实测：建房 / 开战 / 双开互连）](docs/gbe-fork-fix.md)
- [SteamLAN 管理器 v1.1（多游戏预设 + 组件勾选，单文件 EXE）：设计、预设 schema、验证记录](docs/manager.md) / [使用说明](installer/README.md)
- [v1.0 旧版安装器记录（已取代）](docs/installer.md)

## 目录

```
docs/            调研、方案、分析记录
games/defilade/  Defilade 专用文件（profile / 脚本 / 测试记录）
games/bigwalk/   Big Walk（二期）
src/proxy/       steam_api64 trace/修复代理（M0 + ConvertPingLocationToString 修复）
installer/       SteamLAN 管理器（ManagerGui.cs + presets/*.json + app.manifest + assets + build_installer.py；v1.0 旧 ps1 也在）
dist/            构建产物（.gitignore；python installer/build_installer.py 生成）
```

## 原则

- 不修改 `Defilade.exe` / `Defilade.pck` / `libgodotsteam*.dll`，只替换 `steam_api64.dll`（原件改名备份，可一键还原）。
- 不打 VAC 保护游戏的主意；仅用于自带/社区联机的 PvE 与好友联机。
- 改动全部可逆：`install` 写备份，`uninstall` 还原。
