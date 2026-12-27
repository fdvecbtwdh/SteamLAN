# Big Walk（二期）

- AppID `1478500`，安装目录 `F:\SteamLibrary\steamapps\common\Big Walk`，Unity IL2CPP（`GameAssembly.dll`、`UnityPlayer.dll`、`Big Walk_Data\`）。
- **联机不走 Steam**：官方 EULA 写明「Network traffic is sent via Epic Online Services」→ 换 `steam_api64.dll` 没用，靶子是 `EOSSDK-Win64-Shipping.dll`（待确认实际文件名与 SDK 版本）。
- 方向：EOS drop-in LAN 模拟器（参考 `EOS-Reimagined`、`partyessenist/eosemu`）+ 虚拟 LAN。详见 `docs/research.md` §3。
- 待办：
  - [ ] 列出 `Big Walk` 目录下与 EOS 相关的 DLL（`Big Walk_Data\Plugins\x86_64\` 等）
  - [ ] 确认 EOS SDK 版本与导出表
  - [ ] 评估 EOS-Reimagined / eosemu 能否直接覆盖安装
