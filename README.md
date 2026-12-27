# SteamLAN

把 Steam 联机游戏的「大厅发现 + 联机服务」改造成**局域网 / 自建网络**联机，做成**覆盖安装式 DLL 外挂**（替换 `steam_api64.dll` 及配套注入器），不改游戏本体、不打 exe/pck 补丁，游戏更新后依旧可用。

目标游戏（同一套 shim 框架，各自一个 profile）：

| 游戏 | AppID | 引擎 / Steam 接入 | 状态 |
| --- | --- | --- | --- |
| **Defilade** | 5246700 | Godot 4.7.1 自定义构建 + GodotSteam GDExtension（静态导入 `steam_api64.dll`） | 先做（静态分析完成） |
| **Big Walk** | 1478500 | Unity IL2CPP（`GameAssembly.dll` + `UnityPlayer.dll`） | 二期 |

## 文档

- [调研：Steam 联机改局域网的既有方案](docs/research.md)
- [Defilade 实现方案](docs/design-defilade.md)
- [Defilade 静态分析（本机取证）](docs/defilade-static-analysis.md)

## 目录

```
docs/            调研、方案、分析记录
games/defilade/  Defilade 专用文件（profile / 脚本 / 测试记录）
games/bigwalk/   Big Walk（二期）
src/             shim 源码（待写）
```

## 原则

- 不修改 `Defilade.exe` / `Defilade.pck` / `libgodotsteam*.dll`，只替换 `steam_api64.dll`（原件改名备份，可一键还原）。
- 不打 VAC 保护游戏的主意；仅用于自带/社区联机的 PvE 与好友联机。
- 改动全部可逆：`install` 写备份，`uninstall` 还原。
