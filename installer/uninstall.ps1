# SteamLAN for Defilade - 卸载 / 还原原版
#
# 用法（三种都行）：
#   双击游戏目录里的 SteamLAN_卸载.cmd
#   powershell -ExecutionPolicy Bypass -File uninstall.ps1 -GameDir "D:\...\Defilade"
#   powershell -ExecutionPolicy Bypass -File uninstall.ps1 -Gui
#
# 默认把脚本自己所在的目录当作游戏目录（复制进游戏目录后就是这样），
# 否则自动扫描 Steam 库。
[CmdletBinding()]
param(
    [string]$GameDir = '',
    [switch]$Gui,
    [switch]$Quiet
)

$ErrorActionPreference = 'Stop'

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

function Invoke-Uninstall {
    param([string]$Dir)

    if (-not (Test-GameDir $Dir)) { throw ('不是有效的 Defilade 游戏目录：' + $Dir) }
    $Dir = (Resolve-Path -LiteralPath $Dir).Path

    $p = Get-Process -Name 'Defilade' -ErrorAction SilentlyContinue
    if ($p) { throw 'Defilade 正在运行，请先关闭游戏再卸载。' }

    $done = New-Object System.Collections.ArrayList
    $cur = Join-Path $Dir 'steam_api64.dll'
    $bak = Join-Path $Dir 'steam_api64_valve_backup.dll'
    $info = Join-Path $Dir 'SteamLAN_安装信息.txt'

    if (Test-Path -LiteralPath $bak) {
        Copy-Item -LiteralPath $bak -Destination $cur -Force
        Remove-Item -LiteralPath $bak -Force
        [void]$done.Add('已还原原版 steam_api64.dll（来自 steam_api64_valve_backup.dll）')
    } elseif (Test-Path -LiteralPath $cur) {
        $isOurs = $false
        if (Test-Path -LiteralPath $info) {
            try {
                $t = Get-Content -LiteralPath $info -Raw -Encoding UTF8
                $m = [regex]::Match($t, '(?mi)^proxy_sha256=(.+)$')
                if ($m.Success) {
                    $h = (Get-FileHash -LiteralPath $cur -Algorithm SHA256).Hash
                    if ($h -ieq $m.Groups[1].Value.Trim()) { $isOurs = $true }
                }
            } catch { }
        }
        if ($isOurs) {
            Remove-Item -LiteralPath $cur -Force
            [void]$done.Add('未找到原版备份，已删除 SteamLAN 版 steam_api64.dll（请在 Steam 里「验证游戏文件完整性」还原原版）')
        } else {
            [void]$done.Add('未找到原版备份，steam_api64.dll 不是 SteamLAN 装的，保持不动。')
        }
    }

    foreach ($f in @('steam_api64_orig.dll', 'hid.dll', 'SteamLAN_安装信息.txt', 'SteamLAN_卸载.cmd', 'SteamLAN_uninstall.ps1')) {
        $fp = Join-Path $Dir $f
        if (Test-Path -LiteralPath $fp -PathType Leaf) {
            Remove-Item -LiteralPath $fp -Force
            [void]$done.Add('已删除 ' + $f)
        }
    }
    foreach ($d in @('steam_settings', 'defilade_zh')) {
        $dp = Join-Path $Dir $d
        if (Test-Path -LiteralPath $dp -PathType Container) {
            Remove-Item -LiteralPath $dp -Recurse -Force
            [void]$done.Add('已删除 ' + $d + '\')
        }
    }
    return $done.ToArray()
}

# ---------------- main ----------------
if (-not $GameDir) {
    if (Test-GameDir $PSScriptRoot) { $GameDir = $PSScriptRoot }
}
if (-not $GameDir) {
    $found = @(Find-GameDirs)
    if ($found.Count -gt 0) { $GameDir = $found[0].Path }
}

if ($Gui) {
    Add-Type -AssemblyName System.Windows.Forms
    try {
        if (-not (Test-GameDir $GameDir)) { throw '没有找到有效的 Defilade 游戏目录，无法卸载。' }
        $r = @(Invoke-Uninstall -Dir $GameDir)
        [void][System.Windows.Forms.MessageBox]::Show(
            ("卸载完成，已还原原版：`r`n`r`n" + ($r -join "`r`n") + "`r`n`r`n目录：" + $GameDir),
            'SteamLAN 卸载', 'OK', 'Information')
    } catch {
        [void][System.Windows.Forms.MessageBox]::Show(('卸载失败：' + $_.Exception.Message), 'SteamLAN 卸载', 'OK', 'Error')
        exit 1
    }
    exit 0
}

try {
    $r = @(Invoke-Uninstall -Dir $GameDir)
    foreach ($s in $r) { Write-Output ('[uninstall] ' + $s) }
    Write-Output '[uninstall] OK'
    exit 0
} catch {
    Write-Output ('[uninstall] ERROR: ' + $_.Exception.Message)
    exit 1
}
