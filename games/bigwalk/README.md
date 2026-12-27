# Big Walk（AppID 1478500）

- 安装目录：`F:\SteamLibrary\steamapps\common\Big Walk`（只读，别改；测试副本在 `F:\SteamLANTest\`）。
- Unity 6000.3.17 IL2CPP（`GameAssembly.dll` 71 MB、`UnityPlayer.dll`、`Big Walk.exe`、`Big Walk_Data\`）。
- **联机不走 Steam**：走 Epic Online Services（EOS），SDK `1.19.0.3-49960398`，
  `Big Walk_Data\Plugins\x86_64\EOSSDK-Win64-Shipping.dll`（679 导出）；Steam 侧 `steam_api64.dll` 只用于昵称/SteamID/RichPresence 等。
- 联机流程：`EOS_Connect_Login`（Steam ticket）→ `EOS_Lobby_CreateLobby`（6 位房间代码= LobbyId，`JOINVIAPRESENCE` + `EnableJoinById`）→
  客户端 `EOS_Lobby_JoinLobbyById(代码)` → 游戏数据走 Mirror + `EpicTransport.EosTransport`（`EOS_P2P_*`）→
  Mirror `HouseAuthenticator` 核对 **Steam 外部账号** + 存档密码 → 进世界。语音 Dissonance 也走 Mirror。
- 方案：`EOSSDK-Win64-Shipping.dll` 换成 **EOS-Reimagined 分叉**（`third_party/eos-reimagined/`），
  Steam 侧用 **gbe_fork** + `steam_settings`（appid 1478500、昵称、机器 SteamID）。游戏自带简中，不需要汉化组件。
- 管理器 preset：`presets/bigwalk.json`（组件 `eos`、`steam`），资产在 Release `components-v1`（`bigwalk-eos-v1.zip`、`bigwalk-steam-v1.zip`）。
- 完整记录（取证、改动、验证、限制）：[`docs/bigwalk-eos.md`](../../docs/bigwalk-eos.md)。
- 改 EOSR 源码后重新打包：

  ```powershell
  $cmake = "C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe"
  & $cmake --build third_party\eos-reimagined\build --config Release --target eos_shared -- /m
  python bigwalk\build_components.py --gbe-dll <gbe_fork\release\regular\x64\steam_api64.dll> --update-presets
  ```
