# SteamLAN for Defilade - 安装器
#
# 双击「SteamLAN-Defilade-懒人包.cmd」时由 stub.cmd 解包后以 GUI 方式调用：
#   powershell -STA -NoProfile -ExecutionPolicy Bypass -File install.ps1 -PayloadDir <解包目录>
# 也可以静默安装（自动化/排错用）：
#   powershell -File install.ps1 -PayloadDir <解包目录> -Silent -GameDir "D:\...\Defilade" -Nick 小明
# 环境变量 STEAMLAN_GAME_DIR 可覆盖自动扫描到的游戏目录（测试时用）。
[CmdletBinding()]
param(
    [string]$GameDir = '',
    [string]$Nick = '',
    [string]$PayloadDir = '',
    [switch]$Silent,
    [switch]$Cleanup,
    [switch]$ScanOnly,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'
if (-not $PayloadDir) { $PayloadDir = $PSScriptRoot }
$script:PayloadRoot = Join-Path $PayloadDir 'payload'

# ---------------------------------------------------------------- helpers

function Test-GameDir {
    param([string]$Dir)
    if (-not $Dir) { return $false }
    if (-not (Test-Path -LiteralPath $Dir -PathType Container)) { return $false }
    return ((Test-Path -LiteralPath (Join-Path $Dir 'Defilade.exe') -PathType Leaf) -and
            (Test-Path -LiteralPath (Join-Path $Dir 'Defilade.pck') -PathType Leaf))
}

function Find-GameDirs {
    $res = New-Object System.Collections.ArrayList

    function Add-Cand {
        param([string]$Path, [string]$Source)
        if (-not $Path) { return }
        $p = $Path.Trim().Trim('"')
        if (-not $p) { return }
        if (-not (Test-GameDir $p)) { return }
        $full = (Resolve-Path -LiteralPath $p).Path
        foreach ($x in $res) { if ($x.Path -ieq $full) { return } }
        [void]$res.Add([pscustomobject]@{ Path = $full; Source = $Source })
    }

    if ($env:STEAMLAN_GAME_DIR) { Add-Cand $env:STEAMLAN_GAME_DIR '环境变量 STEAMLAN_GAME_DIR' }

    $roots = New-Object System.Collections.ArrayList
    foreach ($reg in @('HKLM:\SOFTWARE\WOW6432Node\Valve\Steam', 'HKLM:\SOFTWARE\Valve\Steam')) {
        try {
            $v = (Get-ItemProperty -Path $reg -ErrorAction Stop).InstallPath
            if ($v) { if (-not $roots.Contains($v)) { [void]$roots.Add($v) } }
        } catch { }
    }
    try {
        $v = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -ErrorAction Stop).SteamPath
        if ($v) { $v = $v -replace '/', '\'; if (-not $roots.Contains($v)) { [void]$roots.Add($v) } }
    } catch { }

    $libs = New-Object System.Collections.ArrayList
    foreach ($r in $roots) {
        $r = $r.TrimEnd('\')
        if ($r -and -not $libs.Contains($r)) { [void]$libs.Add($r) }
        $vdf = Join-Path $r 'steamapps\libraryfolders.vdf'
        if (Test-Path -LiteralPath $vdf) {
            try {
                $txt = Get-Content -LiteralPath $vdf -Raw -Encoding UTF8
                foreach ($m in [regex]::Matches($txt, '(?mi)^\s*"path"\s+"((?:[^"\\]|\\.)+)"')) {
                    $p = ($m.Groups[1].Value -replace '\\\\', '\').TrimEnd('\')
                    if ($p -and -not $libs.Contains($p)) { [void]$libs.Add($p) }
                }
                foreach ($m in [regex]::Matches($txt, '(?mi)^\s*"\d+"\s+"((?:[^"\\]|\\.)+)"')) {
                    $p = ($m.Groups[1].Value -replace '\\\\', '\').TrimEnd('\')
                    if ($p -and -not $libs.Contains($p)) { [void]$libs.Add($p) }
                }
            } catch { }
        }
    }

    foreach ($lib in $libs) {
        $src = 'Steam 库 ' + $lib
        $acf = Join-Path $lib 'steamapps\appmanifest_5246700.acf'
        if (Test-Path -LiteralPath $acf) {
            try {
                $at = Get-Content -LiteralPath $acf -Raw -Encoding UTF8
                $mm = [regex]::Match($at, '(?mi)^\s*"installdir"\s+"([^"]+)"')
                if ($mm.Success) {
                    Add-Cand (Join-Path $lib ('steamapps\common\' + $mm.Groups[1].Value)) ($src + ' (appmanifest_5246700.acf)')
                }
            } catch { }
        }
        Add-Cand (Join-Path $lib 'steamapps\common\Defilade') ($src + '\steamapps\common')
    }
    return $res.ToArray()
}

function Get-MachineSteamId {
    # 由计算机名派生一个固定的 SteamID64（7656119xxxxxxxxxx）：同机稳定、不同机器不同。
    $s = ($env:COMPUTERNAME + '|steamlan').ToLowerInvariant()
    [uint64]$h = [uint64]2166136261
    foreach ($ch in $s.ToCharArray()) {
        $h = $h -bxor [uint64][int]$ch
        $h = [uint64](($h * [uint64]16777619) % [uint64]4294967296)
    }
    $x = [uint64]($h % [uint64]2147483648)
    if ($x -lt [uint64]16777216) { $x = $x + [uint64]16777216 }
    $id = [uint64]76561197960265728 + $x
    return $id.ToString()
}

function Invoke-Install {
    param([string]$Dir, [string]$NickName, [scriptblock]$OnStep = $null)

    function Step([string]$msg) { if ($OnStep) { & $OnStep $msg } }

    if (-not (Test-GameDir $Dir)) { throw ('不是有效的 Defilade 游戏目录（需要包含 Defilade.exe 和 Defilade.pck）：' + $Dir) }
    $Dir = (Resolve-Path -LiteralPath $Dir).Path
    if ($NickName) { $NickName = $NickName.Trim() }
    if (-not $NickName) { $NickName = $env:USERNAME }
    if (-not $NickName) { $NickName = 'Player' }
    $NickName = ($NickName -replace "[`r`n\t]", ' ').Trim()
    if (-not $NickName) { $NickName = 'Player' }

    $p = $script:PayloadRoot
    $need = @('steam_api64.dll', 'steam_api64_orig.dll', 'hid.dll', 'defilade_zh', 'steam_settings\steam_appid.txt', 'steam_settings\steam_interfaces.txt', 'SteamLAN_卸载.cmd', 'SteamLAN_uninstall.ps1')
    foreach ($n in $need) {
        if (-not (Test-Path -LiteralPath (Join-Path $p $n))) { throw ('安装包不完整，缺少 payload\' + $n) }
    }
    if (Get-Process -Name 'Defilade' -ErrorAction SilentlyContinue) { throw 'Defilade 正在运行，请先关闭游戏再安装。' }

    Step ('目标目录：' + $Dir)

    # 1) 备份原版 steam_api64.dll（Valve 原版 → steam_api64_valve_backup.dll，已存在不覆盖）
    $cur = Join-Path $Dir 'steam_api64.dll'
    $bak = Join-Path $Dir 'steam_api64_valve_backup.dll'
    $proxySrc = Join-Path $p 'steam_api64.dll'
    $proxySha = (Get-FileHash -LiteralPath $proxySrc -Algorithm SHA256).Hash
    if (-not (Test-Path -LiteralPath $bak)) {
        if (Test-Path -LiteralPath $cur) {
            $curSha = (Get-FileHash -LiteralPath $cur -Algorithm SHA256).Hash
            if ($curSha -ne $proxySha) {
                Copy-Item -LiteralPath $cur -Destination $bak -Force
                Step '已备份原版 steam_api64.dll → steam_api64_valve_backup.dll'
            } else {
                Step 'steam_api64.dll 已经是 SteamLAN 版本（无需备份）'
            }
        } else {
            Step '注意：目录里原本没有 steam_api64.dll（跳过备份）'
        }
    } else {
        Step '已有原版备份 steam_api64_valve_backup.dll（保留不动）'
    }

    # 2) 核心 dll
    Copy-Item -LiteralPath $proxySrc -Destination $cur -Force
    Step '已安装 steam_api64.dll（SteamLAN 代理）'
    Copy-Item -LiteralPath (Join-Path $p 'steam_api64_orig.dll') -Destination (Join-Path $Dir 'steam_api64_orig.dll') -Force
    Step '已安装 steam_api64_orig.dll（gbe_fork 局域网模拟）'

    # 3) steam_settings（昵称 / 机器固定 steamid / 中文）
    $ss = Join-Path $Dir 'steam_settings'
    if (-not (Test-Path -LiteralPath $ss)) { [void](New-Item -ItemType Directory -Path $ss -Force) }
    Copy-Item -LiteralPath (Join-Path $p 'steam_settings\steam_appid.txt') -Destination (Join-Path $ss 'steam_appid.txt') -Force
    Copy-Item -LiteralPath (Join-Path $p 'steam_settings\steam_interfaces.txt') -Destination (Join-Path $ss 'steam_interfaces.txt') -Force
    $sid = Get-MachineSteamId
    $ini = "[user::general]`r`naccount_name=" + $NickName + "`r`naccount_steamid=" + $sid + "`r`nlanguage=schinese`r`n"
    [System.IO.File]::WriteAllText((Join-Path $ss 'configs.user.ini'), $ini, (New-Object System.Text.UTF8Encoding($false)))
    Step ('已写入 steam_settings\configs.user.ini（昵称 ' + $NickName + '，SteamID ' + $sid + '）')

    # 4) Defilade_zh 中文化（hid.dll 加载器 + defilade_zh\ 资源）
    Copy-Item -LiteralPath (Join-Path $p 'hid.dll') -Destination (Join-Path $Dir 'hid.dll') -Force
    $zhDst = Join-Path $Dir 'defilade_zh'
    if (-not (Test-Path -LiteralPath $zhDst)) { [void](New-Item -ItemType Directory -Path $zhDst -Force) }
    Copy-Item -Path (Join-Path $p 'defilade_zh\*') -Destination $zhDst -Recurse -Force
    Step '已安装中文化补丁（hid.dll + defilade_zh\）'

    # 5) 卸载入口 + 安装记录
    Copy-Item -LiteralPath (Join-Path $p 'SteamLAN_卸载.cmd') -Destination (Join-Path $Dir 'SteamLAN_卸载.cmd') -Force
    Copy-Item -LiteralPath (Join-Path $p 'SteamLAN_uninstall.ps1') -Destination (Join-Path $Dir 'SteamLAN_uninstall.ps1') -Force
    Step '已安装卸载脚本 SteamLAN_卸载.cmd'
    $manifest = @(
        '[SteamLAN]',
        ('installed=' + (Get-Date).ToString('yyyy-MM-dd HH:mm:ss')),
        ('nick=' + $NickName),
        ('account_steamid=' + $sid),
        ('proxy_sha256=' + $proxySha),
        ('game_dir=' + $Dir)
    ) -join "`r`n"
    [System.IO.File]::WriteAllText((Join-Path $Dir 'SteamLAN_安装信息.txt'), $manifest + "`r`n", (New-Object System.Text.UTF8Encoding($false)))
    Step '安装完成'
}

# ---------------------------------------------------------------- GUI

function Show-InstallerGui {
    Add-Type -AssemblyName System.Windows.Forms
    Add-Type -AssemblyName System.Drawing
    [System.Windows.Forms.Application]::EnableVisualStyles()

    $script:gStep = 1
    $script:gBusy = $false

    $form = New-Object System.Windows.Forms.Form
    $form.Text = 'SteamLAN · Defilade 局域网联机安装器'
    $form.ClientSize = New-Object System.Drawing.Size(660, 530)
    $form.StartPosition = 'CenterScreen'
    $form.FormBorderStyle = 'FixedDialog'
    $form.MaximizeBox = $false
    $form.MinimizeBox = $true
    $form.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9.5)
    $form.BackColor = [System.Drawing.Color]::FromArgb(30, 30, 34)
    $form.ForeColor = [System.Drawing.Color]::FromArgb(235, 235, 235)

    $lblTitle = New-Object System.Windows.Forms.Label
    $lblTitle.Text = 'SteamLAN · Defilade 局域网联机'
    $lblTitle.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 15, [System.Drawing.FontStyle]::Bold)
    $lblTitle.Location = New-Object System.Drawing.Point(14, 10)
    $lblTitle.Size = New-Object System.Drawing.Size(630, 32)
    $form.Controls.Add($lblTitle)

    $lblSub = New-Object System.Windows.Forms.Label
    $lblSub.Text = '把 Steam 大厅联机改成局域网联机（内置 gbe_fork + SteamLAN 代理 + 简中补丁 Defilade_zh v0.5.2）'
    $lblSub.ForeColor = [System.Drawing.Color]::FromArgb(170, 170, 175)
    $lblSub.Location = New-Object System.Drawing.Point(16, 45)
    $lblSub.Size = New-Object System.Drawing.Size(630, 20)
    $form.Controls.Add($lblSub)

    $grp1 = New-Object System.Windows.Forms.GroupBox
    $grp1.Text = '① 游戏目录（Defilade 安装位置）'
    $grp1.Location = New-Object System.Drawing.Point(14, 74)
    $grp1.Size = New-Object System.Drawing.Size(632, 102)
    $grp1.ForeColor = [System.Drawing.Color]::FromArgb(220, 220, 225)
    $form.Controls.Add($grp1)

    $txtDir = New-Object System.Windows.Forms.TextBox
    $txtDir.Location = New-Object System.Drawing.Point(12, 26)
    $txtDir.Size = New-Object System.Drawing.Size(468, 24)
    $grp1.Controls.Add($txtDir)

    $btnBrowse = New-Object System.Windows.Forms.Button
    $btnBrowse.Text = '浏览…'
    $btnBrowse.Location = New-Object System.Drawing.Point(486, 25)
    $btnBrowse.Size = New-Object System.Drawing.Size(56, 26)
    $grp1.Controls.Add($btnBrowse)

    $btnScan = New-Object System.Windows.Forms.Button
    $btnScan.Text = '重新扫描'
    $btnScan.Location = New-Object System.Drawing.Point(548, 25)
    $btnScan.Size = New-Object System.Drawing.Size(72, 26)
    $grp1.Controls.Add($btnScan)

    $lblDetect = New-Object System.Windows.Forms.Label
    $lblDetect.Text = ''
    $lblDetect.Location = New-Object System.Drawing.Point(12, 58)
    $lblDetect.Size = New-Object System.Drawing.Size(612, 36)
    $lblDetect.ForeColor = [System.Drawing.Color]::FromArgb(160, 160, 165)
    $grp1.Controls.Add($lblDetect)

    $grp2 = New-Object System.Windows.Forms.GroupBox
    $grp2.Text = '② 你的昵称（其他玩家在房间里看到的名字）'
    $grp2.Location = New-Object System.Drawing.Point(14, 184)
    $grp2.Size = New-Object System.Drawing.Size(632, 72)
    $grp2.ForeColor = [System.Drawing.Color]::FromArgb(220, 220, 225)
    $form.Controls.Add($grp2)

    $txtNick = New-Object System.Windows.Forms.TextBox
    $txtNick.Location = New-Object System.Drawing.Point(12, 26)
    $txtNick.Size = New-Object System.Drawing.Size(240, 24)
    $grp2.Controls.Add($txtNick)

    $lblNickHint = New-Object System.Windows.Forms.Label
    $lblNickHint.Text = '默认取 Windows 用户名，可修改'
    $lblNickHint.Location = New-Object System.Drawing.Point(264, 29)
    $lblNickHint.Size = New-Object System.Drawing.Size(356, 20)
    $lblNickHint.ForeColor = [System.Drawing.Color]::FromArgb(160, 160, 165)
    $grp2.Controls.Add($lblNickHint)

    $txtLog = New-Object System.Windows.Forms.TextBox
    $txtLog.Location = New-Object System.Drawing.Point(14, 262)
    $txtLog.Size = New-Object System.Drawing.Size(632, 140)
    $txtLog.Multiline = $true
    $txtLog.ReadOnly = $true
    $txtLog.ScrollBars = 'Vertical'
    $txtLog.BackColor = [System.Drawing.Color]::FromArgb(22, 22, 26)
    $txtLog.ForeColor = [System.Drawing.Color]::FromArgb(215, 215, 220)
    $txtLog.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 9)
    $form.Controls.Add($txtLog)

    $lblStatus = New-Object System.Windows.Forms.Label
    $lblStatus.Text = ''
    $lblStatus.Location = New-Object System.Drawing.Point(14, 408)
    $lblStatus.Size = New-Object System.Drawing.Size(632, 22)
    $lblStatus.ForeColor = [System.Drawing.Color]::FromArgb(120, 210, 160)
    $form.Controls.Add($lblStatus)

    $btnNext = New-Object System.Windows.Forms.Button
    $btnNext.Text = '下一步 ›'
    $btnNext.Location = New-Object System.Drawing.Point(14, 438)
    $btnNext.Size = New-Object System.Drawing.Size(140, 34)
    $form.Controls.Add($btnNext)

    $btnUninstall = New-Object System.Windows.Forms.Button
    $btnUninstall.Text = '卸载（还原原版）'
    $btnUninstall.Location = New-Object System.Drawing.Point(164, 438)
    $btnUninstall.Size = New-Object System.Drawing.Size(160, 34)
    $form.Controls.Add($btnUninstall)

    $btnClose = New-Object System.Windows.Forms.Button
    $btnClose.Text = '退出'
    $btnClose.Location = New-Object System.Drawing.Point(536, 438)
    $btnClose.Size = New-Object System.Drawing.Size(110, 34)
    $form.Controls.Add($btnClose)

    $lblFoot = New-Object System.Windows.Forms.Label
    $lblFoot.Text = '装好后直接运行 Defilade.exe →「多人游戏」→ 创建房间。联机需在同一局域网（或 Radmin VPN / ZeroTier）；防火墙弹窗请点「允许」。'
    $lblFoot.Location = New-Object System.Drawing.Point(14, 478)
    $lblFoot.Size = New-Object System.Drawing.Size(632, 40)
    $lblFoot.Font = New-Object System.Drawing.Font('Microsoft YaHei UI', 8.5)
    $lblFoot.ForeColor = [System.Drawing.Color]::FromArgb(140, 140, 145)
    $form.Controls.Add($lblFoot)

    $script:txtDir = $txtDir
    $script:txtNick = $txtNick
    $script:txtLog = $txtLog
    $script:lblDetect = $lblDetect
    $script:lblStatus = $lblStatus
    $script:btnNext = $btnNext
    $script:btnUninstall = $btnUninstall
    $script:btnBrowse = $btnBrowse
    $script:btnScan = $btnScan
    $script:form = $form
    $script:UninstallScript = (Join-Path $PayloadDir 'uninstall.ps1')

    # ---- helpers bound to the controls ----
    $script:DoScan = {
        $found = @(Find-GameDirs)
        if ($found.Count -gt 0) {
            $script:txtDir.Text = $found[0].Path
            $script:lblDetect.Text = '已自动检测到游戏目录（来源：' + $found[0].Source + '）'
            if ($found.Count -gt 1) { $script:lblDetect.Text += "；还找到 " + ($found.Count - 1) + " 个其它候选，可点「浏览…」更换" }
            $script:lblDetect.ForeColor = [System.Drawing.Color]::FromArgb(120, 210, 160)
        } else {
            $script:lblDetect.Text = '没有自动找到 Defilade：请点「浏览…」选择游戏目录（里面应有 Defilade.exe 和 Defilade.pck），或手动填路径。'
            $script:lblDetect.ForeColor = [System.Drawing.Color]::FromArgb(240, 170, 90)
        }
    }

    $btnScan.Add_Click({
        if ($script:gBusy) { return }
        & $script:DoScan
    })

    $btnBrowse.Add_Click({
        if ($script:gBusy) { return }
        $dlg = New-Object System.Windows.Forms.FolderBrowserDialog
        $dlg.Description = '选择 Defilade 游戏目录（里面有 Defilade.exe 和 Defilade.pck）'
        $dlg.ShowNewFolderButton = $false
        $cur = $script:txtDir.Text.Trim()
        if ($cur -and (Test-Path -LiteralPath $cur)) { $dlg.SelectedPath = $cur }
        if ($dlg.ShowDialog() -eq [System.Windows.Forms.DialogResult]::OK) {
            $script:txtDir.Text = $dlg.SelectedPath
            $script:lblDetect.Text = '已手动选择：' + $dlg.SelectedPath
            $script:lblDetect.ForeColor = [System.Drawing.Color]::FromArgb(160, 200, 235)
        }
    })

    $btnClose.Add_Click({ $script:form.Close() })

    $btnUninstall.Add_Click({
        if ($script:gBusy) { return }
        $d = $script:txtDir.Text.Trim().Trim('"')
        if (-not (Test-GameDir $d)) {
            [void][System.Windows.Forms.MessageBox]::Show('请先在①里选对 Defilade 游戏目录。', 'SteamLAN', 'OK', 'Warning')
            return
        }
        $ans = [System.Windows.Forms.MessageBox]::Show(
            ("确定要卸载并还原原版吗？`r`n`r`n目录：" + $d + "`r`n`r`n会还原 steam_api64.dll，并删除 steam_api64_orig.dll、steam_settings\、hid.dll、defilade_zh\ 等 SteamLAN 新增文件。"),
            'SteamLAN 卸载', 'YesNo', 'Question')
        if ($ans -ne [System.Windows.Forms.DialogResult]::Yes) { return }
        try {
            $script:gBusy = $true
            $r = @(& $script:UninstallScript -GameDir $d -Quiet)
            $script:gBusy = $false
            $script:lblStatus.Text = '✓ 已卸载并还原原版。'
            $script:txtLog.AppendText(("卸载 " + $d + "`r`n"))
            foreach ($line in $r) { $script:txtLog.AppendText('• ' + $line + "`r`n") }
            [void][System.Windows.Forms.MessageBox]::Show(("卸载完成：`r`n`r`n" + ($r -join "`r`n")), 'SteamLAN 卸载', 'OK', 'Information')
        } catch {
            $script:gBusy = $false
            [void][System.Windows.Forms.MessageBox]::Show(('卸载失败：' + $_.Exception.Message), 'SteamLAN 卸载', 'OK', 'Error')
        }
    })

    $btnNext.Add_Click({
        if ($script:gBusy) { return }
        if ($script:gStep -eq 1) {
            $d = $script:txtDir.Text.Trim().Trim('"')
            if (-not (Test-GameDir $d)) {
                [void][System.Windows.Forms.MessageBox]::Show('请选择正确的 Defilade 游戏目录（里面要有 Defilade.exe 和 Defilade.pck）。', 'SteamLAN', 'OK', 'Warning')
                return
            }
            if (Get-Process -Name 'Defilade' -ErrorAction SilentlyContinue) {
                [void][System.Windows.Forms.MessageBox]::Show('Defilade 正在运行，请先关闭游戏再安装。', 'SteamLAN', 'OK', 'Warning')
                return
            }
            $d = (Resolve-Path -LiteralPath $d).Path
            $script:txtDir.Text = $d
            $nick = $script:txtNick.Text.Trim()
            if (-not $nick) { $nick = $env:USERNAME }
            if (-not $nick) { $nick = 'Player' }
            $script:txtLog.Text = ''
            $script:txtLog.AppendText('将安装到：' + $d + "`r`n")
            $script:txtLog.AppendText('昵称：' + $nick + "`r`n`r`n")
            $script:txtLog.AppendText('会做这些事：' + "`r`n")
            $script:txtLog.AppendText('  • 原版 steam_api64.dll 先备份为 steam_api64_valve_backup.dll' + "`r`n")
            $script:txtLog.AppendText('  • 写入 steam_api64.dll（SteamLAN 代理）+ steam_api64_orig.dll（gbe_fork）' + "`r`n")
            $script:txtLog.AppendText('  • 写入 steam_settings\（appid / interfaces / 昵称与机器 SteamID）' + "`r`n")
            $script:txtLog.AppendText('  • 写入 hid.dll + defilade_zh\（简体中文化 Defilade_zh v0.5.2）' + "`r`n")
            $script:txtLog.AppendText('  • 写入卸载入口 SteamLAN_卸载.cmd' + "`r`n`r`n")
            $script:txtLog.AppendText('确认无误后点下面的「安装」。' + "`r`n")
            $script:btnNext.Text = '安装'
            $script:lblStatus.Text = '已就绪：点「安装」开始写入文件。'
            $script:gStep = 2
            return
        }
        if ($script:gStep -eq 2) {
            $script:gBusy = $true
            $script:btnNext.Enabled = $false
            $script:btnUninstall.Enabled = $false
            $script:btnBrowse.Enabled = $false
            $script:btnScan.Enabled = $false
            $script:txtLog.AppendText("`r`n—— 开始安装 ——`r`n")
            $cb = {
                param($m)
                $script:txtLog.AppendText('• ' + $m + "`r`n")
                $script:lblStatus.Text = $m
                [System.Windows.Forms.Application]::DoEvents()
            }
            $ok = $false
            try {
                Invoke-Install -Dir $script:txtDir.Text -NickName $script:txtNick.Text -OnStep $cb
                $ok = $true
            } catch {
                $script:txtLog.AppendText('✗ ' + $_.Exception.Message + "`r`n")
                $script:lblStatus.Text = '安装失败：' + $_.Exception.Message
                [void][System.Windows.Forms.MessageBox]::Show(('安装失败：' + $_.Exception.Message), 'SteamLAN 安装', 'OK', 'Error')
            }
            $script:gBusy = $false
            $script:btnNext.Enabled = $true
            $script:btnUninstall.Enabled = $true
            $script:btnBrowse.Enabled = $true
            $script:btnScan.Enabled = $true
            if ($ok) {
                $script:gStep = 3
                $script:btnNext.Text = '完成'
                $script:lblStatus.Text = '✓ 安装完成！'
                [void][System.Windows.Forms.MessageBox]::Show(
                    ("安装完成！`r`n`r`n现在直接运行游戏目录里的 Defilade.exe 即可：`r`n  • 多人游戏 → 创建房间 / 进别人的房间 → 开战`r`n  • 同一局域网（或 Radmin VPN / ZeroTier）的其他玩家能在列表里看到房间`r`n`r`n要还原原版：运行游戏目录里的 SteamLAN_卸载.cmd，或点本窗口的「卸载」。"),
                    'SteamLAN 安装', 'OK', 'Information')
            }
            return
        }
        $script:form.Close()
    })

    # ---- initial state ----
    $txtNick.Text = $env:USERNAME
    & $script:DoScan

    [void]$form.ShowDialog()
    $form.Dispose()
}

# ---------------------------------------------------------------- main

$exitCode = 0
try {
    if ($ScanOnly) {
        $found = @(Find-GameDirs)
        if ($found.Count -eq 0) { Write-Host '[scan] no Defilade game directory found' }
        foreach ($f in $found) { Write-Host ('[scan] ' + $f.Path + '    <- ' + $f.Source) }
        exit 0
    }
    if ($Uninstall) {
        & (Join-Path $PayloadDir 'uninstall.ps1') -GameDir $GameDir
        $exitCode = $LASTEXITCODE
    } elseif ($Silent) {
        if (-not $GameDir) {
            if ($env:STEAMLAN_GAME_DIR) { $GameDir = $env:STEAMLAN_GAME_DIR }
            else {
                $found = @(Find-GameDirs)
                if ($found.Count -gt 0) { $GameDir = $found[0].Path }
            }
        }
        if ($GameDir -and -not $Nick) { $Nick = $env:USERNAME }
        $cb = { param($m) Write-Host ('[install] ' + $m) }
        Invoke-Install -Dir $GameDir -NickName $Nick -OnStep $cb
        Write-Host '[install] OK'
    } else {
        Show-InstallerGui
    }
} catch {
    if ($Silent) {
        Write-Host ('[install] ERROR: ' + $_.Exception.Message)
    } else {
        try {
            Add-Type -AssemblyName System.Windows.Forms
            [void][System.Windows.Forms.MessageBox]::Show(('安装器出错：' + $_.Exception.Message), 'SteamLAN', 'OK', 'Error')
        } catch { }
    }
    $exitCode = 1
} finally {
    if ($Cleanup -and $PayloadDir -and ((Split-Path -Leaf $PayloadDir) -like 'SteamLAN_*')) {
        for ($i = 0; $i -lt 3; $i++) {
            try { if (Test-Path -LiteralPath $PayloadDir) { Remove-Item -LiteralPath $PayloadDir -Recurse -Force -ErrorAction SilentlyContinue } } catch { }
            if (-not (Test-Path -LiteralPath $PayloadDir)) { break }
            Start-Sleep -Milliseconds 150
        }
    }
}
exit $exitCode
