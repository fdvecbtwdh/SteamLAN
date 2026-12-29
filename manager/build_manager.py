#!/usr/bin/env python3
"""Build the thin-client SteamLAN Manager exe (v1.10) as a compressed loader stub.

Output: dist/SteamLAN-Manager-v1.10.exe  (self-extracting stub, ~115-120 KB;
no payload from presets/components is embedded - those still come from the
GitHub repo / Release assets at runtime).

Two-stage build (v1.10):
  1) inner.exe = csc of ManagerGui.cs + GameAnalyzer.cs + TryFlow.cs
     (/target:winexe /platform:x64 /optimize+ /codepage:65001, NO icon/manifest)
  2) payload.bin = raw deflate (zlib wbits=-15, level 9) of inner.exe
  3) stub = csc of manager/Loader.cs with /win32icon:assets/steamlan.ico,
     /win32manifest:app.manifest and /resource:payload.bin,payload.bin
     At runtime Loader decompresses payload.bin with DeflateStream,
     Assembly.Load(byte[]) and invokes the inner Main(string[] args).

The icon + manifest live on the stub (Explorer icon, window icon via
Icon.ExtractAssociatedIcon(Core.ExePath()), DPI/UAC manifest). Core.ExePath()
uses Process.GetCurrentProcess().MainModule.FileName -> the stub, so self-update
still replaces the stub with the next stub.

`--no-stub` builds the uncompressed inner.exe straight to --out (debugging only).

Usage:
    python manager/build_manager.py
    python manager/build_manager.py --csc <path-to-csc.exe> --out <path>
    python manager/build_manager.py --no-stub
"""
import argparse
import hashlib
import os
import shutil
import subprocess
import sys
import tempfile
import zlib

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
VERSION = '1.10'

DEFAULT_OUT = os.path.join(REPO, 'dist', 'SteamLAN-Manager-v%s.exe' % VERSION)
DEFAULT_CSC = r'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
REFS = ['/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll',
        '/r:System.Windows.Forms.dll', '/r:System.IO.Compression.dll',
        '/r:System.IO.Compression.FileSystem.dll', '/r:System.Web.Extensions.dll']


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


def run_csc(csc, args, what):
    cmd = [csc] + args
    print('[csc %s] %s' % (what, ' '.join(cmd)))
    rc = subprocess.call(cmd)
    if rc != 0:
        sys.exit('csc (%s) failed rc=%d' % (what, rc))


def deflate_raw(data, level=9):
    co = zlib.compressobj(level, zlib.DEFLATED, -15)
    return co.compress(data) + co.flush()


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--csc', default=os.environ.get('CSC', DEFAULT_CSC))
    ap.add_argument('--out', default=DEFAULT_OUT)
    ap.add_argument('--no-stub', action='store_true',
                    help='build the uncompressed inner.exe directly (debugging only)')
    args = ap.parse_args()

    cs = os.path.join(HERE, 'ManagerGui.cs')
    cs2 = os.path.join(HERE, 'GameAnalyzer.cs')
    cs3 = os.path.join(HERE, 'TryFlow.cs')
    loader = os.path.join(HERE, 'Loader.cs')
    manifest = os.path.join(HERE, 'app.manifest')
    icon = os.path.join(HERE, 'assets', 'steamlan.ico')
    need(cs, 'ManagerGui.cs')
    need(cs2, 'GameAnalyzer.cs')
    need(cs3, 'TryFlow.cs')
    need(loader, 'Loader.cs')
    need(manifest, 'app.manifest')
    need(icon, 'steamlan.ico')

    os.makedirs(os.path.dirname(os.path.abspath(args.out)), exist_ok=True)
    if args.no_stub:
        # uncompressed inner exe (with manifest/icon so it behaves like the old build)
        cmd = [
            args.csc, '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
            '/win32manifest:' + manifest,
            '/win32icon:' + icon,
            '/out:' + args.out,
        ] + REFS + [cs, cs2, cs3]
        run_csc(args.csc, cmd[1:], 'inner-no-stub')
        if not os.path.isfile(args.out):
            sys.exit('csc did not produce %s' % args.out)
        print('[done --no-stub] %s' % args.out)
        print('       total = %d bytes  sha256=%s' % (os.path.getsize(args.out), sha256_file(args.out)))
        return

    need(args.csc, 'csc.exe (.NET Framework 4.x)')
    tmp = tempfile.mkdtemp(prefix='steamlan_build_')
    try:
        inner = os.path.join(tmp, 'inner.exe')
        payload = os.path.join(tmp, 'payload.bin')

        # 1) inner.exe: real manager, NO icon / manifest (saves ~22 KB)
        inner_args = [
            '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
            '/out:' + inner,
        ] + REFS + [cs, cs2, cs3]
        run_csc(args.csc, inner_args, 'inner')
        if not os.path.isfile(inner):
            sys.exit('csc did not produce %s' % inner)
        inner_bytes = open(inner, 'rb').read()
        inner_size = len(inner_bytes)

        # 2) raw deflate payload (matches .NET DeflateStream)
        packed = deflate_raw(inner_bytes, 9)
        with open(payload, 'wb') as f:
            f.write(packed)

        # 3) stub: loader + icon + manifest + payload.bin resource
        stub_args = [
            '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
            '/win32manifest:' + manifest,
            '/win32icon:' + icon,
            '/out:' + args.out,
            '/resource:' + payload + ',payload.bin',
        ] + REFS + [loader]
        run_csc(args.csc, stub_args, 'stub')
        if not os.path.isfile(args.out):
            sys.exit('csc did not produce %s' % args.out)

        out_size = os.path.getsize(args.out)
        print('[done] %s' % args.out)
        print('       inner = %d bytes -> payload (raw deflate -15, level 9) = %d bytes' % (inner_size, len(packed)))
        print('       stub  = %d bytes  sha256=%s' % (out_size, sha256_file(args.out)))
    finally:
        shutil.rmtree(tmp, ignore_errors=True)


if __name__ == '__main__':
    main()
