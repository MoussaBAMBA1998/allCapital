#!/usr/bin/env python3
"""Static preflight only; it cannot establish Windows execution or installation correctness."""
import argparse
import hashlib
import json
import struct
from pathlib import Path

REQUIRED = (
    "AllianceCapital.Desktop.exe", "AllianceCapital.Desktop.dll",
    "AllianceCapital.Desktop.deps.json", "AllianceCapital.Desktop.runtimeconfig.json",
    "AllianceCapital.Application.dll", "AllianceCapital.Domain.dll", "AllianceCapital.Infrastructure.dll",
    "hostfxr.dll", "hostpolicy.dll", "coreclr.dll", "System.Windows.Forms.dll",
    "Microsoft.Data.Sqlite.dll", "SQLitePCLRaw.batteries_v2.dll", "e_sqlite3.dll",
    "PDFtoImage.dll", "pdfium.dll", "SkiaSharp.dll", "libSkiaSharp.dll", "PhoneNumbers.dll",
)
NATIVE = ("AllianceCapital.Desktop.exe", "hostfxr.dll", "hostpolicy.dll", "coreclr.dll", "e_sqlite3.dll", "pdfium.dll", "libSkiaSharp.dll")

def pe_x64(path):
    with path.open("rb") as stream:
        header = stream.read(64)
        if len(header) < 64 or header[:2] != b"MZ":
            return False
        offset = struct.unpack_from("<I", header, 60)[0]
        if offset > 16 * 1024 * 1024:
            return False
        stream.seek(offset)
        pe = stream.read(6)
    return len(pe) == 6 and pe[:4] == b"PE\0\0" and struct.unpack_from("<H", pe, 4)[0] == 0x8664

def sha256(path):
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("publish_dir", type=Path)
    args = parser.parse_args()
    root = args.publish_dir.resolve(strict=True)
    if not root.is_dir():
        raise SystemExit("Not a directory")
    files = list(root.rglob("*"))
    if any(p.is_symlink() for p in files):
        raise SystemExit("Symbolic links/reparse-like publish entries must be investigated")
    missing = [name for name in REQUIRED if not (root / name).is_file()]
    if missing:
        raise SystemExit("Missing required files: " + ", ".join(missing))
    bad = [name for name in NATIVE if not pe_x64(root / name)]
    if bad:
        raise SystemExit("Not a Windows x64 PE: " + ", ".join(bad))
    forbidden = [str(p.relative_to(root)) for p in files if p.is_file() and (p.suffix.lower() in {".db", ".sqlite", ".sqlite3", ".acbackup"} or "testdata" in (part.lower() for part in p.relative_to(root).parts))]
    if forbidden:
        raise SystemExit("Unexpected database, backup or test data in publish: " + ", ".join(forbidden))
    config = json.loads((root / "AllianceCapital.Desktop.runtimeconfig.json").read_text(encoding="utf-8"))
    frameworks = {f["name"]: f["version"] for f in config["runtimeOptions"].get("includedFrameworks", [])}
    for name in ("Microsoft.NETCore.App", "Microsoft.WindowsDesktop.App"):
        if not frameworks.get(name, "").startswith("10."):
            raise SystemExit("Missing included .NET 10 framework: " + name)
    count = sum(p.is_file() for p in files)
    size = sum(p.stat().st_size for p in files if p.is_file())
    print(f"Static preflight OK: {count} files, {size} bytes; included frameworks: {frameworks}")
    print("Desktop executable SHA-256:", sha256(root / "AllianceCapital.Desktop.exe"))
    print("NOT verified: runtime launch, full native imports, embedded logo, shortcuts, installer, Windows behavior or user data.")

if __name__ == "__main__":
    main()
