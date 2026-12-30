# Defilade_zh（汉化）更新机制

Defilade 的「完整汉化 + 字体加粗」组件（`presets/defilade.json` 里 `id: "zh"`）不是我们自己的代码，而是上游
[Minidoracat/Defilade_zh](https://github.com/Minidoracat/Defilade_zh) 的 release 资产。上游发版很频：
`0.4.1`（12-19）→ `0.5.0`（12-22）→ `0.5.1`（12-25）→ `0.5.2`（12-27）→ `0.5.3`（12-29）。

所以这条线分两层：

1. **仓库端（数据侧）**：`tools/sync_defilade_zh.py` 把上游新版本重打包成我们的组件 zip、传到 `components-v1`、改 preset；
   `.github/workflows/sync-defilade-zh.yml` 每 2 小时自动跑一次。
2. **管理器端（客户端，v2.1）**：已装组件的版本旧于预设时，界面提示「可更新 vX → vY」，点一下先卸载/还原旧版再装新版。

## 1. 上游 → 我们的组件 zip

每个 `defilade-zh-v<ver>.zip` 的结构（`manager/build_components.py` 的 `build_zh` 同规则，版本参数化）：

```
defilade-zh-v<ver>.zip
├─ manifest.json          {schema:1, id:"zh", name:"完整汉化 + 字体加粗（Defilade_zh v<ver>）",
│                          version:"<ver>", game:"defilade", files:[{from,to}...],
│                          uninstall:{restore:[], remove:["hid.dll","defilade_zh"]},
│                          installed_if:["hid.dll","defilade_zh/VERSION"]}
├─ hid.dll                上游 Defilade_zh-win64-<tag>.zip 里的加载器
└─ defilade_zh/**         上游里的 defilade_zh/ 目录（VERSION、字体、翻译表、脚本…）
```

- 只取上游 zip 里的 `hid.dll` 与 `defilade_zh/**`（上游的 `Defilade_zh-macos-*.zip`、其它文件不要）。
- `presets/defilade.json` 的 zh 组件指向 `https://github.com/fdvecbtwdh/SteamLAN/releases/download/components-v1/defilade-zh-v<ver>.zip`，
  `version` / `size` / `sha256` 与实际 zip 一致；`installed_if` 仍依赖 `hid.dll` + `defilade_zh/VERSION`，所以工具会先检查上游 zip 里确实有这两个（没有就报错，提示适配 preset，不会瞎传）。
- **旧资产保留**：每次新版本用新文件名（`defilade-zh-v0.5.3.zip` …），`components-v1` 里的旧 zip（如 `defilade-zh-v0.5.2.zip`）不动，老版本 preset / 回退都还能下。
- 注意：更新后游戏目录里 `SteamLAN_zh.json` 的 `version` 来自**新 zip 里的 manifest**，所以 manifest 的 `version` 和 preset 的 `version` 必须同源（sync 工具两处都写上游 tag 的版本号）。

## 2. `tools/sync_defilade_zh.py`

```powershell
# 看上游最新、下载校验、重打包、打印将改的 preset 字段（不上传、不改文件）
python tools\sync_defilade_zh.py --dry-run

# 正式同步（上传 components-v1 + 改 presets/defilade.json；不 commit）
python tools\sync_defilade_zh.py

# 指定版本 / 不上传（只本地打包 + 改 preset）/ 已同版本也重做
python tools\sync_defilade_zh.py --tag v0.5.3
python tools\sync_defilade_zh.py --no-upload
python tools\sync_defilade_zh.py --force
```

步骤（每步失败都会 `ERROR: …` 并以 rc=1 退出）：

1. `gh api repos/Minidoracat/Defilade_zh/releases/latest`（或 `--tag vX`）→ tag / 版本（去掉前导 `v`）/ 资产表；
2. `gh release download <tag> --repo Minidoracat/Defilade_zh` 取 `Defilade_zh-win64-<tag>.zip` 与 `SHA256SUMS.txt`；
   下载缓存在 `%TEMP%\steamlan_zh_sync`（可用 `--work-dir` 改）；
3. 按 `SHA256SUMS.txt` 校验 zip 的 sha256（必须一致，否则退出）；
4. 检查 zip 内有 `hid.dll` 和 `defilade_zh/VERSION`，打印 VERSION 内容（如 `v0.5.3`）；
5. 重打包 `dist/defilade-zh-v<ver>.zip`（固定时间戳 2026-12-28、deflate level 9、manifest version=ver）；
6. `gh release upload components-v1 dist\defilade-zh-v<ver>.zip --repo fdvecbtwdh/SteamLAN --clobber`（新文件名；`--clobber` 只影响同名的新文件）；
7. 改 `presets/defilade.json` 的 zh 组件：`name`（…`（Defilade_zh v<ver>）`）、`version`、`url`、`size`、`sha256`、`details` 里的 `Defilade_zh v<ver>`；`description` / `installed_if` / `author` / `page` 等其它字段原样保留（`description` 里若出现 `Defilade_zh vX` 也会一起换）；
8. 打印变更摘要（旧 → 新 的每个字段）；若设了 `GITHUB_ENV`（Actions 里）还写一行 `ZH_VERSION=<ver>` 给 workflow 用。

行为约定：

- 预设版本 **≥** 上游 → 直接「nothing to do」退出 0（不下载/不上传/不改文件）；
- 预设版本 == 上游：**默认 no-op 退出 0**（不下载、不上传、不改 preset）；只有 `--force` 才重打/重传/重写。原因：同一个上游 zip 重打包出的字节取决于本机 zlib 版本（Windows 本地 23,923,091 B / `72ca695a…`，Linux CI 23,784,898 B / `fd518f50…`），同版本再跑会无意义地覆盖已发布资产并改 preset；所以 preset 里的 `size`/`sha256` 永远以**同一次运行实际上传的 zip** 为准（本地用 `--force` 重传后记得更新 preset 再提交）；
- 版本比较用数字点分段（`0.5.10 > 0.5.9`）。
- 需要 `gh` CLI 已登录（`gh auth login`）或设了 `GH_TOKEN`；走代理就设 `HTTPS_PROXY` / `HTTP_PROXY`（gh 自动用）。

手动同步后照常提交：

```powershell
git add presets/defilade.json
git commit -m "chore(zh): auto-sync Defilade_zh v0.5.3"
git -c http.proxy=http://127.0.0.1:7890 push origin HEAD:main
```

## 3. GitHub Actions：定时自动跟进（每 2 小时）

`.github/workflows/sync-defilade-zh.yml`

- 触发：`schedule` 每 2 小时 `17 */2 * * *`（UTC；上游常在每日窗口外发版，从每天一次改为每 2 小时）+ `workflow_dispatch`（可选 `tag`、`dry_run`）；
- `permissions: contents: write`（需要上传 release 资产 + push main）；
- 步骤：checkout main → setup-python 3.12 → `python tools/sync_defilade_zh.py`（`GH_TOKEN: secrets.GITHUB_TOKEN`）→
  若 `presets/defilade.json` 有变化且不是 dry-run：`git config user.name 'github-actions[bot]'` /
  `user.email '41898282+github-actions[bot]@users.noreply.github.com'` → 只 `git add presets/defilade.json` →
  commit `chore(zh): auto-sync Defilade_zh v<ver>`（`ZH_VERSION` 从脚本写的 `GITHUB_ENV` 来）→ `git push origin HEAD:main`；
- 没有新版本 → 脚本退出 0 且不改文件 → 不进 commit 步骤；
- 并发组 `sync-defilade-zh`（不取消进行中的）。
- 已验证（2026-12-29）：`gh workflow run sync-defilade-zh.yml` → run 52526430577 success，CI 以 `github-actions[bot]` 提交 `chore(zh): auto-sync Defilade_zh v0.5.3`（只改 `presets/defilade.json` 的 size/sha256）；修掉「同版本仍重打」后再次 dispatch → 脚本 `preset already at v0.5.3 — nothing to do`，无 commit。

手动触发：

```powershell
$env:HTTPS_PROXY='http://127.0.0.1:7890'; $env:HTTP_PROXY='http://127.0.0.1:7890'
gh workflow run sync-defilade-zh.yml --repo fdvecbtwdh/SteamLAN
gh run list --repo fdvecbtwdh/SteamLAN --workflow sync-defilade-zh.yml --limit 5
gh run view <run-id> --repo fdvecbtwdh/SteamLAN --log
```

（若仓库 Actions 未启用或 token 无权限，`gh workflow run` 会报错，此时先手动跑脚本提交。workflow 也可以在 GitHub 网页 Actions 页点「Run workflow」。）

## 4. 管理器端怎么用上（v2.1）

管理器每次启动拉 `presets/defilade.json`；如果游戏目录里已装 zh：

- 已装版本 = `SteamLAN_zh.json` 的 `version`（如 `0.5.2`）；
- 预设版本 = 远端 preset 的 `zh.version`（如 `0.5.3`）；
- `Core.IsNewerVersion(预设, 已装)` 为真（数字点分比较，`0.5.10 > 0.5.9`）→ 卡片状态金色 **`可更新 v0.5.2 → 0.5.3`**，组件详情弹窗也显示 `已安装 · 可更新 v0.5.2 → 0.5.3`，该组件自动勾选，主按钮变 **`更新所选（n）`**，底部状态行 `有 N 个组件可更新（已自动勾选）：点「更新所选」一键更新（先还原旧版再装新版）。`
- 点「更新所选」：`Core.PrepareUpdate` 读旧 `SteamLAN_zh.json` → `ApplyUninstall`（zh 是覆盖式：删 `hid.dll` + `defilade_zh/`）→ 再走原来的下载 → size+sha256 校验 → 解压 → `ApplyInstall`（写新 `SteamLAN_zh.json`，`version=0.5.3`）。
- 同一机制适用于所有组件（lan / defiladese 是备份还原式：先 restore 原版 DLL 再装新版；见 `docs/manager.md` §18）。
- 没有 `SteamLAN_<id>.json` 或 `version` 为空 → 不提示更新（只显示已安装/未安装）。

## 5. 已知边界

- 上游如果改了 zip 内部结构（不再有 `hid.dll` 或 `defilade_zh/VERSION`，或 `VERSION` 内容变了格式），sync 工具会报错停下，需要人工看是否需要改 `installed_if` / `uninstall.remove` / 管理器。
- 组件本体不走 Nexus（Defilade_zh 的 release 资产直接从 GitHub 下；国内走 `manager/mirrors.json` 的镜像兜底）。
- `build_components.py` 里 `build_zh()` 仍保留 0.5.2 的硬编码字符串（历史构建脚本）；新版本请用 `tools/sync_defilade_zh.py`。
- 旧版 `defilade-zh-v0.5.2.zip` 留在 `components-v1` 里，不会自动删。
