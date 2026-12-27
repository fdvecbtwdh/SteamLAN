# Defilade（一期）

- AppID `5246700`，Build `27690032`（EA v0.1.277，2026-12-26），安装目录 `D:\SteamLibrary\steamapps\common\Defilade`。
- Godot 4.7.1 自定义构建（`4.7.1.stable.defilade_mt9g`）+ GodotSteam GDExtension + `steam_api64.dll` 10.83.75.46。
- 取证见 [`docs/defilade-static-analysis.md`](../../docs/defilade-static-analysis.md)，方案见 [`docs/design-defilade.md`](../../docs/design-defilade.md)。
- 关键事实：大厅/门禁走 Steam Matchmaking/Apps；数据面是 UDP **24850** IP 直连（日志 `[net] hosting on port 24850`）；`Defilade.pck` 为自定义加密包。
- 覆盖安装入口：游戏目录 `hid.dll` 代理 + IAT `GetProcAddress` 拦 `godotsteam_init`（Defilade_zh 已在本 build 实机验证），不改游戏原档。

## 待办（对应方案里程碑）

- [ ] M0：770 导出表自动生成 + trace 代理，产出 `docs/defilade-api-trace.md`
- [ ] M0b：用 gbe_fork 快速试一遍（半天，判断能否直接白拿）
- [ ] M1：不启 Steam 进主菜单/开单机
- [ ] M2：伪大厅 + LAN 发现，两台机互相看到并开打
- [ ] M3：`hid.dll` loader + install/uninstall 脚本，验证完整性后仍可用
- [ ] M4：配置/日志/文档
