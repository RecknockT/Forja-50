"""Compara ampliaciones 4K originales y compactas con la función del chat."""
import argparse
import json
import os
import subprocess
import sys
from pathlib import Path
from types import SimpleNamespace

from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0,str(Path(__file__).resolve().parent))
import vision_adaptativa as lab

CHAT = Path(__file__).resolve().parents[1]/"src/MiIALocal.Desktop/Workspace/Chat.js"


def trim(src, dest):
    js = CHAT.read_text(encoding="utf8")
    code = js[js.index("function regionBounds("):js.index("async function visualRegions(")]
    with Image.open(src) as im:
        result = subprocess.run(["node","-e",code+"""
const d=require("node:fs").readFileSync(0);
const view=new Uint32Array(d.buffer,d.byteOffset,d.length/4);
console.log(JSON.stringify(regionBounds(view,+process.argv[1],+process.argv[2])));
""",str(im.width),str(im.height)],input=im.convert("RGBA").tobytes(),capture_output=True,check=True)
        box=json.loads(result.stdout)
        if box is None:
            return src
        x,y,w,h=(box[k] for k in ("x","y","width","height"))
        im.crop((x,y,x+w,y+h)).save(dest)
        return dest


def plan(folder):
    jobs=list(lab.jobs(folder))
    _,files,prompt,expected=jobs[-2]
    yield "etiquetas",files,prompt,expected
    font=ImageFont.truetype(str(Path(os.environ["WINDIR"])/"Fonts/consola.ttf"),18)
    for case,values in [("terminal",["M4-5K2","R_H03","NB7.0","T12-8G"]),
                        ("tabla",["AZ_1762","MX-048","GT9-BP","KH.410"])]:
        im=Image.new("RGB",(3840,2160),"#fcfcfc" if case=="tabla" else "#191919")
        draw=ImageDraw.Draw(im)
        for i,val in enumerate(values):
            x=(i%2)*1920+270
            y=(i//2)*1080+340
            if case=="terminal":
                draw.text((x,y),f"PS > test --slot {i+1}\nresult = {val}",font=font,fill="white")
            else:
                draw.rectangle((x-30,y-70,x+640,y+65),outline="black",width=2)
                draw.text((x,y-50), "ITEM       CODIGO       TOTAL",font=font,fill="black")
                draw.text((x,y),f"{i+1}          {val:<12}  350",font=font,fill="black")
        path=folder/(case+".png")
        im.save(path)
        files=[path]
        for i in range(4):
            tile=folder/f"{case}-{i}.png"
            x,y=1920*(i%2),1080*(i//2)
            im.crop((max(0,x-32),max(0,y-32),min(3840,x+1952),min(2160,y+1112))).save(tile)
            files.append(tile)
        field="los cuatro valores de result" if case=="terminal" else "los cuatro valores de la columna CODIGO"
        yield case,files,f"Transcribí {field} en orden de lectura. Solo array JSON de cuatro cadenas."+lab.HELP+lab.TILES,values


def run(args):
    folder=args.root.resolve()/str(args.k)
    folder.mkdir(parents=True)
    meter=lab.Meter()
    bench=lab.lab.bench
    name,sha=bench.PACKS["glimmer"]
    bench.PACKS["glimmer"]=(args.pack.resolve()/name,sha)
    opts=SimpleNamespace(model="glimmer",context=args.k*1024,data=args.data.resolve(),work=folder,
                         wait=60,xhigh=False,paired_high=True,muse_lab=args.binary)
    def suite(base,key,model):
        with bench.call(base,key,"/vision/prepare",{}) as response:
            if json.load(response)["status"]!="ok":
                raise RuntimeError("Preparación")
        with (folder/"answers.jsonl").open("x",encoding="utf8") as stream:
            for case,files,prompt,expected in plan(folder):
                compact=[files[0]]+[trim(f,folder/("mini-"+f.name)) for f in files[1:]]
                variants=[("base",files),("compacto",compact)]
                if args.k==96:
                    variants.reverse()
                for mode,pics in [("completa",files[:1])]+variants:
                    meter.stage=case+"-"+mode
                    r=lab.lab.ask(base,key,model,pics,prompt.removesuffix(lab.TILES) if mode=="completa" else prompt)
                    r.update(case=case,mode=mode,expected=expected,ok=bench.score(r["answer"],expected) and r["finish"]=="stop")
                    print(json.dumps(r),file=stream,flush=True)
                    print(meter.stage,r["ok"],r["seconds"],flush=True)
        meter.stage="cierre"
    meter.run(folder,opts,suite)


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("root",type=Path)
    p.add_argument("k",type=int,choices=[96,128])
    p.add_argument("--binary",type=Path,required=True)
    p.add_argument("--pack",type=Path,required=True)
    p.add_argument("--data",type=Path,required=True)
    run(p.parse_args())
