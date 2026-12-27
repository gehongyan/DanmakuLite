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
STAGES = ("idle", "chat", "burst", "scroll", "resize")
STEADY_STAGES = ("idle", "grow", "chat", "burst", "scroll")
MIB = 1024 * 1024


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
    exe = ROOT / host / "bin/Release/net10.0-windows/win-x64" / f"DanmakuLite.RenderLab.{host}.exe"
    args = [exe, kind]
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
                if mode in ("quick", "full", "steady"):
                    process = psutil.Process(child.pid)
                    meter = GpuMeter(child.pid)
                    try:
                        order = STEADY_STAGES if mode == "steady" else STAGES
                        stages = [measure(child, process, meter, stage) for stage in order]
                    finally:
                        meter.close()
                if child.wait(timeout=10):
                    raise RuntimeError(f"See {log.name}")
                return dict(name=name, mode=mode, ready=ready, stages=stages)
            finally:
                timeout.cancel()
                if child.poll() is None:
                    child.kill()


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--mode", choices=("full", "quick", "steady", "capture", "probe", "text"), default="full")
    parser.add_argument("--rounds", type=int, default=1)
    args = parser.parse_args()
    if args.rounds < 1:
        parser.error("Expected at least one round.")
    output = args.output.resolve()
    output.mkdir(parents=True, exist_ok=True)
    if args.mode == "text":
        for host, styles in (
            ("Wpf", ("controls", "display", "cleartype", "display-cleartype")),
            ("Avalonia", ("controls", "grayscale", "subpixel")),
        ):
            for style in styles:
                replay(host, style, output, "capture")
        return
    with (output / f"{args.mode}.jsonl").open("w", encoding="utf-8") as stream:
        for index in range(args.rounds):
            # Balance order and immediate predecessors across four rounds.
            for offset in (0, 1, 3, 2):
                host, kind = VARIANTS[(index + offset) % len(VARIANTS)]
                record = replay(host, kind, output, args.mode)
                record["round"] = index + 1
                print(json.dumps(record, ensure_ascii=False), file=stream, flush=True)
                problems = []
                if not record["ready"]["state"]["AtEnd"]:
                    problems.append("startup")
                for sample in record["stages"]:
                    scroll_failed = sample["stage"] == "scroll" and (
                        sample["moved"] < sample["count"] - 1
                        or sample["middle"]["LastSequence"] >= sample["initial"]["LastSequence"]
                        or not sample["state"]["AtEnd"]
                    )
                    expected_growth = sample["count"] if sample["stage"] == "grow" else 0
                    if (sample["misses"] or sample["sizeErrors"] or scroll_failed
                            or sample["finalCount"] - sample["initialCount"] != expected_growth
                            or kind == "draw" and sample["stage"] != "idle" and not sample["paints"]
                            or sample["stage"] == "resize" and sample["sizeChanges"] != sample["count"]):
                        problems.append(sample["stage"])
                print(index + 1, record["name"], "check " + ", ".join(problems) if problems else "ok", flush=True)


if __name__ == "__main__":
    main()
