# LyricsMeter v0.1 benchmark

Windows 11 Home build 26300, Intel Core i5-11260H, 12 logical processors, 7.7 GiB usable RAM. The benchmark loaded the optimized AnyCPU executable shipped inside the Windows installer into an x64 .NET Framework process.

| Windows taskbar workload | CPU, % of one core | CPU range across runs | Median working set | P95 working set | Median private bytes |
| --- | ---: | ---: | ---: | ---: | ---: |
| Network speeds only | 0.62% | 0.23–0.63% | 42.5 MiB | 43.7 MiB | 26.8 MiB |
| Default settings, detecting media, no song | 0.94% | 0.70–2.49% | 52.9 MiB | 54.1 MiB | 28.4 MiB |
| Network speeds and cached synced lyrics | 0.47% | 0.39–1.02% | 44.1 MiB | 44.7 MiB | 27.4 MiB |

Each workload ran in three fresh processes, rotating the order. Each process used an isolated settings key and the real Explorer taskbar. We excluded five warm-up ticks, then sampled every second for 20 intervals. The nine runs cover 180.3 measured seconds. CPU is the median of the three process CPU-time deltas divided by elapsed time. Memory statistics use all 63 snapshots per workload.

Working set counts resident pages, including shared libraries. Private bytes measure committed private memory. The synced workload advances a synthetic track by the clock, reads cached timestamps and renders changing lines. It bypasses media discovery and provider requests. This measures the rendering path. Network latency, album artwork and the open player can change real playback costs.

**Live executable check.** We also restarted the standalone x64 widget with the user's existing settings, with speeds and lyrics enabled. An external sampler waited ten seconds and recorded 61 snapshots over 60 seconds. CPU averaged **1.25% of one core**. Median working set was **50.0 MiB**, P95 was **51.7 MiB**, and median private bytes were **27.6 MiB**. Playback and other desktop activity were uncontrolled in this run.

[Per-run Windows measurements](windows-results.csv)

**Windows reproduction.** Run `.\build-installer.ps1`, then `.\benchmarks\windows.ps1` in an interactive Windows desktop session. The script prints the tested executable hash and saves the per-second CSVs and summary under the temporary folder. The executable measured above had SHA-256 `76e7dc05ed2fdd4e254256c8358a629d4da687925b8f0c90f4fa0939b70fb1d6`.

**Linux and macOS.** The desktop CI workflow can collect native measurements on demand. Linux measures the Waybar speed process on x86-64 and ARM64. macOS measures the menu bar app with its popover closed. Each job uploads three runs of CPU and resident memory samples. Native Linux and macOS measurements are pending. WSL could not start a Linux guest on the Windows test host, and the host has no macOS runtime.

To run locally after building, use the matching command.

```sh
python3 benchmarks/unix.py --output measurements platforms/linux/lyricsmeter -- --waybar
python3 benchmarks/unix.py --output measurements platforms/macos/build/LyricsMeter.app/Contents/MacOS/LyricsMeter
```
