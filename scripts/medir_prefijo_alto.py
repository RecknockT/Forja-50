"""Mide prefijos con código real en alto sin ejecutar las salidas."""
import argparse
import hashlib
import json
import sys
from pathlib import Path
from types import SimpleNamespace

sys.path.insert(0,str(Path(__file__).resolve().parent))
import comparar_alto as pair
import vision_adaptativa as vision


def main():
    parser=argparse.ArgumentParser()
    parser.add_argument("root",type=Path)
    parser.add_argument("k",type=int,choices=[96,128])
    parser.add_argument("--binary",type=Path,required=True)
    parser.add_argument("--pack",type=Path,required=True)
    parser.add_argument("--data",type=Path,required=True)
    args=parser.parse_args()
    work=args.root.resolve()/str(args.k)
    work.mkdir(parents=True)
    bench=vision.lab.bench
    name,sha=bench.PACKS["glimmer"]
    bench.PACKS["glimmer"]=(args.pack.resolve()/name,sha)
    opts=SimpleNamespace(model="glimmer",context=args.k*1024,data=args.data.resolve(),work=work,
                         wait=60,xhigh=False,paired_high=True,muse_lab=args.binary)
    meter=vision.Meter()

    def suite(base,key,model):
        for name,task,prompt,expected in pair.jobs():
            if task not in ("edicion","control"):
                continue
            meter.stage=name
            r=bench.measure(base,key,model,prompt,effort="high",output_limit=6144,timeout=480)
            r["checks"],r["shape"]=pair.evaluate(r,task,expected)
            r["sha"]=hashlib.sha256(prompt.encode()).hexdigest()
            (work/(name+".json")).write_text(json.dumps(r,ensure_ascii=False),encoding="utf8")
            print(name,r["first_s"],r["seconds"],r["finish"],sum(r["checks"]),r["shape"],flush=True)
        meter.stage="cierre"
    meter.run(work,opts,suite)


if __name__=="__main__":
    main()
