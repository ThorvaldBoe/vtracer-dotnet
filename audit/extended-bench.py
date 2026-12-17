"""Prepare real-image workloads and benchmark at 512/1024 px on the long edge."""
import argparse
import hashlib
import json
from pathlib import Path
import subprocess
import tempfile

parser = argparse.ArgumentParser()
parser.add_argument("--rounds", type=int, default=2)
parser.add_argument("--warm", type=int, default=1)
parser.add_argument("--repeat", type=int, default=3)
args = parser.parse_args()
root = Path(__file__).resolve().parent
sources = json.loads((root / "extended-sources.json").read_text(encoding="utf-8"))
for filename, source in sources.items():
    digest = hashlib.sha256((root / "fixtures" / filename).read_bytes()).hexdigest()
    if digest != source["sha256"]:
        raise ValueError(f"Fixture hash mismatch: {filename}")
out = Path(tempfile.mkdtemp(prefix="extended-input-", dir=root / ".build"))
dotnet = root / "harness-dotnet/bin/Release/net10.0/Audit.dll"
subprocess.run(["dotnet", str(dotnet), "prepare-extended", str(out), str(root / "fixtures")], check=True)
subprocess.run(["python", str(root / "randomized-bench.py"), "--input-root", str(out),
                "--filter", ".", "--rounds", str(args.rounds), "--warm", str(args.warm),
                "--repeat", str(args.repeat), "--seed", "7341"], check=True)
print("Decoded-image timings:", out / "results/decode-images.tsv")
