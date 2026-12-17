"""Aggregate timings, SVG structure, raster metrics and paired comparisons."""
from pathlib import Path
import csv, math, statistics as s, re, xml.etree.ElementTree as ET
root=Path(__file__).resolve().parent
out=root/"results"
def read(path):
    with path.open(encoding="utf-8-sig",newline="") as f: return list(csv.DictReader(f,delimiter="\t"))
def write(path,rows):
    if not rows: return
    with path.open("w",encoding="utf-8",newline="") as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0]),delimiter="\t",lineterminator="\n")
        w.writeheader(); w.writerows(rows)
jobs=read(root/".build/jobs.tsv")
metrics={(r["id"],r["impl"]):r for r in read(out/"raster-metrics.tsv")}
pairs={r["id"]:r for r in read(out/"pair-metrics.tsv")}
timings={}
for impl in ("dotnet","rust"):
    for r in read(out/impl/"timings.tsv"):
        timings.setdefault((r["id"],impl),[]).append(r)
def structure(path):
    if not path.exists(): return dict(bytes=0,paths=0,commands=0,cubics=0,subpaths=0)
    doc=ET.parse(path)
    paths=[e.attrib.get("d","") for e in doc.iter() if e.tag.split("}")[-1]=="path"]
    # Count explicit command letters. Implicit repeated coordinate groups are excluded.
    return dict(bytes=path.stat().st_size,paths=len(paths),
                commands=sum(len(re.findall(r"[MmLlHhVvCcSsQqTtAaZz]",d)) for d in paths),
                cubics=sum(len(re.findall(r"[CcSs]",d)) for d in paths),
                subpaths=sum(len(re.findall(r"[Mm]",d)) for d in paths))
rows=[]
for job in jobs:
    ident=job["id"]
    for impl in ("dotnet","rust","potrace"):
        if (ident,impl) not in metrics: continue
        ts=timings.get((ident,impl),[])
        ok=[r for r in ts if r["status"]=="ok"]
        row={"id":ident,"image":job["name"],"cluster":job["cluster"],"hierarchy":job["hierarchy"],
             "mode":job["mode"],"profile":job["profile"],"impl":impl,
             "status":"ok" if impl=="potrace" or ok else (ts[0]["status"] if ts else "missing")}
        for field in ("decode_ms","build_ms","trace_ms","write_ms","segment_ms","finish_ms"):
            values=[float(r[field]) for r in ok]
            med=s.median(values) if values else 0
            row[field+"_median"]=round(med,4) if values else ""
            if field=="trace_ms":
                row["trace_min"]=round(min(values),4) if values else ""
                row["trace_max"]=round(max(values),4) if values else ""
                row["trace_mad"]=round(s.median(abs(v-med) for v in values),4) if values else ""
        row.update(structure(out/impl/(ident+".svg")))
        row.update({k:metrics[(ident,impl)][k] for k in ("mae","alpha_mae","edge_mae","transparent_fraction")})
        row["pair_fraction_gt40"]=pairs.get(ident,{}).get("fraction_gt40","")
        rows.append(row)
write(out/"audit-table.tsv",rows)
for impl in ("dotnet","rust","potrace"):
    print(impl, sum(r["impl"]==impl for r in rows))
paired=[]
for job in jobs:
    a=next(r for r in rows if r["id"]==job["id"] and r["impl"]=="dotnet")
    b=next(r for r in rows if r["id"]==job["id"] and r["impl"]=="rust")
    paired.append({"id":job["id"],"dotnet_mae":a["mae"],"rust_mae":b["mae"],
                   "net_minus_rust_mae":round(float(a["mae"])-float(b["mae"]),4),
                   "net_trace_ms":a["trace_ms_median"],"rust_trace_ms":b["trace_ms_median"],
                   "net_over_rust":round(float(a["trace_ms_median"])/max(.0001,float(b["trace_ms_median"])),3),
                   "net_bytes":a["bytes"],"rust_bytes":b["bytes"],
                   "pair_fraction_gt40":a["pair_fraction_gt40"]})
write(out/"paired.tsv",paired)
