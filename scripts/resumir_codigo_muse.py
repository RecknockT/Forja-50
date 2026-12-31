"""Reúne métricas de las dos ventanas después de revisar y probar las funciones."""
import argparse
import csv
import json
import sys
from pathlib import Path

def rows(folder,ctx):
    plan=json.loads((folder/"plan.json").read_text())
    for model in ("qwen","glimmer"):
        for file in sorted((folder/model).glob("*.json")):
            r=json.loads(file.read_text("utf8"))
            target=next(v for v in plan[r["task"]].values() if v["sha"]==r["sha"])
            code=target["code"][model]
            js=file.with_suffix(".js.test")
            passed=""
            if js.exists():
                result=json.loads(js.read_text("utf-8-sig"))
                passed=result["checks"]-len(result["failures"])
            yield [ctx,model,r["task"],r["label"],code,r["prompt"],r["tokens"],r["finish"],
                   r["seconds"],r["visible_s"],r["free_min"],int(r["shape"]),sum(r["checks"]),len(r["checks"]),passed,
                   int(r["shape"] and all(r["checks"]) and r["finish"]=="stop" and (r["task"]=="perfil" or passed==19)),r["sha"]]

if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("base",type=Path)
    parser.add_argument("expanded",type=Path)
    args=parser.parse_args()
    writer=csv.writer(sys.stdout,lineterminator="\n")
    writer.writerow(["contexto","modelo","tarea","variante","tokens_codigo","entrada","salida","fin",
                     "segundos","primera_respuesta_visible_s","min_libre_MiB","estructura","aciertos_json","preguntas","js_de_19","exito","sha256_texto"])
    for folder,ctx in [(args.base,98304),(args.expanded,131072)]:
        writer.writerows(rows(folder,ctx))
