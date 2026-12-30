#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""Sync the bundled Chinese patch (component "zh", Defilade_zh) from upstream.

Upstream: https://github.com/Minidoracat/Defilade_zh (releases are frequent:
0.4.1 -> 0.5.0 -> 0.5.1 -> 0.5.2 -> 0.5.3 ...).

What it does (same repackaging as manager/build_components.py build_zh, but the
version comes from the upstream tag instead of being hard-coded):

  1. resolve the upstream release (`latest` or `--tag vX`), pick the
     `Defilade_zh-win64-<tag>.zip` asset + `SHA256SUMS.txt`;
  2. download both (gh CLI) and verify the zip's sha256 against SHA256SUMS.txt;
  3. check the zip really contains `hid.dll` and `defilade_zh/VERSION`
     (the preset's installed_if depends on them) and read the VERSION file;
  4. repack `dist/defilade-zh-v<ver>.zip` = manifest.json (version=<ver>) +
     hid.dll + defilade_zh/**  (deterministic timestamps, deflate level 9);
  5. upload the new zip to the `components-v1` release as a NEW asset name
     (old zips are kept; only the same new filename is clobbered on re-run);
  6. update presets/defilade.json component "zh": name / version / url / size /
     sha256 / details version strings, keeping every other field intact
     (including the v2.2 `upstream` block);
  7. print a change summary. When run from GitHub Actions, writes
     `ZH_VERSION=<ver>` to $GITHUB_ENV so the workflow can build its commit
     message.

Flags: --tag vX (default: latest), --no-upload, --dry-run, --force,
       --preset PATH, --out-dir DIR, --repo OWNER/NAME, --work-dir DIR.

Same version as the preset => no-op unless --force (zip bytes depend on the
platform zlib: Windows vs Linux CI produce different size/sha256 for the same
input; the preset always records what the same run uploaded).

Exit codes: 0 ok (incl. "already up to date" / "upstream older"), 1 error.

Requires: python 3.8+, gh CLI (authenticated via `gh auth login` or GH_TOKEN).
Behind a proxy set HTTPS_PROXY / HTTP_PROXY (gh picks them up).
"""
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

HERE = os.path.dirname(os.path.abspath(__file__))
REPO = os.path.dirname(HERE)
DEFAULT_PRESET = os.path.join(REPO, 'presets', 'defilade.json')
DEFAULT_OUT_DIR = os.path.join(REPO, 'dist')
UPSTREAM = 'Minidoracat/Defilade_zh'
REPO_SLUG = 'fdvecbtwdh/SteamLAN'
COMPONENT_RELEASE = 'components-v1'
RELEASE_DOWNLOAD_BASE = 'https://github.com/fdvecbtwdh/SteamLAN/releases/download'

# NOTE: build_zh() in manager/build_components.py keeps these strings for the
# historical 0.5.2 build. This tool is the source of truth for newer versions.
ZH_NAME_TMPL = '完整汉化 + 字体加粗（Defilade_zh v%s）'
ZH_REPO_URL = 'https://github.com/Minidoracat/Defilade_zh'


def log(msg):
    print(msg, flush=True)


def die(msg):
    sys.stderr.write('ERROR: %s\n' % msg)
    sys.exit(1)


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, 'rb') as f:
        for chunk in iter(lambda: f.read(1 << 20), b''):
            h.update(chunk)
    return h.hexdigest()


def run(cmd, capture=True):
    log('$ ' + ' '.join(cmd))
    p = subprocess.run(cmd, stdout=subprocess.PIPE if capture else None,
                       stderr=subprocess.PIPE if capture else None,
                       encoding='utf-8', errors='replace')
    if p.returncode != 0:
        die('command failed (rc=%d): %s\n%s' % (p.returncode, ' '.join(cmd),
                                                (p.stderr or '').strip()))
    return (p.stdout or '').strip()


def gh_json(args):
    out = run(['gh'] + args)
    return json.loads(out)


def parse_ver(v):
    """Numeric dot-segment version (leading v stripped); None if not numeric."""
    s = (v or '').strip()
    if s[:1] in ('v', 'V'):
        s = s[1:].strip()
    if not s:
        return None
    parts = s.split('.')
    out = []
    for p in parts:
        if not p.isdigit():
            return None
        out.append(int(p))
    # normalise trailing zeros: 0.5 == 0.5.0
    while len(out) > 1 and out[-1] == 0:
        out.pop()
    return tuple(out)


def is_newer(candidate, current):
    a, b = parse_ver(candidate), parse_ver(current)
    if a is None or b is None:
        return (candidate or '').strip() != (current or '').strip()
    return a > b


def resolve_release(upstream, tag):
    """Return (tag_name, version, {asset_name: asset_dict})."""
    if tag:
        if not tag.startswith('v'):
            tag = 'v' + tag
        rel = gh_json(['api', 'repos/%s/releases/tags/%s' % (upstream, tag)])
    else:
        rel = gh_json(['api', 'repos/%s/releases/latest' % upstream])
    tag_name = rel.get('tag_name') or tag or ''
    if not tag_name:
        die('could not determine upstream tag')
    ver = tag_name[1:] if tag_name[:1] in ('v', 'V') else tag_name
    assets = {}
    for a in rel.get('assets') or []:
        assets[a['name']] = a
    return tag_name, ver, assets


def download_asset(upstream, tag_name, name, dest_dir):
    path = os.path.join(dest_dir, name)
    if os.path.isfile(path) and os.path.getsize(path) > 0:
        log('  cached %s' % name)
        return path
    run(['gh', 'release', 'download', tag_name, '--repo', upstream,
         '--pattern', name, '--dir', dest_dir])
    if not os.path.isfile(path):
        die('download did not produce %s' % path)
    return path


def verify_sha(zip_name, zip_path, sums_path):
    want = None
    with open(sums_path, 'r', encoding='utf-8', errors='replace') as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            # formats: "<sha>  <name>" or "<sha> *<name>" (sha256sum)
            m = re.match(r'^([0-9a-fA-F]{64})\s+\*?(.+)$', line)
            if not m:
                continue
            if m.group(2).strip().lstrip('./').lower() == zip_name.lower():
                want = m.group(1).lower()
                break
    if not want:
        die('SHA256SUMS.txt has no entry for %s' % zip_name)
    got = sha256_file(zip_path)
    if got != want:
        die('sha256 mismatch for %s: expected %s, got %s' % (zip_name, want, got))
    log('  sha256 ok %s (%s)' % (got, zip_name))
    return got


def inspect_upstream_zip(zip_path, ver):
    """Check hid.dll + defilade_zh/VERSION exist; return (names, version_file)."""
    with zipfile.ZipFile(zip_path) as z:
        names = z.namelist()
        lower = {n.replace('\\', '/').lower(): n.replace('\\', '/') for n in names}
        has_hid = 'hid.dll' in lower
        ver_name = lower.get('defilade_zh/version')
        if not has_hid:
            die('upstream zip has no hid.dll (installed_if would break) — adapt the preset')
        if not ver_name:
            die('upstream zip has no defilade_zh/VERSION (installed_if would break) — adapt the preset')
        raw = z.read(ver_name)
        vfile = raw.decode('utf-8', errors='replace').strip()
    log('  zip ok: hid.dll + defilade_zh/VERSION = %r' % vfile)
    return names, vfile


def repack_zh(zh_zip, ver, out_dir):
    """Copy of build_components.build_zh() with version parameterised."""
    os.makedirs(out_dir, exist_ok=True)
    with zipfile.ZipFile(zh_zip) as z:
        names = z.namelist()
        want = [n for n in names if n.replace('\\', '/').lower() == 'hid.dll'
                or n.replace('\\', '/').lower().startswith('defilade_zh/')]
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
        'name': ZH_NAME_TMPL % ver,
        'version': ver,
        'game': 'defilade',
        'files': files,
        'uninstall': {'restore': [], 'remove': ['hid.dll', 'defilade_zh']},
        'installed_if': ['hid.dll', 'defilade_zh/VERSION'],
    }
    entries = [('manifest.json',
                (json.dumps(manifest, ensure_ascii=False, indent=2) + '\n').encode('utf-8'))] + payload
    out = os.path.join(out_dir, 'defilade-zh-v%s.zip' % ver)
    with zipfile.ZipFile(out, 'w', zipfile.ZIP_DEFLATED, compresslevel=9) as z:
        for name, data in entries:
            zi = zipfile.ZipInfo(name, date_time=(2026, 12, 28, 0, 0, 0))
            zi.compress_type = zipfile.ZIP_DEFLATED
            zi.external_attr = 0o644 << 16
            z.writestr(zi, data)
    size = os.path.getsize(out)
    sha = sha256_file(out)
    log('[zh] %s  %d bytes  sha256=%s  (%d files)' % (out, size, sha, len(payload)))
    return out, size, sha


def version_in_text(s, ver):
    """Replace 'v<old>' / 'Defilade_zh v<old>' version tokens with ver."""
    if not s:
        return s
    s = re.sub(r'(Defilade_zh\s+v)[0-9][0-9A-Za-z.\-]*', r'\g<1>' + ver, s)
    return s


def update_preset(preset_path, ver, size, sha, dry_run=False):
    """Rewrite the zh component; returns list of change lines."""
    with open(preset_path, 'r', encoding='utf-8') as f:
        old_text = f.read()
    doc = json.loads(old_text)
    comps = doc.get('components') or []
    zh = None
    for c in comps:
        if c.get('id') == 'zh':
            zh = c
            break
    if zh is None:
        die('%s has no component id=zh' % preset_path)
    url = '%s/%s/defilade-zh-v%s.zip' % (RELEASE_DOWNLOAD_BASE, COMPONENT_RELEASE, ver)
    changes = []
    # v2.2: `upstream` (GitHub-release direct source config) and every other
    # field not listed below are kept verbatim; only name/version/url/size/
    # sha256/details (and textual version mentions) are rewritten.
    upstream_before = zh.get('upstream')
    new = dict(zh)  # keeps key order of the original component
    new['name'] = ZH_NAME_TMPL % ver
    new['version'] = ver
    new['url'] = url
    new['size'] = size
    new['sha256'] = sha
    if 'details' in new:
        new['details'] = re.sub(r'Defilade_zh\s+v[0-9][0-9A-Za-z.\-]*',
                                'Defilade_zh v' + ver, new['details'])
    # also scrub any other textual version mention (description keeps generic text)
    if 'description' in new:
        new['description'] = version_in_text(new['description'], ver)
    for k in new:
        if new.get(k) != zh.get(k):
            ov, nv = zh.get(k), new.get(k)
            os_ = str(ov)
            ns_ = str(nv)
            if len(os_) > 90:
                os_, ns_ = os_[:90] + '...', ns_[:90] + '...'
            changes.append('  %s: %s -> %s' % (k, os_, ns_))
    zh.update(new)
    if 'upstream' in zh and zh.get('upstream') != upstream_before:
        die('internal error: upstream block changed while updating the preset')
    if not changes:
        log('preset already up to date: %s' % preset_path)
        return changes
    text = json.dumps(doc, ensure_ascii=False, indent=2) + '\n'
    if dry_run:
        log('[dry-run] would update %s' % preset_path)
        return changes
    with open(preset_path, 'w', encoding='utf-8', newline='') as f:
        f.write(text)
    log('updated %s' % preset_path)
    return changes


def set_github_env(ver):
    p = os.environ.get('GITHUB_ENV')
    if not p:
        return
    try:
        with open(p, 'a', encoding='utf-8') as f:
            f.write('ZH_VERSION=%s\n' % ver)
        log('wrote ZH_VERSION=%s to GITHUB_ENV' % ver)
    except OSError as e:
        log('warning: could not write GITHUB_ENV: %s' % e)


def main():
    try:
        sys.stdout.reconfigure(encoding='utf-8', errors='replace')
    except Exception:
        pass
    ap = argparse.ArgumentParser(description='Sync Defilade_zh (component "zh") from upstream')
    ap.add_argument('--tag', default='', help='upstream tag, e.g. v0.5.3 (default: latest)')
    ap.add_argument('--upstream', default=UPSTREAM, help='upstream repo owner/name')
    ap.add_argument('--repo', default=REPO_SLUG, help='our repo owner/name')
    ap.add_argument('--component-release', default=COMPONENT_RELEASE,
                    help='our release tag that holds component zips')
    ap.add_argument('--preset', default=DEFAULT_PRESET)
    ap.add_argument('--out-dir', default=DEFAULT_OUT_DIR)
    ap.add_argument('--work-dir', default='', help='download cache dir (default: temp)')
    ap.add_argument('--no-upload', action='store_true', help='do not upload to components-v1')
    ap.add_argument('--dry-run', action='store_true', help='do not upload or edit preset')
    ap.add_argument('--force', action='store_true',
                    help='re-upload/rewrite even if the preset already has this version')
    args = ap.parse_args()

    preset_path = os.path.abspath(args.preset)
    with open(preset_path, 'r', encoding='utf-8') as f:
        doc = json.load(f)
    zh = next((c for c in doc.get('components') or [] if c.get('id') == 'zh'), None)
    if zh is None:
        die('%s has no component id=zh' % preset_path)
    cur_ver = zh.get('version') or ''
    cur_sha = (zh.get('sha256') or '').lower()

    tag_name, ver, assets = resolve_release(args.upstream, args.tag)
    log('upstream %s -> %s (version %s)' % (args.upstream, tag_name, ver))
    log('preset zh -> v%s (sha %s)' % (cur_ver, cur_sha[:12]))

    win_name = 'Defilade_zh-win64-%s.zip' % tag_name
    sums_name = 'SHA256SUMS.txt'
    if win_name not in assets:
        die('upstream release %s has no asset %s (assets: %s)' % (
            tag_name, win_name, ', '.join(sorted(assets))))
    if sums_name not in assets:
        die('upstream release %s has no asset %s' % (tag_name, sums_name))

    up_sha = None
    if is_newer(ver, cur_ver):
        mode = 'update'
    elif cur_ver and parse_ver(ver) is not None and parse_ver(cur_ver) is not None and parse_ver(ver) < parse_ver(cur_ver):
        log('preset v%s is newer than upstream v%s — nothing to do' % (cur_ver, ver))
        set_github_env(ver)
        return 0
    else:
        # Same version as the preset. Don't repack/re-upload: the zip bytes depend
        # on the platform's zlib (Windows local vs Linux CI give different
        # size/sha256 for the same input), so re-running would clobber the
        # published asset and rewrite the preset for no reason. --force redoes it.
        if not args.force:
            log('preset already at v%s — nothing to do (use --force to re-upload/rewrite)' % cur_ver)
            set_github_env(ver)
            return 0
        mode = 'same'

    work = args.work_dir or os.path.join(tempfile.gettempdir(), 'steamlan_zh_sync')
    os.makedirs(work, exist_ok=True)
    log('downloading to %s' % work)
    zip_path = download_asset(args.upstream, tag_name, win_name, work)
    sums_path = download_asset(args.upstream, tag_name, sums_name, work)
    up_sha = verify_sha(win_name, zip_path, sums_path)
    inspect_upstream_zip(zip_path, ver)

    out_zip, size, sha = repack_zh(zip_path, ver, os.path.abspath(args.out_dir))

    if not args.dry_run and not args.no_upload:
        run(['gh', 'release', 'upload', args.component_release, out_zip,
             '--repo', args.repo, '--clobber'])
        log('uploaded %s to release %s' % (os.path.basename(out_zip), args.component_release))
    else:
        log('[skip upload] %s' % out_zip)

    changes = update_preset(preset_path, ver, size, sha, dry_run=args.dry_run)

    log('')
    log('=== sync summary ===')
    log('upstream : %s %s (asset %s, %d bytes, sha256 %s)' % (
        args.upstream, tag_name, win_name, assets[win_name].get('size', 0), up_sha))
    log('repacked : %s (%d bytes, sha256 %s)' % (out_zip, size, sha))
    log('preset   : zh v%s -> v%s' % (cur_ver, ver))
    if changes:
        for c in changes:
            log(c)
    else:
        log('  (no field changes)')
    log('asset    : %s/%s/%s' % (RELEASE_DOWNLOAD_BASE, args.component_release, os.path.basename(out_zip)))
    if args.dry_run:
        log('(dry-run: nothing uploaded, preset untouched)')
    set_github_env(ver)
    return 0


if __name__ == '__main__':
    sys.exit(main())
