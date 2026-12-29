#!/usr/bin/env python3
"""Fetch a game's DLC appid list from the Steam store API.

Used to fill the `dlc` field of a SteamLAN preset (docs/manager.md §15.5):

    python tools/fetch_dlc_list.py 394360
    -> ["4758580=...", "4758590=...", ...]   (id=name lines for steam_settings/configs.app.ini)

How it works:
  1. GET https://store.steampowered.com/api/appdetails?appids=<appid>&l=english&cc=us
     -> data.dlc = [dlc appid, ...]
  2. For each DLC id, GET appdetails?appids=<id>&filters=basic -> data.name (optional, --no-names to skip)
  3. Print a JSON array of "id=name" (or just "id" with --no-names) lines.

Proxy: uses env HTTPS_PROXY / HTTP_PROXY / STEAMLAN_PROXY if set.
Results are cached under %TEMP%/steamlan_dlc_cache/ (or /tmp) for 7 days.
"""
import argparse
import json
import os
import sys
import time
import urllib.parse
import urllib.request

API = 'https://store.steampowered.com/api/appdetails'
CACHE_DIR = os.path.join(
    os.environ.get('TEMP') or os.environ.get('TMPDIR') or '/tmp', 'steamlan_dlc_cache')
CACHE_TTL = 7 * 24 * 3600


def fetch_json(url, timeout=15):
    req = urllib.request.Request(url, headers={'User-Agent': 'SteamLAN-tools/1'})
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return json.loads(r.read().decode('utf-8', 'replace'))


def cached_appdetails(appid, filters=''):
    os.makedirs(CACHE_DIR, exist_ok=True)
    key = '%s_%s.json' % (appid, filters or 'full')
    path = os.path.join(CACHE_DIR, key)
    if os.path.isfile(path) and time.time() - os.path.getmtime(path) < CACHE_TTL:
        try:
            return json.load(open(path, encoding='utf-8'))
        except Exception:
            pass
    url = '%s?appids=%s&l=english&cc=us' % (API, urllib.parse.quote(str(appid)))
    if filters:
        url += '&filters=' + urllib.parse.quote(filters)
    data = fetch_json(url)
    try:
        json.dump(data, open(path, 'w', encoding='utf-8'), ensure_ascii=False)
    except Exception:
        pass
    return data


def app_data(appid, filters=''):
    j = cached_appdetails(appid, filters)
    entry = j.get(str(appid)) if isinstance(j, dict) else None
    if not entry or not entry.get('success'):
        return None
    return entry.get('data')


def main():
    try:
        sys.stdout.reconfigure(encoding='utf-8')
    except Exception:
        pass
    ap = argparse.ArgumentParser(description='Fetch a Steam game DLC appid list (for SteamLAN preset `dlc`).')
    ap.add_argument('appid', help='base game appid, e.g. 394360')
    ap.add_argument('--no-names', action='store_true', help='only ids, skip per-DLC name lookup')
    ap.add_argument('--unlock-all', action='store_true', help='note only: emit ids even if base app has no dlc array?')
    args = ap.parse_args()

    data = app_data(args.appid)
    if data is None:
        sys.exit('appdetails failed for %s' % args.appid)
    ids = data.get('dlc') or []
    out = []
    for did in ids:
        s = str(did)
        if not args.no_names:
            dd = app_data(s, 'basic')
            if dd and dd.get('name'):
                s = '%s=%s' % (s, dd['name'])
        out.append(s)
    sys.stderr.write('%s (%s): %d DLC\n' % (data.get('name', '?'), args.appid, len(out)))
    print(json.dumps(out, ensure_ascii=False, indent=2))


if __name__ == '__main__':
    main()
