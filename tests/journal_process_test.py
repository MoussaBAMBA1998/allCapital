#!/usr/bin/env python3
"""Fictitious-data process tests for the isolated journal, not a restore/crash-safety proof.
Usage: python3 tests/journal_process_test.py /absolute/path/to/probe.dll
"""
import os, secrets, subprocess, sys, tempfile, uuid
probe = os.path.abspath(sys.argv[1])
key = secrets.token_hex(32)
profile = str(uuid.uuid4())
with tempfile.TemporaryDirectory(prefix='ac-journal-proc-') as temp:
    path = os.path.join(temp, 'journal.db')
    def command(action): return ['dotnet', probe, action, path, profile, key]
    def run(action): return subprocess.run(command(action), check=True, capture_output=True, text=True, timeout=30).stdout.strip()
    run('create')
    with subprocess.Popen(command('append-and-hold'), stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True) as p:
        assert p.stdout.readline().strip() == 'COMMITTED'
        p.kill(); p.wait(timeout=10)
    assert run('verify') == '1'
    processes = [subprocess.Popen(command('append'), stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True) for _ in range(2)]
    for p in processes:
        stdout, stderr = p.communicate(timeout=30)
        assert p.returncode == 0 and stdout.strip() == 'COMMITTED', (stdout, stderr)
    assert run('verify') == '3'
    print('PASS: forced termination after journal commit; two concurrent append processes; reopened journal (3 events)')
