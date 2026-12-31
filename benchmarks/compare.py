# /// script
# requires-python = ">=3.12"
# ///
"""Compares two BenchmarkDotNet runs of the flat-file benchmarks (#362).

Usage:
    uv run benchmarks/compare.py BASELINE CANDIDATE [--threshold 10] [--filter TEXT] [--metrics mean,median,p99,alloc]
        [--base-params NAME=VALUE,...]

BASELINE and CANDIDATE are BenchmarkDotNet JSON exports (`*-report-full*.json`, from `--exporters json`), or folders that hold
them (searched recursively; one file per benchmark class, as BenchmarkDotNet writes them). A benchmark found twice (a run folder
whose subfolders each hold a set of the same benchmarks) is a usage error: pass the subfolder. Benchmarks are matched by class,
method, parameters and job (the runtime), and the table shows the mean, the median, the allocated bytes per operation and the
99th percentile of each, with the change in percent. The median is BenchmarkDotNet's; it moves less than the mean when a few
iterations stall (#548). The 99th percentile is computed from the measurements of the actual workload
iterations (time per operation), since BenchmarkDotNet's export stops at P95; when an export has no measurements, P95 stands in
(marked "p95").

A change is a regression when a chosen metric grows by more than --threshold percent (default 10): the script then exits with 1,
else 0 (2 for a usage error). Allocation changes of less than 1 KiB per operation are never regressions. Benchmarks found in
only one run are listed, not counted.

--base-params keeps only the baseline's benchmarks with those parameter values and leaves the parameters out of their names, so a
parameterised run pairs with one that lacks the parameter: the library comparison (#465) pairs each profile of the package
(`--base-params Profile=Balanced`) with the other library's single variant. When it pairs no benchmark, that is a usage error (exit
2), since "0 compared" would pass unnoticed: when no baseline benchmark has the parameters, the message lists the baseline's
parameter sets; when some have them but none is in the candidate, it gives their count.
"""

from __future__ import annotations

import argparse
import json
import math
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import NoReturn

ALLOC_FLOOR = 1024  # bytes per operation: smaller changes are noise (BenchmarkDotNet rounds allocations)


@dataclass
class Result:
    key: str
    mean: float | None  # ns per operation
    median: float | None  # ns per operation
    alloc: float | None  # bytes per operation
    p99: float | None  # ns per operation
    p99_is_p95: bool


def job_of(display: str) -> str:
    """The job part of DisplayInfo, "Type.Method: Job(Runtime=...) [Params]" -> "Job(Runtime=...)"."""
    if ": " not in display:
        return ""
    job = display.split(": ", 1)[1]
    return job.split(" [", 1)[0].strip()


def percentile(values: list[float], p: float) -> float:
    ordered = sorted(values)
    rank = max(1, math.ceil(p * len(ordered)))
    return ordered[rank - 1]


def usage_error(message: str) -> NoReturn:
    """Exit 2, like argparse: exit code 1 is kept for "a metric regressed"."""
    print(f"error: {message}", file=sys.stderr)
    raise SystemExit(2)


def select_parameters(parameters: str, selected: list[str]) -> str | None:
    """The parameters without the selected NAME=VALUE pairs, or None when one is missing (the JSON export joins them with '&')."""
    items = parameters.split("&") if parameters else []
    if any(pair not in items for pair in selected):
        return None
    return "&".join(item for item in items if item not in selected)


def load(path: Path, selected: list[str] | None = None, seen: set[str] | None = None) -> dict[str, Result]:
    """The results of the exports under path; seen, when given, collects every benchmark's parameters before the selection."""
    files = sorted(path.rglob("*-report-full*.json")) if path.is_dir() else [path]
    if not files:
        usage_error(f"no *-report-full*.json under {path}")
    results: dict[str, Result] = {}
    sources: dict[str, Path] = {}
    for file in files:
        try:
            report = json.loads(file.read_text(encoding="utf-8-sig"))
        except (OSError, json.JSONDecodeError) as error:
            usage_error(f"{file} isn't a BenchmarkDotNet JSON export: {error}")
        for benchmark in report.get("Benchmarks", []):
            name = f"{benchmark.get('Type', '?')}.{benchmark.get('Method', '?')}"
            parameters = benchmark.get("Parameters") or ""
            if seen is not None:
                seen.add(parameters)
            if selected:
                kept = select_parameters(parameters, selected)
                if kept is None:
                    continue
                parameters = kept
            job = job_of(benchmark.get("DisplayInfo", ""))
            key = name + (f" [{parameters}]" if parameters else "") + (f" {job}" if job else "")
            if key in sources:
                where = f"twice in {file}" if sources[key] == file else f"in {sources[key]} and in {file}"
                usage_error(f"{key} is {where}: pass one set of results (the subfolder, when a run folder holds several)")
            sources[key] = file
            statistics = benchmark.get("Statistics") or {}
            memory = benchmark.get("Memory") or {}
            per_op = [
                m["Nanoseconds"] / m["Operations"]
                for m in benchmark.get("Measurements") or []
                if m.get("IterationMode") == "Workload" and m.get("IterationStage") == "Actual" and m.get("Operations")
            ]
            if per_op:
                p99, is_p95 = percentile(per_op, 0.99), False
            else:
                p99, is_p95 = (statistics.get("Percentiles") or {}).get("P95"), True
            results[key] = Result(key, statistics.get("Mean"), statistics.get("Median"), memory.get("BytesAllocatedPerOperation"), p99, is_p95)
    return results


def change(old: float | None, new: float | None) -> float | None:
    if old is None or new is None:
        return None
    if old == 0:
        return 0.0 if new == 0 else math.inf
    return (new - old) / old * 100


def time_text(ns: float | None) -> str:
    if ns is None:
        return "-"
    for unit, size in (("s", 1e9), ("ms", 1e6), ("µs", 1e3)):
        if ns >= size:
            return f"{ns / size:,.2f} {unit}"
    return f"{ns:,.2f} ns"


def bytes_text(value: float | None) -> str:
    if value is None:
        return "-"
    for unit, size in (("GB", 1e9), ("MB", 1e6), ("KB", 1e3)):
        if value >= size:
            return f"{value / size:,.2f} {unit}"
    return f"{value:,.0f} B"


def delta_text(value: float | None) -> str:
    if value is None:
        return "-"
    if math.isinf(value):
        return "+inf%"
    return f"{value:+.1f}%"


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="Compare two BenchmarkDotNet JSON exports (benchmarks/README.md).")
    parser.add_argument("baseline", type=Path)
    parser.add_argument("candidate", type=Path)
    parser.add_argument("--threshold", type=float, default=10.0, help="regression threshold in percent (default 10)")
    parser.add_argument("--filter", default="", help="only benchmarks whose name contains this text")
    parser.add_argument("--metrics", default="mean,p99,alloc",
                        help="metrics that count as regressions: mean, median, p99, alloc (default mean,p99,alloc)")
    parser.add_argument("--base-params", default="", help="NAME=VALUE pairs the baseline's benchmarks must have; left out of their names")
    args = parser.parse_args(argv)
    metrics = {m.strip() for m in args.metrics.split(",") if m.strip()}
    if not metrics <= {"mean", "median", "p99", "alloc"} or args.threshold < 0:
        parser.error("--metrics takes mean, median, p99 and alloc; --threshold isn't negative")
    for path in (args.baseline, args.candidate):
        if not path.exists():
            parser.error(f"{path} doesn't exist")

    selected = [pair.strip() for pair in args.base_params.split(",") if pair.strip()]
    if any("=" not in pair for pair in selected):
        parser.error("--base-params takes NAME=VALUE pairs separated by commas")
    seen: set[str] = set()
    base = load(args.baseline, selected, seen)
    new = load(args.candidate)
    if selected and not base.keys() & new.keys():
        wanted = ",".join(selected)
        if base:
            usage_error(f"--base-params {wanted} pairs no benchmark: {len(base)} baseline benchmark(s) have it, none of them is in the candidate")
        sets = sorted(seen)
        shown = ", ".join(item or "(no parameters)" for item in sets[:10]) or "none"
        more = f", ... ({len(sets)} in all)" if len(sets) > 10 else ""
        usage_error(f"no baseline benchmark has {wanted}; the baseline's parameter sets: {shown}{more}")
    keys = sorted(k for k in base.keys() & new.keys() if args.filter in k)

    print("| Benchmark | Mean | Δ | Median | Δ | Allocated | Δ | p99 | Δ | |")
    print("|---|---:|---:|---:|---:|---:|---:|---:|---:|---|")
    regressions = 0
    for key in keys:
        old, cur = base[key], new[key]
        mean_change = change(old.mean, cur.mean)
        median_change = change(old.median, cur.median)
        alloc_change = change(old.alloc, cur.alloc)
        p99_change = change(old.p99, cur.p99)
        flags = []
        if "mean" in metrics and mean_change is not None and mean_change > args.threshold:
            flags.append("mean")
        if "median" in metrics and median_change is not None and median_change > args.threshold:
            flags.append("median")
        if "p99" in metrics and p99_change is not None and p99_change > args.threshold:
            flags.append("p95" if cur.p99_is_p95 else "p99")
        if ("alloc" in metrics and alloc_change is not None and alloc_change > args.threshold
                and (cur.alloc or 0) - (old.alloc or 0) >= ALLOC_FLOOR):
            flags.append("alloc")
        if flags:
            regressions += 1
        p99_label = " (p95)" if cur.p99_is_p95 else ""
        print(f"| {key} | {time_text(old.mean)} → {time_text(cur.mean)} | {delta_text(mean_change)} "
              f"| {time_text(old.median)} → {time_text(cur.median)} | {delta_text(median_change)} "
              f"| {bytes_text(old.alloc)} → {bytes_text(cur.alloc)} | {delta_text(alloc_change)} "
              f"| {time_text(old.p99)} → {time_text(cur.p99)}{p99_label} | {delta_text(p99_change)} "
              f"| {'REGRESSION: ' + ', '.join(flags) if flags else ''} |")

    only_base = sorted(k for k in base.keys() - new.keys() if args.filter in k)
    only_new = sorted(k for k in new.keys() - base.keys() if args.filter in k)
    for label, missing in (("only in the baseline", only_base), ("only in the candidate", only_new)):
        if missing:
            print(f"\n{len(missing)} benchmark(s) {label}:")
            for key in missing:
                print(f"- {key}")

    print(f"\n{len(keys)} compared, {regressions} regression(s) above {args.threshold:g}% ({', '.join(sorted(metrics))}).")
    return 1 if regressions else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
