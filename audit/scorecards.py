"""Visual ratings for inspected spline sheets and cutout polygon cases.

Other modes inherit the nearest visual rating as a provisional estimate.
"""
from pathlib import Path
import csv
root=Path(__file__).resolve().parent
out=root/"results"
def read(p):
    with p.open(encoding="utf-8-sig",newline="") as f: return list(csv.DictReader(f,delimiter="\t"))
def write(p,rows):
    with p.open("w",encoding="utf8",newline="") as f:
        w=csv.DictWriter(f,fieldnames=list(rows[0]),delimiter="\t",lineterminator="\n")
        w.writeheader(); w.writerows(rows)

# Fidelity, edges, colors, artifacts. Higher is better. Scores refer to the source.
color={
"mark":((5,4,5,4),"Ring and diamond remain recognizable; slight rounding at tips."),
"icons":((5,4,5,4),"Three symbols retain their fills; diamond tips soften."),
"text":((4,4,5,4),"Block lettering readable; small corners soften."),
"scan":((3,3,4,2),"Lettering survives; mottled background becomes many patches."),
"line-art":((4,3,5,3),"Triangle and circle survive; thin strokes vary in width."),
"landscape":((5,4,5,4),"Flat hills and sun retain color; curved borders soften."),
"gradient":((1,1,2,2),"Smooth ramp collapses to one gray fill with defaults."),
"radial":((1,1,2,2),"Radial variation collapses to a single muted fill."),
"ring":((5,4,5,4),"Hole remains open; slight edge rounding."),
"checker":((5,5,5,5),"Square cells and corners remain clear."),
"thin":((3,2,4,2),"Diagonal breaks or widens around junctions."),
"junction":((5,5,5,5),"Three color junction is clean at source size."),
"alpha":((2,3,2,2),"Translucent band becomes opaque blue."),
"holes":((5,4,5,4),"Ring opening and inner hole survive."),
"bands":((5,5,5,5),"Flat vertical bands remain clean."),
"noise":((3,3,4,2),"Noise becomes small flat patches; disc remains clear."),
"curves":((4,3,5,3),"Crossing curves remain legible; width varies near crossings."),
"tiny":((3,3,5,3),"Spline rounds the pixel diamond noticeably."),
"panorama":((5,5,5,5),"Alternating bars retain placement."),
"forest":((3,2,3,2),"Texture becomes flat patches; fine fronds are lost."),
"luciano":((4,3,4,3),"Dog remains recognizable; grass and fur become patches."),
}
bw={
"mark":((4,4,5,4),"Threshold intentionally discards the lighter diamond."),
"text":((5,4,5,4),"Letters remain readable after thresholding."),
"scan":((4,4,5,4),"Fixed threshold removes much of the background noise."),
"line-art":((4,3,5,3),"Thin strokes vary in width around the intersection."),
"ring":((5,4,5,4),"Hole survives thresholding and smoothing."),
"checker":((5,5,5,5),"Alternating cells retain their boundaries."),
"thin":((3,2,5,2),"Diagonal is interrupted where small components are filtered."),
"noise":((5,4,5,4),"Threshold retains disc and suppresses speckle."),
"tiny":((3,3,5,3),"Small diamond is visibly rounded by spline fitting."),
"panorama":((5,5,5,5),"Bars remain intact after thresholding."),
}
profiles={
 "fine":{"gradient":((4,3,4,3),"Fine settings preserve the ramp with visible bands."),
         "radial":((4,4,4,3),"Fine settings preserve concentric color variation.")},
 "keep":{"thin":((3,2,5,2),"Disabling speckle filtering still leaves a broken diagonal.")},
 "photo":{"landscape":((5,4,5,4),"Flat colors remain clear."),
          "gradient":((3,2,4,2),"Photo preset produces visible bands and patches."),
          "radial":((3,3,4,2),"Concentric bands approximate the ramp."),
          "forest":((3,2,3,3),"Coarse patches lose fine texture."),
          "luciano":((3,2,4,3),"Dog is recognizable with flattened fur.")},
 "quant8":{"landscape":((5,4,5,4),"Flat colors remain clear."),
           "gradient":((1,1,2,2),"Palette fitting leaves a single gray region."),
           "radial":((1,1,2,2),"Palette fitting leaves a single muted region."),
           "forest":((2,2,3,2),"Eight-color limit removes fine texture."),
           "luciano":((2,2,2,2),"Limited palette suppresses the dog's warm colors.")},
 "water":{"landscape":((5,4,5,4),"Hills and sun retain their structure."),
          "gradient":((2,2,3,2),"Horizontal bands lose the horizontal color variation."),
          "radial":((2,2,3,2),"Large regions obscure the radial ramp."),
          "forest":((2,2,3,2),"Large flat regions discard most texture."),
          "luciano":((3,2,3,2),"Dog silhouette survives with limited facial detail.")},
 "adaptive":{"scan":((5,4,5,4),"Adaptive threshold retains the lettering."),
             "noise":((2,2,5,3),"Local threshold extracts a rim from the dark disc.")}
}
rows=[]
for r in read(out/"audit-table.tsv"):
    if r["impl"]=="potrace": continue
    name=r["image"]; impl=r["impl"]; cluster=r["cluster"]; mode=r["mode"]; hier=r["hierarchy"]
    base, note=(bw if cluster=="bw" else color)[name]
    scores=list(base)
    reviewed=(r["profile"]=="default" and mode=="spline" and hier=="stacked" and cluster in ("color","bw"))
    if r["profile"]=="default" and mode=="polygon" and hier=="cutout":
        reviewed=True
        if cluster=="color" and name in ("forest","luciano","thin","scan","noise"):
            if impl=="rust":
                scores[0]=max(1,scores[0]-1); scores[3]=max(1,scores[3]-1)
                note+=" Transparent gaps or light seams are visible in Rust."
            else: note+=" .NET retains more coverage in this case."
        elif name=="tiny":
            if impl=="dotnet": scores=[5,5,5,5]; note="Pixel staircase retained exactly; many line commands."
            else: scores=[3,3,5,3]; note="Polygon rounds the staircase and alters coverage."
        else: note+=" Cutout polygon inspected on the comparison sheets."
    elif not reviewed:
        note+=" Provisional rating inherited from stacked spline; inspect this mode separately."
        if mode=="pixel":
            note+=" Pixel mode preserves lattice geometry."
    if name=="tiny" and mode=="spline" and impl=="dotnet":
        scores[0]=max(1,scores[0]-1); scores[1]=max(1,scores[1]-1)
    profile="water" if cluster=="water" else r["profile"]
    if profile in profiles:
        values,note=profiles[profile][name]
        scores=list(values); reviewed=True
    paths,commands=int(r["paths"]),int(r["commands"])
    edit=5 if paths<=8 and commands<=100 else 4 if paths<=30 and commands<=400 else 3 if paths<=150 and commands<=2000 else 2 if paths<=1000 and commands<=10000 else 1
    simple=5 if commands<=30 else 4 if commands<=150 else 3 if commands<=600 else 2 if commands<=3000 else 1
    rows.append(dict(id=r["id"],impl=impl,visual_basis="sheet" if reviewed else "inferred",
        fidelity=scores[0],edges=scores[1],colors=scores[2],artifacts=scores[3],
        editability_proxy=edit,simplicity_proxy=simple,note=note))
pot={
 "mark":(4,4,5,4),"text":(5,4,5,4),"scan":(4,4,5,4),"line-art":(4,4,5,4),
 "ring":(5,4,5,4),"checker":(5,4,5,4),"thin":(4,4,5,3),"noise":(5,4,5,4),
 "tiny":(3,3,5,3),"panorama":(5,5,5,5)}
for r in read(out/"audit-table.tsv"):
    if r["impl"]!="potrace": continue
    scores=pot[r["image"]]; paths,commands=int(r["paths"]),int(r["commands"])
    edit=5 if paths<=8 and commands<=100 else 4 if paths<=30 and commands<=400 else 3 if paths<=150 and commands<=2000 else 2 if paths<=1000 and commands<=10000 else 1
    simple=5 if commands<=30 else 4 if commands<=150 else 3 if commands<=600 else 2 if commands<=3000 else 1
    rows.append(dict(id=r["id"],impl="potrace",visual_basis="sheet",fidelity=scores[0],edges=scores[1],
        colors=scores[2],artifacts=scores[3],editability_proxy=edit,simplicity_proxy=simple,
        note="Independent binary trace; see potrace sheets."))
write(out/"scorecards.tsv",rows)
