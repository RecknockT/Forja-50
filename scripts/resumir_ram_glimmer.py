"""Valida la secuencia y compara la salida visible y los tiempos sin ejecutar código."""
import csv
import hashlib
import json
from pathlib import Path
import re
import sys
import tempfile

sys.path.insert(0,str(Path(__file__).resolve().parent))
import medir_ram_glimmer as lab


def rows(folder, k, mode, plan, reference):
    with (folder/"vram.csv").open() as f:
        samples=list(csv.DictReader(f))
    if not samples or min(int(r["libre_bytes"]) for r in samples)<=0:
        raise ValueError("Muestreo incompleto")
    log=(folder/"glimmer.log").read_text(errors="replace")
    if "CPU fallback" in log or f"context={k*1024} " not in log:
        raise ValueError(folder)
    engine=(folder/"engine.sha").read_text()
    answers=[json.loads(s) for s in (folder/"answers.jsonl").read_text().splitlines()]
    events=re.findall(r"images=(\d+) hits=(\d+) cells=(\d+) media_ms=([\d.]+)",log)
    if len(events)!=6:
        raise ValueError(events)
    groups=re.split(r"\[muse\] KV rows=",log)
    text=[block for block in groups if re.match(r"(90112|24576) ",block)]
    if len(text)!=6:
        raise ValueError("Comprobar longitudes de entrada")
    counts={}
    for i,(answer,(name,msg,expected)) in enumerate(zip(answers,plan,strict=True)):
        counts[name]=counts.get(name,0)+1
        stage=name+"-"+str(counts[name])
        fingerprint=hashlib.sha256(json.dumps(msg,sort_keys=True).encode()).hexdigest()
        if answer["case"]!=stage or fingerprint!=answer["sha"] or answer["finish"]!="stop":
            raise ValueError(stage)
        value=answer["answer"]
        correct=lab.bench.score(value,expected)
        baseline=reference.setdefault(stage,(fingerprint,value))
        if baseline[0]!=fingerprint:
            raise ValueError("Cambio en los mensajes")
        vram=[int(r["libre_bytes"]) for r in samples if r["etapa"]==stage]
        images,hits,cells,ms=events[i-6] if i>=6 else ("","","","")
        block=text[i] if i<6 else ""
        prefixes=re.findall(r"prefix hit tokens=(\d+)",block)
        saved=re.findall(r"prefix save tokens=(\d+)",block)
        yield dict(k=k,motor=mode,caso=stage,entrada=answer["tokens"],salida=answer["output"],
                   primero_s=answer["first"],total_s=answer["seconds"],exacta=int(correct),
                   identica=int(baseline[1]==value),prefijo=int(prefixes[0]) if prefixes else 0,
                   guardados=len(saved),imagenes=images,reusadas=hits,celdas=cells,vision_ms=ms,
                   rss_mib=answer["rss"],privada_mib=answer["private"],muestras=len(vram),
                   libre_mib=round(min(vram)/2**20,2),
                   minimo_sesion_mib=round(min(int(x["libre_bytes"]) for x in samples)/2**20,2),
                   motor_sha256=engine,entrada_sha256=fingerprint,
                   respuesta_sha256=hashlib.sha256(value.encode()).hexdigest())


if __name__=="__main__":
    result=[]
    with tempfile.TemporaryDirectory() as tmp:
        plan=list(lab.turns(Path(tmp)))
        for k in (96,128):
            ref={}
            for mode,root in zip(("base","ram"),sys.argv[1:3],strict=True):
                data=list(rows(Path(root)/str(k),k,mode,plan,ref))
                result.extend(data)
                print(k,mode,sum(r["exacta"] for r in data),sum(r["identica"] for r in data),
                      round(sum(r["total_s"] for r in data),3),data[0]["minimo_sesion_mib"])
    with Path(sys.argv[3]).open("x",encoding="utf8",newline="") as f:
        w=csv.DictWriter(f,fieldnames=result[0].keys(),lineterminator="\n")
        w.writeheader()
        w.writerows(result)
