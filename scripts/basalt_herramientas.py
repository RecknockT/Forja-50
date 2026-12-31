"""Control de lectura y edición con herramientas para Basalt y Glimmer."""
import argparse
import base64
import difflib
import hashlib
import json
import os
import re
from pathlib import Path
import runpy
import shutil
import threading
import time
import zipfile

import psutil

ICON_EXPECTED = ["F", ">"]


def new_image(base, key, model, lab, result):
    """Tras expirar, usar una imagen que el servidor aún no pudo guardar."""
    icon = (Path(__file__).resolve().parents[1]/"src/MiIALocal.Desktop/Assets/logo.png").read_bytes()
    parts = [{"type": "image_url", "image_url": {"url": "data:image/png;base64," + base64.b64encode(icon).decode()}},
             {"type": "text", "text": "Respondé únicamente un array JSON de dos cadenas. Primero la letra "
              "mayúscula del centro del icono y luego el signo matemático naranja como un único carácter ASCII."}]
    reply = lab["ask"](base, key, model, [{"role": "user", "content": parts}], [], perfil_diario=True)
    choice = reply["choices"][0]
    answer = choice["message"].get("content") or ""
    result.update(icono_sha=hashlib.sha256(icon).hexdigest(), tokens=reply["usage"]["completion_tokens"],
                  turns=1, finish=choice["finish_reason"], answer=answer, answer_chars=len(answer),
                  ok=lab["bench"].score(answer, ICON_EXPECTED))


def score_values(result, lab):
    """Separar el contenido de una única respuesta de su formato estricto."""
    files = {c.get("file") for c in result["calls"] if c["name"] == "leer" and c.get("ok")}
    if not {lab["BASALT"], lab["PLANNER"]} <= files:
        return False
    answer = result.get("answer", "").strip()
    if answer.count("```") == 2:
        block = re.fullmatch(r"[^\[\]]*```(?:json)?\s*(\[.*\])\s*```", answer, re.S)
        if not block:
            return False
        answer = block.group(1)
    return lab["bench"].score(answer, lab["READS"][result["case"]][1])


def score_images(answer, lab):
    try:
        values = json.loads(answer)
    except ValueError:
        return 0
    if not isinstance(values, list):
        return 0
    return sum(lab["bench"].score(json.dumps(value), expected)
               for value, expected in zip(values, lab["EXPECTED"]))


def media_events(work):
    logs = list(work.glob(".cache/basalt/*/engine.log"))
    if len(logs) != 1:
        raise ValueError("Se esperaba un solo registro de Basalt")
    text = logs[0].read_text(encoding="utf8", errors="replace")
    if text.count("vision deferred until first image") != 1 or "image encoder staged:" in text:
        raise ValueError("El motor no inició una única sesión con visión diferida")
    loads = re.findall(r"deferred vision ready: (\d+) MiB in ([\d.]+) ms", text)
    releases = re.findall(r"deferred vision released: (idle|RAM pressure) after ([\d.]+) s", text)
    if any(float(t) < 300 for reason, t in releases if reason == "idle"):
        raise ValueError("Liberación prematura del codificador")
    return dict(cargas=len(loads), preparacion_ms=[float(t) for _, t in loads],
                memoria_mib=[int(n) for n, _ in loads], liberaciones=releases)


def main():
    lab = runpy.run_path(str(Path(__file__).with_name("muse_proyectos.py")))
    bench = lab["bench"]
    parser = argparse.ArgumentParser()
    parser.add_argument("--data", required=True, type=Path)
    parser.add_argument("--work", required=True, type=Path)
    parser.add_argument("--basalt-lab", type=Path)
    parser.add_argument("--perfil-diario", choices=["qwen", "glimmer"],
                        help="Qwen4 estándar o Glimmer en alto, conservando xhigh en el ensayo histórico")
    parser.add_argument("--contexto-k", type=int, choices=[96, 128], default=128)
    parser.add_argument("--muse-lab", type=Path)
    parser.add_argument("--con-vision", action="store_true", help="Tras las lecturas, analizar dos veces tres capturas")
    parser.add_argument("--capturas-codigo", action="store_true",
                        help="Leer código en tres resoluciones antes de comprobar el icono")
    parser.add_argument("--imagen-nueva", action="store_true",
                        help="Probar la reapertura de cuBLAS con el icono después de reutilizar tres capturas")
    parser.add_argument("--sin-codificador", action="store_true",
                        help="Control de texto de Qwen4 con visión desactivada solo en el proceso de ensayo")
    parser.add_argument("--vision-diferida", choices=["control", "breve", "completa"],
                        help="Intercalar imágenes y texto en el laboratorio, con espera de cinco minutos en completa")
    parser.add_argument("--esquema-visual", action="store_true",
                        help="Restringir únicamente la estructura y los tipos de la respuesta sobre capturas")
    parser.add_argument("--respuesta-completa", action="store_true",
                        help="Conservar la respuesta final sin recortar en los resultados locales")
    parser.add_argument("--clase-explicita", action="store_true",
                        help="Nombrar la clase de MinimumFreeFor en un control separado")
    parser.add_argument("--spec-explicito", action="store_true",
                        help="Pedir el valor de spec en vez de la cantidad de borradores")
    parser.add_argument("--huellas-lectura", action="store_true",
                        help="Comparar los cuerpos de las solicitudes de lectura con y sin IDs variables")
    parser.add_argument("--repeticion-inmediata", action="store_true",
                        help="Añadir una cuarta consulta de memoria tras la repetición intercalada")
    parser.add_argument("--cache-conversaciones-mib", type=int, choices=[0, 512, 768],
                        help="Presupuesto de RAM del ensayo de alternancia de Basalt")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--ediciones", action="store_true", help="Editar dos copias independientes del proyecto")
    mode.add_argument("--json-estricto", action="store_true",
                        help="Reforzar el formato de la respuesta final sin alterar el evaluador")
    parser.add_argument("--expertos-gib", type=int, choices=[7],
                        help="Limitar la RAM de expertos en la prueba visual de caché")
    parser.add_argument("--cache-min-tokens", type=int, choices=[1024],
                        help="Excluir conversaciones breves de la prueba de caché en RAM")
    parser.add_argument("--checkpoint-mib", type=int, choices=[256, 384],
                        help="Ajustar el presupuesto de checkpoints en la comparación de cuatro lecturas")
    args = parser.parse_args()
    if args.capturas_codigo and not args.imagen_nueva:
        parser.error("--capturas-codigo requiere --imagen-nueva")
    if args.imagen_nueva and (args.perfil_diario != "glimmer" or not args.con_vision or not args.muse_lab):
        parser.error("--imagen-nueva requiere Glimmer de laboratorio con imágenes")
    if args.esquema_visual and args.vision_diferida not in ("breve", "control"):
        parser.error("--esquema-visual requiere --vision-diferida breve o control")
    if args.vision_diferida in ("breve", "completa") and not args.basalt_lab:
        parser.error("La carga diferida requiere --basalt-lab. El motor instalado solo admite el control")
    if args.vision_diferida and (args.perfil_diario != "qwen" or not args.con_vision
                                or args.ediciones or args.repeticion_inmediata or args.sin_codificador):
        parser.error("--vision-diferida requiere --perfil-diario qwen y --con-vision")
    if args.sin_codificador and (args.perfil_diario != "qwen" or not args.repeticion_inmediata
                                or args.con_vision or args.ediciones):
        parser.error("--sin-codificador requiere cuatro lecturas con Qwen4 sin imágenes")
    if args.checkpoint_mib and (args.perfil_diario != "qwen" or not args.repeticion_inmediata):
        parser.error("--checkpoint-mib requiere --perfil-diario qwen --repeticion-inmediata")
    if args.expertos_gib and (args.vision_diferida not in ("control", "breve")
                             or not args.cache_conversaciones_mib):
        parser.error("--expertos-gib requiere caché de conversaciones y el protocolo visual breve o control")
    if args.cache_min_tokens and not args.cache_conversaciones_mib:
        parser.error("--cache-min-tokens requiere un presupuesto de caché positivo")
    if args.cache_conversaciones_mib is not None and (
            args.perfil_diario != "qwen" or not (args.repeticion_inmediata or args.vision_diferida in ("control", "breve"))):
        parser.error("--cache-conversaciones-mib requiere Qwen4 con repetición inmediata o control visual breve")
    if args.repeticion_inmediata:
        if not args.perfil_diario or args.ediciones or args.con_vision:
            parser.error("--repeticion-inmediata requiere solo lecturas con perfil diario")
        args.huellas_lectura = True
    if args.spec_explicito:
        if not args.perfil_diario or args.ediciones:
            parser.error("--spec-explicito requiere el ensayo de lectura con perfil diario")
        prompt, expected = lab["READS"]["perfiles"]
        original = "la cantidad de borradores 'spec' de Configuration"
        if prompt.count(original) != 1:
            parser.error("La pregunta de perfiles cambió")
        lab["READS"]["perfiles"] = (prompt.replace(
            original, "el valor entero asignado a la clave 'spec' en Configuration"), expected)
    if args.clase_explicita:
        if not args.perfil_diario or args.ediciones:
            parser.error("--clase-explicita requiere el ensayo de lectura con perfil diario")
        prompt, expected = lab["READS"]["memoria"]
        if prompt.count("calculá MinimumFreeFor.") != 1:
            parser.error("La pregunta de memoria cambió")
        lab["READS"]["memoria"] = (prompt.replace("calculá MinimumFreeFor.",
                                                   "calculá BasaltProfile.MinimumFreeFor."), expected)
    if args.con_vision and (not args.perfil_diario or args.ediciones):
        parser.error("--con-vision requiere un perfil diario y el ensayo de lectura")
    if args.muse_lab and args.perfil_diario != "glimmer":
        parser.error("--muse-lab requiere --perfil-diario glimmer")
    if args.basalt_lab and args.perfil_diario == "glimmer":
        parser.error("El laboratorio de Basalt requiere Qwen4")
    args.model = args.perfil_diario or "qwen"
    args.context, args.wait, args.xhigh = args.contexto_k * 1024, 30, not args.perfil_diario
    args.serie_basalt = args.perfil_diario == "qwen"
    if args.checkpoint_mib is None and args.serie_basalt and args.basalt_lab:
        args.checkpoint_mib = 384
    if args.model == "glimmer":
        binary = bench.muse_binary(args.muse_lab)
    if args.json_estricto:
        for case, (prompt, expected) in lab["READS"].items():
            lab["READS"][case] = (prompt + "\nDespués de usar las herramientas, un programa va a "
                                   "procesar tu respuesta final con JSON.parse. Empezá con [ y terminá "
                                   "con ]. Omití Markdown, explicaciones y bloques de código.", expected)
    args.work = args.work.resolve()
    if not args.work.is_relative_to(bench.ROOT.resolve()):
        parser.error("Usá una carpeta nueva en artifacts")
    args.work.mkdir()
    if args.con_vision:
        if args.capturas_codigo:
            lab = dict(lab, IMAGES=lab["CODE_IMAGES"], EXPECTED=lab["CODE_EXPECTED"])
        hashes = [hashlib.sha256(image.read_bytes()).hexdigest() for image in lab["IMAGES"]]
        (args.work / "capturas.json").write_text(json.dumps(hashes), encoding="utf8")
    # Aislar también los registros del motor instalado en la carpeta del ensayo.
    os.environ["USERPROFILE"] = str(args.work)
    if args.model == "glimmer":
        with binary.open("rb") as f:
            digest = hashlib.file_digest(f, "sha256").hexdigest()
        (args.work / "engine.json").write_text(json.dumps(dict(sha=digest, pack=bench.PACKS["glimmer"][1],
                                                               context=args.context, overrides={})))
    args.prefill = "auto:32768" if args.basalt_lab else None
    root = args.work / "archivos"
    base_zip = lab["WORK"] / "base.zip"
    with zipfile.ZipFile(base_zip) as archive:
        for name in {lab["BASALT"], lab["PLANNER"], *(item[0] for item in lab["EDITS"].values())}:
            archive.extract(name, root)
    with base_zip.open("rb") as f:
        (args.work / "base.sha256").write_text(hashlib.file_digest(f, "sha256").hexdigest())
    samples = []
    stop = threading.Event()

    def monitor(process):
        parent = psutil.Process(process.pid)
        def sample():
            while not stop.is_set():
                try:
                    rss = sum(p.memory_info().rss for p in [parent, *parent.children(recursive=True)])
                    samples.append([time.monotonic(), bench.gpu_free(), round(rss / 1048576, 1)])
                except psutil.NoSuchProcess:
                    pass
                stop.wait(.4)
        worker = threading.Thread(target=sample, daemon=True)
        worker.start()
        workers.append(worker)

    def suite(base, key, model):
        out = args.work / model
        if args.ediciones:
            for index in (0, 1):
                shutil.copytree(root, out / f"proyecto{index}")
        cases = ("historial", "velocidad", "formatos", "marcador") if args.ediciones else ("memoria", "perfiles", "memoria")
        if args.repeticion_inmediata:
            cases += ("memoria",)
        if args.con_vision:
            cases += ("vision", "vision")
            if args.imagen_nueva:
                cases += ("vision",)
        if args.vision_diferida:
            cases = ("memoria", "vision", "vision", "memoria")
            if args.vision_diferida == "completa":
                cases += ("vision", "memoria")
        for number, case in enumerate(cases):
            if args.vision_diferida and number == 4:
                deadline = time.monotonic() + 330
                while not media_events(args.work)["liberaciones"]:
                    if time.monotonic() > deadline:
                        raise TimeoutError("No se liberó la visión tras cinco minutos")
                    time.sleep(2)
                time.sleep(1)
                print("Liberación verificada", flush=True)
            project = out / f"proyecto{number % 2}" if args.ediciones else root
            result = dict(case=case, tokens=0, turns=0, calls=[], ok=None, json_estricto=args.json_estricto)
            start = time.monotonic()
            result["perfil"] = args.perfil_diario or "xhigh"
            if args.capturas_codigo:
                result["capturas_codigo"] = True
            result["clase_explicita"] = args.clase_explicita
            result["spec_explicito"] = args.spec_explicito
            if args.vision_diferida:
                result["rss_antes"] = samples[-1][2] if samples else None
                result["protocolo"] = args.vision_diferida
                result["esquema_visual"] = args.esquema_visual
            if args.vision_diferida and args.vision_diferida != "control":
                result["antes"] = media_events(args.work)
                if not number and result["antes"]["cargas"]:
                    raise ValueError("Visión cargada durante el calentamiento de texto")
            if args.huellas_lectura and (case in lab["READS"] or (case == "vision" and args.esquema_visual)):
                result["request_hashes"] = []
            if (args.vision_diferida == "completa" and number == 4) or (args.imagen_nueva and number == 5):
                new_image(base, key, model, lab, result)
            else:
                lab["episode"](base, key, model, case, project, result, perfil_diario=bool(args.perfil_diario),
                               respuesta_completa=args.respuesta_completa)
            result["seconds"] = round(time.monotonic() - start, 4)
            if args.vision_diferida and args.vision_diferida != "control":
                result["despues"] = media_events(args.work)
                print(result["despues"], flush=True)
            if args.ediciones:
                name = lab["EDITS"][case][0]
                before = (root / name).read_text("utf8").splitlines()
                after = (project / name).read_text("utf8").splitlines()
                diff = "\n".join(difflib.unified_diff(before, after, name, name, lineterm=""))
                (out / f"{case}.diff").write_text(diff, encoding="utf8")
                result["changed"] = bool(diff)
            elif case == "vision":
                result["capturas_ok"] = int(result["ok"]) if "icono_sha" in result else score_images(result.get("answer", ""), lab)
            else:
                result["values_ok"] = score_values(result, lab)
            current = [s for s in samples if s[0] >= start]
            result["free_min"] = min((s[1] for s in current), default=None)
            result["rss_max"] = max((s[2] for s in current), default=None)
            with (args.work / "tools.jsonl").open("a", encoding="utf8") as log:
                print(json.dumps(result), file=log)
            print(case, result["seconds"], result.get("changed", result["ok"]), flush=True)

    workers = []
    args.on_start = monitor
    try:
        bench.run(args, suite)
    finally:
        stop.set()
        for worker in workers:
            worker.join()
        (args.work / "samples.json").write_text(json.dumps(samples))


if __name__ == "__main__":
    main()
