#!/usr/bin/env python3
"""Build the SteamLAN component asset zips (uploaded to a GitHub Release).

Outputs (default dist/):
  steam-base-v1.zip                 -> generic base component "lan" (game-agnostic: proxy + gbe_fork +
                                       steam_settings/steam_interfaces.txt + manifest; appid/nick/steamid
                                       are generated from templates via ${APPID}/${NICK}/${STEAMID})
  eos-base-v1.zip                   -> generic EOS base component "eos" (EOS-Reimagined fork DLL +
                                       eosr-version.txt; target_dir applied by the preset/UI; v1.9)
  defilade-lan-v1.zip               -> component "lan"        (SteamLAN proxy + gbe_fork + steam_settings bits)
  defilade-zh-v0.5.2.zip            -> component "zh"         (Defilade_zh: hid.dll + defilade_zh/...)
  defilade-defiladese-v1.3.2.zip    -> component "defiladese" (DefiladeSE: libsentry dll + mods/DefiladeSE + example mod)
  defilade-cheatmenu-v1.2.5.zip     -> component "cheatmenu"  (Defilade Cheat & Sandbox Menu: mods/defilade_cheat_menu)
  defilade-lowtide-v0.60.0.zip      -> component "lowtide"    (Low Tide: mods/zombie_mode/...)
  defilade-mayodefense-v0.16.5.zip  -> component "mayodefense"(Mayo Defense Pack: mods/hesco_guard_tower/...)
  defilade-megacity-v1.8.0.zip      -> component "megacity"   (Urban warfare: mods/mega_city_generator/...)
  defilade-smoothcam-v1.3.3.zip     -> component "smoothcam"  (Smooth Camera Rotation: mods/smooth_camera_rotation/...)
  scamwithfriends-b1-v1.zip         -> component "b1"        (Scam With Your Friends: patched Assembly-CSharp.dll, B1 gate bypass)
  scamwithfriends-byok-v1.zip       -> component "byok"      (Scam With Your Friends: patched ScriptsAssDef.dll enabling OpenRouter BYOK + local dialogue schema)
  components-info.json              -> {file, size, sha256} for each built zip

Each zip contains a `manifest.json` (schema documented in docs/manager.md):

  {
    "schema": 1, "id": "lan", "name": "...", "version": "1", "game": "defilade",
    "files":    [ {"from": "<zip path>", "to": "<game dir relative path>"} ],
    "generate": [ {"to": "steam_settings/configs.user.ini",
                   "template": "[user::general]\naccount_name=${NICK}\n..." } ],
    "backup":   [ {"file": "steam_api64.dll", "to": "steam_api64_valve_backup.dll"} ],
    "uninstall": { "restore": [ {"from": "steam_api64_valve_backup.dll", "to": "steam_api64.dll"} ],
                   "remove":  [ "steam_api64_orig.dll", "steam_settings", ... ] },
    "installed_if": [ "steam_api64_orig.dll", "steam_settings/steam_appid.txt" ]
  }

With --update-presets the script also fills size/sha256/url of the matching
components in presets/defilade.json (release tag: --release-tag, default
"components-v1" -> https://github.com/fdvecbtwdh/SteamLAN/releases/download/<tag>/<file>).

Usage:
    python manager/build_components.py --update-presets
    python manager/build_components.py --proxy-dll X --gbe-dll Y --zh-zip Z --out-dir dist
"""
import argparse
import hashlib
import json
import os
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)

DEFAULT_PROXY = os.path.join(REPO, 'src', 'proxy', 'gen', 'steam_api64.dll')
DEFAULT_GBE = r'D:\SteamLANTest\gbefork_raw\release\regular\x64\steam_api64.dll'
DEFAULT_ZH_ZIP = r'D:\SteamLANTest\dl\Defilade_zh-win64-v0.5.2.zip'
NEXUS_DL_DIR = r'D:\SteamLANTest\dl\nexus'
DEFAULT_SE_ZIP = os.path.join(NEXUS_DL_DIR, 'mods_003_defiladese_latest.zip')
DEFAULT_CHEAT_ZIP = os.path.join(NEXUS_DL_DIR, 'mods_001_cheatmenu_latest.zip')
DEFAULT_LOWTIDE_ZIP = os.path.join(NEXUS_DL_DIR, 'mods_338_low_tide.zip')
DEFAULT_MAYO_ZIP = os.path.join(NEXUS_DL_DIR, 'mods_216_mayo_defense_pack.zip')
DEFAULT_MEGACITY_ZIP = os.path.join(NEXUS_DL_DIR, 'mods_167_urban_warfare.zip')
DEFAULT_SMOOTHCAM_ZIP = os.path.join(NEXUS_DL_DIR, 'mods_119_smooth_camera_rotation.zip')
DEFAULT_SCAM_B1_DLL = r'D:\SteamLANTest\scam_b1\Assembly-CSharp.patched.dll'
DEFAULT_SCAM_BYOK_DLL = r'D:\SteamLANTest\scam_byok\ScriptsAssDef.patched.dll'
DEFAULT_SCAM_BYOK_SCHEMA = r'D:\SteamLANTest\scam_byok\system-prompt.schema.json'
# versions synced from the upstream mod.json / README (also written into the
# manifests and --update-presets version fields)
VERSION_DEFILADESE = '1.3.2'
VERSION_CHEATMENU = '1.2.5'
VERSION_LOWTIDE = '0.60.0'
VERSION_MAYODEFENSE = '0.16.5'
VERSION_MEGACITY = '1.8.0'
VERSION_SMOOTHCAM = '1.3.3'
VERSIONS = {
    'defiladese': VERSION_DEFILADESE,
    'cheatmenu': VERSION_CHEATMENU,
    'lowtide': VERSION_LOWTIDE,
    'mayodefense': VERSION_MAYODEFENSE,
    'megacity': VERSION_MEGACITY,
    'smoothcam': VERSION_SMOOTHCAM,
}
DEFAULT_APPID = os.path.join(REPO, 'installer', 'assets', 'steam_settings', 'steam_appid.txt')
DEFAULT_IFACES = os.path.join(REPO, 'installer', 'assets', 'steam_settings', 'steam_interfaces.txt')
DEFAULT_UNINST_CMD = os.path.join(REPO, 'installer', 'SteamLAN_卸载.cmd')
DEFAULT_UNINST_PS1 = os.path.join(REPO, 'installer', 'uninstall.ps1')
DEFAULT_OUT_DIR = os.path.join(REPO, 'dist')
DEFAULT_PRESET = os.path.join(REPO, 'presets', 'defilade.json')
GITHUB_RELEASE = 'https://github.com/fdvecbtwdh/SteamLAN/releases/download'


def need(path, what):
    if not os.path.isfile(path):
        sys.exit('missing %s: %s' % (what, path))
    if os.path.getsize(path) == 0:
        sys.exit('empty %s: %s' % (what, path))


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()


def write_zip(out_path, entries):
    """entries: list of (arcname, bytes)"""
    with zipfile.ZipFile(out_path, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for name, data in entries:
            zi = zipfile.ZipInfo(name, date_time=(2026, 12, 28, 0, 0, 0))
            zi.compress_type = zipfile.ZIP_DEFLATED
            zi.external_attr = 0o644 << 16
            z.writestr(zi, data)
    return os.path.getsize(out_path), sha256_file(out_path)


def manifest_bytes(d):
    return (json.dumps(d, ensure_ascii=False, indent=2) + '\n').encode('utf-8')


def build_zh(zh_zip, out_dir):
    with zipfile.ZipFile(zh_zip) as z:
        names = z.namelist()
        want = [n for n in names if n.lower() == 'hid.dll' or n.lower().startswith('defilade_zh/')]
        if not any(n.lower() == 'hid.dll' for n in want):
            sys.exit('Defilade_zh zip has no hid.dll')
        files = []
        payload = []
        for n in want:
            if n.endswith('/'):
                continue
            rel = n.replace('\\', '/')
            files.append({'from': rel, 'to': rel})
            payload.append((rel, z.read(n)))
    manifest = {
        'schema': 1,
        'id': 'zh',
        'name': '完整汉化 + 字体加粗（Defilade_zh v0.5.2）',
        'version': '0.5.2',
        'game': 'defilade',
        'files': files,
        'uninstall': {'restore': [], 'remove': ['hid.dll', 'defilade_zh']},
        'installed_if': ['hid.dll', 'defilade_zh/VERSION'],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'defilade-zh-v0.5.2.zip')
    size, sha = write_zip(out, entries)
    print('[zh] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_base(proxy_dll, gbe_dll, ifaces, out_dir):
    """Game-agnostic Steam base component (v1.8): drop into any Steam game dir
    to get offline identity (gbe_fork) + LAN lobby/P2P, with appid/nick/steamid
    and the optional DLC list generated from the preset via manifest templates
    (${APPID} / ${NICK} / ${STEAMID} / ${DLC} / ${DLC_UNLOCK_ALL})."""
    need(proxy_dll, 'proxy dll (run src/proxy/build.cmd first)')
    need(gbe_dll, 'gbe_fork dll')
    need(ifaces, 'steam_interfaces.txt')
    payload = [
        ('steam_api64.dll', open(proxy_dll, 'rb').read()),
        ('steam_api64_orig.dll', open(gbe_dll, 'rb').read()),
        ('steam_settings/steam_interfaces.txt', open(ifaces, 'rb').read()),
    ]
    manifest = {
        'schema': 1,
        'id': 'lan',
        'name': 'Steam 离线身份 + 局域网联机基座（SteamLAN）',
        'version': '1',
        'game': '*',
        'files': [{'from': n, 'to': n} for n, _ in payload],
        'generate': [
            {
                'to': 'steam_settings/steam_appid.txt',
                'template': '${APPID}',
            },
            {
                'to': 'steam_settings/configs.user.ini',
                'template': '[user::general]\r\naccount_name=${NICK}\r\naccount_steamid=${STEAMID}\r\nlanguage=schinese\r\n',
            },
            {
                # gbe_fork DLC ownership list (release-2026_09_27: configs.app.ini
                # [app::dlcs], NOT a DLC.txt): unlock_all=1 keeps gbe's default
                # (all DLC reported owned); a preset `dlc` list makes the manager
                # fill ${DLC} with "id=Name" lines and ${DLC_UNLOCK_ALL}=0.
                'to': 'steam_settings/configs.app.ini',
                'template': '[app::dlcs]\r\nunlock_all=${DLC_UNLOCK_ALL}\r\n${DLC}\r\n',
            },
        ],
        'backup': [{'file': 'steam_api64.dll', 'to': 'steam_api64_valve_backup.dll'}],
        'uninstall': {
            'restore': [{'from': 'steam_api64_valve_backup.dll', 'to': 'steam_api64.dll'}],
            'remove': ['steam_api64_orig.dll', 'steam_settings'],
        },
        'installed_if': ['steam_api64_orig.dll', 'steam_settings/steam_appid.txt'],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'steam-base-v1.zip')
    size, sha = write_zip(out, entries)
    print('[base] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_eos_base(eos_src_zip, out_dir):
    """Game-agnostic EOS base component (v1.9): EOS-Reimagined fork DLL + eosr-version.txt
    + manifest with backup/restore; the caller supplies target_dir (directory that
    holds the game's EOSSDK-Win64-Shipping.dll)."""
    need(eos_src_zip, 'bigwalk-eos-v1.zip (source of the EOS-Reimagined fork DLL)')
    dll = ver = None
    with zipfile.ZipFile(eos_src_zip) as z:
        for n in z.namelist():
            low = n.lower()
            if low.endswith('eossdk-win64-shipping.dll'):
                dll = z.read(n)
            elif low.endswith('eosr-version.txt'):
                ver = z.read(n)
    if not dll:
        sys.exit('eos source zip has no EOSSDK-Win64-Shipping.dll')
    if not ver:
        ver = b'SteamLAN EOS base (EOS-Reimagined fork)\n'
    payload = [
        ('EOSSDK-Win64-Shipping.dll', dll),
        ('eosr-version.txt', ver),
    ]
    manifest = {
        'schema': 1,
        'id': 'eos',
        'name': 'EOS \u5c40\u57df\u7f51\u8054\u673a\u57fa\u5ea7\uff08EOS-Reimagined \u5206\u53c9\uff09',
        'version': '1',
        'game': '*',
        'files': [{'from': n, 'to': n} for n, _ in payload],
        'backup': [{'file': 'EOSSDK-Win64-Shipping.dll', 'to': 'EOSSDK-Win64-Shipping_valve_backup.dll'}],
        'uninstall': {
            'restore': [{'from': 'EOSSDK-Win64-Shipping_valve_backup.dll', 'to': 'EOSSDK-Win64-Shipping.dll'}],
            'remove': ['eosr-version.txt'],
        },
        'installed_if': ['eosr-version.txt'],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'eos-base-v1.zip')
    size, sha = write_zip(out, entries)
    print('[eosbase] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_scam_b1(dll_path, out_dir):
    """Scam With Your Friends (AppID 4954910) component "b1": patched
    Assembly-CSharp.dll (B1 client gate bypass: CanStartGame=true,
    ShowPiracyMarkers=false, BackendAuthStatus=SignedIn, ShouldShowPiracyWarning=false).
    back up the original DLL -> Assembly-CSharp_orig.dll (restored on uninstall)."""
    need(dll_path, 'patched Assembly-CSharp.dll (B1, see docs/scamwithfriends-kolkataapi.md)')
    payload = [('Assembly-CSharp.dll', open(dll_path, 'rb').read())]
    manifest = {
        'schema': 1,
        'id': 'b1',
        'name': '\u884c\u4e3a\u6821\u9a8c\u7ed5\u8fc7\u8865\u4e01 B1\uff08Scam With Your Friends\uff09',
        'version': '1',
        'game': 'scamwithfriends',
        'files': [{'from': 'Assembly-CSharp.dll', 'to': 'Assembly-CSharp.dll'}],
        'backup': [{'file': 'Assembly-CSharp.dll', 'to': 'Assembly-CSharp_orig.dll'}],
        'uninstall': {
            'restore': [{'from': 'Assembly-CSharp_orig.dll', 'to': 'Assembly-CSharp.dll'}],
            'remove': [],
        },
        'installed_if': ['Assembly-CSharp_orig.dll'],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'scamwithfriends-b1-v1.zip')
    size, sha = write_zip(out, entries)
    print('[b1] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_scam_byok(dll_path, schema_path, out_dir):
    """Scam With Your Friends (AppID 4954910) component "byok": enable the
    game's built-in OpenRouter BYOK path by patching one method in
    ScriptsAssDef.dll (HostAiSettings.get_OpenRouterByokEnabled:
    ldc.i4.0; ret -> ldc.i4.1; ret), plus the local dialogue JSON schema file
    that this build is missing (core-prompts/system-prompt.schema.json, copied
    from official-system-prompt.schema.json) so direct-path dialogue gets
    response_format. Root-level manifest (no target_dir): every path is the
    full game-dir relative path. Backs up the original ScriptsAssDef.dll ->
    ScriptsAssDef_orig.dll (restored on uninstall)."""
    need(dll_path, 'patched ScriptsAssDef.dll (BYOK, see docs/scamwithfriends-ai-service.md)')
    need(schema_path, 'dialogue response schema (system-prompt.schema.json)')
    managed_to = 'Scam With Your Friends_Data/Managed/ScriptsAssDef.dll'
    managed_bak = 'Scam With Your Friends_Data/Managed/ScriptsAssDef_orig.dll'
    schema_to = 'Scam With Your Friends_Data/StreamingAssets/kolkata-json/core-prompts/system-prompt.schema.json'
    schema_bak = schema_to + '.orig'
    payload = [
        (managed_to, open(dll_path, 'rb').read()),
        (schema_to, open(schema_path, 'rb').read()),
    ]
    manifest = {
        'schema': 1,
        'id': 'byok',
        'name': 'OpenRouter BYOK 开关（Scam With Your Friends）',
        'version': '1',
        'game': 'scamwithfriends',
        'files': [{'from': n, 'to': n} for n, _ in payload],
        'backup': [
            {'file': managed_to, 'to': managed_bak},
            {'file': schema_to, 'to': schema_bak},
        ],
        'uninstall': {
            'restore': [
                {'from': managed_bak, 'to': managed_to},
                {'from': schema_bak, 'to': schema_to},
            ],
            'remove': [],
        },
        'installed_if': [managed_bak],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'scamwithfriends-byok-v1.zip')
    size, sha = write_zip(out, entries)
    print('[byok] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_lan(proxy_dll, gbe_dll, appid, ifaces, uninst_cmd, uninst_ps1, out_dir):
    need(proxy_dll, 'proxy dll (run src/proxy/build.cmd first)')
    need(gbe_dll, 'gbe_fork dll')
    need(appid, 'steam_appid.txt')
    need(ifaces, 'steam_interfaces.txt')
    need(uninst_cmd, 'SteamLAN_卸载.cmd')
    need(uninst_ps1, 'uninstall.ps1')
    with open(uninst_ps1, 'rb') as f:
        ps1 = f.read()
    if not ps1.startswith(b'\xef\xbb\xbf'):
        ps1 = b'\xef\xbb\xbf' + ps1  # UTF-8 BOM for Windows PowerShell 5.1
    payload = [
        ('steam_api64.dll', open(proxy_dll, 'rb').read()),
        ('steam_api64_orig.dll', open(gbe_dll, 'rb').read()),
        ('steam_settings/steam_appid.txt', open(appid, 'rb').read()),
        ('steam_settings/steam_interfaces.txt', open(ifaces, 'rb').read()),
        ('SteamLAN_卸载.cmd', open(uninst_cmd, 'rb').read()),
        ('SteamLAN_uninstall.ps1', ps1),
    ]
    manifest = {
        'schema': 1,
        'id': 'lan',
        'name': '联机补丁（SteamLAN）',
        'version': '1',
        'game': 'defilade',
        'files': [{'from': n, 'to': n} for n, _ in payload],
        'generate': [
            {
                'to': 'steam_settings/configs.user.ini',
                'template': '[user::general]\r\naccount_name=${NICK}\r\naccount_steamid=${STEAMID}\r\nlanguage=schinese\r\n',
            }
        ],
        'backup': [{'file': 'steam_api64.dll', 'to': 'steam_api64_valve_backup.dll'}],
        'uninstall': {
            'restore': [{'from': 'steam_api64_valve_backup.dll', 'to': 'steam_api64.dll'}],
            'remove': ['steam_api64_orig.dll', 'steam_settings', 'SteamLAN_卸载.cmd', 'SteamLAN_uninstall.ps1'],
        },
        'installed_if': ['steam_api64_orig.dll', 'steam_settings/steam_appid.txt'],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'defilade-lan-v1.zip')
    size, sha = write_zip(out, entries)
    print('[lan] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_defiladese(se_zip, out_dir):
    need(se_zip, 'DefiladeSE zip')
    payload = []
    with zipfile.ZipFile(se_zip) as z:
        for n in z.namelist():
            if n.endswith('/') or n.lower() == 'manifest.json':
                continue
            rel = n.replace('\\', '/')
            payload.append((rel, z.read(n)))
    if not any(n == 'libsentry.windows.release.x86_64.dll' for n, _ in payload):
        sys.exit('DefiladeSE zip has no libsentry.windows.release.x86_64.dll')
    if not any(n == 'mods/DefiladeSE/core/DefiladeSE.gd' for n, _ in payload):
        sys.exit('DefiladeSE zip has no mods/DefiladeSE/core/DefiladeSE.gd')
    manifest = {
        'schema': 1,
        'id': 'defiladese',
        'name': 'DefiladeSE — Script Extender（F9 Mod 菜单 / Mod 加载器）',
        'version': VERSION_DEFILADESE,
        'game': 'defilade',
        'requires': [],
        'files': [{'from': n, 'to': n} for n, _ in payload],
        'backup': [{'file': 'libsentry.windows.release.x86_64.dll', 'to': 'libsentry_orig.dll'}],
        'uninstall': {
            'restore': [{'from': 'libsentry_orig.dll', 'to': 'libsentry.windows.release.x86_64.dll'}],
            'remove': ['mods/DefiladeSE', 'mods/example_tactical_tweaks',
                       'docs/MODDER_SDK_GUIDE.md', 'README.md', 'LICENSE'],
        },
        'installed_if': ['libsentry_orig.dll', 'mods/DefiladeSE/core/DefiladeSE.gd'],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'defilade-defiladese-v%s.zip' % VERSION_DEFILADESE)
    size, sha = write_zip(out, entries)
    print('[defiladese] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_cheatmenu(cheat_zip, out_dir):
    need(cheat_zip, 'cheatmenu zip')
    payload = []
    with zipfile.ZipFile(cheat_zip) as z:
        for n in z.namelist():
            if n.endswith('/') or n.lower() == 'manifest.json':
                continue
            rel = n.replace('\\', '/')
            # the upstream zip has README.md at its root; keep it inside the mod folder
            if rel.lower() == 'readme.md':
                rel = 'mods/defilade_cheat_menu/README.md'
            payload.append((rel, z.read(n)))
    for must in ['mods/defilade_cheat_menu/main.gd', 'mods/defilade_cheat_menu/mod.json',
                 'mods/defilade_cheat_menu/i18n.gd']:
        if not any(n == must for n, _ in payload):
            sys.exit('cheatmenu zip has no %s' % must)
    manifest = {
        'schema': 1,
        'id': 'cheatmenu',
        'name': 'Defilade Cheat & Sandbox Menu（F10 作弊 / 沙盒面板）',
        'version': VERSION_CHEATMENU,
        'game': 'defilade',
        'requires': ['defiladese'],
        'files': [{'from': n, 'to': n} for n, _ in payload],
        'uninstall': {'restore': [], 'remove': ['mods/defilade_cheat_menu']},
        'installed_if': ['mods/defilade_cheat_menu/main.gd', 'mods/defilade_cheat_menu/mod.json'],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, 'defilade-cheatmenu-v%s.zip' % VERSION_CHEATMENU)
    size, sha = write_zip(out, entries)
    print('[cheatmenu] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_simple_mod(zip_path, out_dir, out_name, cid, name, version, requires,
                     remove, installed_if, check_files, map_rel=None):
    """Build a mod component zip from an upstream/Nexus zip: every file is a
    payload file at its final game-relative path (map_rel can rewrite paths,
    e.g. Mayo's hesco_guard_tower/ root -> mods/hesco_guard_tower/)."""
    need(zip_path, '%s zip' % cid)
    payload = []
    with zipfile.ZipFile(zip_path) as z:
        for n in z.namelist():
            if n.endswith('/') or n.lower() == 'manifest.json':
                continue
            rel = n.replace('\\', '/')
            if map_rel is not None:
                rel = map_rel(rel)
            payload.append((rel, z.read(n)))
    for must in check_files:
        if not any(n == must for n, _ in payload):
            sys.exit('%s zip has no %s' % (cid, must))
    manifest = {
        'schema': 1,
        'id': cid,
        'name': name,
        'version': version,
        'game': 'defilade',
        'requires': list(requires),
        'files': [{'from': n, 'to': n} for n, _ in payload],
        'uninstall': {'restore': [], 'remove': list(remove)},
        'installed_if': list(installed_if),
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload
    out = os.path.join(out_dir, out_name)
    size, sha = write_zip(out, entries)
    print('[%s] %s  %d bytes  sha256=%s  (%d files)' % (cid, out, size, sha, len(payload)))
    return out, size, sha


def build_lowtide(zip_path, out_dir):
    return build_simple_mod(
        zip_path, out_dir, 'defilade-lowtide-v%s.zip' % VERSION_LOWTIDE,
        'lowtide', 'Low Tide — Zombie Evacuation Mode（退潮：殭屍模式）', VERSION_LOWTIDE,
        ['defiladese'], ['mods/zombie_mode'], ['mods/zombie_mode/mod.json'],
        ['mods/zombie_mode/mod.json', 'mods/zombie_mode/boot.gd', 'mods/zombie_mode/main.gd'])


def _mayo_map(rel):
    # upstream Nexus zip root is hesco_guard_tower/... (no mods/ prefix);
    # the installed layout must be mods/hesco_guard_tower/...
    if rel.startswith('hesco_guard_tower/'):
        return 'mods/' + rel
    return rel


def build_mayodefense(zip_path, out_dir):
    return build_simple_mod(
        zip_path, out_dir, 'defilade-mayodefense-v%s.zip' % VERSION_MAYODEFENSE,
        'mayodefense', 'Mayo Defense Pack — HESCO, TOW, HMG & AA Defences', VERSION_MAYODEFENSE,
        ['defiladese'], ['mods/hesco_guard_tower'], ['mods/hesco_guard_tower/mod.json'],
        ['mods/hesco_guard_tower/mod.json', 'mods/hesco_guard_tower/main.gd'], map_rel=_mayo_map)


def build_megacity(zip_path, out_dir):
    return build_simple_mod(
        zip_path, out_dir, 'defilade-megacity-v%s.zip' % VERSION_MEGACITY,
        'megacity', 'Urban Warfare — Mega City Generator', VERSION_MEGACITY,
        ['defiladese'], ['mods/mega_city_generator'], ['mods/mega_city_generator/mod.json'],
        ['mods/mega_city_generator/mod.json', 'mods/mega_city_generator/main.gd'])


def build_smoothcam(zip_path, out_dir):
    return build_simple_mod(
        zip_path, out_dir, 'defilade-smoothcam-v%s.zip' % VERSION_SMOOTHCAM,
        'smoothcam', 'Smooth Camera Rotation（平滑相机旋转）', VERSION_SMOOTHCAM,
        ['defiladese'], ['mods/smooth_camera_rotation'], ['mods/smooth_camera_rotation/mod.json'],
        ['mods/smooth_camera_rotation/mod.json', 'mods/smooth_camera_rotation/main.gd'])


def update_presets(preset_path, built, release_tag, release_base):
    with open(preset_path, 'r', encoding='utf-8') as f:
        p = json.load(f)
    changed = False
    for c in p.get('components', []):
        if c['id'] in built:
            fn, size, sha = built[c['id']]
            c['size'] = size
            c['sha256'] = sha
            c['url'] = '%s/%s/%s' % (release_base.rstrip('/'), release_tag, fn)
            if c['id'] in VERSIONS:
                c['version'] = VERSIONS[c['id']]
            changed = True
    if changed:
        with open(preset_path, 'w', encoding='utf-8') as f:
            json.dump(p, f, ensure_ascii=False, indent=2)
            f.write('\n')
        print('[presets] updated %s' % preset_path)


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--proxy-dll', default=DEFAULT_PROXY)
    ap.add_argument('--gbe-dll', default=os.environ.get('GBE_DLL', DEFAULT_GBE))
    ap.add_argument('--zh-zip', default=os.environ.get('ZH_ZIP', DEFAULT_ZH_ZIP))
    ap.add_argument('--se-zip', default=os.environ.get('SE_ZIP', DEFAULT_SE_ZIP))
    ap.add_argument('--cheat-zip', default=os.environ.get('CHEAT_ZIP', DEFAULT_CHEAT_ZIP))
    ap.add_argument('--lowtide-zip', default=os.environ.get('LOWTIDE_ZIP', DEFAULT_LOWTIDE_ZIP))
    ap.add_argument('--mayo-zip', default=os.environ.get('MAYO_ZIP', DEFAULT_MAYO_ZIP))
    ap.add_argument('--megacity-zip', default=os.environ.get('MEGACITY_ZIP', DEFAULT_MEGACITY_ZIP))
    ap.add_argument('--smoothcam-zip', default=os.environ.get('SMOOTHCAM_ZIP', DEFAULT_SMOOTHCAM_ZIP))
    ap.add_argument('--eos-zip', default=os.environ.get('EOS_ZIP', r'D:\SteamLANTest\dl\bigwalk-eos-v1.zip'))
    ap.add_argument('--scam-b1-dll', default=os.environ.get('SCAM_B1_DLL', DEFAULT_SCAM_B1_DLL))
    ap.add_argument('--scam-byok-dll', default=os.environ.get('SCAM_BYOK_DLL', DEFAULT_SCAM_BYOK_DLL))
    ap.add_argument('--scam-byok-schema', default=os.environ.get('SCAM_BYOK_SCHEMA', DEFAULT_SCAM_BYOK_SCHEMA))
    ap.add_argument('--only', default='', help='comma list of ids to build (base,eosbase,lan,zh,defiladese,cheatmenu,lowtide,mayodefense,megacity,smoothcam,b1,byok); default all')
    ap.add_argument('--appid', default=DEFAULT_APPID)
    ap.add_argument('--interfaces', default=DEFAULT_IFACES)
    ap.add_argument('--uninst-cmd', default=DEFAULT_UNINST_CMD)
    ap.add_argument('--uninst-ps1', default=DEFAULT_UNINST_PS1)
    ap.add_argument('--out-dir', default=DEFAULT_OUT_DIR)
    ap.add_argument('--release-tag', default='components-v1')
    ap.add_argument('--release-base', default=os.environ.get('RELEASE_BASE', GITHUB_RELEASE))
    ap.add_argument('--preset', default=DEFAULT_PRESET)
    ap.add_argument('--update-presets', action='store_true')
    args = ap.parse_args()

    os.makedirs(args.out_dir, exist_ok=True)
    only = [x.strip() for x in args.only.split(',') if x.strip()]
    def want(cid):
        return not only or cid in only
    built = {}
    if want('base'):
        fn, size, sha = build_base(args.proxy_dll, args.gbe_dll, args.interfaces, args.out_dir)
        built['base'] = (os.path.basename(fn), size, sha)
    if want('eosbase'):
        fn, size, sha = build_eos_base(args.eos_zip, args.out_dir)
        built['eosbase'] = (os.path.basename(fn), size, sha)
    if want('lan'):
        fn, size, sha = build_lan(args.proxy_dll, args.gbe_dll, args.appid, args.interfaces,
                                  args.uninst_cmd, args.uninst_ps1, args.out_dir)
        built['lan'] = (os.path.basename(fn), size, sha)
    if want('zh'):
        fn, size, sha = build_zh(args.zh_zip, args.out_dir)
        built['zh'] = (os.path.basename(fn), size, sha)
    if want('defiladese'):
        fn, size, sha = build_defiladese(args.se_zip, args.out_dir)
        built['defiladese'] = (os.path.basename(fn), size, sha)
    if want('cheatmenu'):
        fn, size, sha = build_cheatmenu(args.cheat_zip, args.out_dir)
        built['cheatmenu'] = (os.path.basename(fn), size, sha)
    if want('lowtide'):
        fn, size, sha = build_lowtide(args.lowtide_zip, args.out_dir)
        built['lowtide'] = (os.path.basename(fn), size, sha)
    if want('mayodefense'):
        fn, size, sha = build_mayodefense(args.mayo_zip, args.out_dir)
        built['mayodefense'] = (os.path.basename(fn), size, sha)
    if want('megacity'):
        fn, size, sha = build_megacity(args.megacity_zip, args.out_dir)
        built['megacity'] = (os.path.basename(fn), size, sha)
    if want('smoothcam'):
        fn, size, sha = build_smoothcam(args.smoothcam_zip, args.out_dir)
        built['smoothcam'] = (os.path.basename(fn), size, sha)
    if want('b1'):
        fn, size, sha = build_scam_b1(args.scam_b1_dll, args.out_dir)
        built['b1'] = (os.path.basename(fn), size, sha)
    if want('byok'):
        fn, size, sha = build_scam_byok(args.scam_byok_dll, args.scam_byok_schema, args.out_dir)
        built['byok'] = (os.path.basename(fn), size, sha)

    info = {}
    for cid, (fn, size, sha) in built.items():
        info[cid] = {'file': fn, 'size': size, 'sha256': sha,
                     'url': '%s/%s/%s' % (args.release_base.rstrip('/'), args.release_tag, fn)}
    with open(os.path.join(args.out_dir, 'components-info.json'), 'w', encoding='utf-8') as f:
        json.dump(info, f, ensure_ascii=False, indent=2)
        f.write('\n')
    print('[done] %s' % os.path.join(args.out_dir, 'components-info.json'))
    if args.update_presets:
        update_presets(args.preset, built, args.release_tag, args.release_base)


if __name__ == '__main__':
    main()
