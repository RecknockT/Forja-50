"""Medición local de dos tareas largas, repetición y edición de prefijo."""
import argparse
import hashlib
import json
from pathlib import Path
import runpy
import threading

code = runpy.run_path(str(Path(__file__).with_name("muse_codigo.py")))
bench = code["bench"]


def jobs(model, plans, files):
    levels = ["low", "medium", "high", "xhigh"] if model == "glimmer" else ["estandar"]
    for level in levels:
        for task in code["TASKS"]:
            row = plans[task][model]
            text = code["material"](files, task, row["end"])
            if hashlib.sha256(text.encode()).hexdigest() != row["sha"]:
                raise ValueError("Fuentes distintas del plan")
            for mode in ("inicial", "repetida"):
                yield task, level, mode, text, code["EXPECTED"][task], 16384
    text = text.split("\nFIN DE LAS FUENTES\n")[0] + (
        "\nFIN DE LAS FUENTES\nDevolvé [valor entero de QwenPlannerProfile.PlaybackReserveMiB,"
        " array de índices de CLAVE en ContextProbe.History para 98304 tokens].")
    yield "control", level, "pregunta", text, [512, [4, 3554, 7103]], 6144
    changed = text.replace("PlaybackReserveMiB = 512", "PlaybackReserveMiB = 617", 1)
    if changed == text:
        raise ValueError("Falta la constante del control")
    yield "control", level, "cambio", changed, [617, [4, 3554, 7103]], 6144


def suite(base, key, model):
    folder = args.work / model
    folder.mkdir()
    plans = json.loads((args.work / "plan.json").read_text())
    for task, level, mode, text, expected, limit in jobs(model, plans, code["sources"]()):
        if args.control and (level != "xhigh" or task == "perfil"):
            continue
        samples = []
        ram = []
        stop = threading.Event()

        def monitor():
            while not stop.is_set():
                samples.append(bench.gpu_free())
                ram.append(bench.psutil.virtual_memory().available // 1024**2)
                stop.wait(.75)

        before = bench.gpu_free()
        thread = threading.Thread(target=monitor)
        thread.start()
        try:
            r = bench.measure(base, key, model, text, output_limit=limit, timeout=480,
                              effort=level if model == "glimmer" else None,
                              budget=2048 if model == "qwen" else None)
        finally:
            stop.set()
            thread.join()
        if not 91000 <= r["prompt"] < 92160:
            raise ValueError(r["prompt"])
        try:
            values = json.loads(r["answer"])
        except ValueError:
            values = []
        r["checks"] = [isinstance(values, list) and len(values) > i and bench.score(json.dumps(values[i]), v)
                       for i, v in enumerate(expected)]
        r["shape"] = isinstance(values, list) and len(values) == len(expected) + (task == "edicion")
        r.update(task=task, level=level, mode=mode, context=args.context, limit=limit,
                 sha=hashlib.sha256(text.encode()).hexdigest(), free_before=before,
                 free_min=min(samples), free_after=bench.gpu_free(), ram_free_min_mib=min(ram))
        (folder / f"{task}-{level}-{mode}.json").write_text(json.dumps(r, ensure_ascii=False, indent=2), encoding="utf8")
        print(task, level, mode, r["prompt"], r["first_s"], r["seconds"], r["tokens"],
              sum(r["checks"]), r["free_min"], flush=True)
    if args.basalt_lab:
        # El pedido siguiente drena las últimas transferencias del diagnóstico.
        bench.measure(base, key, model, "Respondé con el entero 43.", budget=2048)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("model", choices=["glimmer", "qwen"])
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--work", type=Path, required=True)
    parser.add_argument("--basalt-lab", type=Path, help="Árbol 0.12 de laboratorio con serve y bin bajo artifacts")
    parser.add_argument("--prefill", choices=["auto:16384", "auto:32768"], help="Tope de lectura de Basalt 0.12")
    parser.add_argument("--control", action="store_true", help="Solo edición xhigh y controles de cambio de prefijo")
    args = parser.parse_args()
    if args.prefill and not args.basalt_lab:
        parser.error("--prefill requiere --basalt-lab")
    if args.basalt_lab and args.model != "qwen":
        parser.error("--basalt-lab requiere qwen")
    if args.control and args.model != "glimmer":
        parser.error("--control requiere glimmer")
    args.work = args.work.resolve()
    args.context, args.wait, args.xhigh = 131072, 300, args.model == "glimmer"
    if (args.work / args.model).exists():
        raise FileExistsError("Usar otra carpeta de resultados")
    bench.run(args, suite)
