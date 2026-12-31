# /// script
# requires-python = ">=3.12"
# ///
"""Summarizes the per-iteration logs of WriteStallBenchmarks (#548).

Usage:
    uv run benchmarks/stalls.py [PATH ...] [--factor 2]

PATH is a run's folder (artifacts/benchmarks/stalls/<run>), a folder of runs, or one CSV (default: artifacts/benchmarks/stalls,
every run in it). Each `run` command is a run (OUN_BENCH_STALL_RUN names it, else a time stamp), and each benchmark process writes
one file in its folder, named <Source>-<Mode>-<runtime>-<time>-<pid>.csv; the files of one case in one run (every launch) are read
together, and runs are never merged. A stalled
iteration is one whose total time is more than --factor times the case's typical time (default 2): its 25th percentile, not its
median, since a short run can stall in more than half of its iterations. Each file's first row is left out: BenchmarkDotNet's
jitting iteration, whose code runs cold. A value that isn't a number in a column it reads stops it with the file and line
(exit 2).

It prints each run's machine (the disk, the volume, Defender and whether the folder was excluded, from the files' headers), an
overview (iterations, stalls, median and worst time per case), then per case the median of every column over the normal and over
the stalled iterations, so the phase and the counters that grow with a stall stand out. benchmarks/README.md
("Write stalls") says how to read them.
"""

from __future__ import annotations

import argparse
import csv
import statistics
import sys
from collections import defaultdict
from pathlib import Path

# The columns compared between normal and stalled iterations, with their labels (StallLog.cs writes them).
COLUMNS = [
    ("total_ms", "total (ms)"),
    ("write_ms", "writes (ms)"),
    ("flush_ms", "flush to disk (ms)"),
    ("before_close_ms", "check before close (ms)"),
    ("close_ms", "close (ms)"),
    ("after_close_ms", "after close (ms)"),
    ("delete_ms", "delete, untimed (ms)"),
    ("free_gb", "free space (GB)"),
    ("disk_write_mb", "disk writes (MB)"),
    ("disk_write_latency_ms", "disk write latency (ms)"),
    ("disk_queue", "disk queue"),
    ("dirty_start_mb", "dirty cache at start (MB)"),
    ("dirty_end_mb", "dirty cache at end (MB)"),
    ("defender_cpu_s", "Defender CPU (s)"),
    ("gap_defender_cpu_s", "Defender CPU before (s)"),
    ("gap_disk_write_mb", "disk writes before (MB)"),
    ("cpu_busy_pct", "CPU busy (%)"),
    ("cpu_perf_pct", "CPU clock (% of nominal)"),
]


def case_of(path: Path) -> str:
    """<Source>-<Mode>-<runtime> from <Source>-<Mode>-<runtime>-<yyyyMMdd>-<HHmmss>-<pid>.csv."""
    parts = path.stem.split("-")
    return "-".join(parts[:-3]) if len(parts) > 3 else path.stem


HEADER_FACTS = ("# volume:", "# disk:", "# defender:")


def files_of(paths: list[Path]) -> list[Path]:
    """The CSVs: a folder's own, else those of its subfolders (one per run)."""
    files: list[Path] = []
    for path in paths:
        if path.is_dir():
            own = sorted(path.glob("*.csv"))
            files.extend(own if own else sorted(path.glob("*/*.csv")))
        elif path.exists():
            files.append(path)
        else:
            print(f"error: {path} doesn't exist", file=sys.stderr)
            raise SystemExit(2)
    if not files:
        print(f"error: no CSV under {', '.join(map(str, paths))}", file=sys.stderr)
        raise SystemExit(2)
    return files


def read(paths: list[Path]) -> tuple[dict[str, list[dict[str, str]]], dict[str, list[str]]]:
    """The rows per "run / case", and per run the header lines that describe the machine (distinct, in order)."""
    cases: dict[str, list[dict[str, str]]] = defaultdict(list)
    facts: dict[str, list[str]] = defaultdict(list)
    for file in files_of(paths):
        run = file.parent.name
        text_lines = file.read_text(encoding="utf-8").splitlines()
        for line in text_lines:
            fact = line[2:]
            # The volume line only once per run (its free space changes from case to case); the others whenever they differ.
            seen_volume = any(f.startswith("volume:") for f in facts[run])
            if line.startswith(HEADER_FACTS) and fact not in facts[run] and not (fact.startswith("volume:") and seen_volume):
                facts[run].append(fact)
        # The data lines with their line numbers in the file: the first is the column row, then one row per line.
        lines = [(index, line) for index, line in enumerate(text_lines, 1) if line and not line.startswith("#")]
        rows = list(zip((index for index, _ in lines[1:]), csv.DictReader(line for _, line in lines)))
        for index, row in rows:
            check_numbers(file, index, row)
        cases[f"{run} / {case_of(file)}"].extend(row for _, row in rows if row.get("sequence") != "1")
    return cases, facts


def check_numbers(file: Path, index: int, row: dict[str, str]) -> None:
    """Stops with the file and line (exit 2) when a column the summary reads holds something other than a number."""
    for column, _ in COLUMNS:
        value = row.get(column)
        if value:
            try:
                float(value)
            except ValueError:
                print(f"error: {file}:{index}: {column} is {value!r}, not a number", file=sys.stderr)
                raise SystemExit(2) from None


def number(row: dict[str, str], column: str) -> float | None:
    value = row.get(column, "")
    return float(value) if value else None


def median(rows: list[dict[str, str]], column: str) -> float | None:
    values = [v for v in (number(row, column) for row in rows) if v is not None]
    return statistics.median(values) if values else None


def text(value: float | None) -> str:
    if value is None:
        return "-"
    return f"{value:,.0f}" if abs(value) >= 100 else f"{value:,.2f}"


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="Summarize WriteStallBenchmarks' logs (benchmarks/README.md, Write stalls).")
    parser.add_argument("paths", nargs="*", type=Path, default=[Path("artifacts/benchmarks/stalls")])
    parser.add_argument("--factor", type=float, default=2.0,
                        help="a stall takes more than this times the typical time, the 25th percentile (default 2)")
    args = parser.parse_args(argv)
    if args.factor <= 1:
        parser.error("--factor is more than 1")

    cases, facts = read(args.paths)
    for run, lines in sorted(facts.items()):
        print(f"- **{run}**: " + "; ".join(lines))
    print()
    split: dict[str, tuple[list[dict[str, str]], list[dict[str, str]]]] = {}
    print("| Case | Iterations | Stalls | Typical (ms) | Median (ms) | Worst (ms) | Time in stalls |")
    print("|---|---:|---:|---:|---:|---:|---:|")
    for case in sorted(cases):
        rows = [row for row in cases[case] if number(row, "total_ms") is not None]
        if not rows:
            continue
        totals = sorted(number(row, "total_ms") or 0 for row in rows)
        typical = totals[(len(totals) - 1) // 4]
        stalled = [row for row in rows if (number(row, "total_ms") or 0) > args.factor * typical]
        normal = [row for row in rows if (number(row, "total_ms") or 0) <= args.factor * typical]
        split[case] = (normal, stalled)
        total = sum(number(row, "total_ms") or 0 for row in rows)
        in_stalls = sum(number(row, "total_ms") or 0 for row in stalled)
        worst = max(number(row, "total_ms") or 0 for row in rows)
        print(f"| {case} | {len(rows)} | {len(stalled)} | {text(typical)} | {text(statistics.median(totals))} | {text(worst)} "
              f"| {in_stalls / total * 100 if total else 0:.0f} % |")

    for case, (normal, stalled) in sorted(split.items()):
        print(f"\n### {case}\n")
        print(f"Medians over {len(normal)} normal and {len(stalled)} stalled iterations.\n")
        print("| Column | Normal | Stalled |")
        print("|---|---:|---:|")
        for column, label in COLUMNS:
            print(f"| {label} | {text(median(normal, column))} | {text(median(stalled, column)) if stalled else '-'} |")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
