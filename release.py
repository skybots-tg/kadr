"""
Publishes a release: builds dist/Kadr.exe, describes it in dist/update.json and puts both on GitHub.

    python release.py notes.md [--dry-run]

The version comes from Kadr.csproj; the commit checked out must already be on origin/main.
Installed copies read update.json from github.com, which has no hourly limit, unlike the API.
"""
import hashlib, json, re, subprocess, sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent
DIST = ROOT / "dist"


def run(*cmd):
    return subprocess.run(cmd, cwd=ROOT, check=True, capture_output=True, text=True, encoding="utf-8").stdout.strip()


def main():
    dry = "--dry-run" in sys.argv
    args = [a for a in sys.argv[1:] if a != "--dry-run"]
    if len(args) != 1:
        sys.exit(__doc__)
    notes_file = Path(args[0]).resolve()
    notes = notes_file.read_text(encoding="utf-8")
    version = re.search(r"<Version>(\d+\.\d+\.\d+)</Version>", (ROOT / "Kadr.csproj").read_text(encoding="utf-8"))[1]
    tag = "v" + version

    commit = run("git", "rev-parse", "HEAD")
    if not dry:
        run("git", "fetch", "-q", "origin")
        if run("git", "status", "--porcelain", "--untracked-files=no"):
            sys.exit("uncommitted changes: the release must be what is in the repository")
        if subprocess.run(["git", "merge-base", "--is-ancestor", commit, "origin/main"], cwd=ROOT).returncode:
            sys.exit("this commit is not on origin/main yet")

    subprocess.run(["dotnet", "publish", "Kadr.csproj", "-c", "Release", "-r", "win-x64", "--self-contained", "true",
                    "-p:PublishSingleFile=true", "-p:IncludeNativeLibrariesForSelfExtract=true",
                    "-p:EnableCompressionInSingleFile=true", "-o", "dist", "-v", "q", "-clp:ErrorsOnly"], cwd=ROOT, check=True)
    exe = DIST / "Kadr.exe"
    data = exe.read_bytes()
    manifest = DIST / "update.json"
    manifest.write_text(json.dumps({"version": version, "size": len(data), "sha256": hashlib.sha256(data).hexdigest(), "notes": notes},
                                   ensure_ascii=False, indent=2), encoding="utf-8")
    print(f"{tag}: {len(data)} bytes, {manifest.name} written")
    if dry:
        return
    # gh uploads into a draft and publishes last, so nobody meets a release without its files
    print(run("gh", "release", "create", tag, str(exe), str(manifest), "--target", commit, "--title", f"Кадр {version}",
              "--notes-file", str(notes_file), "--latest"))


if __name__ == "__main__":
    main()
