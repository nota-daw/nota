import csv
from pathlib import Path
import subprocess
import sys

folder = Path(__file__).parent
before, after = map(Path, sys.argv[1:])
builds = [('before', before), ('after', after)]
writer = csv.writer(sys.stdout)
writer.writerow(['build', 'run', 'format', 'transport', 'warp_ms', 'quiet_seconds', 'warp_cache_misses'])
for run in range(1, 4):
    for codec in ('mp3', 'wav'):
        for transport in ('playing', 'stopped'):
            for build, library in (builds if run % 2 else builds[::-1]):
                output = subprocess.check_output(
                    [sys.executable, str(folder / 'warp-bench.py'), str(library),
                     str(folder / f'probe.{codec}'), transport], text=True)
                writer.writerow([build, run, codec, transport, *output.strip().split(',')])
                sys.stdout.flush()
