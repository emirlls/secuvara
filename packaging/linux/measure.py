#!/usr/bin/env python3
"""Measures an installed Secuvara: idle load, then log lines at a constant rate with attacks in between.

Needs root and a machine without a real nginx, because it writes the access log. Never run this on a
server you use. Usage: measure.py [seconds] [lines per second]
"""
import json
import os
import sqlite3
import subprocess
import sys
import threading
import time

DURATION = int(sys.argv[1]) if len(sys.argv) > 1 else 600
RATE = int(sys.argv[2]) if len(sys.argv) > 2 else 500
IDLE_SECONDS = int(os.environ.get("IDLE", "60"))
ATTACK_INTERVAL = 5
LOG = "/var/log/nginx/access.log"
DATABASE = "/var/lib/secuvara/secuvara.db"
PROGRAMS = ("secuvara-server", "secuvara-sensor")


def find(program):
    return subprocess.check_output(["systemctl", "show", "--property=MainPID", "--value", program], text=True).strip()


def cpu_seconds(pid):
    with open(f"/proc/{pid}/stat") as stat:
        fields = stat.read().rpartition(")")[2].split()
    return (int(fields[11]) + int(fields[12])) / os.sysconf("SC_CLK_TCK")


def memory_megabytes(pid):
    with open(f"/proc/{pid}/status") as status:
        return next(int(line.split()[1]) / 1024 for line in status if line.startswith("VmRSS"))


def usage(seconds):
    pids = [find(program) for program in PROGRAMS]
    before = [cpu_seconds(pid) for pid in pids]
    time.sleep(seconds)
    for program, pid, start in zip(PROGRAMS, pids, before):
        cpu = (cpu_seconds(pid) - start) / seconds * 100
        print(f"  {program}: {memory_megabytes(pid):.0f} MB, {cpu:.2f}% of one core", flush=True)


def line(address, path, status):
    now = time.strftime("%d/%b/%Y:%H:%M:%S +0000", time.gmtime())
    return f'{address} - - [{now}] "GET {path} HTTP/1.1" {status} 153 "-" "Mozilla/5.0"\n'


def address(prefix, number):
    return f"{prefix}.{number >> 16 & 255}.{number >> 8 & 255}.{number & 255}"


def incidents():
    output = subprocess.run(["secuvara", "incidents", "list", "--json"], capture_output=True, text=True).stdout
    return {incident.get("sourceIp") for incident in json.loads(output)["incidents"]}


def watch(attacks, delays, done):
    while not done.is_set() or attacks:
        now = time.monotonic()
        seen = incidents()
        for source in [source for source in list(attacks) if source in seen]:
            delays.append(time.monotonic() - attacks.pop(source))
        for source in [source for source, start in list(attacks.items()) if now - start > 60]:
            del attacks[source]
        time.sleep(0.25)


print(f"Idle for {IDLE_SECONDS} s:", flush=True)
usage(IDLE_SECONDS)

os.makedirs(os.path.dirname(LOG), exist_ok=True)
open(LOG, "a").close()
time.sleep(40)  # The sensor looks for new logs once in a while.

attacks, delays, done = {}, [], threading.Event()
watcher = threading.Thread(target=watch, args=(attacks, delays, done))
watcher.start()
print(f"{RATE} lines a second for {DURATION} s:", flush=True)
report = threading.Thread(target=usage, args=(DURATION,))
report.start()

written = started_attacks = 0
start = time.monotonic()
with open(LOG, "a") as log:
    while (elapsed := time.monotonic() - start) < DURATION:
        due = int(elapsed * RATE) + 1
        while written < due:
            # Every line is an event, but no address misses often enough to be an attack.
            log.write(line(address("10", written % 100_000), f"/page-{written}", 404))
            written += 1
        if elapsed >= started_attacks * ATTACK_INTERVAL:
            source = address("100", started_attacks)
            log.write(line(source, "/?id=1%27%20UNION%20SELECT%20password%20FROM%20users--", 200) )
            attacks[source] = time.monotonic()
            started_attacks += 1
            written += 1
        log.flush()
        time.sleep(0.02)

report.join()
end = time.monotonic()
stored = 0
while time.monotonic() - end < 60 and stored < written:
    time.sleep(1)
    with sqlite3.connect(f"file:{DATABASE}?mode=ro", uri=True) as database:
        stored = database.execute("SELECT COUNT(*) FROM Events WHERE Source = 'web/nginx'").fetchone()[0]
print(f"  written {written}, stored {stored}, caught up {time.monotonic() - end:.0f} s after the last line")

done.set()
watcher.join()
delays.sort()
print(f"  attacks {started_attacks}, detected {len(delays)}")
if delays:
    print(f"  delay: median {delays[len(delays) // 2]:.1f} s, p95 {delays[int(len(delays) * 0.95) - 1]:.1f} s, max {delays[-1]:.1f} s")
print(f"  database {os.path.getsize(DATABASE) / 2**20:.0f} MB")
