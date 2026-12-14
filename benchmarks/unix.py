"""Measure one running release process. Run on the OS being measured."""
import argparse
import csv
import json
import math
import os
import platform
import statistics
import subprocess
import time
from pathlib import Path


def sample(pid):
    if platform.system() == "Linux":
        fields = Path(f"/proc/{pid}/stat").read_text().rsplit(")", 1)[1].split()
        seconds = (int(fields[11]) + int(fields[12])) / os.sysconf("SC_CLK_TCK")
        return seconds, int(fields[21]) * os.sysconf("SC_PAGE_SIZE") / 1048576
    output = subprocess.check_output(["ps", "-o", "rss=,time=", "-p", str(pid)], text=True)
    rss, duration = output.split()
    seconds = 0.0
    for part in duration.split(":"):
        seconds = seconds * 60 + float(part)
    return seconds, int(rss) / 1024


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("executable", type=Path)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--runs", type=int, default=3)
    parser.add_argument("--warmup", type=int, default=5)
    parser.add_argument("--samples", type=int, default=20)
    parser.add_argument("arguments", nargs="*")
    args = parser.parse_args()
    if args.runs < 1 or args.warmup < 0 or args.samples < 2:
        parser.error("specify at least one run and two measurement intervals")
    args.output.mkdir(parents=True, exist_ok=True)
    runs = []
    for run in range(1, args.runs + 1):
        with subprocess.Popen([str(args.executable.resolve()), *args.arguments], stdout=subprocess.DEVNULL) as proc:
            try:
                time.sleep(args.warmup)
                points = []
                start = time.monotonic()
                for i in range(args.samples + 1):
                    time.sleep(max(0, start + i - time.monotonic()))
                    if proc.poll() is not None:
                        raise RuntimeError(f"process exited early with status {proc.returncode}")
                    cpu, rss = sample(proc.pid)
                    points.append((time.monotonic() - start, cpu, rss))
            finally:
                if proc.poll() is None:
                    proc.terminate()
                    try:
                        proc.wait(timeout=5)
                    except subprocess.TimeoutExpired:
                        proc.kill()
        with (args.output / f"run-{run}.csv").open("w", newline="") as f:
            writer = csv.writer(f)
            writer.writerow(["seconds", "cumulative_cpu_seconds", "rss_MiB"])
            writer.writerows(points)
        elapsed = points[-1][0] - points[0][0]
        memory = sorted(row[2] for row in points)
        runs.append(dict(seconds=round(elapsed, 2), cpu_one_core_pct=round(100*(points[-1][1]-points[0][1])/elapsed, 3),
                         median_rss_MiB=round(statistics.median(memory), 2),
                         p95_rss_MiB=round(memory[math.ceil(.95*len(memory))-1], 2)))
    result = dict(platform=platform.platform(), machine=platform.machine(), command=[str(args.executable), *args.arguments],
                  warmup_seconds=args.warmup, intervals=args.samples, runs=runs)
    report = json.dumps(result, indent=2)
    (args.output / "summary.json").write_text(report + "\n")
    print(report)


if __name__ == "__main__":
    main()
