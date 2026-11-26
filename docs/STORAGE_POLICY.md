# AllianceCapital — workspace storage policy

The workspace limit is approximately 128 MB / 10,000 files. For operational checks use the more conservative **128,000,000-byte** threshold. Limits and snapshot exclusions may change; the platform's reported quota is authoritative. Only files under `/home/user` persist across turns, and snapshots are best-effort.

## Before and after every major task

1. Run `python3 tools/workspace_storage.py status` from the project and record bytes, files and remaining headroom in the milestone report. Do this before installing an SDK, restoring packages, building, publishing or making archives.
2. Estimate temporary and final space for the actual operation. Check free space separately for any scratch filesystem (`df -h /tmp /dev/shm`). If insufficient, stop and report the constraint; do not delete protected material to make room.
3. Use scratch storage outside the workspace for regenerable SDKs, NuGet caches and publish output when feasible. Such scratch storage is not persistent: never put the only copy of source, test data, assets or deliverables there. Check scratch capacity and execution permissions first.
4. Reuse an SDK/package cache or build output within a task when it saves work and remains within the available capacity. Do not retain extracted SDKs, package caches or publish directories at the milestone boundary unless explicitly required and budgeted.
5. After verification, inventory cleanup candidates and identify the exact paths and why each is regenerable. Remove only confirmed build `bin`/`obj`, temporary publish directories, caches or explicitly superseded generated archives. Never remove project source, project files, specifications, schema/migrations, tests, the sample database or required assets. Do not assume an unknown file is disposable.
6. Keep one current, integrity-checked Windows test ZIP and one current source backup archive. Before replacing an existing archive, stage and verify the replacement and ensure there is enough headroom; never destroy the only verified copy first. The Windows ZIP must retain its isolated test database and instructions.
7. Run `python3 tools/workspace_storage.py backup` after source changes, then `python3 tools/workspace_storage.py verify`. The source backup includes project files, uploaded specifications and the standalone sample database; `bin`/`obj` and caches are excluded. The tool refuses to stage a backup when conservative headroom is insufficient and never automatically cleans files.
8. Re-run `status` at the end, and report the exact usage, remaining capacity, files removed, build/test results and any validation limitations. Ensure usage is under both the byte and file-count limits. The monitor's status check returns nonzero when above the conservative byte or file-count limit; inspect platform warnings for any stricter limit.

## Build and reproducibility

The project pins .NET SDK `10.0.403` via `global.json` and direct NuGet versions in project files. Temporary SDK/cache cleanup requires those tools and packages to be restored for a future build; an Internet connection or a separate trusted offline package source is needed for restoration. Direct versions are pinned, but a full transitive package lock and offline dependency bundle are not yet present; do not claim fully reproducible or offline builds until those are established. The packaged Windows application is self-contained and remains offline at runtime.

Do not infer that a ZIP is runnable from its CRC alone. Check required files, seed database, Windows x64 target, and where available run the package on Windows 11. Retain a valid previous package until a new package passes appropriate checks; do not delete it merely to make room for an unverified candidate. The final end-of-milestone archive count is one of each only after replacement is verified.

## Source-of-truth and unknown omissions

`AllianceCapital/` is the working source; the source ZIP is a backup, not a replacement. Archive verification proves equality with the current files included in the backup, not that an earlier snapshot never omitted an unknown file. A snapshot warning that does not provide a missing-file manifest cannot be resolved by guessing: report the limitation and seek a manifest or separate backup if essential material is suspected.
