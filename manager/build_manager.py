#!/usr/bin/env python3
"""Build the thin-client SteamLAN Manager exe (v1.9).

Output: dist/SteamLAN-Manager-v1.6.exe  (plain C# WinForms exe, ~150 KB; no payload
is embedded: presets/tools come from the GitHub repo and components from GitHub
Release assets - see manager/build_components.py and presets/).

Usage:
    python manager/build_manager.py
    python manager/build_manager.py --csc <path-to-csc.exe> --out <path>
"""
import argparse
import hashlib
import os
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
VERSION = '1.9'

DEFAULT_OUT = os.path.join(REPO, 'dist', 'SteamLAN-Manager-v%s.exe' % VERSION)
DEFAULT_CSC = r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()


def need(path, what):
    if not os.path.isfile(path):
        sys.exit('missing %s: %s' % (what, path))
    if os.path.getsize(path) == 0:
        sys.exit('empty %s: %s' % (what, path))


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--csc', default=os.environ.get('CSC', DEFAULT_CSC))
    ap.add_argument('--out', default=DEFAULT_OUT)
    args = ap.parse_args()

    cs = os.path.join(HERE, 'ManagerGui.cs')
    cs2 = os.path.join(HERE, 'GameAnalyzer.cs')
    cs3 = os.path.join(HERE, 'TryFlow.cs')
    manifest = os.path.join(HERE, 'app.manifest')
    icon = os.path.join(HERE, 'assets', 'steamlan.ico')
    need(cs, 'ManagerGui.cs')
    need(cs2, 'GameAnalyzer.cs')
    need(cs3, 'TryFlow.cs')
    need(manifest, 'app.manifest')
    need(icon, 'steamlan.ico')
    need(args.csc, 'csc.exe (.NET Framework 4.x)')

    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    cmd = [
        args.csc, '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
        '/win32manifest:' + manifest,
        '/win32icon:' + icon,
        '/out:' + args.out,
        '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll', '/r:System.IO.Compression.dll',
        '/r:System.IO.Compression.FileSystem.dll', '/r:System.Web.Extensions.dll',
        cs, cs2, cs3,
    ]
    print('[csc] ' + ' '.join(cmd))
    rc = subprocess.call(cmd)
    if rc != 0:
        sys.exit('csc failed rc=%d' % rc)
    if not os.path.isfile(args.out):
        sys.exit('csc did not produce %s' % args.out)
    print('[done] %s' % args.out)
    print('       total = %d bytes  sha256=%s' % (os.path.getsize(args.out), sha256_file(args.out)))


if __name__ == '__main__':
    main()
