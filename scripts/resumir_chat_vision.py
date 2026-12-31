"""Resume perfiles aislados del ensayo de lectura e imágenes. No exporta conversaciones."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import sqlite3


def score_fields(answer, expected):
    if not isinstance(answer, list) or len(answer) != len(expected) or any(
            not isinstance(a, list) or len(a) != len(b) for a, b in zip(answer, expected)):
        raise ValueError("Estructura inesperada, revisar el caso por separado")
    return sum(type(x) is type(y) and x == y for a, b in zip(answer, expected) for x, y in zip(a, b))


def media_metrics(log):
    batches = re.findall(r"\bimages=(\d+) [^\n]*?media_ms=([\d.]+)", log)
    if len(batches) != 1 or batches[0][0] != "3":
        raise ValueError("Se esperaba un único lote de tres imágenes")
    return float(batches[0][1])


def resident_peak(samples, key):
    values = [row[key] for row in samples]
    if not values or any(not re.fullmatch(r"[0-9]+(?:[.,][0-9]+)?", v) for v in values):
        raise ValueError("Mediciones de RAM inválidas")
    peak = max(float(v.replace(",", ".")) for v in values)
    if peak <= 0:
        raise ValueError("No se observó el proceso")
    return peak


def paired_history(tools, folder, count):
    rows = []
    verified = False
    for tool in tools:
        state = tool["state"]
        if state["status"] != "completed":
            raise ValueError("Operación incompleta en la lectura fija")
        if tool["name"] == "read":
            path = Path(state["input"]["path"])
            verified |= path.name == "prueba-0fa2e6bbadb2402099244f4c8112b69c.txt" and any(
                "1: acf618409eda" in part.get("text", "").splitlines() for part in state["content"])
        rows.append([tool["name"], state["input"], state["content"]])
    if not verified or len(rows) != count:
        raise ValueError("No se verificó la lectura fija con las herramientas registradas")
    raw = json.dumps(rows, sort_keys=True).replace(json.dumps(str(folder))[1:-1], "<root>")
    return hashlib.sha256(raw.encode()).hexdigest()


def double_metrics(log, internal, failed, first_failed=False):
    batches = re.findall(r"\bimages=(\d+) [^\n]*?media_ms=([\d.]+)", log)
    if first_failed and (not failed or "deferred vision ready:" in internal):
        raise ValueError("El primer rechazo no coincide con el registro")
    expected_count = 0 if first_failed else 1 if failed else 2
    if len(batches) != expected_count or (batches and batches[0][0] != "3"):
        raise ValueError("Número de tandas visuales inesperado")
    if not failed and batches[1][0] != "6":
        raise ValueError("Cantidad inesperada de imágenes en el segundo lote")
    refused = "deferred vision admission refused" in internal
    if refused != failed or (failed and "insufficient RAM or commit" not in internal):
        raise ValueError("Rechazo de memoria no confirmado")
    prompts = []
    for section in re.split(r"\bimages=\d+ ", log)[1:]:
        matches = re.findall(r"\bs1 done\s+pp=(\d+)/(\d+)c[^\n]*", section)
        if len(matches) != 1 or int(matches[0][1]) > int(matches[0][0]):
            raise ValueError("Métricas de KV ambiguas o incompletas")
        prompts.extend(matches)
    if len(prompts) != len(batches):
        raise ValueError("Faltan métricas de KV")
    disk = re.search(r"(\d+) experts on SSD \(([\d.]+) GiB\)", log)
    final_ssd = re.search(r"\bssd=([\d.]+)%", section) if not failed else None
    loads = re.findall(r"deferred vision ready: \d+ MiB in ([\d.]+) ms", internal)
    return dict(rechazo_memoria=int(refused), cargas=len(loads), carga_ms=sum(map(float, loads)),
                liberaciones=internal.count("deferred vision released:"), preparacion_ms=float(batches[0][1]) if batches else None,
                imagenes_segunda=int(batches[1][0]) if not failed else None,
                preparacion_codigo_ms=float(batches[1][1]) if not failed else None,
                entrada_codigo=int(prompts[-1][0]) if not failed else None,
                kv_codigo=int(prompts[-1][1]) if not failed else None,
                expertos_ssd=int(disk[1]) if disk else None,
                ssd_codigo_pct=float(final_ssd[1]) if final_ssd else None)


def muse_double_metrics(log, patched):
    parts = re.split(r"\[muse\] images=(\d+) hits=(\d+) cells=(\d+) media_ms=([\d.]+)", log)
    if len(parts) != 11 or parts[1:3] != ["3", "0"] or parts[6] != "6" or int(parts[7]) > 3:
        raise ValueError("Se esperaban tres imágenes iniciales y seis con historial")
    for segment in (parts[0], parts[5]):
        if segment.count("vision released draft rings MiB=") != int(patched):
            raise ValueError("Liberación de anillos fuera del lote correspondiente")
    return dict(preparacion_ms=float(parts[4]), preparacion_codigo_ms=float(parts[9]),
                imagenes_segunda=int(parts[6]), reutilizadas=int(parts[7]),
                celdas_primera=int(parts[3]), celdas_segunda=int(parts[8]))


def summarize(folder, expected, code_expected=None):
    folder = folder.resolve()
    match = re.fullmatch(r"smoke-(glimmer|anillos|directos|basalt10|basalt12)-(96|128)-[0-9a-f]{32}", folder.name)
    if not match or folder.parent != Path(__file__).resolve().parents[1] / "artifacts":
        raise ValueError("Se requiere una carpeta de prueba de Verificar-LecturaChat")
    engine, context = match.groups()
    read, result = [json.loads((folder / "report" / f"{name}.json").read_bytes())
                    for name in ("lectura", "resultado")]
    vision_file = folder / "report/vision.json"
    vision = json.loads(vision_file.read_bytes()) if vision_file.exists() else None
    if vision is None and (engine != "basalt12" or code_expected is None or result["status"] != "FAIL"):
        raise ValueError("Falta la primera tanda visual")
    if not read["exact"] or read["errors"] or not read["tools"]:
        raise ValueError("Lectura previa incompleta")
    database = folder / "agent-data/v2/opencode/opencode.db"
    if not database.resolve().is_relative_to(folder):
        raise ValueError("Base de prueba externa")
    db = sqlite3.connect(database.as_uri() + "?mode=ro", uri=True)
    history = ""
    try:
        if read.get("paired"):
            tools = db.execute("""SELECT p.data FROM session_part p JOIN session_message m ON p.message_id=m.id
                WHERE p.type='tool' ORDER BY m.seq, p.ordinal""")
            history = paired_history((json.loads(data) for data, in tools), folder, read["tools"])
        code_file = folder / "report/codigo.json"
        if code_expected is None and code_file.exists():
            raise ValueError("Usar --codigo con dos tandas")
        code = json.loads(code_file.read_bytes()) if code_file.exists() else None
        texts = db.execute("""SELECT p.data FROM session_part p
            JOIN session_message m ON p.message_id=m.id
            WHERE m.type='assistant' AND p.type='text'
            ORDER BY m.seq DESC, p.ordinal DESC LIMIT 2""").fetchall()
        (text,) = texts[int(code is not None)]
    finally:
        db.close()
    fields = score_fields(json.loads(json.loads(text)["text"]), expected) if vision else None
    exact = fields == sum(map(len, expected))
    success = exact
    code_fields = None
    if code_expected is not None:
        if not read.get("paired") or (vision and vision["context"] != int(context) * 1024) or (code and not vision):
            raise ValueError("Se requiere lectura fija y contexto verificado")
        if code is not None:
            code_fields = score_fields(json.loads(json.loads(texts[0][0])["text"]), code_expected)
            if code["exact"] != (code_fields == sum(map(len, code_expected))) or code["context"] != vision["context"]:
                raise ValueError("Informe de código inconsistente")
        success = bool(exact and code and code["exact"])
    if (vision and exact != vision["exact"]) or success != (result["status"] == "PASS"):
        raise ValueError("El informe del chat difiere de la respuesta almacenada")
    if success and result["context"] != int(context) * 1024:
        raise ValueError("El informe corresponde a otro contexto")
    with (folder / "samples.csv").open(encoding="utf-8-sig") as stream:
        samples = list(csv.DictReader(stream))
    log = "\n".join(p.read_text(encoding="utf8", errors="replace") for p in (folder / "logs").glob("modelo*.log"))
    rings = engine in ("anillos", "directos") or (engine == "glimmer" and "vision prefetch ready=" in log)
    if log.count("vision released draft rings MiB=") != int(rings) * (1 + int(code is not None)):
        raise ValueError("La liberación de anillos no corresponde a la variante")
    if code_expected is not None:
        budget = None
        if engine.startswith("basalt"):
            root = folder / "basalt12" if engine == "basalt12" else folder
            internal_file, = root.glob(".cache/basalt/*/engine.log")
            internal = internal_file.read_text(encoding="utf8", errors="replace")
            budget, = re.findall(r"resident-budget=(\d+(?:\.\d+)?)GiB", log)
            if not re.search(rf"\bctx={int(context)*1024}\b", log):
                raise ValueError("Contexto de Basalt incorrecto")
            metrics = double_metrics(log, internal, code is None, vision is None)
        else:
            if code is None or f"[muse] context={int(context)*1024} " not in log:
                raise ValueError("Glimmer sin segunda tanda completa o contexto incorrecto")
            metrics = muse_double_metrics(log, rings)
            stage, = re.findall(r"vision CUDA stage_ms=([\d.]+)", log)
            metrics["carga_visual_ms"] = float(stage)
            metrics["inicio_hasta_chat_ms"] = min(int(row["ms"]) for row in samples if row["reading"] == "True")
        def low(key):
            return min(int(row[key]) for row in samples) if key in samples[0] else None
        return dict(motor=engine, contexto_k=int(context), expertos_gib=budget, herramientas_sha256=history,
                    operaciones=read["tools"], lectura_ms=read["elapsedMs"], vision_ms=vision["elapsedMs"] if vision else None,
                    campos=fields, codigo_ms=code["elapsedMs"] if code else None, campos_codigo=code_fields,
                    total_ms=read["elapsedMs"] + vision["elapsedMs"] + code["elapsedMs"] if code else None,
                    vram_libre_mib=low("freeMiB"), ram_libre_mib=low("ramFreeMiB"), compromiso_libre_mib=low("commitFreeMiB"),
                    motor_rss_mib=resident_peak(samples, "motorMiB"), **metrics)
    def minimum(stage):
        return min(int(s["freeMiB"]) for s in samples if s[stage] == "True" and
                   (stage == "images" or s["images"] == "False"))
    return dict(motor=engine, contexto_k=int(context), lectura_fija=int(read.get("paired", False)), lectura_ms=read["elapsedMs"],
                operaciones=read["tools"], herramientas_sha256=history, vision_ms=vision["elapsedMs"],
                consultas_ms=read["elapsedMs"] + vision["elapsedMs"], campos=fields,
                exacto=int(exact), lectura_libre_mib=minimum("reading"), vision_libre_mib=minimum("images"),
                serie_libre_mib=min(int(s["freeMiB"]) for s in samples), procesamiento_imagen_ms=media_metrics(log),
                motor_rss_max_mib=resident_peak(samples, "motorMiB"), ui_rss_max_mib=resident_peak(samples, "uiMiB"))


if __name__ == "__main__":
    import runpy
    parser = argparse.ArgumentParser()
    parser.add_argument("--codigo", action="store_true")
    parser.add_argument("output", type=Path)
    parser.add_argument("folders", nargs="+", type=Path)
    args = parser.parse_args()
    fixtures = runpy.run_path(str(Path(__file__).with_name("muse_proyectos.py")))
    rows = [summarize(folder, fixtures["EXPECTED"], fixtures["CODE_EXPECTED"] if args.codigo else None) for folder in args.folders]
    if not args.codigo and len({r["lectura_fija"] for r in rows}) != 1:
        raise ValueError("No mezclar lecturas fijas y aleatorias")
    if len({r["contexto_k"] for r in rows}) != 1 or len(set(f.resolve() for f in args.folders)) != len(rows):
        raise ValueError("Contextos distintos o pruebas duplicadas")
    if any(row.keys() != rows[0].keys() for row in rows):
        raise ValueError("Separar los informes de Glimmer y Basalt con dos tandas")
    with args.output.open("x", encoding="utf8", newline="") as stream:
        writer = csv.DictWriter(stream, fieldnames=rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
