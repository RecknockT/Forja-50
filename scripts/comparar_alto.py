"""Comparación finita de texto idéntico con ambos perfiles altos de Forja."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import runpy
import subprocess
import threading
import time
from types import SimpleNamespace

HERE = Path(__file__).resolve().parent
mem = runpy.run_path(str(HERE / "memoria_muse.py"))
kv = mem["kv"]
bench = kv["bench"]
PROGRAM = {"python", "sql", "csharp", "microtareas", "ventanas", "bytecode"}
TOOLS = ("memoria", "perfiles", "historial", "velocidad")


def tool_case(base, key, model, name, folder):
    lab = mem["lab"]
    root = folder / name
    root.mkdir()
    for path in (lab["CHAT"], lab["BASALT"], lab["PLANNER"], lab["CORE"] + "Scoreboard.cs",
                 lab["CORE"] + "VisualAnimation.cs"):
        file = root / path
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_bytes(subprocess.check_output(["git", "show", kv["code"]["REV"] + ":" + path], cwd=HERE.parent))
    r = dict(case=name, turns=0, tokens=0, calls=[], ok=None, request_hashes=[])
    before = (root / lab["CHAT"]).read_bytes()
    start = time.monotonic()
    try:
        lab["episode"](base, key, model, name, root, r, alto=True)
    except (OSError, ValueError, KeyError, IndexError, TypeError) as error:
        r.update(finish="error", error=type(error).__name__, ok=False)
    r.update(seconds=round(time.monotonic()-start, 4), changed=(root / lab["CHAT"]).read_bytes() != before)
    (folder / (name + ".json")).write_text(json.dumps(r, ensure_ascii=False), encoding="utf8")
    print(model, name, r["turns"], r["finish"], r["seconds"], r["ok"], r["changed"], flush=True)


def jobs():
    for name, (prompt, expected) in (bench.CASES | bench.HARD).items():
        yield name, "programacion" if name in PROGRAM else "razonamiento", prompt, [expected]
    plan = json.loads((HERE / "plan_basalt91.json").read_bytes())
    for task, _, mode, prompt, expected, _ in kv["jobs"]("qwen", plan, kv["code"]["sources"]()):
        yield f"{task}-high-{mode}", task, prompt, expected


def evaluate(r, task, expected):
    try:
        values = json.loads(r["answer"])
    except ValueError:
        values = None
    if task in ("programacion", "razonamiento"):
        return [bench.score(r["answer"], expected[0]) and r["finish"] == "stop"], values is not None
    checks = [isinstance(values, list) and len(values) > i and bench.score(json.dumps(values[i]), v)
              for i, v in enumerate(expected)]
    shape = isinstance(values, list) and len(values) == len(expected) + int(task == "edicion")
    if task == "edicion":
        shape = shape and len(values) == 6 and isinstance(values[5], str) and values[5].strip().startswith("function generationRate(")
    return checks, shape and r["finish"] == "stop"


def run(model, k, data, root, optimized=False):
    work = root / f"{model}-{k}"
    work.mkdir()
    folder = work / model
    folder.mkdir()
    args = SimpleNamespace(model=model, data=data.resolve(), context=k * 1024, wait=60, work=work,
                           serie_basalt=model == "qwen", checkpoint_mib=None, paired_high=True, xhigh=False,
                           muse_lab=bench.ROOT / ("muse-optimized" if optimized else "muse-direct-tools"), on_start=mem["monitor"])
    state = mem["monitor"].__globals__
    state.update(origin=time.monotonic(), stop=threading.Event(), samples=[], threads=[], stage="inicio")
    engine = (bench.muse_binary(args.muse_lab) if model == "glimmer" else
              bench.basalt_launcher(data / "runtime")[0] / "bin/basalt.exe")
    meta = dict(model=model, context=args.context, effort="high", budget=4096 if model == "qwen" else None,
                engine=hashlib.sha256(engine.read_bytes()).hexdigest(), pack=bench.PACKS[model][1],
                revision=kv["code"]["REV"], limit=6144)
    (work / "profile.json").write_text(json.dumps(meta), encoding="utf8")

    def suite(base, key, model):
        for name, task, prompt, expected in jobs():
            state["stage"] = name
            r = bench.measure(base, key, model, prompt, effort="high", budget=meta["budget"],
                              output_limit=meta["limit"], timeout=480)
            if r["prompt"] + meta["limit"] > args.context:
                raise ValueError("El contexto no admite la salida completa")
            checks, shape = evaluate(r, task, expected)
            r.update(case=name, task=task, checks=checks, shape=shape, sha=hashlib.sha256(prompt.encode()).hexdigest())
            (folder / (name + ".json")).write_text(json.dumps(r, ensure_ascii=False), encoding="utf8")
            print(model, k, name, r["seconds"], r["finish"], sum(checks), shape, flush=True)
        for name in TOOLS:
            state["stage"] = name
            tool_case(base, key, model, name, folder)

    try:
        bench.run(args, suite)
    finally:
        state["stop"].set()
        for thread in state["threads"]:
            thread.join()
        with (work / "memory.csv").open("x", newline="", encoding="utf8") as stream:
            writer = csv.writer(stream)
            writer.writerow("s,case,rss,private,ram_free,vram_free,used,gpu,watts,temp".split(","))
            writer.writerows(state["samples"])


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("model", choices=["qwen", "glimmer"])
    parser.add_argument("k", type=int, choices=[96, 128])
    parser.add_argument("--data", required=True, type=Path)
    parser.add_argument("--work", required=True, type=Path)
    parser.add_argument("--optimized", action="store_true")
    args = parser.parse_args()
    root = args.work.resolve()
    if not root.is_relative_to(bench.ROOT.resolve()):
        parser.error("Usar un directorio en artifacts")
    root.mkdir(exist_ok=True)
    run(args.model, args.k, args.data, root, args.optimized)
