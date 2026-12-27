"""Summarize a completed replay. Keep individual operations in the original JSONL file."""

import argparse
import csv
import json
import math
from collections import defaultdict
from pathlib import Path
from statistics import median

MIB = 1024 * 1024


def percentile(values, fraction):
    return sorted(values)[math.ceil(len(values) * fraction) - 1]


def typical(values):
    available = [v for v in values if v is not None]
    return round(median(available), 3) if available else None


def summarize(records, stage):
    samples = [record["stages"][stage] for record in records]
    first = samples[0]
    times = [time for sample in samples for time in sample["times"]]
    active = first["stage"] != "idle"
    data = {
        "name": records[0]["name"],
        "stage": first["stage"],
        "rounds": len(records),
        "ready_ms": typical(r["ready"]["startup_ms"] for r in records),
        "operations": len(times) if active else None,
        "p50_ms": round(median(times), 3) if active else None,
        "p95_ms": round(percentile(times, .95), 3) if active else None,
        "max_ms": round(max(times), 3) if active else None,
        "late": sum(t > first["period"] for t in times) if active else None,
        "misses": sum(s["misses"] for s in samples),
        "corrections": sum(s["corrections"] for s in samples),
        "size_errors": sum(s["sizeErrors"] for s in samples),
        "max_rows": max(s["maxRows"] for s in samples),
        "alloc_mib": typical(s["allocated"] / MIB for s in samples),
        "cpu_core_pct": typical(100 * s["cpu_ms"] / s["durationMs"] for s in samples),
        "gpu_samples": sum(s["gpu_busy_pct"] is not None for s in samples),
    }
    for key in ("durationMs", "cpu_ms", "rss_mib", "private_mib", "gpu_busy_pct",
                "gpu_ms", "gpu_dedicated_mib", "gpu_shared_mib"):
        data[key] = typical(s[key] for s in samples)
    data["row_paints"] = typical(s["paints"] for s in samples) if data["name"].endswith("draw") else None
    data["containers_prepared"] = typical(s.get("prepared") for s in samples)
    return data


def load(path):
    groups = defaultdict(list)
    seen = set()
    dimensions = set()
    schedules = set()
    with path.open(encoding="utf-8") as stream:
        for line in stream:
            r = json.loads(line)
            key = (r["round"], r["name"])
            if key in seen or not r["stages"]:
                raise ValueError(f"Repeated or empty run: {key}")
            seen.add(key)
            schedules.add((r["mode"], tuple((s["stage"], s["period"], s["count"]) for s in r["stages"])))
            state = r["ready"]["state"]
            dimensions.add((r["ready"]["Scale"], state["Width"], state["Height"]))
            groups[r["name"]].append(r)
    if len(schedules) != 1 or len(dimensions) != 1:
        raise ValueError("Expected the same stages, DPI and viewport.")
    expected = 6 if next(iter(schedules))[0] == "compare" else 4
    if len(groups) != expected:
        raise ValueError(f"Expected {expected} variants.")
    if len({tuple(r["round"] for r in records) for records in groups.values()}) != 1:
        raise ValueError("Unbalanced rounds.")
    return groups


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    args = parser.parse_args()
    groups = load(args.source)
    rows = [summarize(records, i) for records in groups.values() for i in range(len(records[0]["stages"]))]
    with args.source.with_suffix(".csv").open("w", encoding="utf-8", newline="") as output:
        writer = csv.DictWriter(output, fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)
    for row in rows:
        if row["misses"] or row["size_errors"] or row["gpu_samples"] < row["rounds"]:
            print("Check:", row["name"], row["stage"], "tail misses", row["misses"],
                  "size errors", row["size_errors"], "valid GPU samples", row["gpu_samples"])


if __name__ == "__main__":
    main()
