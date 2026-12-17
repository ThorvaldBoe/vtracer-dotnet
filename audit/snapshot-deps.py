"""Capture the exact .NET dependency source files used by the audit."""
from pathlib import Path
import hashlib, json, subprocess, zipfile, sys
root=Path(__file__).resolve().parent
ports=Path(sys.argv[1] if len(sys.argv)>1 else "C:/Code/rust-library-ports")
repos={"flo":ports/"targets/flo-curves-dotnet","vision":ports/"targets/visioncortex-dotnet"}
subdirs={"flo":"src/FloCurves","vision":"src/VisionCortex"}
manifest={"description":"Source snapshot for isolated audit builds. Includes working-tree changes in the dependency checkout.","repos":{},"files":{}}
with zipfile.ZipFile(root/"dependencies.zip","w",compression=zipfile.ZIP_DEFLATED,compresslevel=9) as z:
    def add(name,data):
        info=zipfile.ZipInfo(name,(2026,12,17,0,0,0)); info.compress_type=zipfile.ZIP_DEFLATED
        z.writestr(info,data)
        manifest["files"][name]=hashlib.sha256(data).hexdigest()
    for key,repo in repos.items():
        def git(*args): return subprocess.check_output(["git","-C",str(repo),*args],text=True).strip()
        manifest["repos"][key]={"head":git("rev-parse","HEAD"),"status":git("status","--short","--untracked-files=all")}
        for p in sorted((repo/subdirs[key]).rglob("*.cs")):
            if {"bin","obj"}.intersection(p.parts): continue
            add(key+"/"+p.relative_to(repo/subdirs[key]).as_posix(),p.read_bytes())
        for p in sorted(repo.iterdir()):
            if p.is_file() and (p.name.startswith("LICENSE") or p.name=="THIRD_PARTY_NOTICES.md"):
                add(key+"/notices/"+p.name,p.read_bytes())
manifest["archive_sha256"]=hashlib.sha256((root/"dependencies.zip").read_bytes()).hexdigest()
(root/"dependencies.json").write_text(json.dumps(manifest,indent=2)+"\n",encoding="utf8")
