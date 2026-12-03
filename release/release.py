"""
Daily Seeds release script (run locally: the build needs the game's assemblies).

    python release/release.py 0.2.0                 # release
    python release/release.py 0.2.0 --prerelease    # test build (GitHub pre-release, still published to the stores)
    python release/release.py 0.2.0 --dry-run       # build and package only, no GitHub release

Steps:
  1. Checks: version matches Plugin.cs (ModInfo.Version) and the .csproj, working tree is clean and
     pushed, the tag is free.
  2. Builds DailySeeds in Release (without copying into the game).
  3. Packages into release/out/<version>/:
       DailySeeds.zip              GitHub / Nexus (folder for BepInEx/plugins)
       DailySeeds-thunderstore.zip Thunderstore (DLL only + icon.png, manifest.json, README.md)
     No version in the names: releases/latest/download/DailySeeds.zip is a stable link.
  4. Creates the GitHub release v<version> with both zips. Notes come from CHANGELOG.md
     ("## <version>" section) or --notes. Publishing the release starts .github/workflows/publish.yml,
     which uploads to Nexus Mods and Thunderstore. Targets: release/packages.json.
"""
import argparse
import glob
import json
import os
import re
import shutil
import subprocess
import sys
import zipfile

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "release", "out")
with open(os.path.join(ROOT, "release", "packages.json"), encoding="utf-8") as _f:
    CFG = json.load(_f)
PROJECT = CFG["project"]
ASSEMBLY = CFG["assembly"]
TAG_PREFIX = CFG["tag_prefix"]
GH_FALLBACK = r"C:\Program Files\GitHub CLI\gh.exe"


def fail(msg):
    print("ERROR: " + msg, file=sys.stderr)
    sys.exit(1)


def run(cmd, capture=False):
    print("> " + " ".join(cmd))
    r = subprocess.run(cmd, cwd=ROOT, text=True, capture_output=capture)
    if r.returncode != 0:
        if capture:
            print(r.stdout + r.stderr, file=sys.stderr)
        fail("command failed: " + " ".join(cmd))
    return r.stdout if capture else None


def git(*args):
    return run(["git", *args], capture=True).strip()


def gh_path():
    found = shutil.which("gh")
    if found:
        return found
    if os.path.exists(GH_FALLBACK):
        return GH_FALLBACK
    fail("GitHub CLI not found. Install it (winget install GitHub.cli) and run: gh auth login")


def read(path):
    with open(os.path.join(ROOT, path), encoding="utf-8") as f:
        return f.read()


def check_versions(version):
    plugin = read(os.path.join(PROJECT, "src", "Plugin.cs"))
    m = re.search(r'const string Version\s*=\s*"([^"]+)"', plugin)
    if not m or m.group(1) != version:
        fail(f"{PROJECT}/src/Plugin.cs has Version {m.group(1) if m else '?'}, expected {version}")
    csproj = read(os.path.join(PROJECT, PROJECT + ".csproj"))
    m = re.search(r"<Version>([^<]+)</Version>", csproj)
    if not m or m.group(1) != version:
        fail(f"{PROJECT}.csproj has Version {m.group(1) if m else '?'}, expected {version}")


def png_size(path):
    with open(path, "rb") as f:
        head = f.read(24)
    if head[:8] != b"\x89PNG\r\n\x1a\n":
        return None
    return int.from_bytes(head[16:20], "big"), int.from_bytes(head[20:24], "big")


def check_icon():
    """Thunderstore takes only a 256x256 PNG; a larger square icon is scaled down when packaging."""
    path = os.path.join(ROOT, CFG["thunderstore"]["icon"])
    if not os.path.exists(path):
        fail(f"Thunderstore icon missing: {CFG['thunderstore']['icon']} (square PNG, 256x256 or larger)")
    size = png_size(path)
    if not size or size[0] != size[1] or size[0] < 256:
        fail(f"{CFG['thunderstore']['icon']} must be a square PNG of at least 256x256 (is {size})")


def icon_256(outdir):
    """The icon as 256x256 PNG bytes (scaled with Windows' System.Drawing when it is larger)."""
    src = os.path.join(ROOT, CFG["thunderstore"]["icon"])
    if png_size(src) == (256, 256):
        return open(src, "rb").read()
    dst = os.path.join(outdir, "icon-256.png")
    ps = ("Add-Type -AssemblyName System.Drawing; "
          f"$s = [System.Drawing.Image]::FromFile('{src}'); "
          "$b = New-Object System.Drawing.Bitmap 256, 256; "
          "$g = [System.Drawing.Graphics]::FromImage($b); "
          "$g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic; "
          "$g.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality; "
          "$g.DrawImage($s, 0, 0, 256, 256); "
          f"$b.Save('{dst}', [System.Drawing.Imaging.ImageFormat]::Png); "
          "$g.Dispose(); $b.Dispose(); $s.Dispose()")
    run(["powershell", "-NoProfile", "-Command", ps])
    if png_size(dst) != (256, 256):
        fail("could not scale the icon to 256x256")
    data = open(dst, "rb").read()
    os.remove(dst)
    return data


def changelog_section(version):
    if not os.path.exists(os.path.join(ROOT, "CHANGELOG.md")):
        return None
    m = re.search(r"^## +" + re.escape(version) + r"[^\n]*\n(.*?)(?=^## |\Z)", read("CHANGELOG.md"), re.S | re.M)
    return m.group(1).strip() if m else None


def build():
    run(["dotnet", "build", PROJECT, "-c", "Release", "-nologo", "-v", "q", "-p:DeployToGame=false"])
    out = os.path.join(ROOT, PROJECT, "bin", "Release", "net48")
    files = [os.path.join(out, ASSEMBLY + ext) for ext in (".dll", ".pdb")]
    for f in files:
        if not os.path.exists(f):
            fail("build output missing: " + f)
    return files


def package(version, files, outdir):
    entries = [(f"{ASSEMBLY}/{os.path.basename(f)}", f) for f in files]
    for art in sorted(glob.glob(os.path.join(ROOT, PROJECT, "assets", "*.png"))):
        entries.append((f"{ASSEMBLY}/assets/{os.path.basename(art)}", art))
    for doc in ("README.md", "LICENSE", "CHANGELOG.md"):
        entries.append((f"{ASSEMBLY}/{doc}", os.path.join(ROOT, doc)))

    plain = os.path.join(outdir, CFG["assets"]["plain"])
    with zipfile.ZipFile(plain, "w", zipfile.ZIP_DEFLATED) as z:
        for arc, src in entries:
            z.write(src, arc)
    print("  " + os.path.relpath(plain, ROOT))
    for arc, _ in entries:
        print("    " + arc)

    # Thunderstore: only the plugin DLL in its folder, plus the package files at the zip root
    # (the documentation is the package README; extra files got the first upload rejected).
    ts = CFG["thunderstore"]
    manifest = {
        "name": ts["name"],
        "version_number": version,
        "website_url": ts["website_url"],
        "description": ts["description"],
        "dependencies": ts["dependencies"],
    }
    if len(ts["description"]) > 250:
        fail("Thunderstore description is longer than 250 characters")
    store = os.path.join(outdir, CFG["assets"]["thunderstore"])
    with zipfile.ZipFile(store, "w", zipfile.ZIP_DEFLATED) as z:
        dll = f"{ASSEMBLY}/{ASSEMBLY}.dll"
        z.write(dict(entries)[dll], dll)
        z.writestr("icon.png", icon_256(outdir))
        z.writestr("manifest.json", json.dumps(manifest, indent=2))
        z.writestr("README.md", read(ts["readme"]).encode("utf-8"))
    print("  " + os.path.relpath(store, ROOT))
    return [plain, store]


def main():
    ap = argparse.ArgumentParser(description="Build, package and release Daily Seeds.")
    ap.add_argument("version", help="x.y.z, without prefix")
    ap.add_argument("--notes", help="file with release notes (default: CHANGELOG.md section)")
    ap.add_argument("--prerelease", action="store_true", help="mark the GitHub release as a pre-release (test build)")
    ap.add_argument("--dry-run", action="store_true", help="build and package only, no GitHub release")
    args = ap.parse_args()

    version = args.version
    if not re.fullmatch(r"\d+\.\d+\.\d+", version):
        fail("version must look like 1.2.3 (Thunderstore needs plain x.y.z)")
    check_versions(version)
    check_icon()

    if args.notes:
        with open(args.notes, encoding="utf-8") as f:
            notes = f.read().strip()
    else:
        notes = changelog_section(version)
    if not notes:
        fail(f"no release notes: add a '## {version}' section to CHANGELOG.md or pass --notes")

    tag = TAG_PREFIX + version
    gh = None
    if not args.dry_run:
        gh = gh_path()
        run([gh, "auth", "status"], capture=True)
        if git("status", "--porcelain"):
            fail("working tree has uncommitted changes: commit and push first")
        git("fetch", "origin")
        branch = git("rev-parse", "--abbrev-ref", "HEAD")
        if git("rev-parse", "HEAD") != git("rev-parse", f"origin/{branch}"):
            fail(f"HEAD is not pushed to origin/{branch}")
        if git("tag", "--list", tag) or git("ls-remote", "--tags", "origin", tag):
            fail(f"tag {tag} already exists")

    outdir = os.path.join(OUT, version)
    if os.path.isdir(outdir):
        shutil.rmtree(outdir)
    os.makedirs(outdir)

    print(f"\n== Daily Seeds {version}")
    archives = package(version, build(), outdir)

    if args.dry_run:
        print(f"\nDry run: the package is in {os.path.relpath(outdir, ROOT)}. Nothing was released.")
        return

    notes_file = os.path.join(outdir, "notes.md")
    with open(notes_file, "w", encoding="utf-8") as f:
        f.write(notes + "\n")
    cmd = [gh, "release", "create", tag, *archives,
           "--title", f"{CFG['release_title']} {version}" + (" (test build)" if args.prerelease else ""),
           "--notes-file", notes_file, "--target", git("rev-parse", "HEAD")]
    if args.prerelease:
        cmd.append("--prerelease")
    run(cmd)
    print("\nRelease created: " + run([gh, "release", "view", tag, "--json", "url", "-q", ".url"], capture=True).strip())
    print("The publish workflow uploads it to Nexus Mods and Thunderstore:")
    print("  " + run([gh, "repo", "view", "--json", "url", "-q", ".url"], capture=True).strip() + "/actions")


if __name__ == "__main__":
    main()
