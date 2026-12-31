"""Compara el mismo código antes y después de reducir la reserva de KV de generación."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import runpy
import statistics


phases = runpy.run_path(str(Path(__file__).with_name("resumir_memoria_muse.py")))["context_phases"]


def read(path):
    return json.loads(path.read_bytes())


def check_reservations(log, k, name):
    expected = {96: {"stage96": 162, "kv144": 135},
                128: {"stage96": 180, "kv144": 144}}[k][name]
    sizes = re.findall(r"decode KV resident extra MiB=([\d.]+)", log)
    if [float(n) for n in sizes] != [expected, expected]:
        raise ValueError(f"Reservas inesperadas en {name} a {k}K: {sizes}")
    return sizes


def check_probe(probe, chunk=256):
    expected_checkpoint = max(0, probe["prompt"] - 2112 - 1024) // chunk * chunk
    if (not probe["ok"] or probe["finish"] != "stop" or probe.get("limit") != 8192
            or not 0 < probe["tokens"] <= probe["limit"]
            or json.dumps(json.loads(probe["answer"])) != "[98304, 131072, 8]"
            or probe["checkpoint"] != expected_checkpoint
            or not 2048 <= probe["checkpoint"] < 8192):
        raise ValueError("Lectura intercalada inesperada")
    return dict(sonda_entrada=probe["prompt"], sonda_salida=probe["tokens"], sonda_limite=probe["limit"],
                sonda_segundos=probe["seconds"],
                sonda_checkpoint=probe["checkpoint"], sonda_sha=probe["sha"])


def check_order_plan(plan, reference, name):
    if name == "final":
        if plan != reference:
            raise ValueError("Cambió el plan del control")
        return
    if (plan.get("sha_original") != reference["sha"] or plan["sha"] == reference["sha"]
            or any(plan[key] != reference[key] for key in ("revision", "end", "tokens"))):
        raise ValueError("Cambió el material de la edición al mover la consigna")


def idle_memory(samples):
    result = {}
    for phase in ("antes", "reposo-high", "reposo-intercalado", "reposo-texto", "despues"):
        values = [float(row["vram_libre_mib"]) for row in samples if row["fase"] == phase]
        if not values:
            raise ValueError(f"Sin muestras de VRAM para {phase}")
        result[phase.replace("-", "_") + "_libre_mib"] = statistics.median(values)
    return result


def visual_interval(folder, log, samples):
    memory = runpy.run_path(str(Path(__file__).with_name("memoria_muse.py")))
    batches = memory["verify_visual_interval"](log)
    expected = [memory["bench"].hashlib.sha256(p.read_bytes()).hexdigest() for p in memory["lab"]["IMAGES"]]
    if read(folder / "capturas.json") != expected:
        raise ValueError("Cambió el contenido o el orden de las capturas")
    extra = {}
    for i, (hits, ms, free) in enumerate(batches):
        turn = read(folder / "glimmer" / f"vision-{i}.json")
        if turn["turns"] != 1 or turn["calls"] or turn["finish"] != "stop":
            raise ValueError("Respuesta visual incompleta")
        ok = memory["bench"].score(turn["answer"], memory["lab"]["EXPECTED"])
        if ok != turn["ok"]:
            raise ValueError("Cambió el criterio de evaluación visual")
        phase = [row for row in samples if row["fase"] == f"vision-{i}"]
        if not phase:
            raise ValueError(f"Sin muestras de memoria del lote visual {i}")
        extra.update({f"vision_{i}_s": turn["seconds"], f"vision_{i}_ok": int(ok),
                      f"vision_{i}_ms": ms, f"vision_{i}_hits": hits,
                      f"vision_{i}_libre_mib": min(float(r["vram_libre_mib"]) for r in phase),
                      f"vision_{i}_rss_mib": max(float(r["rss_mib"]) for r in phase)})
        if not i:
            extra["vision_cuda_libre_mib"] = free
    return extra


def check_draft_release(log, enabled):
    releases = re.findall(r"vision released draft rings MiB=([\d.]+)", log)
    if not enabled and not releases:
        return 0.0
    if not enabled or len(releases) != 1 or float(releases[0]) <= 0:
        raise ValueError("Número o tamaño de liberaciones de DFlash inesperado")
    if not 0 <= log.find("vision released draft rings") < log.find("images=3 hits=0") < log.find("images=3 hits=3"):
        raise ValueError("La liberación debe preceder al primer lote visual")
    return float(releases[0])


def rows(root, k, repeat=False, interleaved=False, order=False, visual=False, visual_repeat=False, visual_handle=False, development=False, draft_vision=False):
    development = development or draft_vision
    visual = visual or visual_repeat or visual_handle or development
    ref = root / "stage96" / str(k)
    variants = [("stage96", ref), ("kv144", ref.parent / "kv144" / str(k))]
    if interleaved:
        ref = ref.parent / "kv144" / str(k)
        run = "intercalada-96-r2" if k == 96 else "intercalada-128"
        variants = [("kv144", ref), ("prefixpair", root / "stage96" / "prefixpair" / run)]
    if visual:
        lab = root / "stage96" / "prefixpair"
        ref = lab / f"edicion-final-{k}"
        variants = [("control", ref), ("vision", lab / f"vision-larga-{k}")]
        if visual_handle:
            variants.append(("visualhandle", lab.parent / "visualhandle" / f"vision-larga-{k}"))
        if visual_repeat or (visual_handle and k == 128):
            variants.append(("vision-r2", lab / f"vision-larga-{k}-r2"))
        if development:
            variants = [("visualhandle", lab.parent / "visualhandle" / f"vision-larga-{k}"),
                        ("desarrollo", root / f"dev-optimized-{k}")]
        if draft_vision:
            variants = [("desarrollo", root / f"dev-optimized-{k}"),
                        ("anillos", root / f"draft-vision-{k}")]
    if order:
        lab = root / "stage96" / "prefixpair"
        ref = lab / f"edicion-final-{k}"
        variants = [(name, lab / f"edicion-{name}-{k}") for name in ("final", "inicio")]
        if k == 128:
            variants.reverse()
    if repeat:
        variants.reverse()
    for name, original in variants:
        folder = original.with_name(f"{k}-r2") if repeat else original
        engine = read(folder / "muse-engine.json")
        if repeat and engine != read(original / "muse-engine.json"):
            raise ValueError(f"Motor o configuración distinta en {folder}")
        plan = read(folder / "plan.json")
        if order:
            check_order_plan(plan, read(root / "stage96" / "kv144" / str(k) / "plan.json"), name)
            if engine != read(ref / "muse-engine.json"):
                raise ValueError("Motor diferente en la comparación de orden")
        if engine["context"] != k * 1024 or (not order and plan != read(ref / "plan.json")):
            raise ValueError(f"Entrada o contexto distinto en {folder}")
        with (folder / "glimmer-mem.csv").open() as stream:
            samples = list(csv.DictReader(stream))
        ready = statistics.median(float(s["vram_libre_mib"]) for s in samples if s["fase"] == "listo")
        low = min(float(s["vram_libre_mib"]) for s in samples)
        log = (folder / "glimmer.log").read_text("utf8")
        hit, = re.findall(r"prefix hit tokens=(\d+)", log)
        sizes = check_reservations(log, k, "kv144" if interleaved or order or visual else name)
        extra = dict(texto=plan["sha"]) if order else {}
        if visual and name != "control":
            expected_engine = read(ref / "muse-engine.json")
            if name in ("visualhandle", "desarrollo", "anillos"):
                binary = {"desarrollo": root.parent / "muse-optimized",
                          "anillos": root.parent / "muse-verify-opt"}.get(name, folder.parent)
                digest = hashlib.sha256((binary / "muse.exe").read_bytes()).hexdigest()
                if digest == expected_engine["sha"]:
                    raise ValueError("La variante visual debe usar el ejecutable experimental")
                expected_engine["sha"] = digest
            if engine != expected_engine:
                raise ValueError("Motor diferente en la comparación visual")
            extra = visual_interval(folder, log, samples)
            if draft_vision:
                extra["anillos_liberados_mib"] = check_draft_release(log, name == "anillos")
            extra.update(idle_memory(samples))
        if interleaved:
            extra = dict.fromkeys(("sonda_entrada", "sonda_salida", "sonda_limite", "sonda_segundos",
                                   "sonda_checkpoint", "sonda_sha"))
            if name == "prefixpair":
                memory = runpy.run_path(str(Path(__file__).with_name("memoria_muse.py")))
                memory["verify_interleaved_cache"](log)
                reference_hit, = re.findall(r"prefix hit tokens=(\d+)", (ref/"glimmer.log").read_text("utf8"))
                if hit != reference_hit or engine["prompt_chunk"] != read(ref/"muse-engine.json")["prompt_chunk"]:
                    raise ValueError("Cambió el tamaño del bloque o del prefijo largo")
                extra = check_probe(read(folder / "glimmer" / "lectura-intercalada.json"), engine["prompt_chunk"])
        initial, cached = phases(folder)
        if development:
            edits = [read(folder / "glimmer" / (p["fase"] + ".json")) for p in (initial, cached)]
            extra.update(
                cuatro_consultas_s=round(sum(r["seconds"] for r in edits) +
                                         extra["vision_0_s"] + extra["vision_1_s"], 4),
                privada_max_mib=max(float(s["privada_mib"]) for s in samples),
                ram_libre_min_mib=min(float(s["ram_disponible_mib"]) for s in samples))
        for index, phase in enumerate((initial, cached)):
            if visual and index:
                extra = {}  # Los dos lotes corresponden al intervalo posterior a la primera edición.
            stem = folder / "glimmer" / phase["fase"]
            r = read(stem.with_suffix(".json"))
            reference_folder = variants[0][1] if development else ref
            reference = read(reference_folder / "glimmer" / stem.with_suffix(".json").name)
            test = read(stem.with_suffix(".js.test"))
            if r["prompt"] != reference["prompt"] or not r["shape"] or r["finish"] != "stop":
                raise ValueError(stem)
            if json.loads(r["answer"])[5].strip() != stem.with_suffix(".js").read_text("utf8").strip():
                raise ValueError(f"La prueba corresponde a otra función en {stem}")
            yield dict(contexto_k=k, variante=name, **phase, entrada=r["prompt"], salida=r["tokens"],
                       primer_token_s=r["first_s"], total_s=r["seconds"], reuso=hit if index else 0,
                       respuesta_identica=int(r["answer"] == reference["answer"]), campos=sum(r["checks"]),
                       js=test["checks"]-len(test["failures"]), kv_extra_mib=sizes[index],
                       libre_listo_mib=ready, libre_min_serie_mib=low, caida_mib=ready-low,
                       rss_max_mib=max(float(s["rss_mib"]) for s in samples), motor=engine["sha"], **extra)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("output", type=Path)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--repeticion", action="store_true")
    mode.add_argument("--intercalada", action="store_true")
    mode.add_argument("--orden-edicion", action="store_true")
    mode.add_argument("--vision-intercalada", action="store_true")
    mode.add_argument("--liberar-cublas", action="store_true", help="Comparar la liberación de cuBLAS entre lotes")
    mode.add_argument("--repetir-vision", action="store_true", help="Incluir la segunda tanda con imágenes")
    mode.add_argument("--desarrollo", action="store_true", help="Contrastar el port recompilado con el ensayo de liberación de cuBLAS")
    mode.add_argument("--anillos-vision", action="store_true", help="Comparar la liberación temporal de DFlash con el port de desarrollo")
    parser.add_argument("--contexto-k", type=int, choices=(96, 128))
    args = parser.parse_args()
    contexts = (args.contexto_k,) if args.contexto_k else (96, 128)
    results = [row for k in contexts for row in rows(args.root, k, args.repeticion, args.intercalada,
                                                       args.orden_edicion, args.vision_intercalada, args.repetir_vision, args.liberar_cublas, args.desarrollo, args.anillos_vision)]
    if (args.orden_edicion or args.vision_intercalada or args.repetir_vision) and len({r["motor"] for r in results}) != 1:
        raise ValueError("Motor diferente entre contextos al comparar ediciones")
    if args.intercalada and len({(r["motor"], r["sonda_sha"], r["sonda_entrada"]) for r in results
                                if r["variante"] == "prefixpair"}) != 1:
        raise ValueError("Motor o lectura intercalada diferente entre contextos")
    with args.output.open("x", newline="", encoding="utf8") as stream:
        writer = csv.DictWriter(stream, fieldnames=dict.fromkeys(key for row in results for key in row), lineterminator="\n")
        writer.writeheader()
        writer.writerows(results)
