"""Valida y resume las cuatro sesiones de cada banco sin publicar respuestas."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import runpy

HERE = Path(__file__).resolve().parent
bench = runpy.run_path(str(HERE / "comparar_alto.py"))
chat = runpy.run_path(str(HERE / "resumir_chat_vision.py"))
fixtures = bench["mem"]["lab"]


def read(path):
    return json.loads(path.read_bytes())


def chat_rows(folders):
    rows = []
    for folder in folders:
        row = chat["summarize"](folder, fixtures["EXPECTED"], fixtures["CODE_EXPECTED"])
        if read(folder / "settings.json")["ReasoningLevel"] != 2:
            raise ValueError("No se seleccionó alto")
        if row["motor"] == "basalt10":
            cfg = read(folder / "basalt.json")
            if cfg["models"][0]["reasoning-budget-tokens"] != 4096:
                raise ValueError("No se confirmó el presupuesto alto")
            with (folder / "samples.csv").open(encoding="utf-8-sig") as stream:
                row["inicio_hasta_chat_ms"] = min(int(r["ms"]) for r in csv.DictReader(stream) if r["reading"] == "True")
        rows.append(row)
    if sorted((r["motor"], r["contexto_k"]) for r in rows) != [
            (m, k) for m in ("basalt10", "directos") for k in (96, 128)]:
        raise ValueError("Se requieren las cuatro sesiones de chat")
    return rows


def tool_rows(root):
    rows = []
    initial = {}
    for model in ("qwen", "glimmer"):
        for k in (96, 128):
            folder = root / f"{model}-{k}" / model
            with (folder.parent / "memory.csv").open() as stream:
                samples = list(csv.DictReader(stream))
            for case in bench["TOOLS"]:
                r = read(folder / f"{case}.json")
                digest = r["request_hashes"][0]["body"]
                if r["case"] != case or initial.setdefault((model, case), digest) != digest:
                    raise ValueError("Cambió la tarea inicial entre contextos")
                current = [s for s in samples if s["case"] == case]
                calls = r["calls"]
                test_count = passed = None
                ok = r["ok"]
                if case in fixtures["EDITS"]:
                    ok = False
                    if r["changed"]:
                        test = read(folder / f"{case}.test")
                        source = (folder / case / fixtures["CHAT"]).read_bytes()
                        if test["sha"] != hashlib.sha256(source).hexdigest():
                            raise ValueError("La copia cambió después de verificarla")
                        test_count = test["checks"]
                        passed = test_count - len(test["failures"])
                        ok = test_count == (6 if case == "historial" else 19) and passed == test_count
                rows.append(dict(modelo=model, contexto_k=k, caso=case, segundos=r["seconds"],
                                 turnos=r["turns"], operaciones=len(calls), errores=sum(not c["ok"] for c in calls),
                                 secuencia=" ".join(c["name"] for c in calls), fin=r["finish"],
                                 exito=int(bool(ok)), pruebas=test_count, aprobadas=passed,
                                 confirmacion=int(r.get("answer","").strip() == "LISTO") if case in fixtures["EDITS"] else None,
                                 muestras=len(current),
                                 vram_libre_min_mib=min((float(s["vram_free"]) for s in current), default=None),
                                 rss_max_mib=max((float(s["rss"]) for s in current), default=None)))
    return rows


def text_rows(root):
    jobs = list(bench["jobs"]())
    rows = []
    engines = {}
    for model in ("qwen", "glimmer"):
        for k in (96, 128):
            work = root / f"{model}-{k}"
            prof = read(work / "profile.json")
            if (prof["effort"] != "high" or prof["budget"] != (4096 if model == "qwen" else None)
                    or prof["context"] != k * 1024 or prof["model"] != model or prof["limit"] != 6144
                    or prof["pack"] != bench["bench"].PACKS[model][1]
                    or engines.setdefault(model, prof["engine"]) != prof["engine"]):
                raise ValueError("Motor, pesos o nivel no coincidente")
            log = (work / f"{model}.log").read_text(encoding="utf8", errors="replace")
            if model == "qwen":
                if read(work / "engine.json")["sha"] != prof["engine"] or f"ctx={k*1024} " not in log:
                    raise ValueError("Revisar Basalt")
            elif f"context={k*1024} " not in log:
                raise ValueError("Revisar Glimmer")
            with (work / "memory.csv").open() as stream:
                samples = list(csv.DictReader(stream))
            for name, task, prompt, expected in jobs:
                path = work / model / f"{name}.json"
                r = read(path)
                checks, shape = bench["evaluate"](r, task, expected)
                if (r["case"] != name or r["task"] != task or r["sha"] != hashlib.sha256(prompt.encode()).hexdigest()
                        or checks != r["checks"] or shape != r["shape"] or r["prompt"] + prof["limit"] > prof["context"]):
                    raise ValueError(path)
                js = None
                if task == "edicion" and shape:
                    if path.with_suffix(".js").read_text(encoding="utf8").strip() != json.loads(r["answer"])[5].strip():
                        raise ValueError("La función probada difiere de la respuesta")
                    test = read(path.with_suffix(".js.test"))
                    if test["checks"] != 19:
                        raise ValueError("Faltan verificaciones JS")
                    js = test["checks"] - len(test["failures"])
                current = [s for s in samples if s["case"] == name]
                rows.append(dict(modelo=model, contexto_k=k, tarea=task, caso=name, segundos=r["seconds"],
                                 primer_token_s=r["first_s"], visible_s=r["visible_s"], entrada=r["prompt"],
                                 salida=r["tokens"], tps=r["tps"], fin=r["finish"], aciertos=sum(checks),
                                 campos=len(checks), formato=int(shape), js=js, muestras=len(current),
                                 vram_libre_min_mib=min((float(s["vram_free"]) for s in current), default=None),
                                 rss_max_mib=max((float(s["rss"]) for s in current), default=None),
                                 pregunta_sha256=r["sha"], motor_sha256=prof["engine"]))
    return rows


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    source = parser.add_mutually_exclusive_group(required=True)
    source.add_argument("--chat", nargs=4, type=Path)
    source.add_argument("--texto", type=Path)
    source.add_argument("--herramientas", type=Path)
    args = parser.parse_args()
    rows = chat_rows(args.chat) if args.chat else tool_rows(args.herramientas) if args.herramientas else text_rows(args.texto)
    with args.output.open("x", newline="", encoding="utf8") as f:
        w = csv.DictWriter(f, fieldnames=list(dict.fromkeys(key for row in rows for key in row)), lineterminator="\n")
        w.writeheader()
        w.writerows(rows)
