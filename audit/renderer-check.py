"""Compare Skia SVG and resvg rendering of freshly traced .NET and Rust output."""
import argparse
import csv
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument("--filter", default=r"^(forest|luciano|thin|alpha|junction)-color-(cutout-polygon|stacked-spline)$")
args = parser.parse_args()
root = Path(__file__).resolve().parent
build = root / ".build"
dotnet = root / "harness-dotnet/bin/Release/net10.0/Audit.dll"
renderer = build / "rust-target/release" / ("render-svg.exe" if os.name == "nt" else "render-svg")
rust = build / "rust-target/release" / ("vtracer-audit.exe" if os.name == "nt" else "vtracer-audit")
with (build / "jobs.tsv").open(encoding="utf-8-sig", newline="") as f:
    reader = csv.DictReader(f, delimiter="\t")
    fields = reader.fieldnames
    jobs = [r for r in reader if re.search(args.filter, r["id"])]
if not jobs or not dotnet.is_file() or not renderer.is_file() or not rust.is_file():
    parser.error("No matching jobs or missing harness; run audit/setup.ps1 first")
out = Path(tempfile.mkdtemp(prefix="renderer-check-", dir=build))
(out / ".build/inputs").mkdir(parents=True)
for name in {r["name"] for r in jobs}:
    shutil.copyfile(build / "inputs" / (name + ".rgba"), out / ".build/inputs" / (name + ".rgba"))
with (out / ".build/jobs.tsv").open("w", encoding="utf-8", newline="") as f:
    writer = csv.DictWriter(f, fieldnames=fields, delimiter="\t", lineterminator="\n")
    writer.writeheader()
    writer.writerows(jobs)
env = os.environ.copy()
env.pop("VTRACER_AUDIT_FILTER", None)
subprocess.run(["dotnet", str(dotnet), "run", str(out), "1", "3"], check=True, env=env)
subprocess.run([str(rust), str(out), "1", "3"], check=True, env=env)
subprocess.run(["dotnet", str(dotnet), "render", str(out)], check=True, env=env)
(out / "results/resvg").mkdir(parents=True)
for job in jobs:
    for implementation in ("dotnet", "rust"):
        subprocess.run([str(renderer), str(out / "results" / implementation / (job["id"] + ".svg")),
                        str(out / "results/resvg" / (job["id"] + "-" + implementation + ".png"))], check=True)
subprocess.run(["dotnet", str(dotnet), "compare-renderers", str(out)], check=True, env=env)
(out / "results/resvg4").mkdir()
for job in jobs:
    if not job["id"].endswith("cutout-polygon") or job["name"] == "alpha":
        continue
    for implementation in ("dotnet", "rust"):
        subprocess.run([str(renderer), str(out / "results" / implementation / (job["id"] + ".svg")),
                        str(out / "results/resvg4" / (job["id"] + "-" + implementation + ".png")), "4"], check=True)
subprocess.run(["dotnet", str(dotnet), "scaled-coverage", str(out)], check=True, env=env)
print(out)
