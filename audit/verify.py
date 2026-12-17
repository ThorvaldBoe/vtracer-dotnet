"""Verify deliverable integrity. Pass --record to refresh asset hashes after a rerun."""
from pathlib import Path
import argparse,csv,hashlib,json
root=Path(__file__).resolve().parent
p=argparse.ArgumentParser(); p.add_argument("--record",action="store_true"); args=p.parse_args()
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
def tsv(p):
    with p.open(encoding="utf-8-sig",newline="") as f: return list(csv.DictReader(f,delimiter="\t"))
sources=json.loads((root/"sources.json").read_text(encoding="utf8"))
for name,digest in sources["sha256"].items(): assert sha(root/"fixtures"/name)==digest,name
deps=json.loads((root/"dependencies.json").read_text(encoding="utf8"))
assert sha(root/"dependencies.zip")==deps["archive_sha256"]
rows=tsv(root/"results/audit-table.tsv")
for impl,count in (("dotnet",207),("rust",207),("potrace",10)):
    found=[r for r in rows if r["impl"]==impl]
    assert len(found)==count,(impl,len(found))
    for r in found:
        assert r["status"]=="ok",r
        assert (root/"results"/impl/(r["id"]+".svg")).is_file(),r["id"]
        assert (root/"results/rendered"/(r["id"]+"-"+impl+".png")).is_file(),r["id"]
assert len(tsv(root/"results/scorecards.tsv"))==len(rows)
assets=sorted(p for folder in ("dotnet","rust","potrace","rendered","sources","sheets","focus")
              for p in (root/"results"/folder).rglob("*") if p.is_file())
inventory=root/"results/checksums.sha256"
if args.record:
    inventory.write_text("".join(f"{sha(p)}  {p.relative_to(root).as_posix()}\n" for p in assets),encoding="utf8")
else:
    for line in inventory.read_text(encoding="utf8").splitlines():
        digest,name=line.split("  ",1); assert sha(root/name)==digest,name
print(f"Verified {len(rows)} scored conversions and {len(assets)} visual assets.")
