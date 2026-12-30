# Defilade_zh（汉化）更新机制

Defilade 的「完整汉化 + 字体加粗」组件（`presets/defilade.json` 里 `id: "zh"`）不是我们自己的代码，而是上游
[Minidoracat/Defilade_zh](https://github.com/Minidoracat/Defilade_zh) 的 release 资产。上游发版很频：
`0.4.1`（12-19）→ `0.5.0`（12-22）→ `0.5.1`（12-25）→ `0.5.2`（12-27）→ `0.5.3`（12-29）。

所以这条线分两层：

1. **仓库端（数据侧，兜底）**：`tools/sync_defilade_zh.py` 把上游新版本重打包成我们的组件 zip、传到 `components-v1`、改 preset；
   `.github/workflows/sync-defilade-zh.yml` 每 2 小时自动跑一次（只更新 name/version/url/size/sha256/details，**保留 `upstream` 块**）。
2. **管理器端（客户端，v2.2）**：预设组件带 `upstream` 块时，**版本检测和下载都优先直连上游**（自动跟随上游最新 release，10 分钟缓存）；
   上游查询/下载/校验任何一步失败 → 自动**回退到 preset 的 `url`**（我们仓库的 `components-v1` zip，v2.1 的路径）。已装版本旧于目标版本时界面提示
   「可更新 vX → vY」，点一下先卸载/还原旧版再装新版。

`presets/defilade.json` 里 `zh` 的 `upstream`（v2.2 新增；**不删现有 `url/size/sha256/version`，它们继续作兜底**）：

```json
"upstream": {
  "type": "github-release",
  "repo": "Minidoracat/Defilade_zh",
  "asset": "Defilade_zh-win64-${TAG}.zip",
  "sums": "SHA256SUMS.txt",
  "expect": ["hid.dll", "defilade_zh/VERSION"],
  "uninstall": {"restore": [], "remove": ["hid.dll", "defilade_zh"]}
}
```

- `asset` 占位：`${TAG}` = 上游 tag（如 `v0.5.4`），`${VERSION}` = 去掉前导 v 的版本（如 `0.5.4`）；`{TAG}`/`{VERSION}` 也认。
- `sums`（可选，默认 `SHA256SUMS.txt`，空串关闭）：能拿到就对 zip 的 sha256；**拿不到不强制**（只是跳过）。
- `expect` 校验 zip 解压后必须有这些文件（复用 `nexus` 的无 manifest zip 安装规则：`expect`/`remap`/`backup`/`uninstall`）。
- 装完 `SteamLAN_zh.json` 的 `version` = 去 v 的版本（`0.5.4`），`source` = `"upstream"`；卸载仍按 `uninstall.remove` 删 `hid.dll` + `defilade_zh`（干净）；回退安装时 `source` = `"github"`。
- 上游版本为 `0.5.4` 时 `sha256`/`size` 是上游原包：`Defilade_zh-win64-v0.5.4.zip` 23,794,444 B / `14991d2411d8b75848f720d3ae42b83853a380de2f4ce63e672071dc53710162`（2026-12-30 实测），与仓库兜底 zip 不同字节是正常的。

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
- v2.2 起 sync 工具只改上面列出的字段，`upstream` 块（以及 `installed_if`/`author`/`page` 等）原样保留；改完会校验 `upstream` 未被改动（源码里有断言）。

## 1.1 管理器：优先上游 → 回退仓库（v2.2）

**查最新版本**（`UpstreamClient.LatestTag`）：

1. 主途径：`https://github.com/<repo>/releases.atom` → 取第一个 `<entry>` 里的 `/releases/tag/<tag>`（再兜底 `<id>…/Repository/<n>/<tag>` / 标题里的版本号）。
   2026-12-30 实测：**直连可用**（200，47,843 B），**`https://gh-proxy.com/https://github.com/Minidoracat/Defilade_zh/releases.atom` 也可用**（200）。直连→镜像按 `manager/mirrors.json` 的顺序自动切换（`STEAMLAN_GH_DIRECT_BLOCK=1` 时跳过直连）。
2. 兜底途径：`https://api.github.com/repos/<repo>/releases/latest`（取 `tag_name`）。实测：本机系统代理直连 `api.github.com` 被共享出口 IP 限流（403 rate limit），但 **`https://gh-proxy.com/https://api.github.com/repos/Minidoracat/Defilade_zh/releases/latest` 返回 200** —— 前缀镜像对 `api.github.com` 也有效；所以 atom 失败时才走它，直连失败会自动换镜像。
3. 结果按 repo 缓存在 `%LOCALAPPDATA%\SteamLAN\upstream_cache.json`（`tag` + `ts`，TTL **10 分钟**，`STEAMLAN_UPSTREAM_TTL_MS` 可改）；重绘/普通启动不重复打 API；标题栏 **刷新** 按钮 / F5 用 `force=true` 忽略缓存重查。
4. 查询失败（断网 / 404 / 解析失败 / `STEAMLAN_UPSTREAM_OFFLINE=1`）→ **静默回退 preset 的 `version`**（行为同 v2.1）；卡片元信息显示 `上游不可用 · 仓库 vX`，详情「下载」行写原因。
5. 如果上游 tag 比 preset `version` 还旧（少见）→ 用仓库版本（`TargetVersion` = preset version）。

**装/更新**（`Core.InstallComponents` 里在 Nexus/仓库分支之前）：

1. 拼 `https://github.com/<repo>/releases/download/<tag>/<asset>`（`asset` 占位替换；tag 用查到的，也可用 10 分钟缓存里的值）；
2. 下载走现有 `PresetClient.DownloadToFile`（**直连 30s / 镜像 8s 短超时**、带进度、镜像逐个重试、`LastDownloadSource` 记录直连/镜像）；
3. 可选 `SHA256SUMS.txt` 校验（拿到且有条目就校验，拿不到跳过；校验不一致 → 算上游失败）；解压（zip-slip 防护）→ `expect` 校验（允许一层包装目录）→ 按 `upstream.remap/backup/uninstall` 生成 manifest（`source="upstream"`，`version=<tag 去 v>`）→ `PrepareUpdate`（先按旧 `SteamLAN_<id>.json` 卸载/还原旧版）→ `ApplyInstall`（写新 `SteamLAN_<id>.json` + `installed_files`）；
4. 日志/状态：`来源：上游 Minidoracat/Defilade_zh v0.5.4（直连）` / `（镜像 gh-proxy.com）` / `（本地）`；
5. 上游任何一步失败（超时 / 404 / 仓库没了 / 资产名不对 / `expect` 不过 / sha 不过 / zip 坏）→ 打印
   `上游不可用（<原因>）→ 回退仓库组件…`，然后走原有的仓库 zip 路径（`preset.url` + `size`/`sha256` + zip 内 `manifest.json`），`source="github"`。
6. 没有 `upstream` 的组件行为不变（`lan` / `defiladese` / `cheatmenu` 仍是 Nexus → GitHub 仓库）。

**UI**：卡片状态 `可更新 v0.5.3 → v0.5.4`（用目标版本）；元信息 `上游 v0.5.4`（与仓库版本不同时再显示 `仓库 vX`；上游失败时 `上游不可用 · 仓库 vX`）；
详情弹窗状态行同样用目标版本，版本行带 `（上游）`/`（仓库回退）`，多一行「下载：上游优先（Minidoracat/Defilade_zh v0.5.4，失败回退 GitHub 仓库）」；
底部状态行 `有 1 个组件可更新（完整汉化 + 字体加粗 → 上游 v0.5.4，已自动勾选）：…`。

**标题栏「↻ 刷新」/ F5（v2.2）**：重拉 presets + presets/index.json + tools.json（不读缓存）、重扫本机 Steam 库、重查管理器更新
（`manager/latest.json`）、**强制重查上游最新版本（忽略 TTL 缓存）**、重查 Radmin VPN 状态；保留用户已勾选/取消勾的组件
（`_explicitUnchecked`）；完成时状态行 `✓ 已刷新 · presets 更新于 HH:mm · 来源：…` / 失败 `✗ 刷新失败：…（已保留旧数据）`。
（v2.1 的「重新扫描」按钮就是它，文案改成「↻ 刷新」并高亮。）

**测试钩子**：

| 变量 | 作用 |
| --- | --- |
| `STEAMLAN_UPSTREAM_OFFLINE=1` | 强制上游版本查询与下载失败 → 验证回退到 `preset.url`（`上游不可用（上游离线（STEAMLAN_UPSTREAM_OFFLINE=1））→ 回退仓库组件…`）。 |
| `STEAMLAN_UPSTREAM_BASE=<本地目录\|http(s) URL>` | 替换 `https://github.com` 作为上游 base：查询读 `<base>/<repo>/releases.atom`，下载读 `<base>/<repo>/releases/download/<tag>/<asset>`（`sums` 同目录）。本地假上游目录用。设了它不吃缓存。 |
| `STEAMLAN_UPSTREAM_TTL_MS=<ms>` | 上游版本缓存 TTL（默认 600000 = 10 分钟；`0` = 缓存立即过期/不用缓存）。 |
| `STEAMLAN_GH_DIRECT_BLOCK=1` | 已有钩子：模拟直连被墙 → 上游查询/下载都走镜像（实测可用）。 |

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
7. 改 `presets/defilade.json` 的 zh 组件：`name`（…`（Defilade_zh v<ver>）`）、`version`、`url`、`size`、`sha256`、`details` 里的 `Defilade_zh v<ver>`；`description` / `installed_if` / `author` / `page` / **`upstream`** 等其它字段原样保留（`description` 里若出现 `Defilade_zh vX` 也会一起换；`upstream` 改完有断言确认未动）；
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

## 4. 管理器端怎么用上（v2.1 检测 + v2.2 上游优先）

管理器每次启动/点「↻ 刷新」拉 `presets/defilade.json` 并查上游最新版本；如果游戏目录里已装 zh：

- 已装版本 = `SteamLAN_zh.json` 的 `version`（如 `0.5.3`）；
- 目标版本 = 上游最新 tag 去 v（`upstream` 查到 `v0.5.4` → `0.5.4`；离线/失败回退 preset 的 `zh.version`）；
- `Core.IsNewerVersion(目标版本, 已装)` 为真（数字点分比较，`0.5.10 > 0.5.9`）→ 卡片状态金色 **`可更新 v0.5.3 → 0.5.4`**（元信息 `上游 v0.5.4`），组件详情弹窗也显示 `已安装 · 可更新 v0.5.3 → 0.5.4` + 「下载：上游优先（…）」行，该组件自动勾选，主按钮变 **`更新所选（n）`**，底部状态行 `有 N 个组件可更新（完整汉化 + 字体加粗 → 上游 v0.5.4，已自动勾选）：点「更新所选」一键更新（先还原旧版再装新版）。`
- 点「更新所选 / 安装」：`Core.PrepareUpdate` 读旧 `SteamLAN_zh.json` → `ApplyUninstall`（zh 是覆盖式：删 `hid.dll` + `defilade_zh/`）→ **先试上游**（下载 `Defilade_zh-win64-v0.5.4.zip` + 可选 SHA256SUMS + `expect` 校验 → `ApplyInstall` 写 `SteamLAN_zh.json` `version=0.5.4` `source=upstream`）；上游失败则自动回退 preset 的 `url`（`size`/`sha256` 校验 + zip 内 `manifest.json`，`source=github`）。
- 同一机制适用于所有组件（lan / defiladese 是备份还原式：先 restore 原版 DLL 再装新版；见 `docs/manager.md` §18；无 `upstream` 的组件不查上游）。
- 没有 `SteamLAN_<id>.json` 或 `version` 为空 → 不提示更新（只显示已安装/未安装）。

## 5. 已知边界

- 上游如果改了 zip 内部结构（不再有 `hid.dll` 或 `defilade_zh/VERSION`，或 `VERSION` 内容变了格式），`expect`/sync 工具都会报错停下（管理器会按上游校验失败**回退仓库 zip**），需要人工看是否需要改 `installed_if` / `uninstall.remove` / 管理器。
- 组件本体不走 Nexus（Defilade_zh 优先直连上游 GitHub release；上游不可用/校验失败回退我们 `components-v1` 仓库 zip；两条路都走 `manager/mirrors.json` 的镜像兜底）。
- 上游新版刚发布、但仓库端 CI（最多 2 小时）还没同步出兜底 zip 时，若此时上游又不可用，回退会 404（管理器报错不安装）；等 CI 同步或刷新重试即可。
- 上游 `SHA256SUMS.txt` 拿不到只跳过校验，不会阻止上游安装（`expect` 仍会校验 zip 内文件）。
- `build_components.py` 里 `build_zh()` 仍保留 0.5.2 的硬编码字符串（历史构建脚本）；新版本请用 `tools/sync_defilade_zh.py`。
- 旧版 `defilade-zh-v0.5.2.zip` 留在 `components-v1` 里，不会自动删。
