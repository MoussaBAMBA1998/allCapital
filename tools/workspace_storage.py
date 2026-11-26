#!/usr/bin/env python3
"""Measure the workspace and verify current backups; never deletes files."""
from __future__ import annotations
import argparse
import hashlib
import os
from pathlib import Path
import subprocess
import sys
import zipfile

WORKSPACE = Path(__file__).resolve().parents[2]
PROJECT = WORKSPACE / 'AllianceCapital'
SOURCE_BACKUP = WORKSPACE / 'AllianceCapital-UI-source.zip'
WINDOWS_PACKAGE = WORKSPACE / 'AllianceCapital-UI-Windows11-TEST.zip'
# Decimal 128 MB is more conservative than 128 MiB and the platform's approximate cap.
LIMIT = 128_000_000
FILE_LIMIT = 10_000
EXCLUDED = {'bin', 'obj', '.git', 'node_modules', '__pycache__'}

def current_files():
    for base in (PROJECT, WORKSPACE / 'uploads'):
        if not base.is_dir():
            raise FileNotFoundError(f'Required directory missing: {base}')
        for root, dirs, files in os.walk(base, followlinks=False):
            dirs[:] = [name for name in dirs if name not in EXCLUDED]
            for name in files:
                path = Path(root) / name
                if path.is_symlink():
                    raise RuntimeError(f'Symlink requires manual review: {path}')
                yield path
    sample = WORKSPACE / 'AllianceCapital-sample.db'
    if not sample.is_file():
        raise FileNotFoundError(f'Required test database missing: {sample}')
    yield sample

def usage():
    output = subprocess.check_output(['du', '-sb', str(WORKSPACE)], text=True)
    used = int(output.split()[0])
    count = sum(len(files) for _, _, files in os.walk(WORKSPACE, followlinks=False))
    print(f'Workspace: {used:,} bytes; files: {count:,} / {FILE_LIMIT:,}; conservative limit: {LIMIT:,} bytes')
    print(f'Remaining: {max(0, LIMIT-used):,} bytes; usage: {used/LIMIT*100:.1f}%')
    return used, count

def backup():
    files = sorted(current_files())
    estimate = sum(p.stat().st_size for p in files) + 2_000_000
    used, count = usage()
    if count + 1 > FILE_LIMIT:
        raise RuntimeError('Insufficient file-count headroom for a staged backup.')
    if used + estimate > LIMIT:
        raise RuntimeError(f'Insufficient workspace headroom to stage backup ({estimate:,} bytes estimated); inspect storage before proceeding.')
    temp = WORKSPACE / 'AllianceCapital-UI-source.zip.staging'
    if temp.exists():
        raise FileExistsError(f'Staging path already exists; inspect it manually: {temp}')
    try:
        with zipfile.ZipFile(temp, 'x', compression=zipfile.ZIP_DEFLATED, compresslevel=6) as archive:
            for path in files:
                archive.write(path, path.relative_to(WORKSPACE).as_posix())
        with zipfile.ZipFile(temp) as archive:
            if archive.testzip() is not None:
                raise RuntimeError('Staged source backup failed CRC verification')
            for path in files:
                name = path.relative_to(WORKSPACE).as_posix()
                if hashlib.sha256(path.read_bytes()).digest() != hashlib.sha256(archive.read(name)).digest():
                    raise RuntimeError(f'Staged source backup differs: {name}')
        os.replace(temp, SOURCE_BACKUP)
        print(f'Verified current source backup: {SOURCE_BACKUP.name} ({len(files)} files)')
    finally:
        if temp.exists():
            temp.unlink()  # Only the uniquely named staging file created by this command.

def verify():
    files = list(current_files())
    expected = {p.relative_to(WORKSPACE).as_posix(): p for p in files}
    with zipfile.ZipFile(SOURCE_BACKUP) as archive:
        names = {x.filename for x in archive.infolist() if not x.is_dir()}
        if archive.testzip() is not None:
            raise RuntimeError('Source backup ZIP is corrupt')
        missing = sorted(set(expected) - names)
        extra = sorted(names - set(expected))
        changed = [name for name, path in expected.items() if name in names and hashlib.sha256(path.read_bytes()).digest() != hashlib.sha256(archive.read(name)).digest()]
        if missing or extra or changed:
            print('Missing:', missing, '\nExtra:', extra, '\nChanged:', changed)
            raise RuntimeError('Source backup is not an exact copy of current protected files')
        print(f'Source backup: {len(expected)} protected files match')
    with zipfile.ZipFile(WINDOWS_PACKAGE) as archive:
        required = {'ac-win-test/AllianceCapital.Desktop.exe', 'ac-win-test/AllianceCapital.Desktop.dll', 'ac-win-test/AllianceCapital.Desktop.runtimeconfig.json',
                    'ac-win-test/hostfxr.dll', 'ac-win-test/hostpolicy.dll', 'ac-win-test/coreclr.dll', 'ac-win-test/System.Windows.Forms.dll',
                    'ac-win-test/e_sqlite3.dll', 'ac-win-test/Lancer-test.cmd', 'ac-win-test/Reinitialiser-test.cmd',
                    'ac-win-test/READ_ME_FIRST.txt', 'ac-win-test/testdata/sample.db'}
        missing = required - set(archive.namelist())
        if missing or archive.testzip() is not None:
            raise RuntimeError(f'Windows package missing required files or corrupt: {sorted(missing)}')
        print('Windows package: ZIP integrity and required entries verified (Windows execution not verified)')

def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['status', 'backup', 'verify'])
    args = parser.parse_args()
    try:
        if args.action == 'backup': backup()
        elif args.action == 'verify': verify()
        used, count = usage()
        return 2 if used > LIMIT or count > FILE_LIMIT else 0
    except (OSError, RuntimeError, zipfile.BadZipFile, subprocess.SubprocessError) as exc:
        print(f'Storage check failed: {exc}', file=sys.stderr)
        return 1

if __name__ == '__main__':
    sys.exit(main())
