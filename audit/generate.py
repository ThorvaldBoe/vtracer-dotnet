"""Deterministic raster fixtures and matched conversion matrix. Python 3 stdlib."""
from pathlib import Path
import hashlib, json, math, random, struct, zlib

ROOT = Path(__file__).resolve().parent
FIX = ROOT / "fixtures"
BUILD = ROOT / ".build"
INPUT = BUILD / "inputs"
INPUT.mkdir(parents=True, exist_ok=True)

def png(path, w, h, data):
    def chunk(tag, body):
        return struct.pack(">I", len(body))+tag+body+struct.pack(">I", zlib.crc32(tag+body)&0xffffffff)
    rows = b"".join(b"\0"+data[y*w*4:(y+1)*w*4] for y in range(h))
    path.write_bytes(b"\x89PNG\r\n\x1a\n"+chunk(b"IHDR",struct.pack(">IIBBBBB",w,h,8,6,0,0,0))+
                     chunk(b"IDAT",zlib.compress(rows,9))+chunk(b"IEND",b""))

INK=(24,35,55,255); PAPER=(248,245,235,255); RED=(220,65,58,255)
BLUE=(38,105,190,255); GOLD=(244,180,55,255); GREEN=(42,150,105,255)
CLEAR=(0,0,0,0)
GLYPHS={"V":["10001","10001","10001","10001","01010","01010","00100"],
        "E":["11111","10000","10000","11110","10000","10000","11111"],
        "C":["01111","10000","10000","10000","10000","10000","01111"],
        "T":["11111","00100","00100","00100","00100","00100","00100"],
        "O":["01110","10001","10001","10001","10001","10001","01110"],
        "R":["11110","10001","10001","11110","10100","10010","10001"]}
def segment(x,y,ax,ay,bx,by):
    t=max(0,min(1,((x-ax)*(bx-ax)+(y-ay)*(by-ay))/((bx-ax)**2+(by-ay)**2)))
    return math.hypot(x-ax-t*(bx-ax),y-ay-t*(by-ay))
def color(name,x,y,w,h):
    u=x/w; v=y/h; r=math.hypot(u-.5,(v-.5)*h/w)
    if name=="mark":
        if .18<r<.34: return BLUE
        if abs(u-.5)+abs((v-.5)*h/w)<.14: return GOLD
        return PAPER
    if name=="icons":
        k=min(2,int(u*3)); a=u*3-k-.5; b=v-.5
        if k==0 and abs(a)+abs(b)<.36: return RED
        if k==1 and .19<math.hypot(a,b)<.31: return BLUE
        if k==2 and abs(a)<.27 and abs(b)<.27: return GREEN
        return PAPER
    if name in ("text","scan"):
        scale=3; xx=int(x//scale)-3; yy=int(y//scale)-4
        word="VECTOR"; k=xx//6; col=xx%6
        ink=0<=k<len(word) and 0<=yy<7 and col<5 and GLYPHS[word[k]][yy][col]=="1"
        if name=="scan":
            seed=(int(x)*73856093 ^ int(y)*19349663 ^ 12345)&0xffffffff
            noise=(seed%31)-15
            base=(45 if ink else 210)+int(25*u)+noise
            if seed%173==0: base=30
            return (base,base,base,255)
        return INK if ink else PAPER
    if name=="line-art":
        d=min(segment(x,y,w*.1,h*.8,w*.45,h*.15),
              segment(x,y,w*.45,h*.15,w*.9,h*.8),
              segment(x,y,w*.1,h*.8,w*.9,h*.8))
        return INK if d<1.25 or abs(r-.16)<.008 else PAPER
    if name=="landscape":
        if v>.72+.09*math.sin(13*u): return GREEN
        if v>.53+.14*math.sin(8*u+1): return BLUE
        if math.hypot(u-.72,(v-.25)*h/w)<.11: return GOLD
        return (133,199,223,255)
    if name=="gradient":
        return (int(255*u),int(255*v),int(255*(1-u)),255)
    if name=="radial":
        q=min(255,int(255*r/.55)); return (q,80,255-q,255)
    if name=="ring":
        return BLUE if .17<r<.37 else PAPER
    if name=="checker":
        return INK if (int(x//12)+int(y//12))%2 else PAPER
    if name=="thin":
        return INK if int(x)%13==0 or int(y)%17==0 or abs(y-x*h/w)<.7 else PAPER
    if name=="junction":
        if u<.5: return RED
        return BLUE if v<.5 else GOLD
    if name=="alpha":
        return (*BLUE[:3], 255 if r<.24 else 96) if r<.38 else CLEAR
    if name=="holes":
        return GREEN if .15<r<.36 and not (.48<u<.52 and v<.5) else CLEAR
    if name=="bands":
        return [RED,GOLD,GREEN,BLUE][min(3,int(u*4))]
    if name=="tiny":
        return RED if abs(u-.5)+abs(v-.5)<.42 else PAPER
    if name=="panorama":
        return BLUE if int(u*24)%2==0 and .15<v<.85 else PAPER
    if name=="noise":
        seed=(int(x)*73856093 ^ int(y)*19349663 ^ 7301)&0xffffffff
        n=seed%25-12
        base=65 if r<.27 else 220
        return tuple(max(0,min(255,c+n)) for c in (base,base,base))+(255,)
    if name=="curves":
        if abs(v-(.5+.29*math.sin(u*math.tau)))<.035: return RED
        if abs(r-.25)<.018: return BLUE
        return PAPER
    raise ValueError(name)

sizes={n:(160,120) for n in ["mark","icons","text","scan","line-art","landscape","gradient","radial",
                             "ring","checker","thin","junction","alpha","holes","bands","noise","curves"]}
sizes.update(tiny=(16,16),panorama=(768,24),forest=(256,171),luciano=(256,170))
aa={"mark","line-art","landscape","ring","alpha","holes","curves"}
for name,(w,h) in sizes.items():
    if name in ("forest","luciano"): continue
    data=bytearray()
    for y in range(h):
        for x in range(w):
            if name in aa:
                samples=[color(name,x+dx,y+dy,w,h) for dx in (.25,.75) for dy in (.25,.75)]
                # Average premultiplied samples, then store straight RGBA.
                a=sum(s[3] for s in samples)
                rgb=[round(sum(s[c]*s[3] for s in samples)/a) if a else 0 for c in range(3)]
                data.extend([*rgb,round(a/4)])
            else: data.extend(color(name,x+.5,y+.5,w,h))
    png(FIX/(name+".png"),w,h,data)
    (INPUT/(name+".rgba")).write_bytes(data)

jobs=[]
for name,(w,h) in sizes.items():
    for hierarchy in ("stacked","cutout"):
        for mode in ("pixel","polygon","spline"):
            jobs.append((name+"-color-"+hierarchy+"-"+mode,name,w,h,"color",hierarchy,mode,"default"))
    if name in {"mark","text","scan","line-art","ring","checker","thin","noise","tiny","panorama"}:
        for hierarchy in ("stacked","cutout"):
            for mode in ("pixel","polygon","spline"):
                jobs.append((name+"-bw-"+hierarchy+"-"+mode,name,w,h,"bw",hierarchy,mode,"default"))
    if name in {"scan","noise"}:
        jobs.append((name+"-adaptive",name,w,h,"bw","stacked","spline","adaptive"))
    if name in {"gradient","radial","forest","luciano","landscape"}:
        for cluster,profile in (("color","photo"),("color","quant8"),("water","default")):
            jobs.append((name+"-"+profile+"-"+cluster,name,w,h,cluster,"stacked","spline",profile))
    if name in {"gradient","radial"}:
        jobs.append((name+"-fine-color",name,w,h,"color","stacked","spline","fine"))
    if name=="thin":
        for mode in ("polygon","spline"):
            jobs.append((name+"-keep-bw-"+mode,name,w,h,"bw","stacked",mode,"keep"))
(BUILD/"jobs.tsv").write_text("id\tname\twidth\theight\tcluster\thierarchy\tmode\tprofile\n"+
                            "".join("\t".join(map(str,j))+"\n" for j in jobs),encoding="utf8")
def sha(p): return hashlib.sha256(p.read_bytes()).hexdigest()
manifest={"synthetic":"audit/generate.py, formulas and seeds embedded; 2x2 coverage sampling where listed",
          "generated-forest.png":{"source":"built-in image_gen","seed":"unavailable",
          "prompt":"Photorealistic natural texture reference photograph for raster vectorization testing. Close-up of a sunlit mossy forest floor with small fern fronds, tiny pebbles and textured bark, detailed organic edges, realistic natural daylight, no text, no borders, no watermark.",
          "license":"AI-generated for this audit; no external license asserted"},
          "unsplash-luciano.jpg":{"source":"https://unsplash.com/photos/LATYeZyw88c ; pinned VTracer docs/assets/samples/angel-luciano-LATYeZyw88c-unsplash-s.jpg",
          "license":"Unsplash License https://unsplash.com/license ; verify individual rights before reuse"},
          "sha256":{p.name:sha(p) for p in sorted(FIX.iterdir()) if p.is_file()}}
(ROOT/"sources.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf8")
print(f"{len(sizes)} images, {len(jobs)} jobs")
