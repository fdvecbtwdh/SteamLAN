#!/usr/bin/env python3
"""Build the SteamLAN-for-Defilade lazy installer (self-extracting .cmd + appended zip).

Layout of the produced file (dist/SteamLAN-Defilade-懒人包.cmd):
    [ installer/stub.cmd  (ASCII batch, ends with `exit /b`) ]
    [ zip archive: install.ps1, uninstall.ps1, payload/...           ]

The zip is simply appended after the stub with its own offsets untouched, so:
  * double-click -> cmd runs stub -> finds the zip tail, slices it, extracts to %TEMP%,
    runs install.ps1 (WinForms GUI, Chinese);
  * rename to .zip -> 7-Zip / WinRAR can open it (they tolerate the stub prefix).

Payload (inside payload/):
    steam_api64.dll            <- src/proxy/gen/steam_api64.dll   (SteamLAN proxy)
    steam_api64_orig.dll       <- gbe_fork regular x64 steam_api64.dll
    steam_settings/steam_appid.txt, steam_interfaces.txt
    hid.dll, defilade_zh/...   <- Defilade_zh zip (localization patch)
    SteamLAN_卸载.cmd, SteamLAN_uninstall.ps1

Usage:
    python installer/build_installer.py
    python installer/build_installer.py --build-proxy
    python installer/build_installer.py --gbe-dll X --zh-zip Y --out Z
"""
import argparse
import hashlib
import io
import os
import shutil
import struct
import subprocess
import sys
import tempfile
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)

DEFAULT_PROXY = os.path.join(REPO, 'src', 'proxy', 'gen', 'steam_api64.dll')
DEFAULT_GBE = r'D:\SteamLANTest\gbefork_raw\release\regular\x64\steam_api64.dll'
DEFAULT_ZH_ZIP = r'D:\SteamLANTest\dl\Defilade_zh-win64-v0.5.2.zip'
DEFAULT_OUT = os.path.join(REPO, 'dist', 'SteamLAN-Defilade-懒人包.cmd')


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()


def read_text_utf8(path):
    with open(path, 'r', encoding='utf-8-sig') as f:
        return f.read()


def need(path, what):
    if not os.path.isfile(path):
        sys.exit('missing %s: %s' % (what, path))
    if os.path.getsize(path) == 0:
        sys.exit('empty %s: %s' % (what, path))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--proxy-dll', default=DEFAULT_PROXY)
    ap.add_argument('--gbe-dll', default=os.environ.get('GBE_DLL', DEFAULT_GBE))
    ap.add_argument('--zh-zip', default=os.environ.get('ZH_ZIP', DEFAULT_ZH_ZIP))
    ap.add_argument('--assets', default=os.path.join(HERE, 'assets'))
    ap.add_argument('--out', default=DEFAULT_OUT)
    ap.add_argument('--build-proxy', action='store_true', help='run src/proxy/build.cmd first')
    args = ap.parse_args()

    if args.build_proxy:
        print('[build] running src/proxy/build.cmd ...')
        rc = subprocess.call(['cmd', '/c', os.path.join(REPO, 'src', 'proxy', 'build.cmd')], cwd=REPO)
        if rc != 0:
            sys.exit('proxy build failed rc=%d' % rc)

    need(args.proxy_dll, 'proxy dll (run src/proxy/build.cmd first)')
    need(args.gbe_dll, 'gbe_fork dll')
    need(args.zh_zip, 'Defilade_zh zip')
    need(os.path.join(HERE, 'stub.cmd'), 'stub.cmd')
    need(os.path.join(HERE, 'install.ps1'), 'install.ps1')
    need(os.path.join(HERE, 'uninstall.ps1'), 'uninstall.ps1')
    need(os.path.join(HERE, 'SteamLAN_卸载.cmd'), 'SteamLAN_卸载.cmd')
    need(os.path.join(args.assets, 'steam_settings', 'steam_appid.txt'), 'steam_appid.txt')
    need(os.path.join(args.assets, 'steam_settings', 'steam_interfaces.txt'), 'steam_interfaces.txt')

    stage = tempfile.mkdtemp(prefix='steamlan_build_')
    payload = os.path.join(stage, 'payload')
    os.makedirs(os.path.join(payload, 'steam_settings'))

    # 1) Defilade_zh: hid.dll + defilade_zh/... from its official zip
    zh_count = 0
    with zipfile.ZipFile(args.zh_zip) as z:
        names = z.namelist()
        want = [n for n in names if n.lower() == 'hid.dll' or n.lower().startswith('defilade_zh/')]
        if not any(n.lower() == 'hid.dll' for n in want):
            sys.exit('Defilade_zh zip has no hid.dll')
        if not any(n.lower().startswith('defilade_zh/') for n in want):
            sys.exit('Defilade_zh zip has no defilade_zh/ folder')
        for n in want:
            if n.endswith('/'):
                continue
            dst = os.path.join(payload, *n.replace('\\', '/').split('/'))
            os.makedirs(os.path.dirname(dst), exist_ok=True)
            with z.open(n) as src, open(dst, 'wb') as out:
                shutil.copyfileobj(src, out)
            zh_count += 1
    print('[stage] Defilade_zh files: %d' % zh_count)

    # 2) dlls
    shutil.copyfile(args.proxy_dll, os.path.join(payload, 'steam_api64.dll'))
    shutil.copyfile(args.gbe_dll, os.path.join(payload, 'steam_api64_orig.dll'))

    # 3) steam_settings assets
    for fn in ('steam_appid.txt', 'steam_interfaces.txt'):
        shutil.copyfile(os.path.join(args.assets, 'steam_settings', fn),
                        os.path.join(payload, 'steam_settings', fn))

    # 4) uninstaller bits copied into the game dir
    shutil.copyfile(os.path.join(HERE, 'SteamLAN_卸载.cmd'), os.path.join(payload, 'SteamLAN_卸载.cmd'))
    shutil.copyfile(os.path.join(HERE, 'uninstall.ps1'), os.path.join(payload, 'SteamLAN_uninstall.ps1'))

    # 5) build the payload zip in memory (deterministic order)
    zip_buf = io.BytesIO()
    script_entries = [
        ('install.ps1', os.path.join(HERE, 'install.ps1')),
        ('uninstall.ps1', os.path.join(HERE, 'uninstall.ps1')),
    ]
    with zipfile.ZipFile(zip_buf, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for arcname, path in script_entries:
            text = read_text_utf8(path)
            data = text.encode('utf-8-sig')  # BOM so Windows PowerShell 5.1 reads Chinese correctly
            zi = zipfile.ZipInfo(arcname, date_time=(2026, 12, 28, 0, 0, 0))
            zi.compress_type = zipfile.ZIP_DEFLATED
            zi.external_attr = 0o644 << 16
            z.writestr(zi, data)
        allfiles = []
        for root, dirs, files in os.walk(payload):
            dirs.sort()
            for fn in sorted(files):
                full = os.path.join(root, fn)
                rel = os.path.relpath(full, stage).replace('\\', '/')
                allfiles.append((rel, full))
        for rel, full in allfiles:
            zi = zipfile.ZipInfo(rel, date_time=(2026, 12, 28, 0, 0, 0))
            zi.compress_type = zipfile.ZIP_DEFLATED
            zi.external_attr = 0o644 << 16
            with open(full, 'rb') as f:
                z.writestr(zi, f.read())
        entries = z.namelist()
    zip_bytes = zip_buf.getvalue()

    # 6) stub (CRLF, ASCII) + zip
    with open(os.path.join(HERE, 'stub.cmd'), 'rb') as f:
        stub = f.read().replace(b'\r\n', b'\n').replace(b'\n', b'\r\n')
    if not stub.endswith(b'\r\n'):
        stub += b'\r\n'
    for ch in stub:
        if ch > 0x7F:
            sys.exit('stub.cmd must be ASCII only')
    if b'exit /b' not in stub.lower():
        sys.exit('stub.cmd must end its flow with exit /b before the zip data')

    # 6b) Patch the zip so that its central-directory offsets are absolute in the
    # final file (they include the stub length). That makes 7-Zip / WinRAR /
    # .NET ZipArchive / Explorer read the archive straight out of the .cmd file
    # (no slicing needed): zipfile still works too.
    plen = len(stub)
    z = bytearray(zip_bytes)
    eocd = z.rfind(b'PK\x05\x06')
    if eocd < 0:
        sys.exit('EOCD not found in built zip')
    cd_size, cd_off = struct.unpack_from('<II', z, eocd + 12)
    if eocd - cd_size != cd_off:
        sys.exit('unexpected zip layout: eocd-cd_size != cd_off')
    pos = eocd - cd_size
    (count,) = struct.unpack_from('<H', z, eocd + 10)
    for _ in range(count):
        if z[pos:pos + 4] != b'PK\x01\x02':
            sys.exit('bad central directory entry at %d' % pos)
        (lho,) = struct.unpack_from('<I', z, pos + 42)
        struct.pack_into('<I', z, pos + 42, lho + plen)
        nlen, elen, clen = struct.unpack_from('<HHH', z, pos + 28)
        pos += 46 + nlen + elen + clen
    struct.pack_into('<I', z, eocd + 16, cd_off + plen)
    zip_bytes = bytes(z)

    out_path = args.out
    os.makedirs(os.path.dirname(os.path.abspath(out_path)), exist_ok=True)
    with open(out_path, 'wb') as f:
        f.write(stub)
        f.write(zip_bytes)

    # 7) report
    print('[done] %s' % out_path)
    print('       stub  = %d bytes' % len(stub))
    print('       zip   = %d bytes (%d entries) at offset %d' % (len(zip_bytes), len(entries), len(stub)))
    print('       total = %d bytes  sha256=%s' % (os.path.getsize(out_path), sha256_file(out_path)))
    print('       proxy sha256=%s (%d bytes)' % (sha256_file(args.proxy_dll), os.path.getsize(args.proxy_dll)))
    print('       gbe   sha256=%s (%d bytes)' % (sha256_file(args.gbe_dll), os.path.getsize(args.gbe_dll)))
    for e in entries:
        print('       zip entry: %s' % e)
    shutil.rmtree(stage, ignore_errors=True)


if __name__ == '__main__':
    main()
