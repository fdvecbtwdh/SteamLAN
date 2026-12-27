#!/usr/bin/env python3
"""Build the SteamLAN component asset zips (uploaded to a GitHub Release).

Outputs (default dist/):
  defilade-lan-v1.zip      -> component "lan"  (SteamLAN proxy + gbe_fork + steam_settings bits)
  defilade-zh-v0.5.2.zip   -> component "zh"   (Defilade_zh: hid.dll + defilade_zh/...)
  components-info.json     -> {file, size, sha256} for each built zip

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
    built = {}
    fn, size, sha = build_lan(args.proxy_dll, args.gbe_dll, args.appid, args.interfaces,
                              args.uninst_cmd, args.uninst_ps1, args.out_dir)
    built['lan'] = (os.path.basename(fn), size, sha)
    fn, size, sha = build_zh(args.zh_zip, args.out_dir)
    built['zh'] = (os.path.basename(fn), size, sha)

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
