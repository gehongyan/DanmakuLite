"""Compare paired WPF scroll runs. Write one CSV row per workload and switch position."""

import argparse
import csv
import json
from collections import defaultdict
from pathlib import Path

from summarize import MIB, percentile, typical


def load(path):
    groups = defaultdict(list)
    with path.open(encoding="utf-8-sig") as stream:
        config = json.loads(next(stream))
        for line in stream:
            record = json.loads(line)
            key = record["size"], record["period"], record["mixed"], record["enabled"]
            if len(record["timings"]) != record["batches"] or not record["input"]:
                raise ValueError(f"Incomplete samples in round {record['round']}: {key}")
            groups[key].append(record)

    period = config["Interval"]
    split = config.get("split", False)
    if split:
        workloads = [(size, period, True) for size in (12, 120)]
    else:
        workloads = [(1, 480, False)] + [(size, period, size == 12) for size in (1, 2, 12, 60, 120)]
    if set(groups) != {(*work, enabled) for work in workloads for enabled in (False, True)}:
        raise ValueError("Expected a pair for every scroll workload.")
    for key, runs in groups.items():
        batches = config["batches"] if key[1] == period else config["batches"] // 2
        if sorted(r["round"] for r in runs) != list(range(config["rounds"])) or any(
                r["batches"] != batches for r in runs):
            raise ValueError(f"Unbalanced rounds or batch counts: {key}")
        if split and any(len(r.get("paneAnimations", [])) != 3 for r in runs):
            raise ValueError(f"Missing per-pane animation counts: {key}")
    return config, groups


def summarize(runs, processors):
    first = runs[0]
    period = first["period"]
    times = [t for run in runs for t in run["timings"]]
    delays = [t for run in runs for t in run["input"]]
    core = [100 * r["cpuMs"] / r["elapsed"] for r in runs]
    return {
        "rate": round(1000 * first["size"] / period, 2),
        "mixed": first["mixed"],
        "enabled": first["enabled"],
        "rounds": len(runs),
        "batches": len(times),
        "animations": sum(r["animations"] for r in runs),
        "cpu_machine_pct": typical(v / processors for v in core),
        "cpu_core_pct": typical(core),
        "layout_p50_ms": typical(times),
        "layout_p95_ms": percentile(times, .95),
        "layout_max_ms": max(times),
        "late": sum(t > period for t in times),
        "input_p95_ms": percentile(delays, .95),
        "input_max_ms": max(delays),
        "alloc_mib_s": typical(1000 * r["bytes"] / MIB / r["elapsed"] for r in runs),
        "rss_mib": typical(r["workingSet"] / MIB for r in runs),
        "gen0": sum(r["gen0"] for r in runs),
        "misses": sum(r["misses"] for r in runs),
        "gaps": sum(r["gaps"] for r in runs),
        "max_rows": max(r["maxRows"] for r in runs),
        **pane_counts(runs),
    }


def pane_counts(runs):
    if len(runs[0].get("paneAnimations", [])) != 3:
        return {}
    return {key: sum(r["paneAnimations"][i] for r in runs)
            for i, key in enumerate(("chat_animations", "gift_animations", "sc_animations"))}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    args = parser.parse_args()
    config, groups = load(args.source)
    rows = [summarize(runs, config["Processors"]) for runs in groups.values()]
    with args.source.with_suffix(".csv").open("w", encoding="utf-8", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)
    print(config)
    for row in rows:
        if row["late"] or row["misses"] or row["gaps"]:
            print("Check:", row)


if __name__ == "__main__":
    main()
