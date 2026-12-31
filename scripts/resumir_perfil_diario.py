"""Compara consultas de lectura y visión sin exportar respuestas ni rutas locales."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import runpy


def vision_samples(log, *, reopen=False):
    """Asocia solo las capturas recalculadas con la memoria medida dentro del motor."""
    expected = (3, 3, 1) if reopen else (3, 3)
    pending = []
    batches = []
    for line in log.splitlines():
        sample = re.search(r"vision CUDA cells=(\d+) free_MiB=([\d.]+)", line)
        if sample:
            pending.append((int(sample[1]), float(sample[2])))
        batch = re.search(r"images=(\d+) hits=(\d+) cells=(\d+) media_ms=([\d.]+)", line)
        if not batch:
            continue
        images, hits, cells = map(int, batch.groups()[:3])
        if (len(batches) >= len(expected) or images != expected[len(batches)]
                or images - hits != len(pending) or (not hits and sum(n for n, _ in pending) != cells)):
            raise ValueError("Muestras de visión incompletas o incompatibles")
        if reopen and hits != (0, 3, 0)[len(batches)]:
            raise ValueError("Muestras de visión incompletas o incompatibles")
        batches.append((hits, float(batch[4]), min((v for _, v in pending), default=None)))
        pending.clear()
    if pending or len(batches) != len(expected):
        raise ValueError("Faltan lotes visuales completos")
    return batches


def code_image_metrics(log):
    batches = vision_samples(log, reopen=True)
    stages = re.findall(r"vision CUDA stage_ms=([\d.]+)", log)
    cells = [int(v) for v in re.findall(r"vision CUDA cells=(\d+)", log)]
    if len(stages) != 1 or float(stages[0]) > batches[0][1] or len(cells) != 4 or min(cells) < 1:
        raise ValueError("Preparación de las capturas de código inconsistente")
    return float(stages[0]), cells


def basalt_samples(log, episodes):
    """Excluir el único turno de calentamiento y verificar la alineación por salida."""
    turns = re.findall(r"\[server\] s\d+ done\s+pp=(\d+)/(\d+)c\s+.*?tg=(\d+)\s", log)
    if len(turns) != 1 + sum(e["turns"] for e in episodes):
        raise ValueError("Cantidad inesperada de turnos de Basalt")
    pending = iter(turns[1:])
    samples = []
    for episode in episodes:
        group = [tuple(map(int, next(pending))) for _ in range(episode["turns"])]
        if sum(t for _, _, t in group) != episode["tokens"] or any(c > p for p, c, _ in group):
            raise ValueError("Tokens de Basalt inconsistentes")
        samples.append((sum(p for p, _, _ in group), sum(c for _, c, _ in group)))
    return samples


def basalt_phases(log, episodes, prompts):
    pattern = (r"prompt (\d+) tokens = (\d+) reused \+ (\d+) read in (\d+) ms .*?"
               r"(\d+) generated in (\d+) ms .*?drafts accepted (\d+) of (\d+), (\d+) checkpoints?")
    turns = re.findall(pattern, log)
    if len(turns) != 1 + sum(e["turns"] for e in episodes):
        raise ValueError("Registro de fases de Basalt incompleto")
    pending = iter(turns[1:])
    phases = []
    for episode, prompt in zip(episodes, prompts, strict=True):
        group = [tuple(map(int, next(pending))) for _ in range(episode["turns"])]
        p, c, _, read, generated, decode, accepted, drafts, _ = map(sum, zip(*group))
        if ((p, c) != prompt or generated != episode["tokens"]
                or any(row[0] != row[1] + row[2] or row[6] > row[7] for row in group)):
            raise ValueError("Fases de Basalt inconsistentes")
        phases.append((read, decode, accepted, drafts, group[-1][-1]))
    return phases


def basalt_startup(log, mode):
    staged = re.findall(r"image encoder staged: ([\d.]+) MiB of weights in pinned memory, [^\n]*?\(([\d.]+) s\)", log)
    resident = re.findall(r"resident RAM mode: ([\d.]+) GiB of experts in RAM \(page-locked\), (\d+) in the GPU cache", log)
    if (mode not in ("off", "dynamic") or len(staged) != int(mode == "dynamic")
            or len(staged) != log.count("image encoder staged:") or len(resident) != 1):
        raise ValueError("El registro de visión o la residencia de expertos no coincide con el control")
    weights, seconds = map(float, staged[0]) if staged else (0, None)
    return weights, seconds, float(resident[0][0]), int(resident[0][1])


def verify_ram_budget(log, overrides):
    resident = overrides.get("resident-budget-gib")
    if resident is not None and re.findall(r"\bresident-budget=(\d+(?:\.\d+)?)GiB\b", log) != [str(resident)]:
        raise ValueError("El presupuesto de expertos anunciado no coincide con la serie")
    expected = overrides.get("conversation-cache-mib", 0)
    reported = re.findall(r"\bram-cache=(\d+)MiB\b", log)
    if (expected and not reported) or any(int(n) != expected for n in reported):
        raise ValueError("El presupuesto de RAM anunciado no coincide con la serie")
    minimum = overrides.get("conversation-cache-min-tokens", 0)
    reported_min = re.findall(r"\bconversation-cache-min-tokens=(\d+)\b", log)
    if (minimum and not reported_min) or any(int(n) != minimum for n in reported_min):
        raise ValueError("El mínimo de tokens anunciado no coincide con la serie")
    pool = overrides.get("checkpoint-pool-mib")
    if pool is not None and re.findall(r"\bcheckpoint-pool=(\d+)MiB\b", log) != [str(pool)]:
        raise ValueError("El presupuesto de checkpoints anunciado no coincide con la serie")


def checkpoint_pool(log, budget):
    entries = re.findall(r"checkpoint pool: (\d+) checkpoints of ([\d.]+) MiB and one for a save, "
                         r"(\d+) MiB ([\w-]+)", log)
    if len(entries) != 1:
        raise ValueError("Falta la reserva efectiva de checkpoints o está duplicada")
    count, block, total, kind = entries[0]
    count, total = int(count), int(total)
    if (count < 1 or total < 1 or (budget is not None and total > budget)
            or abs((count + 1) * float(block) - total) > 1 + (count + 1) * .05):
        raise ValueError("Reserva de checkpoints inconsistente")
    return count, total, kind


def parked_conversations(log, episodes):
    """Eventos entre cierres de turno. Un guardado puede corresponder al diálogo anterior."""
    spans = re.split(r"prompt \d+ tokens = \d+ reused \+ \d+ read in ", log)
    if len(spans) != 2 + sum(e["turns"] for e in episodes):
        raise ValueError("Registro de conversaciones de Basalt incompleto")
    # El primer cierre es el calentamiento. Descartar lo posterior al último cierre.
    pending = iter(spans[1:-1])
    result = []
    for episode in episodes:
        text = "\n".join(next(pending) for _ in range(episode["turns"]))
        stores = re.findall(r"conversation cache: the outgoing conversation of \d+ tokens went to RAM "
                            r"\((\d+) MiB\) in ([\d.]+) ms", text)
        loads = re.findall(r"conversation cache: restored (\d+) tokens \([^)]*\) in ([\d.]+) ms", text)
        if len(stores) != text.count("went to RAM (") or len(loads) != text.count("conversation cache: restored "):
            raise ValueError("Formato desconocido de la caché de conversaciones")
        drops = re.findall(r"conversation cache: dropped a parked conversation of \d+ tokens \((\d+) MiB\): "
                           r"the host is short of free RAM", text)
        if len(drops) != text.count("conversation cache: dropped a parked conversation"):
            raise ValueError("Descarte de conversación sin causa o tamaño reconocible")
        deficits = []
        for line in text.splitlines():
            if "conversation cache: parking refused" not in line or "commit charge" not in line:
                continue
            match = re.search(r"free (\d+) MiB < required (\d+) MiB", line)
            if not match or int(match[2]) < int(match[1]):
                raise ValueError("Déficit de compromiso de Windows no reconocible")
            deficits.append(int(match[2]) - int(match[1]))
        result.append((sum(int(n) for n, _ in stores), round(sum(float(t) for _, t in stores), 3),
                       sum(int(n) for n, _ in loads), round(sum(float(t) for _, t in loads), 3),
                       text.count("conversation cache: parking refused"),
                       text.count("conversation cache: RAM admission short"), sum(map(int, drops)),
                       max(deficits, default=None)))
    return result


def muse_prefixes(log, episodes):
    """Solo para la serie de lecturas con un cambio de capacidad KV por turno."""
    _, marker, text = log.partition("OpenAI-compatible server listening")
    parts = re.split(r"\[muse\] KV rows=\d+ ", text)
    if not marker or len(parts) != 2 + sum(e["turns"] for e in episodes):
        raise ValueError("No se pueden alinear los turnos KV de Glimmer")
    if "prefix " in parts[0] or "prefix " in parts[1]:
        raise ValueError("Prefijo de Glimmer antes de las lecturas")
    turns = iter(parts[2:])
    result = []
    for episode in episodes:
        saved = reused = copied = 0
        for _ in range(episode["turns"]):
            for line in next(turns).splitlines():
                if "[muse] prefix " not in line:
                    continue
                event = re.fullmatch(r"\[muse\] prefix (save|hit) tokens=(\d+) bytes=(\d+)", line)
                if not event:
                    raise ValueError("Registro de prefijo de Glimmer inválido")
                if event[1] == "save":
                    saved += int(event[2])
                else:
                    reused += int(event[2])
                copied += int(event[3])
        result.append((saved, reused, copied))
    return result


def repeated_requests(reads):
    """Comparar la secuencia completa de turnos sin publicar las huellas."""
    if not any("request_hashes" in e for e in reads):
        return None, None
    for episode in reads:
        hashes = episode.get("request_hashes", [])
        if not hashes or len(hashes) != episode["turns"] or any(
                not re.fullmatch("[a-f0-9]{64}", h.get(k, ""))
                for h in hashes for k in ("body", "normalized")):
            raise ValueError("Huellas de lectura incompletas")
    first, last = reads[0]["request_hashes"], reads[-1]["request_hashes"]
    return tuple(int([h[k] for h in first] == [h[k] for h in last])
                 for k in ("body", "normalized"))


def visual_request_digest(data):
    images = [row for row in data if row["case"] == "vision" and "icono_sha" not in row]
    if not any("request_hashes" in row for row in images):
        return None
    if (len(images) != 2 or any(row["turns"] != 1 for row in images)
            or repeated_requests(images) != (1, 1)):
        raise ValueError("Las dos solicitudes visuales no coinciden")
    return images[0]["request_hashes"][0]["body"]


def verify_reverse(folders):
    """Validar el orden declarado A, B, B, A o A, B, C, C, B, A."""
    if len(folders) not in (4, 6) or len({p.resolve() for p in folders}) != len(folders):
        raise ValueError("La comparación inversa requiere cuatro o seis carpetas distintas")
    engines = [json.loads((p/"engine.json").read_bytes()) for p in folders]
    first = engines[:len(engines)//2]
    if engines != engines[::-1] or any(engine in first[:i] for i, engine in enumerate(first)):
        raise ValueError("Las configuraciones de la segunda tanda no invierten la primera")


def visual_shape(answer, schema):
    def matches(value, node):
        if node["type"] == "integer":
            return type(value) is int
        if node["type"] == "string":
            return isinstance(value, str)
        if not isinstance(value, list):
            return False
        if "prefixItems" in node:
            fields = node["prefixItems"]
            return len(value) == len(fields) and all(matches(v, s) for v, s in zip(value, fields))
        return all(matches(v, node["items"]) for v in value)
    try:
        return matches(json.loads(answer), schema)
    except ValueError:
        return False


def verify_media_sequence(data, events):
    protocol = data[0]["protocolo"]
    expected = ["memoria", "vision", "vision", "memoria"]
    if protocol == "completa":
        expected.extend(["vision", "memoria"])
    if (protocol not in ("control", "breve", "completa") or [r["case"] for r in data] != expected
            or any(r["protocolo"] != protocol or r["perfil"] != "qwen" for r in data)):
        raise ValueError("Secuencia de visión diferida incompleta")
    if protocol == "control":
        return
    if protocol == "completa":
        icon = Path(__file__).resolve().parents[1]/"src/MiIALocal.Desktop/Assets/logo.png"
        if data[4].get("icono_sha") != hashlib.sha256(icon.read_bytes()).hexdigest():
            raise ValueError("La recarga requiere una imagen nueva y verificada")
    counts = [0, 1, 1, 1, 2, 2][:len(data)]
    if ([r["despues"]["cargas"] for r in data] != counts
            or [r["antes"]["cargas"] for r in data] != [0, *counts[:-1]]
            or data[-1]["despues"] != events):
        raise ValueError("La carga del codificador no coincide con las solicitudes de imágenes")
    if protocol == "completa" and (len(events["liberaciones"]) != 1
                                   or events["liberaciones"][0][0] != "idle"
                                   or not data[4]["antes"]["liberaciones"]):
        raise ValueError("No se observó la expiración por inactividad antes de la recarga")


def rows(folders):
    root = Path(__file__).parent
    evaluator = runpy.run_path(str(root/"basalt_herramientas.py"))
    lab = runpy.run_path(str(root/"muse_proyectos.py"))
    reference = None
    # En orden inverso la primera serie puede ser la de carga diferida.
    visual_reference = None
    reference_folder = None
    for candidate in folders:
        log = candidate / "qwen.log"
        if not log.exists():
            continue
        with (candidate / "tools.jsonl").open(encoding="utf8") as stream:
            if json.loads(stream.readline()).get("protocolo") != "control":
                continue
        digests = re.findall(r"visual_embedding_sha256=([0-9a-f]{64})\b", log.read_text("utf8"))
        if digests:
            visual_reference, reference_folder = digests, candidate
            break
    for folder in folders:
        engine = json.loads((folder/"engine.json").read_bytes())
        ready_path = folder / "ready.json"
        ready = json.loads(ready_path.read_bytes()) if ready_path.exists() else None
        project = (folder/"base.sha256").read_text().strip()
        data = [json.loads(line) for line in (folder/"tools.jsonl").read_text("utf8").splitlines()]
        cases = [r["case"] for r in data]
        protocol = data[0].get("protocolo") if data else None
        deferred = protocol in ("breve", "completa")
        if protocol:
            events = evaluator["media_events"](folder) if deferred else None
            if events:
                events["liberaciones"] = [list(v) for v in events["liberaciones"]]
            verify_media_sequence(data, events)
        repeat = cases == ["memoria", "perfiles", "memoria", "memoria"]
        standard = ["memoria", "perfiles", "memoria", "vision", "vision"]
        reopen = cases == standard + ["vision"]
        code_images = data[0].get("capturas_codigo", False) if data else False
        if any(r.get("capturas_codigo", False) != code_images for r in data) or (code_images and not reopen):
            raise ValueError("Protocolo de capturas de código inconsistente")
        expected_images = lab["CODE_EXPECTED"] if code_images else lab["EXPECTED"]
        if reopen:
            icon_path = root.parent/"src/MiIALocal.Desktop/Assets/logo.png"
            if data[0]["perfil"] != "glimmer" or data[-1].get("icono_sha") != hashlib.sha256(icon_path.read_bytes()).hexdigest():
                raise ValueError("La reapertura de Glimmer requiere el icono verificado")
        if not protocol and not repeat and not reopen and cases != standard:
            raise ValueError(f"Serie incompleta en {folder}")
        captures = [] if repeat else json.loads((folder/"capturas.json").read_bytes())
        if code_images and captures != [hashlib.sha256(p.read_bytes()).hexdigest() for p in lab["CODE_IMAGES"]]:
            raise ValueError("Las capturas de código no coinciden")
        fingerprint = (project, captures, engine["context"], data[0]["json_estricto"],
                       data[0].get("clase_explicita", False), data[0].get("spec_explicito", False), bool(protocol),
                       data[0].get("esquema_visual", False), reopen, visual_request_digest(data), code_images)
        if reference is None:
            reference = fingerprint
        if reference != fingerprint or len(captures) != (0 if repeat else 3):
            raise ValueError("Difieren las entradas, capacidad o instrucciones")
        model = data[0]["perfil"]
        if model not in ("glimmer", "qwen") or engine["pack"] != lab["bench"].PACKS[model][1]:
            raise ValueError("Paquete o perfil incorrecto")
        batches = iter(vision_samples((folder/"glimmer.log").read_text("utf8"), reopen=reopen)) if model == "glimmer" and not repeat else None
        stage_ms, cells = code_image_metrics((folder/"glimmer.log").read_text("utf8")) if code_images else (None, [])
        prefixes = muse_prefixes((folder/"glimmer.log").read_text("utf8"), data) if model == "glimmer" and repeat else None
        log = folder/"qwen.log"
        prompts = None
        equal_images = None
        track_cache = repeat or (protocol and engine.get("overrides", {}).get("conversation-cache-mib", 0) > 0)
        if model == "qwen" and log.exists():
            console = log.read_text("utf8")
            if protocol and "visual_embedding_sha256=" in console:
                hashes = re.findall(r"visual_embedding_sha256=([0-9a-f]{64})\b", console)
                if len(hashes) != (4 if protocol == "completa" else 3):
                    raise ValueError("Cantidad inesperada de representaciones visuales")
                if visual_reference is not None and folder != reference_folder:
                    equal_images = sum(a == b for a, b in zip(hashes[:3], visual_reference, strict=True))
            if track_cache:
                verify_ram_budget(console, engine.get("overrides", {}))
            prompts = basalt_samples(console, data)
        logs = list(folder.glob(".cache/basalt/*/engine.log")) if prompts else []
        if len(logs) > 1:
            raise ValueError("Más de un registro de motor en la serie")
        engine_log = logs[0].read_text("utf8") if logs else None
        mode = engine.get("vision", "dynamic") if model == "qwen" else None
        if mode == "off" and (not repeat or not logs):
            raise ValueError("El control sin visión requiere el registro de cuatro lecturas")
        if protocol and not logs:
            raise ValueError("Falta el registro de arranque visual")
        startup = basalt_startup(engine_log, "off" if deferred else mode) if logs and (repeat or protocol) else (None,) * 4
        phases = basalt_phases(engine_log, data, prompts) if logs else None
        parking = parked_conversations(engine_log, data) if logs and track_cache else None
        budget = engine.get("overrides", {}).get("checkpoint-pool-mib")
        pool = checkpoint_pool(engine_log, budget) if logs and track_cache else (None,) * 3
        repeated = repeated_requests(data[:3]) if not protocol else (None, None)
        immediate = repeated_requests(data[2:]) if repeat else (None, None)
        if repeat and (None in repeated or None in immediate):
            raise ValueError("Faltan huellas de la repetición inmediata")
        for i, record in enumerate(data, 1):
            if (record["perfil"] != model or record["json_estricto"] != reference[3]
                    or record.get("esquema_visual", False) != reference[7]
                    or record.get("clase_explicita", False) != reference[4]
                    or record.get("spec_explicito", False) != reference[5]):
                raise ValueError("Perfil o instrucciones inconsistentes")
            vision = record["case"] == "vision"
            icon = (protocol == "completa" and i == 5) or (reopen and i == 6)
            if vision and not icon and record.get("esquema_visual"):
                if lab["unwrap_vision"](record["respuesta_original"]) != record["answer"]:
                    raise ValueError("El contenido visual difiere de la respuesta original")
            shape = (int(visual_shape(record.get("answer", ""), lab["vision_format"]()["json_schema"]["schema"]["properties"]["capturas"]))
                     if vision and not icon else None)
            if code_images and vision and not icon:
                line = dict(type="array", prefixItems=[dict(type="integer")] * 3)
                shape = int(visual_shape(record.get("answer", ""), dict(type="array", prefixItems=[line] * 3)))
            if icon:
                count = int(lab["bench"].score(record.get("answer", ""), evaluator["ICON_EXPECTED"]))
            elif vision:
                count = evaluator["score_images"](record.get("answer", ""), dict(lab, EXPECTED=expected_images))
                if count != record["capturas_ok"]:
                    raise ValueError("Resultado visual inconsistente")
            else:
                count = int(evaluator["score_values"](record, lab))
                if count != record["values_ok"]:
                    raise ValueError("Resultado de lectura inconsistente")
            length = len(record.get("answer", ""))
            clipped = record["answer_chars"] > length if "answer_chars" in record else length == 600
            if not clipped:
                expected = evaluator["ICON_EXPECTED"] if icon else expected_images if vision else lab["READS"][record["case"]][1]
                exact = (vision or bool(count)) and lab["bench"].score(record.get("answer", ""), expected)
                if exact != record["ok"]:
                    raise ValueError("Puntuación de respuesta exacta inconsistente")
            hits, media_ms, cuda_free = next(batches) if vision and batches is not None else (None, None, None)
            prompt, cached = prompts[i - 1] if prompts is not None else (None, None)
            read, decode, accepted, drafts, checkpoints = phases[i - 1] if phases else (None,) * 5
            identical, normalized = repeated if i == 3 else immediate if i == 4 else (None, None)
            if protocol and not vision and i > 1:
                identical, normalized = repeated_requests([data[0], record])
            saved, reused, copied = prefixes[i - 1] if prefixes else (None,) * 3
            stored, store_ms, restored, load_ms, refused, retried, dropped, deficit = (
                parking[i - 1] if parking else (None,) * 8)
            releases = record["antes"]["liberaciones"] if deferred else []
            series = f"{folder.parent.name}-{folder.name}" if reopen else folder.name
            yield dict(serie=series, contexto=engine["context"], perfil=model, orden=i,
                       arranque_s=round(ready["seconds"], 3) if ready and i == 1 else None,
                       libre_listo_mib=ready["free"] if ready and i == 1 else None,
                       protocolo_visual=protocol, rss_antes_mib=record.get("rss_antes"),
                       esquema_visual=int(reference[7]) if protocol else None, estructura_visual_ok=shape,
                       vectores_identicos_al_control=equal_images if i == 2 else None,
                       cargas_visuales=record["despues"]["cargas"] if deferred else None,
                       carga_visual_ms=(record["despues"]["preparacion_ms"][-1] if deferred and
                                        record["despues"]["cargas"] > record["antes"]["cargas"] else None),
                       liberaciones_previas=len(releases) if deferred else None,
                       motivo_liberacion=releases[-1][0] if releases else None,
                       edad_liberacion_s=releases[-1][1] if releases else None,
                       avisos_compromiso_serie=engine_log.count("commit charge low:") if engine_log else None,
                       vision_basalt=mode, codificador_mib=startup[0], preparacion_visual_s=startup[1],
                       limite_expertos_gib=engine.get("overrides", {}).get("resident-budget-gib", 8) if protocol else None,
                       expertos_ram_gib=startup[2], plazas_expertos_gpu=startup[3],
                       basalt_guardado_mib=stored, basalt_guardado_ms=store_ms,
                       basalt_restaurado_tokens=restored, basalt_restauracion_ms=load_ms,
                       presupuesto_conversaciones_mib=engine.get("overrides", {}).get("conversation-cache-mib"),
                       minimo_conversacion_tokens=engine.get("overrides", {}).get("conversation-cache-min-tokens"),
                       presupuesto_checkpoints_mib=budget, plazas_checkpoints=pool[0],
                       reserva_checkpoints_mib=pool[1], memoria_checkpoints=pool[2],
                       guardados_rechazados=refused, reintentos_ram=retried, descartados_por_presion_mib=dropped,
                       deficit_compromiso_max_mib=deficit,
                       muse_guardados=saved, muse_reutilizados=reused, muse_bytes_copiados=copied,
                       solicitudes_identicas=identical, iguales_sin_ids=normalized,
                       basalt_entrada=prompt, basalt_cache=cached,
                       basalt_lectura_ms=read, basalt_generacion_ms=decode,
                       dflash_aceptados=accepted, dflash_propuestos=drafts, checkpoints_final=checkpoints,
                       refuerzo_json_lecturas=int(reference[3]),
                       clase_explicita=int(reference[4]), spec_explicito=int(reference[5]),
                       tarea="icono" if icon else record["case"], segundos=record["seconds"], turnos=record["turns"],
                       llamadas=len(record["calls"]), errores=sum(not c["ok"] for c in record["calls"]),
                       salida=record["tokens"], fin=record["finish"], json_ok=int(bool(record["ok"])),
                       posible_recorte=int(clipped), aciertos=None if clipped else count,
                       posibles=3 if vision and not icon else 1, vram_libre_min_mib=record["free_min"],
                       rss_max_mib=record["rss_max"], imagenes_reutilizadas=hits,
                       procesamiento_visual_ms=media_ms, cuda_libre_mib=cuda_free, motor=engine["sha"],
                       preparacion_cuda_ms=stage_ms if i == 4 else None,
                       celdas_calculadas=sum(cells[:3]) if code_images and i == 4 else
                                         cells[-1] if code_images and icon else 0 if code_images and vision else None)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("folders", type=Path, nargs="+")
    parser.add_argument("--inversa", action="store_true")
    args = parser.parse_args()
    if args.inversa:
        verify_reverse(args.folders)
    data = list(rows(args.folders))
    with args.output.open("x", newline="", encoding="utf8") as stream:
        writer = csv.DictWriter(stream, fieldnames=data[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(data)
