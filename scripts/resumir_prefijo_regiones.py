"""Consolida la comparación pareada de caché y regiones del chat."""
import csv
import hashlib
import json
from pathlib import Path
import re
import sys


def readings(folder):
    with (folder/"vram.csv").open() as f:
        rows=list(csv.DictReader(f))
    if not rows or any(int(x["libre_bytes"])<=0 for x in rows):
        raise ValueError(folder)
    def free(name=None):
        return round(min(int(x["libre_bytes"]) for x in rows if not name or x["etapa"]==name)/2**20,3)
    return free


def text_rows(base,k):
    reference={}
    for mode in ("base","rapido"):
        folder=base/f"prefijo-{mode}37"/str(k)
        free=readings(folder)
        log=(folder/"glimmer.log").read_text(errors="replace")
        events=re.findall(r"prefix (hit|save) tokens=(\d+) bytes=(\d+)",log)
        if [e[0] for e in events]!=["save","hit","hit","save"]:
            raise ValueError(events)
        cases=["edicion-high-inicial","edicion-high-repetida","control-high-pregunta","control-high-cambio"]
        for name,(event,tokens,size) in zip(cases,events,strict=True):
            r=json.loads((folder/(name+".json")).read_bytes())
            if not r["shape"] or not all(r["checks"]) or r["finish"]!="stop":
                raise ValueError(name)
            pair=(r["sha"],r["answer"])
            if reference.setdefault(name,pair)!=pair:
                raise ValueError("Salida distinta en "+name)
            if name.startswith("edicion"):
                result=json.loads((folder/(name+".js.test")).read_bytes())
                if result["checks"]!=19 or result["failures"]:
                    raise ValueError(result)
            yield dict(k=k,modo=mode,caso=name,entrada=r["prompt"],operacion=event,prefijo=tokens,
                       memoria_mib=round(int(size)/2**20,2),primero_s=r["first_s"],total_s=r["seconds"],
                       campos=sum(r["checks"]),libre_mib=free(name),minimo_sesion_mib=free(),
                       respuesta_sha256=hashlib.sha256(r["answer"].encode()).hexdigest())


def image_rows(base,k,series="regiones37"):
    folder=base/series/str(k)
    free=readings(folder)
    log=(folder/"glimmer.log").read_text(errors="replace")
    media=re.findall(r"images=(\d+) hits=(\d+) cells=(\d+) media_ms=([\d.]+)",log)
    answers=(folder/"answers.jsonl").read_text().splitlines()
    if len(media)!=9 or "CPU fallback" in log:
        raise ValueError(folder)
    seen=set()
    for raw,(count,hits,tokens,ms) in zip(answers,media,strict=True):
        r=json.loads(raw)
        stage=r["case"]+"-"+r["mode"]
        if stage in seen or r["finish"]!="stop":
            raise ValueError(stage)
        seen.add(stage)
        v=json.loads(r["answer"])
        score=sum(x==y for x,y in zip(v,r["expected"]))
        yield dict(k=k,caso=r["case"],modo=r["mode"],imagenes=count,reusadas=hits,celdas=tokens,
                   visual_ms=ms,total_s=r["seconds"],aciertos=score,exacta=int(v==r["expected"]),
                   libre_mib=free(stage),minimo_sesion_mib=free(),valores=json.dumps(v))


if __name__=="__main__":
    for fun,dest in [(text_rows,sys.argv[2]),(image_rows,sys.argv[3])]:
        rows=[r for k in (96,128) for r in fun(Path(sys.argv[1]),k)]
        with Path(dest).open("x",encoding="utf8",newline="") as f:
            writer=csv.DictWriter(f,fieldnames=rows[0].keys(),lineterminator="\n")
            writer.writeheader()
            writer.writerows(rows)
