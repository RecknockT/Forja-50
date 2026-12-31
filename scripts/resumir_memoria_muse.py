"""Métricas de placa y procesos agrupadas por fase del ensayo de código largo."""
import csv
import hashlib
import json
from pathlib import Path
import re
import runpy
import statistics
import sys


def verify_short_prefixes(log, batch):
    events = re.findall(r"\[muse\] prefix (save|hit) tokens=(\d+) bytes=\d+", log)
    if len(events) != len(batch):
        raise ValueError("Cantidad inesperada de eventos de prefijo")
    for (event, tokens), row in zip(events, batch):
        observed = (int(tokens), 0) if event == "save" else (0, int(tokens))
        if observed != (row["guardados"], row["reutilizados"]):
            raise ValueError("El evento de prefijo no coincide con la consulta")


def short_rows(folder, jobs):
    engine = json.loads((folder / "muse-engine.json").read_bytes())
    with (folder / "glimmer-mem.csv").open(newline="") as stream:
        samples = list(csv.DictReader(stream))
    measured = list(dict.fromkeys(s["fase"] for s in samples if s["fase"].startswith(("inicio-", "final-", "cambio-"))))
    if measured != [name for name, _, _ in jobs]:
        raise ValueError("Orden inesperado o faltan muestras de lectura")
    for index, (name, text, expected) in enumerate(jobs, 1):
        result = json.loads((folder / "glimmer" / (name + ".json")).read_bytes())
        if hashlib.sha256(text.encode()).hexdigest() != result["sha"]:
            raise ValueError("Cambió la consulta de lectura")
        try:
            correct = result["finish"] == "stop" and json.dumps(json.loads(result["answer"])) == json.dumps(expected)
        except ValueError:
            correct = False
        if result["ok"] != correct or not 0 <= result["cached"] <= result["prompt"]:
            raise ValueError("Puntuación o caché inconsistente")
        phase = [s for s in samples if s["fase"] == name]
        yield dict(contexto=engine["context"], orden=index, caso=name, entrada=result["prompt"],
                   reutilizados=result["cached"], guardados=result["saved"], salida=result["tokens"],
                   primero_s=result["first_s"], visible_s=result["visible_s"], segundos=result["seconds"],
                   fin=result["finish"], exacta=int(correct), rss_max_mib=max(float(s["rss_mib"]) for s in phase),
                   libre_min_mib=min(float(s["vram_libre_mib"]) for s in phase), texto=result["sha"], motor=engine["sha"])


def context_phases(folder):
    """Mínimos de VRAM antes y después del primer token de cada edición en alto."""
    with (folder / "glimmer-mem.csv").open(newline="") as data:
        records = list(csv.DictReader(data))
    for phase in ("edicion-high-inicial", "edicion-high-repetida"):
        path = folder / "glimmer" / (phase + ".json")
        if not path.exists() and phase.endswith("repetida"):
            continue
        response = json.loads(path.read_text("utf8"))
        samples = [r for r in records if r["fase"] == phase]
        if not samples:
            raise ValueError(f"Faltan muestras de {phase}")
        start = response.get("start_s", float(samples[0]["s"]))
        first = start + response["first_s"]
        end = start + response["seconds"]
        def minimum(a, b):
            return min((float(r["vram_libre_mib"]) for r in samples if a <= float(r["s"]) < b), default=None)
        yield dict(fase=phase, origen_estimado="start_s" not in response,
                   lectura_mib=minimum(start, first), generacion_mib=minimum(first, end))


def rows(folder, model):
    with (folder / (model + "-mem.csv")).open(newline="") as data:
        records = list(csv.DictReader(data))
    phases = dict.fromkeys(row["fase"] for row in records)
    required = {"antes","carga","listo","reposo-texto","despues"}
    if "edicion-high-inicial" in phases:
        metadata = folder / "muse-engine.json"
        context = json.loads(metadata.read_text("utf8"))["context"] if metadata.exists() else 0
        if context not in (196608, 262144):
            required.add("edicion-high-repetida")
        elif not (folder / model / "edicion-high-inicial.json").is_file():
            raise ValueError("Falta la edición de contexto ampliado")
    else:
        required.update(["vision-0","reposo-vision"])
    if not required <= phases.keys():
        raise ValueError(f"Faltan muestras en {model}")
    idle = statistics.median(float(r["vram_libre_mib"]) for r in records if r["fase"] == "antes")
    for phase in phases:
        samples = [r for r in records if r["fase"] == phase]

        def values(field):
            return [float(r[field]) for r in samples]

        filename = folder/model/(phase+".json")
        duration = json.loads(filename.read_text("utf8"))["seconds"] if filename.exists() else ""
        low = min(values("vram_libre_mib"))
        yield [model, phase, len(samples), duration, max(values("rss_mib")), max(values("privada_mib")),
               min(values("ram_disponible_mib")), low, idle-low, max(values("vram_usada_mib")),
               round(statistics.mean(values("gpu_pct")),1), round(statistics.mean(values("watts")),1),
               max(values("watts")), max(values("grados"))]


if __name__ == "__main__":
    if sys.argv[2:3] in (["--orden-lectura"], ["--invalidar-prefijo"]):
        invalidate = sys.argv[2] == "--invalidar-prefijo"
        memory = runpy.run_path(str(Path(__file__).with_name("memoria_muse.py")))
        code = memory["kv"]["code"]
        files = code["sources"]()
        results = []
        for k, order in ((96, "directo"), (128, "inverso")):
            folder = Path(sys.argv[1]) / (f"cambio-{k}" if invalidate else f"orden-{k}")
            plan = dict(revision=code["REV"], orden=order)
            if invalidate:
                plan["invalidar"] = True
            if json.loads((folder/"plan.json").read_bytes()) != plan:
                raise ValueError("Plan de lectura diferente")
            batch = list(short_rows(folder, memory["short_jobs"](files, order == "inverso", invalidate)))
            verify_short_prefixes((folder / "glimmer.log").read_text("utf8"), batch)
            if invalidate:
                for index, row in enumerate(batch):
                    expected_event = (2048, 0) if index < 2 else (0, 2048)
                    row["prefijo_esperado"] = int((row["guardados"], row["reutilizados"]) == expected_event)
            if batch[0]["contexto"] != k * 1024:
                raise ValueError("Contexto inesperado")
            results.extend(batch)
        if len({r["motor"] for r in results}) != 1:
            raise ValueError("Se usaron motores distintos")
        with Path(sys.argv[3]).open("x", newline="", encoding="utf8") as stream:
            writer = csv.DictWriter(stream, fieldnames=results[0], lineterminator="\n")
            writer.writeheader()
            writer.writerows(results)
        sys.exit(0)
    out = csv.writer(sys.stdout,lineterminator="\n")
    if sys.argv[2:] == ["--fases-contexto"]:
        columns = ("fase", "origen_estimado", "lectura_mib", "generacion_mib")
        out.writerow(columns)
        for phase in context_phases(Path(sys.argv[1])):
            out.writerow([phase[k] for k in columns])
        sys.exit(0)
    out.writerow("modelo fase muestras segundos rss_max_mib privada_max_mib ram_disponible_min_mib vram_libre_min_mib "
                 "caida_vram_libre_mib vram_usada_max_mib gpu_media_pct watts_media watts_max grados_max".split())
    for name in sys.argv[2:] or ("glimmer","qwen"):
        out.writerows(rows(Path(sys.argv[1]), name))
