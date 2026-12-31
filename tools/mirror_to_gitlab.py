#!/usr/bin/env python3
"""Mirror SteamLAN (GitHub) repo + release assets to GitLab.

v2.5: GitLab is the first fallback after GitHub direct for SteamLAN Manager.
This script keeps the GitLab side in sync:

  * git mirror:      push local HEAD (+ tags) to GitLab main at
                     https://gitlab.com/steamlan/SteamLAN.git (public repo,
                     anonymous raw access: https://gitlab.com/steamlan/SteamLAN/-/raw/main/...)
  * package mirror:  upload GitHub release assets to the GitLab Generic
                     Package Registry of project 90940117 (anonymous GET):
                     https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/<tag>/<file>

The manager maps GitHub URLs to these two forms:
  raw repo file   -> https://gitlab.com/steamlan/SteamLAN/-/raw/main/<path>
  release asset   -> https://gitlab.com/api/v4/projects/90940117/packages/generic/steamlan/<tag>/<file>

Token: env GITLAB_TOKEN, else the token file (default
D:\\SteamLANTest\\gitlab_token.txt, single line).  The token is never printed,
never written to .git/config and never committed.

Idempotent: files already present in the Generic Package Registry are skipped
(HEAD = 200), so running it again after a new release only uploads what is new.

Examples:
    python tools/mirror_to_gitlab.py                     # packages + git (default tags)
    python tools/mirror_to_gitlab.py --what packages
    python tools/mirror_to_gitlab.py --what git
    python tools/mirror_to_gitlab.py --tags components-v1,v2.5,v2.4,v2.3
    python tools/mirror_to_gitlab.py --dry-run
"""
import argparse
import hashlib
import json
import os
import subprocess
import sys
import tempfile
import urllib.error
import urllib.parse
import urllib.request

DEFAULT_TOKEN_FILE = r"D:\SteamLANTest\gitlab_token.txt"
DEFAULT_API_BASE = "https://gitlab.com/api/v4"
DEFAULT_PROJECT_ID = "90940117"
DEFAULT_PKG = "steamlan"
DEFAULT_TAGS = "components-v1,v2.5,v2.4,v2.3"
GITHUB_REPO = "fdvecbtwdh/SteamLAN"
GITLAB_REPO_WEB = "https://gitlab.com/steamlan/SteamLAN.git"


def die(msg):
    print("ERROR: " + msg, file=sys.stderr)
    sys.exit(2)


def read_token(args):
    tok = (os.environ.get("GITLAB_TOKEN") or "").strip()
    if not tok:
        tf = args.token_file
        if tf and os.path.isfile(tf):
            with open(tf, "r", encoding="utf-8-sig") as f:
                tok = f.read().strip()
    if not tok:
        die("no GitLab token (set GITLAB_TOKEN or create %s)" % args.token_file)
    if not tok.startswith("glpat-"):
        print("WARN: token does not start with glpat- (continuing)", file=sys.stderr)
    return tok


def redact(text, token):
    if not text or not token:
        return text
    return text.replace(token, "***")


def package_url(args, tag, name):
    api = args.api_base.rstrip("/")
    return "%s/projects/%s/packages/generic/%s/%s/%s" % (
        api,
        urllib.parse.quote(args.project_id, safe=""),
        urllib.parse.quote(args.pkg, safe=""),
        urllib.parse.quote(tag, safe=""),
        urllib.parse.quote(name, safe=""),
    )


def gh_release_assets(tag):
    """Return [{name, size, url}] for a GitHub release using gh (or REST)."""
    cmd = ["gh", "release", "view", tag, "-R", GITHUB_REPO, "--json", "assets"]
    try:
        out = subprocess.check_output(cmd, stderr=subprocess.STDOUT)
        data = json.loads(out.decode("utf-8"))
        return [{"name": a.get("name", ""), "size": int(a.get("size") or 0),
                 "url": a.get("url") or a.get("browserDownloadUrl") or ""}
                for a in data.get("assets", [])]
    except Exception as e:
        print("[gh] release view failed (%s); trying GitHub API" % str(e).splitlines()[0])
    req = urllib.request.Request(
        "https://api.github.com/repos/%s/releases/tags/%s" % (GITHUB_REPO, urllib.parse.quote(tag)),
        headers={"Accept": "application/vnd.github+json", "User-Agent": "SteamLAN-mirror"})
    tok = os.environ.get("GITHUB_TOKEN") or os.environ.get("GH_TOKEN")
    if tok:
        req.add_header("Authorization", "Bearer " + tok)
    with urllib.request.urlopen(req, timeout=60) as r:
        data = json.loads(r.read().decode("utf-8"))
    return [{"name": a.get("name", ""), "size": int(a.get("size") or 0),
             "url": a.get("browser_download_url") or ""} for a in data.get("assets", [])]


def download_asset(tag, name, dest_dir):
    """Download a GitHub release asset with gh; fallback to plain HTTPS."""
    dest = os.path.join(dest_dir, name)
    if os.path.isfile(dest) and os.path.getsize(dest) > 0:
        return dest
    cmd = ["gh", "release", "download", tag, "-R", GITHUB_REPO, "-D", dest_dir, "-p", name, "--clobber"]
    try:
        subprocess.check_call(cmd)
        if os.path.isfile(dest):
            return dest
    except Exception as e:
        print("[gh] download failed for %s (%s); trying HTTPS" % (name, str(e).splitlines()[0]))
    url = "https://github.com/%s/releases/download/%s/%s" % (
        GITHUB_REPO, urllib.parse.quote(tag), urllib.parse.quote(name))
    req = urllib.request.Request(url, headers={"User-Agent": "SteamLAN-mirror"})
    with urllib.request.urlopen(req, timeout=300) as r, open(dest + ".part", "wb") as f:
        while True:
            b = r.read(1 << 20)
            if not b:
                break
            f.write(b)
    os.replace(dest + ".part", dest)
    return dest


def sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as f:
        for b in iter(lambda: f.read(1 << 20), b""):
            h.update(b)
    return h.hexdigest()


def package_exists(url, token):
    """HEAD (then ranged GET) to see whether the generic package file exists."""
    req = urllib.request.Request(url, method="HEAD", headers={"PRIVATE-TOKEN": token,
                                                             "User-Agent": "SteamLAN-mirror"})
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            return r.status == 200, r.headers.get("Content-Length")
    except urllib.error.HTTPError as e:
        if e.code == 404:
            return False, None
        # HEAD might not be allowed; try a small ranged GET below
    except Exception:
        pass
    req = urllib.request.Request(url, headers={"PRIVATE-TOKEN": token, "Range": "bytes=0-0",
                                               "User-Agent": "SteamLAN-mirror"})
    try:
        with urllib.request.urlopen(req, timeout=60) as r:
            r.read(1)
            cr = r.headers.get("Content-Range") or ""
            total = cr.split("/")[-1] if "/" in cr else r.headers.get("Content-Length")
            return True, total
    except urllib.error.HTTPError as e:
        if e.code == 404:
            return False, None
        raise


def upload_package(url, token, path, retries=2):
    size = os.path.getsize(path)
    attempt = 0
    while True:
        attempt += 1
        try:
            with open(path, "rb") as f:
                req = urllib.request.Request(url, data=f, method="PUT", headers={
                    "PRIVATE-TOKEN": token,
                    "Content-Type": "application/octet-stream",
                    "Content-Length": str(size),
                    "User-Agent": "SteamLAN-mirror",
                })
                with urllib.request.urlopen(req, timeout=600) as r:
                    body = r.read(2000).decode("utf-8", "replace")
                    if r.status not in (200, 201):
                        raise RuntimeError("HTTP %s: %s" % (r.status, body[:300]))
                    return body
        except Exception as e:
            if attempt > retries:
                raise
            print("[retry %d] %s" % (attempt, redact(str(e), token)))
            import time
            time.sleep(3 * attempt)


def do_packages(args, token):
    tags = [t.strip() for t in (args.tags or "").split(",") if t.strip()]
    if not tags:
        print("no tags to mirror")
        return 0
    total_ok = skipped = uploaded = failed = 0
    for tag in tags:
        try:
            assets = gh_release_assets(tag)
        except Exception as e:
            print("[%s] cannot list GitHub release assets: %s" % (tag, e))
            failed += 1
            continue
        if not assets:
            print("[%s] no assets" % tag)
            continue
        print("[%s] %d asset(s)" % (tag, len(assets)))
        tmp = tempfile.mkdtemp(prefix="steamlan_gl_")
        try:
            for a in assets:
                name = a["name"]
                if not name:
                    continue
                url = package_url(args, tag, name)
                total_ok += 1
                try:
                    exists, clen = package_exists(url, token)
                    if exists and not args.force:
                        print("  [skip] %s/%s (exists%s)" % (
                            tag, name, ", size=%s" % clen if clen else ""))
                        skipped += 1
                        continue
                    if args.dry_run:
                        print("  [dry-run][upload] %s/%s (%d B) -> %s" % (tag, name, a["size"], url))
                        continue
                    path = download_asset(tag, name, tmp)
                    got = os.path.getsize(path)
                    if a["size"] and got != a["size"]:
                        raise RuntimeError("size mismatch after gh download: %d != %d" % (got, a["size"]))
                    sha = sha256_file(path)
                    print("  [upload] %s/%s (%d B, sha256 %s) -> %s" % (tag, name, got, sha[:16], url))
                    upload_package(url, token, path)
                    uploaded += 1
                    print("  [ok] %s/%s" % (tag, name))
                except Exception as e:
                    failed += 1
                    print("  [FAIL] %s/%s: %s" % (tag, name, redact(str(e), token)))
        finally:
            try:
                for f in os.listdir(tmp):
                    os.remove(os.path.join(tmp, f))
                os.rmdir(tmp)
            except Exception:
                pass
    print("packages: total=%d uploaded=%d skipped=%d failed=%d" % (total_ok, uploaded, skipped, failed))
    return 0 if failed == 0 else 1


def do_git(args, token):
    url = "https://oauth2:%s@gitlab.com/steamlan/SteamLAN.git" % urllib.parse.quote(token, safe="")
    cmd = ["git", "-C", args.repo_dir, "-c", "credential.helper=", "push", "--porcelain", url,
           "%s:refs/heads/main" % args.source_ref]
    if not args.no_tags:
        cmd.append("--tags")
    if args.dry_run:
        print("[dry-run][git] " + " ".join(cmd).replace(token, "***"))
        return 0
    env = dict(os.environ)
    env["GIT_TERMINAL_PROMPT"] = "0"
    proc = subprocess.run(cmd, stdout=subprocess.PIPE, stderr=subprocess.STDOUT, env=env)
    out = redact(proc.stdout.decode("utf-8", "replace"), token)
    print("[git] " + out.strip().replace("\n", "\n[git] "))
    print("git push to %s: rc=%d" % (GITLAB_REPO_WEB, proc.returncode))
    return 0 if proc.returncode == 0 else 1


def main():
    ap = argparse.ArgumentParser(description="Mirror SteamLAN to GitLab (v2.5 first fallback source)")
    ap.add_argument("--what", choices=["packages", "git", "all"], default="all",
                    help="what to mirror (default: all)")
    ap.add_argument("--tags", default=os.environ.get("STEAMLAN_MIRROR_TAGS", DEFAULT_TAGS),
                    help="comma separated GitHub release tags (default: %s)" % DEFAULT_TAGS)
    ap.add_argument("--pkg", default=os.environ.get("GITLAB_PKG", DEFAULT_PKG),
                    help="Generic Package Registry package name (default: %s)" % DEFAULT_PKG)
    ap.add_argument("--project-id", default=os.environ.get("GITLAB_PROJECT_ID", DEFAULT_PROJECT_ID),
                    help="GitLab project id (default: %s)" % DEFAULT_PROJECT_ID)
    ap.add_argument("--api-base", default=os.environ.get("GITLAB_API_BASE", DEFAULT_API_BASE),
                    help="GitLab API base (default: %s)" % DEFAULT_API_BASE)
    ap.add_argument("--token-file", default=os.environ.get("GITLAB_TOKEN_FILE", DEFAULT_TOKEN_FILE),
                    help="file with a single-line GitLab token (default: %s)" % DEFAULT_TOKEN_FILE)
    ap.add_argument("--repo-dir", default=os.path.dirname(os.path.dirname(os.path.abspath(__file__))),
                    help="local git repository for --what git (default: repo root)")
    ap.add_argument("--source-ref", default=os.environ.get("STEAMLAN_MIRROR_SOURCE_REF", "HEAD"),
                    help="local ref pushed to GitLab main (default: HEAD)")
    ap.add_argument("--no-tags", action="store_true", help="git push: main only, skip tags")
    ap.add_argument("--force", action="store_true", help="packages: re-upload even if present")
    ap.add_argument("--dry-run", action="store_true", help="print actions without uploading/pushing")
    args = ap.parse_args()

    if args.what == "git":
        # git push only needs the token; don't require it for --dry-run
        token = read_token(args) if not args.dry_run else (os.environ.get("GITLAB_TOKEN") or "").strip()
        if args.dry_run and not token:
            token = "***"
        return do_git(args, token)

    token = read_token(args)
    rc = 0
    if args.what in ("packages", "all"):
        rc = do_packages(args, token) or rc
    if args.what in ("git", "all") and not args.dry_run:
        rc = do_git(args, token) or rc
    elif args.what == "all" and args.dry_run:
        print("[dry-run][git] would push main + tags to " + GITLAB_REPO_WEB)
    return rc


if __name__ == "__main__":
    sys.exit(main())
