"""Consolida la serie de Qwen4 tras revisar y probar las respuestas de edición."""
import argparse
import csv
import json
import re
import statistics
import runpy
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding="utf8"))


def qwen_plan(folder):
    plan = read(folder/"plan.json")
    return tuple((plan[t]["qwen"]["end"], plan[t]["qwen"]["sha"]) for t in ("perfil", "edicion"))


def elastic_metrics(log):
    """Capacidad observada de KV y expertos. Excluye los préstamos temporales de lectura."""
    events = re.findall(r"elastic KV: (?:\d+ -> )?(\d+) cells backed[^\n]*?the expert cache \d+ -> (\d+) slots", log)
    return dict(kv_celdas_max=max((int(c) for c, _ in events), default=None),
                slots_kv_min=min((int(s) for _, s in events), default=None))


def expert_file_metrics(log):
    rows = re.findall(r"\bs1 done\s+pp=91\d{3}/[^\n]+", log)
    fractions = [float(v) for line in rows for v in re.findall(r"\bssd=([\d.]+)%", line)]
    if any(v < 0 or v > 100 for v in fractions):
        raise ValueError("Porcentaje de consultas a expertos fuera de rango")
    return dict(consultas_con_ssd=len(fractions), expertos_ssd_pct_max=max(fractions, default=None))


def generation_metrics(log):
    """Incluye las continuaciones tras el presupuesto de razonamiento, excluye el calentamiento."""
    pattern = (r"prompt (\d+) tokens = (\d+) reused \+ (\d+) read in (\d+) ms .*?"
               r"(\d+) generated in (\d+) ms .*?drafts accepted (\d+) of (\d+), \d+ checkpoints?")
    events = [tuple(map(int, fields)) for fields in re.findall(pattern, log)]
    if (not events or events[0][0] >= 91000 or len(events) != len(re.findall(r"prompt \d+ tokens =", log))
            or sum(91000 <= r[0] < 92000 for r in events[1:]) != 6
            or any(p != c + n or a > d or p < 91000 for p, c, n, _, _, _, a, d in events[1:])):
        raise ValueError("Registro de generación incompleto o inconsistente")
    _, _, _, read_ms, generated, decode_ms, accepted, drafts = map(sum, zip(*events[1:]))
    return dict(lectura_motor_ms=read_ms, generacion_motor_ms=decode_ms, tokens_motor=generated,
                dflash_aceptados=accepted, dflash_propuestos=drafts, continuaciones=len(events)-7)


def summarize(folder):
    engine = read(folder/"engine.json")
    ready = read(folder/"ready.json")
    with (folder/"qwen-mem.csv").open() as f:
        rows = list(csv.DictReader(f))
    before = statistics.median(float(r["vram_libre_mib"]) for r in rows if r["fase"] == "antes")
    active = [r for r in rows if r["fase"] not in ("antes", "despues")]
    free = min(float(r["vram_libre_mib"]) for r in active)
    log, = (folder/".cache/basalt").glob("*/engine.log")
    info = log.read_text(encoding="utf8", errors="replace")
    overrides = engine.get("overrides", {})
    if "resident-budget-gib" in overrides:
        verify = runpy.run_path(str(Path(__file__).with_name("resumir_perfil_diario.py")))["verify_ram_budget"]
        verify((folder/"qwen.log").read_text(encoding="utf8"), overrides)
    reads = re.findall(r"prompt (91\d{3}) tokens = (\d+) reused \+ \d+ read in (\d+) ms", info)
    if len(reads) != 6:
        raise ValueError("Faltan lecturas de 91K en el registro")
    def match(pattern):
        return re.search(pattern, info).group(1)
    result = dict(serie=folder.name, arranque_s=round(ready["seconds"], 2),
                  rss_mib=max(float(r["rss_mib"]) for r in active),
                  privada_mib=max(float(r["privada_mib"]) for r in active),
                  ram_libre_min_mib=min(int(r["ram_disponible_mib"]) for r in active),
                  vram_delta_mib=before-free, vram_libre_min_mib=free,
                  vram_lista_mib=ready["free"], slots=match(r"expert cache auto: .*?-> (\d+) slots"),
                  checkpoints=match(r"checkpoint pool: (\d+) checkpoints"),
                  prefill_configurado=overrides.get("prefill", "auto"),
                  bloque_max=max(map(int, re.findall(r"a read lends .*?chunk (\d+)", info))),
                  dflash_mib=match(r"lane 1: .*?, ([\d.]+) MiB on the device"),
                  pool_mib=match(r"checkpoint pool: .*?save, (\d+) MiB"),
                  limite_expertos_gib=overrides.get("resident-budget-gib", 8),
                  expertos_ram_gib=match(r"resident RAM mode: ([\d.]+) GiB of experts in RAM"),
                  vision_fijada_mib=sum(float(v) for v in re.findall(r"image encoder staged: ([\d.]+) MiB", info)),
                  cache_configurada_mib=overrides.get("conversation-cache-mib"),
                  guardados_rechazados=info.count("conversation cache: parking refused"),
                  max_guardado_mib=max(map(int, re.findall(r"conversation cache: .*?went to RAM \((\d+) MiB", info)), default=0),
                  avisos_compromiso=info.count("commit charge low:"),
                  lectura_inicial_ms=int(reads[0][2])+int(reads[2][2]),
                  reuso_perfil=reads[1][1], reuso_edicion=reads[3][1], reuso_cambio=reads[5][1])
    result.update(elastic_metrics(info))
    result.update(generation_metrics(info))
    result.update(expert_file_metrics((folder/"qwen.log").read_text(encoding="utf8")))
    for task in ("perfil", "edicion", "control"):
        for mode in (("pregunta", "cambio") if task == "control" else ("inicial", "repetida")):
            label = f"{task}-{mode}"
            stem = folder/"qwen"/f"{task}-estandar-{mode}"
            record = read(stem.with_suffix(".json"))
            if record.get("context", 131072) != engine["context"]:
                raise ValueError(f"Contexto inconsistente en {stem}")
            if engine["context"] == 98304 and record.get("limit") != 6144:
                raise ValueError(f"Salida incorrecta en {stem}")
            if record["finish"] != "stop" or not 91000 <= record["prompt"] < 92160:
                raise ValueError(stem)
            result[label+"_s"] = record["seconds"]
            result[label+"_entrada"] = record["prompt"]
            result[label+"_ttft"] = record["first_s"]
            result[label+"_tokens"] = record["tokens"]
            result[label+"_ok"] = sum(record["checks"])
            result[label+"_forma"] = int(record["shape"])
            if task == "control":
                try:
                    values = json.loads(record["answer"])
                except ValueError:
                    values = None
                if isinstance(values, dict):
                    values = list(values.values())
                number = 512 if mode == "pregunta" else 617
                result[label+"_contenido"] = int(isinstance(values, list) and len(values) == 2
                                                  and number in values and [4, 3554, 7103] in values)
            if task == "edicion":
                result[label+"_js"] = 0
                if record["shape"]:
                    code = json.loads(record["answer"])[5]
                    if stem.with_suffix(".js").read_text(encoding="utf8").strip() != code.strip():
                        raise ValueError(stem)
                    test = read(stem.with_suffix(".js.test"))
                    result[label+"_js"] = test["checks"] - len(test["failures"])
    for key in ("inicial", "repetida", "total"):
        result[key+"_seg"] = round(sum(v for k, v in result.items()
                                        if "-" in k and k.endswith("_s") and (key == "total" or key in k)), 4)
    return result | {"motor": engine["sha"], "paquete": engine["pack"]}


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("folders", type=Path, nargs="+")
    args = parser.parse_args()
    results = [summarize(f) for f in args.folders]
    if len({tuple(v for k, v in r.items() if k.endswith("_entrada")) for r in results}) != 1:
        raise ValueError("Las consultas no tienen las mismas longitudes de entrada")
    if len({read(f/"engine.json")["context"] for f in args.folders}) != 1:
        raise ValueError("No mezclar distintas capacidades en una serie")
    if len({r["paquete"] for r in results}) != 1 or len({qwen_plan(f) for f in args.folders}) != 1:
        raise ValueError("Planes o pesos distintos")
    with args.output.open("x", encoding="utf8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=results[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(results)
