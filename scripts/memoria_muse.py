"""Mide GPU global, RAM disponible y memoria del árbol local de inferencia."""
import argparse
import csv
import json
import io
import re
import runpy
import subprocess
import threading
import time
import zipfile
from pathlib import Path

kv = runpy.run_path(str(Path(__file__).with_name("muse_kv.py")))
lab = runpy.run_path(str(Path(__file__).with_name("muse_proyectos.py")))
bench = kv["bench"]
psutil = bench.psutil
MIB = 1024**2


def configure_qwen_cache(args):
    if not (args.serie_basalt and args.model == "qwen" and args.basalt_contexto_k in (96, 128)
            and not args.ampliado and not args.alto):
        raise ValueError("El presupuesto de expertos requiere la serie estándar de Qwen4 en 96K o 128K")
    intermediate = getattr(args, "perfil_625", False)
    reduced = getattr(args, "perfil_6g", False) or intermediate
    if reduced and (not args.basalt_lab or args.checkpoint_mib != 384 or args.prefill != "auto:32768"):
        raise ValueError("El perfil reducido requiere el motor de laboratorio, checkpoints de 384 MiB y prefill auto:32768")
    args.expertos_gib = 6.25 if intermediate else 6 if reduced else 7
    args.cache_conversaciones_mib = 512
    args.cache_min_tokens = 1024


def verify_high_cache(log):
    """Comprueba la política de las dos consultas largas del ensayo en alto."""
    markers = ("KV host layers=13 ", "prefix save tokens=", "decode KV resident extra MiB=",
               "KV host layers=13 ", "prefix hit tokens=", "decode KV resident extra MiB=")
    offset = 0
    for marker in markers:
        index = log.find(marker, offset)
        if index < 0:
            raise ValueError(f"Falta en el registro de Glimmer {marker!r}")
        offset = index + len(marker)


def verify_interleaved_cache(log):
    verify_high_cache(log)
    events = re.findall(r"prefix (save|hit) tokens=(\d+) bytes=(\d+)", log)
    if (len(events) != 2 or [event[0] for event in events] != ["save", "hit"]
            or events[0][1:] != events[1][1:] or int(events[0][1]) < 8192
            or not 0 < int(events[0][2]) <= 512 * MIB):
        raise ValueError("El prefijo largo cambió durante la lectura intercalada")


def verify_visual_interval(log):
    verify_interleaved_cache(log)
    start, end = log.index("prefix save tokens="), log.index("prefix hit tokens=")
    events = [m.start() for m in re.finditer(r"images=\d+ hits=", log)]
    if len(events) != 2 or not start < events[0] < events[1] < end:
        raise ValueError("Los dos lotes visuales deben quedar entre las ediciones")
    parse = runpy.run_path(str(Path(__file__).with_name("resumir_perfil_diario.py")))["vision_samples"]
    batches = parse(log)
    if [b[0] for b in batches] != [0, 3]:
        raise ValueError("Se esperaba codificar tres imágenes y reutilizar las tres")
    return batches


def short_read(files):
    return (files["BasaltProfile.cs"] + files["QwenPlannerProfile.cs"] +
            "\nDevolvé solo un array JSON de tres enteros en este orden. "
            "QwenPlannerProfile.Context, QwenPlannerProfile.ExtendedContext y el valor "
            "de la clave 'spec' en BasaltProfile.Configuration. Sin Markdown ni explicación.")


def short_checkpoint(tokens, chunk):
    # Ventana de 2.048 del paquete validado, 64 posiciones del borrador y 1.024 de margen.
    return max(0, tokens - (2048 + 64) - 1024) // chunk * chunk


def short_jobs(files, reverse=False, invalidate=False):
    source = files["BasaltProfile.cs"] + files["QwenPlannerProfile.cs"]
    if source.count('["spec"] = 8') != 1:
        raise ValueError("Cambió la asignación de spec del control")
    question = short_read(files)[len(source):].strip()
    if invalidate:
        source = files["QwenPlannerProfile.cs"] + files["BasaltProfile.cs"]
        if source.count("const int Context = 98304;") != 1:
            raise ValueError("Cambió la constante Context del control")
    jobs = []
    for spec in (8, 6):
        code = source.replace('["spec"] = 8', f'["spec"] = {spec}')
        if invalidate:
            for context in (98304, 97304):
                edited = code.replace("const int Context = 98304;", f"const int Context = {context};")
                jobs.append((f"cambio-{context}-{spec}", question + "\n" + edited, [context, 131072, spec]))
            continue
        expected = [98304, 131072, spec]
        jobs.extend([(f"final-{spec}", code + "\n" + question, expected),
                     (f"inicio-{spec}", question + "\n" + code, expected)])
    return jobs[::-1] if reverse else jobs


def sample(process, stage):
    start = time.monotonic()
    result = subprocess.check_output(["nvidia-smi",
        "--query-gpu=memory.free,memory.used,utilization.gpu,power.draw,temperature.gpu",
        "--format=csv,noheader,nounits"], text=True, timeout=6).strip()
    free, used, gpu, watts, temp = map(float, result.split(","))
    rss = private = 0
    if process:
        for item in [process] + process.children(recursive=True):
            try:
                mem = item.memory_info()
                rss += mem.rss
                private += mem.private
            except psutil.NoSuchProcess:
                continue
    return [round(start-origin, 3), stage, round(rss/MIB, 1), round(private/MIB, 1),
            psutil.virtual_memory().available//MIB, free, used, gpu, watts, temp]


def monitor(process):
    global stage
    stage = "carga"
    def loop():
        while not stop.is_set():
            name = stage
            try:
                row = sample(process, name)
            except psutil.NoSuchProcess:
                break
            if stage == name:
                samples.append(row)
            stop.wait(.35)
    worker = threading.Thread(target=loop)
    threads.append(worker)
    worker.start()


def move_instruction(text, task):
    header, separator, body = text.partition("\n")
    if not separator or not body.endswith("\nFIN DE LAS FUENTES\n" + task):
        raise ValueError("No se reconoce la estructura del volcado")
    return header + "\n" + task + body[:-len(task)]


def extended_job(work, capacity, reference=None):
    """Construye una entrada de código real con margen para la plantilla y la salida."""
    code = kv["code"]
    files = code["sources"]()
    blob = subprocess.check_output(["git", "archive", "--format=zip", code["REV"], "src", "tests"],
                                   cwd=bench.ROOT.parent)
    with zipfile.ZipFile(io.BytesIO(blob)) as z:
        for path in sorted(z.namelist()):
            if path.endswith((".cs", ".js", ".py", ".xaml")) and not (
                path.startswith("src/MiIALocal.Core/") or path.endswith("/Chat.js")
            ):
                if capacity > 131072:
                    files[path] = "\n// " + path + "\n" + z.read(path).decode("utf-8-sig")
    target = capacity - 16384 - 768
    size = target * 3
    if reference:
        original = json.loads(reference.read_bytes())
        if original["revision"] != code["REV"] or abs(original["tokens"] - target) > 240:
            raise ValueError("Revisión o contexto de referencia incompatible")
        size = original["end"]
    path = work / "entrada.tmp"
    try:
        with path.open("xb"):
            pass
    except FileExistsError:
        raise ValueError("Usá una carpeta nueva") from None
    try:
        for _ in range(12):
            text = code["material"](files, "edicion", size)
            if reference:
                if bench.hashlib.sha256(text.encode()).hexdigest() != original["sha"]:
                    raise ValueError("El código no coincide con el plan de referencia")
                text = move_instruction(text, code["TASKS"]["edicion"])
            path.write_bytes(text.encode())
            count = int(subprocess.check_output([bench.ROOT/"muse-optimized/MuseCount.exe",
                        bench.ROOT/bench.PACKS["glimmer"][0], path]))
            if abs(count - target) <= 240:
                plan = dict(revision=code["REV"], end=size, tokens=count, sha=bench.hashlib.sha256(text.encode()).hexdigest())
                if reference:
                    plan["sha_original"] = original["sha"]
                (work/"plan.json").write_text(json.dumps(plan), encoding="utf8")
                modes = ("inicial", "repetida") if capacity <= 131072 else ("inicial",)
                return [("edicion", "high", mode, text, code["EXPECTED"]["edicion"], 16384) for mode in modes]
            if reference:
                raise ValueError("El cambio de orden excedió el margen previsto")
            size += int((target - count) * 2.6)
        raise ValueError("No se pudo ajustar la entrada al contexto")
    finally:
        path.unlink()


def suite(base, key, model):
    global stage
    def idle(label):
        global stage
        stage = label
        time.sleep(1.8)
    idle("listo")
    out = args.work/model
    out.mkdir()
    if args.ampliado:
        jobs = args.jobs
    else:
        plans = json.loads((args.work/"plan.json").read_text())
        jobs = kv["jobs"](model, plans, kv["code"]["sources"]())
    if args.alto:
        with bench.call(base, key, "/v1/models") as response:
            info = json.load(response)["data"][0]
            if info["context_length"] != args.context:
                raise ValueError("El servidor anunció otro contexto")
            reasoning = info["reasoning"]
        if reasoning["default_effort"] != "high" or "xhigh" not in reasoning["supported_efforts"]:
            raise ValueError(reasoning)
        print("Nivel predeterminado confirmado",reasoning["default_effort"],flush=True)
    if args.lecturas_cortas:
        log = args.work / "glimmer.log"
        for stage, text, expected in jobs:
            offset = log.stat().st_size
            result = bench.measure(base, key, model, text, output_limit=8192, timeout=180, effort="high")
            with log.open("rb") as stream:
                stream.seek(offset)
                events = re.findall(rb"\[muse\] prefix (save|hit) tokens=(\d+)", stream.read())
            result["cached"] = sum(int(n) for event, n in events if event == b"hit")
            result["saved"] = sum(int(n) for event, n in events if event == b"save")
            result["ok"] = result["finish"] == "stop" and bench.score(result["answer"], expected)
            result["sha"] = bench.hashlib.sha256(text.encode()).hexdigest()
            (out / (stage + ".json")).write_text(json.dumps(result), encoding="utf8")
            print(stage, result["seconds"], result["ok"], flush=True)
        idle("reposo-texto")
        stop.set()
        return
    for task, level, mode, text, expected, limit in jobs:
        if args.alto:
            if task != "edicion" or level != "high":
                continue
        elif not args.serie_basalt and (task == "perfil" or level in ("medium","high")):
            continue
        stage = f"{task}-{level}-{mode}"
        effort = level if model == "glimmer" else None
        if args.alto and mode == "inicial":
            effort = None
        if args.serie_basalt and args.context == 98304:
            limit = 6144
        start_s = time.monotonic() - origin
        result = bench.measure(base,key,model,text,output_limit=limit,timeout=480,
                               effort=effort,
                               budget=2048 if model=="qwen" else None)
        if args.ampliado:
            result["start_s"] = round(start_s, 4)
        if args.serie_basalt:
            result.update(context=args.context, limit=limit)
        low, high = (args.context - 18000, args.context - 16384) if args.ampliado else (91000, 92160)
        if not low <= result["prompt"] < high:
            raise ValueError("Entrada inesperada")
        try:
            values = json.loads(result["answer"])
        except ValueError:
            values = []
        result["shape"] = isinstance(values,list) and len(values)==len(expected)+(task=="edicion")
        result["checks"] = [isinstance(values,list) and len(values)>i and bench.score(json.dumps(values[i]), v)
                            for i,v in enumerate(expected)]
        (out/(stage+".json")).write_text(json.dumps(result,ensure_ascii=False,indent=2),encoding="utf8")
        print(stage,result["seconds"],sum(result["checks"]),flush=True)
        if mode=="inicial":
            idle("reposo-"+level)
            if args.intercalar_vision:
                hashes = [bench.hashlib.sha256(p.read_bytes()).hexdigest() for p in lab["IMAGES"]]
                (args.work/"capturas.json").write_text(json.dumps(hashes))
                for i in range(2):
                    stage = f"vision-{i}"
                    r = dict(tokens=0, turns=0, calls=[])
                    start = time.monotonic()
                    lab["episode"](base, key, model, "vision", out, r, perfil_diario=True, respuesta_completa=True)
                    r["seconds"] = round(time.monotonic()-start, 4)
                    (out/(stage+".json")).write_text(json.dumps(r), encoding="utf8")
                    print(stage, r["seconds"], r.get("ok"), flush=True)
                idle("reposo-intercalado")
            if args.intercalar_lectura:
                stage = "lectura-intercalada"
                prompt = short_read(kv["code"]["sources"]())
                probe = bench.measure(base, key, model, prompt, output_limit=8192, timeout=180, effort="high")
                probe["limit"] = 8192
                probe["sha"] = bench.hashlib.sha256(prompt.encode()).hexdigest()
                probe["checkpoint"] = short_checkpoint(probe["prompt"], args.prompt_chunk or 256)
                probe["ok"] = bench.score(probe["answer"], [98304, 131072, 8])
                (out / (stage + ".json")).write_text(json.dumps(probe), encoding="utf8")
                print(stage, probe["prompt"], probe["seconds"], probe["ok"], flush=True)
                idle("reposo-intercalado")
    idle("reposo-texto")
    if args.alto or args.serie_basalt:
        stop.set()
        return
    for i in range(2):
        stage = f"vision-{i}"
        r = dict(tokens=0,turns=0,calls=[])
        start = time.monotonic()
        lab["episode"](base,key,model,"vision",out,r)
        r["seconds"] = round(time.monotonic()-start,3)
        (out/(stage+".json")).write_text(json.dumps(r,ensure_ascii=False),encoding="utf8")
        print(stage,r["seconds"],r["ok"],flush=True)
    idle("reposo-vision")
    stop.set()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("model", choices=["qwen","glimmer"])
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--serie-basalt", action="store_true", help="Seis consultas de texto con Qwen4 y caché aislada")
    budget = parser.add_mutually_exclusive_group()
    budget.add_argument("--perfil-625", action="store_true", help="Presupuesto experimental de 6,25 GiB para expertos")
    budget.add_argument("--perfil-6g", action="store_true",
                        help="Ensayo de 6 GiB para expertos con el perfil de visión diferida")
    budget.add_argument("--perfil-7g", action="store_true",
                        help="Serie de texto con 7 GiB para expertos y 512 MiB de conversaciones")
    parser.add_argument("--basalt-contexto-k", type=int, choices=[96, 128], help="Capacidad de la serie de Qwen4")
    parser.add_argument("--basalt-lab", type=Path)
    parser.add_argument("--muse-lab", type=Path, help="Carpeta de compilación experimental en artifacts")
    parser.add_argument("--checkpoint-mib", type=int, choices=[384])
    parser.add_argument("--prefill", choices=["auto:16384", "auto:32768"],
                        help="Límite del bloque de lectura de Basalt, independiente del contexto")
    parser.add_argument("--alto", action="store_true", help="Comparar nivel omitido y alto explícito en Glimmer")
    parser.add_argument("--intercalar-vision", action="store_true",
                        help="Analizar dos veces las tres capturas entre ediciones largas en alto")
    parser.add_argument("--intercalar-lectura", action="store_true",
                        help="Consultar dos archivos entre la edición larga y su repetición")
    parser.add_argument("--lecturas-cortas", choices=["directo", "inverso"],
                        help="Comparar pregunta antes y después de los mismos archivos, con un cambio de valor")
    parser.add_argument("--invalidar-prefijo", action="store_true",
                        help="Alternar dos versiones del primer archivo y editar después el segundo en memoria")
    parser.add_argument("--consigna-inicial", type=Path, metavar="PLAN",
                        help="Mover la tarea de edición antes del código sin cambiar el material del plan")
    parser.add_argument("--contexto-k", "--ampliado", dest="ampliado", type=int, choices=[96, 128, 192, 256],
                        help="Edición en alto cerca del límite del contexto, en una carpeta nueva")
    parser.add_argument("--prompt-chunk", type=int, choices=[256, 320, 384],
                        help="Filas por bloque de lectura de Glimmer en el ensayo")
    args = parser.parse_args()
    if args.perfil_7g or args.perfil_6g or args.perfil_625:
        try:
            configure_qwen_cache(args)
        except ValueError as error:
            parser.error(str(error))
    if args.intercalar_vision and (args.model != "glimmer" or args.ampliado not in (96, 128)
            or args.intercalar_lectura or args.lecturas_cortas or args.consigna_inicial):
        parser.error("--intercalar-vision requiere una edición de Glimmer en 96K o 128K sin otras variantes")
    if args.consigna_inicial:
        if (args.lecturas_cortas or args.intercalar_lectura or args.ampliado not in (96, 128)
                or args.consigna_inicial.name != "plan.json"
                or not args.consigna_inicial.resolve().is_relative_to(bench.ROOT.resolve())):
            parser.error("--consigna-inicial requiere un plan de edición de 96K o 128K en artifacts")
    if args.invalidar_prefijo and not args.lecturas_cortas:
        parser.error("--invalidar-prefijo requiere --lecturas-cortas")
    if args.lecturas_cortas and (args.intercalar_lectura or args.ampliado not in (96, 128)):
        parser.error("--lecturas-cortas requiere 96K o 128K sin edición intercalada")
    if args.intercalar_lectura and (args.model != "glimmer" or args.ampliado not in (96, 128)):
        parser.error("--intercalar-lectura requiere glimmer y --contexto-k 96 o 128")
    if args.muse_lab:
        if args.model != "glimmer":
            parser.error("--muse-lab requiere glimmer")
        bench.muse_binary(args.muse_lab)
    if args.ampliado:
        args.alto = True
    if (args.prompt_chunk or args.alto) and args.model != "glimmer":
        parser.error("--prompt-chunk y --alto requieren glimmer")
    args.work = args.work.resolve()
    if args.serie_basalt:
        if args.model != "qwen" or not args.work.is_relative_to(bench.ROOT.resolve()):
            parser.error("La serie requiere qwen y una carpeta nueva en artifacts")
        plan = Path(__file__).with_name("plan_basalt91.json").read_bytes()
        args.work.mkdir(parents=True)
        (args.work/"plan.json").write_bytes(plan)
    elif args.basalt_lab or args.checkpoint_mib or args.prefill or args.basalt_contexto_k:
        parser.error("Los ajustes de Basalt requieren --serie-basalt")
    args.wait,args.context,args.xhigh,args.on_start = 300,131072,args.model=="glimmer" and not args.alto,monitor
    if args.serie_basalt and args.basalt_contexto_k:
        args.context = args.basalt_contexto_k * 1024
    if args.ampliado:
        args.context = args.ampliado * 1024
        if not args.work.is_relative_to(bench.ROOT.resolve()):
            parser.error("Usá una carpeta nueva en artifacts")
        args.work.mkdir()
        if args.lecturas_cortas:
            args.jobs = short_jobs(kv["code"]["sources"](), args.lecturas_cortas == "inverso", args.invalidar_prefijo)
            plan = dict(revision=kv["code"]["REV"], orden=args.lecturas_cortas)
            if args.invalidar_prefijo:
                plan["invalidar"] = True
            (args.work/"plan.json").write_text(json.dumps(plan))
        else:
            args.jobs = extended_job(args.work, args.context, args.consigna_inicial)
    if (args.work/args.model).exists() or not (args.work/"plan.json").exists():
        raise ValueError("Se necesita una carpeta nueva con plan.json")
    origin = time.monotonic()
    stop, threads, samples = threading.Event(), [], []
    bench.gpu_free()
    if args.model == "glimmer":
        with bench.muse_binary(args.muse_lab).open("rb") as f:
            digest = bench.hashlib.file_digest(f, "sha256").hexdigest()
        (args.work/"muse-engine.json").write_text(json.dumps(dict(sha=digest, context=args.context,
                                                                prompt_chunk=args.prompt_chunk or 256)))
    for _ in range(3):
        samples.append(sample(None,"antes"))
        time.sleep(.4)
    try:
        bench.run(args,suite)
        if args.alto and not args.lecturas_cortas and args.context <= 131072:
            log = (args.work / "glimmer.log").read_text("utf8", errors="replace")
            if args.intercalar_vision:
                print("Visión intercalada", verify_visual_interval(log), flush=True)
            elif args.intercalar_lectura:
                verify_interleaved_cache(log)
                probe = json.loads((args.work / "glimmer/lectura-intercalada.json").read_text("utf8"))
                if (not probe["ok"] or probe["finish"] != "stop"
                        or not 2048 <= probe["checkpoint"] < 8192):
                    raise ValueError("Verificar la respuesta y la longitud de la lectura intercalada")
            else:
                verify_high_cache(log)
    finally:
        stop.set()
        for thread in threads:
            thread.join()
        time.sleep(1)
        for i in range(3 if args.intercalar_vision else 1):
            if i:
                time.sleep(.4)
            samples.append(sample(None,"despues"))
        with (args.work/(args.model+"-mem.csv")).open("w",newline="") as dest:
            writer = csv.writer(dest)
            writer.writerow("s fase rss_mib privada_mib ram_disponible_mib vram_libre_mib vram_usada_mib gpu_pct watts grados".split())
            writer.writerows(samples)
