#!/usr/bin/env python3
"""Build the Big Walk SteamLAN component zips (uploaded to a GitHub Release).

Outputs (default dist/):
  bigwalk-eos-v1.zip    -> component "eos"    (EOSSDK-Win64-Shipping.dll = EOS-Reimagined fork)
  bigwalk-steam-v1.zip  -> component "steam"  (gbe_fork steam_api64.dll + steam_settings)
  components-info.json  -> {file, size, sha256} for each built zip

Each zip contains a `manifest.json` (schema documented in docs/manager.md):
  {"schema":1, "id":"eos", "name":"...", "version":"1", "game":"bigwalk",
   "files":[{"from":"<zip path>","to":"<game dir relative path>"}],
   "backup":[{"file":"...","to":"..."}],
   "uninstall":{"restore":[{"from":"...","to":"..."}],"remove":["..."]},
   "installed_if":["..."]}

The manager's backup rule looks for the payload inside the zip at the same
relative path as `backup[].file` (the game path), so payload entries are stored
under their final game-relative path (Big Walk_Data/Plugins/x86_64/...).

Big Walk layout (Unity):
  Big Walk_Data/Plugins/x86_64/EOSSDK-Win64-Shipping.dll   <- eos component
  Big Walk_Data/Plugins/x86_64/steam_api64.dll             <- steam component (gbe_fork)
  Big Walk_Data/Plugins/x86_64/steam_settings/             <- read beside the emulator DLL

With --update-presets the script fills size/sha256/url of the two components in
presets/bigwalk.json (release tag: --release-tag, default "components-v1").

Usage:
    python bigwalk/build_components.py --update-presets
    python bigwalk/build_components.py --eos-dll X --gbe-dll Y --out-dir dist
"""
import argparse
import hashlib
import json
import os
import sys
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)

DEFAULT_EOS_DLL = os.path.join(REPO, 'third_party', 'eos-reimagined', 'build', 'Release',
                               'EOSSDK-Win64-Shipping.dll')
DEFAULT_EOS_LICENSE = os.path.join(REPO, 'third_party', 'eos-reimagined', 'LICENSE')
DEFAULT_GBE = os.environ.get('GBE_DLL',
                             r'D:\SteamLANTest\gbefork_raw\release\regular\x64\steam_api64.dll')
DEFAULT_APPID = os.path.join(HERE, 'assets', 'steam_settings', 'steam_appid.txt')
DEFAULT_IFACES = os.path.join(HERE, 'assets', 'steam_settings', 'steam_interfaces.txt')
DEFAULT_LGPL = os.path.join(REPO, 'LICENSES', 'LGPL-3.0.txt')
DEFAULT_OUT_DIR = os.path.join(REPO, 'dist')
DEFAULT_PRESET = os.path.join(REPO, 'presets', 'bigwalk.json')
GITHUB_RELEASE = 'https://github.com/fdvecbtwdh/SteamLAN/releases/download'

PLUGINS = 'Big Walk_Data/Plugins/x86_64'
EOS_VERSION_TEXT = ('SteamLAN Big Walk EOS LAN patch\n'
                    'EOS-Reimagined fork (upstream v0.1.0-alpha.2, 82f0af9)\n'
                    'patches: lobby JoinLobbyById with EOS_LPL_JOINVIAPRESENCE, Steam external account\n')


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


def build_eos(eos_dll, eos_license, out_dir):
    need(eos_dll, 'EOS-Reimagined fork dll (cmake --build third_party/eos-reimagined/build --config Release --target eos_shared)')
    dll_rel = '%s/EOSSDK-Win64-Shipping.dll' % PLUGINS
    ver_rel = '%s/eosr-version.txt' % PLUGINS
    payload = [
        (dll_rel, open(eos_dll, 'rb').read()),
        (ver_rel, EOS_VERSION_TEXT.encode('ascii')),
    ]
    extra = []
    if os.path.isfile(eos_license):
        extra.append(('licenses/EOS-Reimagined-GPL-3.0.txt', open(eos_license, 'rb').read()))
    manifest = {
        'schema': 1,
        'id': 'eos',
        'name': 'EOS 局域网联机补丁（EOS-Reimagined 分叉）',
        'version': '1',
        'game': 'bigwalk',
        'files': [
            {'from': dll_rel, 'to': dll_rel},
            {'from': ver_rel, 'to': ver_rel},
        ],
        'backup': [
            {'file': dll_rel, 'to': '%s/EOSSDK-Win64-Shipping_valve_backup.dll' % PLUGINS},
        ],
        'uninstall': {
            'restore': [
                {'from': '%s/EOSSDK-Win64-Shipping_valve_backup.dll' % PLUGINS,
                 'to': dll_rel},
            ],
            'remove': [ver_rel],
        },
        'installed_if': [ver_rel],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload + extra
    out = os.path.join(out_dir, 'bigwalk-eos-v1.zip')
    size, sha = write_zip(out, entries)
    print('[eos] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def build_steam(gbe_dll, appid, ifaces, lgpl, out_dir):
    need(gbe_dll, 'gbe_fork dll')
    need(appid, 'steam_appid.txt')
    need(ifaces, 'steam_interfaces.txt')
    dll_rel = '%s/steam_api64.dll' % PLUGINS
    appid_rel = '%s/steam_settings/steam_appid.txt' % PLUGINS
    ifaces_rel = '%s/steam_settings/steam_interfaces.txt' % PLUGINS
    payload = [
        (dll_rel, open(gbe_dll, 'rb').read()),
        (appid_rel, open(appid, 'rb').read()),
        (ifaces_rel, open(ifaces, 'rb').read()),
    ]
    extra = []
    if os.path.isfile(lgpl):
        extra.append(('licenses/gbe_fork-LGPL-3.0.txt', open(lgpl, 'rb').read()))
    manifest = {
        'schema': 1,
        'id': 'steam',
        'name': 'Steam 离线身份补丁（gbe_fork）',
        'version': '1',
        'game': 'bigwalk',
        'files': [
            {'from': dll_rel, 'to': dll_rel},
            {'from': appid_rel, 'to': appid_rel},
            {'from': ifaces_rel, 'to': ifaces_rel},
        ],
        'generate': [
            {
                'to': '%s/steam_settings/configs.user.ini' % PLUGINS,
                'template': '[user::general]\r\naccount_name=${NICK}\r\naccount_steamid=${STEAMID}\r\nlanguage=schinese\r\n',
            }
        ],
        'backup': [
            {'file': dll_rel, 'to': '%s/steam_api64_valve_backup.dll' % PLUGINS},
        ],
        'uninstall': {
            'restore': [
                {'from': '%s/steam_api64_valve_backup.dll' % PLUGINS, 'to': dll_rel},
            ],
            'remove': ['%s/steam_settings' % PLUGINS],
        },
        'installed_if': [appid_rel, ifaces_rel],
    }
    entries = [('manifest.json', manifest_bytes(manifest))] + payload + extra
    out = os.path.join(out_dir, 'bigwalk-steam-v1.zip')
    size, sha = write_zip(out, entries)
    print('[steam] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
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
    ap.add_argument('--eos-dll', default=DEFAULT_EOS_DLL)
    ap.add_argument('--eos-license', default=DEFAULT_EOS_LICENSE)
    ap.add_argument('--gbe-dll', default=DEFAULT_GBE)
    ap.add_argument('--appid', default=DEFAULT_APPID)
    ap.add_argument('--interfaces', default=DEFAULT_IFACES)
    ap.add_argument('--lgpl', default=DEFAULT_LGPL)
    ap.add_argument('--out-dir', default=DEFAULT_OUT_DIR)
    ap.add_argument('--release-tag', default='components-v1')
    ap.add_argument('--release-base', default=os.environ.get('RELEASE_BASE', GITHUB_RELEASE))
    ap.add_argument('--preset', default=DEFAULT_PRESET)
    ap.add_argument('--update-presets', action='store_true')
    args = ap.parse_args()

    os.makedirs(args.out_dir, exist_ok=True)
    built = {}
    fn, size, sha = build_eos(args.eos_dll, args.eos_license, args.out_dir)
    built['eos'] = (os.path.basename(fn), size, sha)
    fn, size, sha = build_steam(args.gbe_dll, args.appid, args.interfaces, args.lgpl, args.out_dir)
    built['steam'] = (os.path.basename(fn), size, sha)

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
