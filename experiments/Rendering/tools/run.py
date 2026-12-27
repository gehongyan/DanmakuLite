"""Replay the same workload in a separate Windows process for each UI and round."""

import argparse
import json
import subprocess
import threading
import time
from pathlib import Path

import psutil

from gpu import GpuMeter

ROOT = Path(__file__).resolve().parents[1]
VARIANTS = [(host, kind) for host in ("Wpf", "Avalonia") for kind in ("controls", "draw")]
COMPARISON = VARIANTS + [("Avalonia", "stock-controls"), ("Avalonia", "stock-draw")]
STAGES = ("idle", "chat", "burst", "scroll", "resize")
STEADY_STAGES = ("idle", "grow", "chat", "burst", "scroll")
SCHEDULES = {"quick": STAGES, "full": STAGES, "steady": STEADY_STAGES, "compare": STEADY_STAGES + ("resize",)}
MIB = 1024 * 1024


def executable(host):
    return ROOT / host / "bin/Release/net10.0-windows/win-x64" / f"DanmakuLite.RenderLab.{host}.exe"


def verify(output):
    frames = ("initial", "single", "burst", "narrow", "restored")
    for variant in ("controls", "draw"):
        reference = output / ("stock-" + variant)
        candidate = output / variant
        for folder in (reference, candidate):
            subprocess.run(
                [executable("Avalonia"), folder.name, "--verify", folder],
                check=True, timeout=90, creationflags=subprocess.CREATE_NO_WINDOW,
            )
        for frame in frames:
            png = frame + ".png"
            if (reference / png).read_bytes() != (candidate / png).read_bytes():
                raise RuntimeError(f"Different images for {variant} at {frame}")
        print(variant, "scroll, recycling and five image comparisons passed", flush=True)


def cpu_ms(process):
    times = process.cpu_times()
    return 1000 * (times.user + times.system)


def read(child, stage, signal=None):
    line = child.stdout.readline()
    if not line:
        raise RuntimeError(f"Process exited during {stage}. Check the error log.")
    data = json.loads(line)
    if data["stage"] != stage or data.get("signal") != signal:
        raise RuntimeError(f"Unexpected message: {line}")
    return data


def reply(child, message):
    child.stdin.write(message + "\n")
    child.stdin.flush()


def measure(child, process, meter, stage):
    read(child, stage, "begin")
    before = meter.snapshot()
    start = cpu_ms(process)
    reply(child, "go")
    sample = read(child, stage, "end")
    sample["cpu_ms"] = cpu_ms(process) - start
    sample.update(meter.delta(before, meter.snapshot()))
    memory = process.memory_info()
    sample.update(rss_mib=memory.rss / MIB, private_mib=memory.private / MIB)
    reply(child, "next")
    return sample


def replay(host, kind, output, mode):
    name = f"{host}-{kind}"
    args = [executable(host), kind]
    if mode == "capture":
        args.extend(["--capture", output / f"{name}.png"])
    elif mode != "full":
        args.append("--" + mode)

    with (output / f"{name}.log").open("a", encoding="utf-8") as log:
        start = time.perf_counter()
        with subprocess.Popen(
            args, stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=log,
            encoding="utf-8", creationflags=subprocess.CREATE_NO_WINDOW,
        ) as child:
            timeout = threading.Timer(90, child.kill)
            timeout.start()
            try:
                ready = read(child, "ready")
                ready["startup_ms"] = (time.perf_counter() - start) * 1000
                stages = []
                if mode in SCHEDULES:
                    process = psutil.Process(child.pid)
                    meter = GpuMeter(child.pid)
                    try:
                        stages = [measure(child, process, meter, stage) for stage in SCHEDULES[mode]]
                    finally:
                        meter.close()
                if child.wait(timeout=10):
                    raise RuntimeError(f"See {log.name}")
                return dict(name=name, mode=mode, ready=ready, stages=stages)
            finally:
                timeout.cancel()
                if child.poll() is None:
                    child.kill()


def variants(mode, index):
    if mode == "compare":
        # Reverse each pair of rounds. Every variant occupies each position once in six rounds.
        shift = index // 2 + 3 * (index % 2)
        return [COMPARISON[(shift + i) % 6] for i in (0, 1, 5, 2, 4, 3)]
    return [VARIANTS[(index + i) % 4] for i in (0, 1, 3, 2)]


def problems(record):
    if not record["ready"]["state"]["AtEnd"]:
        yield "startup"
    for sample in record["stages"]:
        stage = sample["stage"]
        scroll_failed = stage == "scroll" and (
            sample["moved"] < sample["count"] - 1
            or sample["middle"]["LastSequence"] >= sample["initial"]["LastSequence"]
            or not sample["state"]["AtEnd"]
        )
        expected_growth = sample["count"] if stage == "grow" else 0
        limit = {"grow": 1, "chat": 1, "burst": 12}.get(stage)
        recycled = record["name"] in ("Avalonia-controls", "Avalonia-draw")
        if (sample["misses"] or sample["sizeErrors"] or scroll_failed
                or sample["finalCount"] - sample["initialCount"] != expected_growth
                or record["name"].endswith("draw") and stage != "idle" and not sample["paints"]
                or stage == "resize" and sample["sizeChanges"] != sample["count"]
                or recycled and limit and sample["prepared"] > limit * sample["count"]):
            yield stage


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--mode", choices=(*SCHEDULES, "capture", "probe", "text", "verify"), default="full")
    parser.add_argument("--rounds", type=int, default=1)
    args = parser.parse_args()
    if args.rounds < 1:
        parser.error("Expected at least one round.")
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    if args.mode == "verify":
        verify(output / "verify")
        return
    if args.mode == "text":
        for host, styles in (
            ("Wpf", ("controls", "display", "cleartype", "display-cleartype")),
            ("Avalonia", ("controls", "grayscale", "subpixel")),
        ):
            for style in styles:
                replay(host, style, output, "capture")
        return
    failed = False
    with (output / f"{args.mode}.jsonl").open("w", encoding="utf-8") as stream:
        for index in range(args.rounds):
            for host, kind in variants(args.mode, index):
                record = replay(host, kind, output, args.mode)
                record["round"] = index + 1
                print(json.dumps(record, ensure_ascii=False), file=stream, flush=True)
                errors = list(problems(record))
                failed |= bool(errors)
                print(index + 1, record["name"], "check " + ", ".join(errors) if errors else "ok", flush=True)
    if failed:
        raise SystemExit("One or more replay checks failed.")


if __name__ == "__main__":
    main()
