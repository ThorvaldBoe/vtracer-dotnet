"""Summarize warmed paired watershed runs. Usage: python summarize-stabilization.py DIR PREFIX."""
import csv
import statistics
import sys
from collections import defaultdict
from pathlib import Path

folder, prefix = Path(sys.argv[1]), sys.argv[2]
samples = {}
for implementation in ("dotnet", "rust"):
    cases = defaultdict(list)
    for round_number in (1, 2, 3):
        path = folder / f"{prefix}{round_number}-{implementation}.tsv"
        with path.open(encoding="utf-8-sig", newline="") as stream:
            for row in csv.DictReader(stream, delimiter="\t"):
                if row["status"] != "ok":
                    raise ValueError(f"Failed run in {path}: {row}")
                cases[row["id"]].append(float(row["trace_ms"]))
    samples[implementation] = cases

ratios = []
print("case\tdotnet_ms\trust_ms\tratio\tdotnet_mad_ms\trust_mad_ms")
for name, net in samples["dotnet"].items():
    rust = samples["rust"][name]
    if len(net) < 21 or len(rust) < 21:
        raise ValueError(f"Insufficient repetitions for {name}")
    n, r = statistics.median(net), statistics.median(rust)
    mad = lambda values, median: statistics.median(abs(x - median) for x in values)
    ratios.append(n / r)
    print(f"{name}\t{n:.2f}\t{r:.2f}\t{n/r:.2f}\t{mad(net,n):.2f}\t{mad(rust,r):.2f}")
print(f"Median ratio: {statistics.median(ratios):.3f}")
