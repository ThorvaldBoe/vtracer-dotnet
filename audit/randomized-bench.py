"""Run isolated, seeded, randomized paired benchmarks after audit/setup.ps1."""
import argparse
import csv
import os
from pathlib import Path
import random
import re
import shutil
import statistics
import subprocess
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument("--filter", default="water$", help="Regex matching job IDs")
parser.add_argument("--rounds", type=int, default=5)
parser.add_argument("--warm", type=int, default=3)
parser.add_argument("--repeat", type=int, default=7)
parser.add_argument("--seed", type=int, default=7341)
parser.add_argument("--input-root", type=Path, help="Directory containing prepared .build/jobs.tsv and inputs")
args = parser.parse_args()
if args.rounds < 1 or args.warm < 1 or args.repeat < 3:
    parser.error("Use at least one round, one warmup and three repetitions")

root = Path(__file__).resolve().parent
build = root / ".build"
input_build = args.input_root.resolve() / ".build" if args.input_root else build
dotnet = root / "harness-dotnet/bin/Release/net10.0/Audit.dll"
rust = build / "rust-target/release" / ("vtracer-audit.exe" if os.name == "nt" else "vtracer-audit")
with (input_build / "jobs.tsv").open(encoding="utf-8-sig", newline="") as f:
    reader = csv.DictReader(f, delimiter="\t")
    fields = reader.fieldnames
    jobs = [row for row in reader if re.search(args.filter, row["id"])]
if not jobs or not dotnet.is_file() or not rust.is_file():
    parser.error("No matching jobs or missing harness; run audit/setup.ps1 first")

out = Path(tempfile.mkdtemp(prefix="random-bench-", dir=build))
work = out / "work"
(work / ".build/inputs").mkdir(parents=True)
for name in {row["name"] for row in jobs}:
    shutil.copyfile(input_build / "inputs" / (name + ".rgba"), work / ".build/inputs" / (name + ".rgba"))

rng = random.Random(args.seed)
samples = []
for round_number in range(args.rounds):
    order = jobs.copy()
    rng.shuffle(order)
    for job in order:
        with (work / ".build/jobs.tsv").open("w", encoding="utf-8", newline="") as f:
            writer = csv.DictWriter(f, fieldnames=fields, delimiter="\t", lineterminator="\n")
            writer.writeheader()
            writer.writerow(job)
        implementations = ["dotnet", "rust"]
        rng.shuffle(implementations)
        for implementation in implementations:
            command = ["dotnet", str(dotnet)] if implementation == "dotnet" else [str(rust)]
            env = os.environ.copy()
            env.pop("VTRACER_AUDIT_FILTER", None)
            if implementation == "dotnet":
                command.append("run")
            command += [str(work), str(args.warm), str(args.repeat)]
            subprocess.run(command, check=True, env=env, stdout=subprocess.DEVNULL)
            with (work / "results" / implementation / "timings.tsv").open(encoding="utf-8-sig", newline="") as f:
                rows = list(csv.DictReader(f, delimiter="\t"))
            if len(rows) != args.repeat or any(row["status"] != "ok" for row in rows):
                raise RuntimeError(f"Failed {implementation} run for {job['id']}: {rows}")
            for row in rows:
                samples.append(dict(round=round_number, implementation=implementation, id=job["id"],
                                    rep=row["rep"], trace_ms=row["trace_ms"], decode_ms=row["decode_ms"],
                                    allocated_bytes=row.get("trace_allocated_bytes", "")))

def write_table(path, rows):
    with path.open("w", encoding="utf-8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=list(rows[0]), delimiter="\t", lineterminator="\n")
        writer.writeheader()
        writer.writerows({k: ("NA" if v == "" and k in ("allocated_bytes", "median_allocated_bytes") else v) for k, v in row.items()} for row in rows)

write_table(out / "samples.tsv", samples)
summary = []
for job in jobs:
    for implementation in ("dotnet", "rust"):
        rows = [s for s in samples if s["id"] == job["id"] and s["implementation"] == implementation]
        times = [float(s["trace_ms"]) for s in rows]
        median = statistics.median(times)
        allocations = [int(s["allocated_bytes"]) for s in rows if s["allocated_bytes"]]
        summary.append(dict(id=job["id"], implementation=implementation, count=len(times),
                            median_ms=round(median, 4),
                            mad_ms=round(statistics.median(abs(t - median) for t in times), 4),
                            median_allocated_bytes=int(statistics.median(allocations)) if allocations else ""))
write_table(out / "summary.tsv", summary)
print(out)
