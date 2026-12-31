"""Convierte la serie de muse_kv.py en CSV y contrasta la reutilización con los registros."""
import argparse
import csv
import json
from pathlib import Path
import re
import sys


def rows(work, model, control=False):
    log = (work / f"{model}.log").read_text("utf8", errors="replace")
    if model == "glimmer":
        events = [(event, int(n) if event == "hit" else 0, int(size))
                  for event, n, size in re.findall(r"prefix (save|hit) tokens=(\d+) bytes=(\d+)", log)]
        levels = ["low", "medium", "high", "xhigh"]
    else:
        events = [("basalt", int(n), "") for n in re.findall(r"done\s+pp=\d+/(\d+)c", log)][1:]
        levels = ["estandar"]
    cases = [(task, level, mode) for level in levels for task in ("perfil", "edicion")
             for mode in ("inicial", "repetida")]
    cases.extend(("control", levels[-1], mode) for mode in ("pregunta", "cambio"))
    if control:
        cases = cases[-4:]
    if len(cases) != len(events):
        raise ValueError((model, len(cases), len(events)))
    for (task, level, mode), (event, reused, size) in zip(cases, events):
        if model == "glimmer" and (mode != "pregunta" or control) and (event == "hit") != (mode in ("repetida", "pregunta")):
            raise ValueError((task, level, mode, event))
        file = work / model / f"{task}-{level}-{mode}.json"
        r = json.loads(file.read_text("utf8"))
        equal = ""
        if mode == "inicial":
            cold = r
        if mode == "repetida":
            if cold["sha"] != r["sha"] or cold["prompt"] != r["prompt"]:
                raise ValueError("Cambió el pedido")
            equal = int(cold["answer"] == r["answer"])
        passed = ""
        if task == "edicion" and r["shape"]:
            result = json.loads(file.with_suffix(".js.test").read_text("utf-8-sig"))
            passed = result["checks"] - len(result["failures"])
        yield ["margen" if control else "serie", model, level, task, mode, r["context"], r["limit"], r["prompt"], reused, size, r["tokens"],
               r["first_s"], r["visible_s"], r["seconds"], r["free_min"], r["finish"], int(r["shape"]),
               sum(r["checks"]), len(r["checks"]), passed, equal, r["sha"]]


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("work", type=Path)
    parser.add_argument("--control", type=Path)
    args = parser.parse_args()
    data = [row for model in ("qwen", "glimmer") for row in rows(args.work, model)]
    if args.control:
        data.extend(rows(args.control, "glimmer", True))
    writer = csv.writer(sys.stdout, lineterminator="\n")
    writer.writerow("serie modelo nivel tarea modo contexto limite entrada reutilizados bytes_kv_host salida primer_s "
                    "visible_s total_s minimo_libre_MiB fin estructura aciertos preguntas js_de_19 misma_respuesta sha256_texto".split())
    writer.writerows(data)
