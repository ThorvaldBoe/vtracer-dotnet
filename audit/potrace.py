"""Independent BW comparator. Requires a separately installed Potrace 1.16."""
from pathlib import Path
import argparse, subprocess, re
root=Path(__file__).resolve().parent
p=argparse.ArgumentParser()
p.add_argument("executable",type=Path)
args=p.parse_args()
out=root/"results"/"potrace"
out.mkdir(parents=True,exist_ok=True)
inputs=root/".build"/"inputs"
for row in (root/".build"/"jobs.tsv").read_text(encoding="utf8").splitlines()[1:]:
    ident,name,ws,hs,cluster,hierarchy,mode,profile=row.split("\t")
    if cluster!="bw" or hierarchy!="stacked" or mode!="spline" or profile!="default": continue
    w,h=int(ws),int(hs)
    raw=(inputs/(name+".rgba")).read_bytes()
    stride=(w+7)//8
    bits=bytearray(stride*h)
    for y in range(h):
        for x in range(w):
            i=(y*w+x)*4
            if sum(raw[i:i+3])//3<128:
                bits[y*stride+x//8] |= 128>>(x%8)
    pbm=root/".build"/(name+".pbm")
    pbm.write_bytes(f"P4\n{w} {h}\n".encode()+bits)
    svg=out/(ident+".svg")
    subprocess.run([str(args.executable.resolve()),"-s","-t","15","--flat","--resolution","72","-o",str(svg),str(pbm)],check=True)
    # Potrace writes physical pt dimensions; the shared renderer uses CSS pixels.
    text=svg.read_text(encoding="utf8").replace(f'{w}.000000pt',str(w)).replace(f'{h}.000000pt',str(h))
    text=re.sub(r"<!DOCTYPE[^>]*>", "", text, flags=re.S)
    svg.write_text(text,encoding="utf8")
