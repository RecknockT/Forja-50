"""Diagnóstico local de transcripción. No ejecuta las respuestas."""
import argparse
import base64
import json
import os
import sys
import time
from pathlib import Path
from types import SimpleNamespace

from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import muse_proyectos as cases

bench = cases.bench
HELP = "\n\n[Forja · Lectura visual] Al transcribir identificadores o modelos, conservá las letras, prefijos, espacios y cifras visibles salvo que se pida omitirlos. Respetá el formato solicitado."
LITERAL = "identificador completo de la placa tal como se ve antes del punto medio, incluidas las letras y espacios"


def fixtures(folder):
    # Pantallas sintéticas con datos ficticios. Variar sólo la fuente.
    for kind, lines, expected in [
        ("tabla", ["ID       GPU              VRAM", "A7       RX 7800 XT       16 GB",
                   "B2       RTX 4070 Ti      12 GB", "C9       Arc A770         16 GB"],
         ["RX 7800 XT", "RTX 4070 Ti", "Arc A770"]),
        ("terminal", ["PS > build --check", "driver: NV-73X", "target: sm_120a", "status: E0427"],
         ["NV-73X", "sm_120a", "E0427"]),
        ("codigo", ["// perfil local", 'const mode = "KV_INT8";', 'const tag = "v2.7-rc3";',
                    'const model = "AX-509B";'], ["KV_INT8", "v2.7-rc3", "AX-509B"])
    ]:
        task = {"tabla": "la columna GPU, sin el encabezado", "terminal": "los valores después de cada dos puntos",
                "codigo": "los valores entre comillas"}[kind]
        for size in (14, 32):
            path = folder / f"{kind}-{size}.png"
            im = Image.new("RGB", (1920, 1080), "#171b23")
            draw = ImageDraw.Draw(im)
            font = ImageFont.truetype(str(Path(os.environ["WINDIR"])/"Fonts/consola.ttf"), size)
            for i, line in enumerate(lines):
                draw.text((170, 200+64*i), line, font=font, fill="#edf0fa")
            im.save(path)
            yield path.stem, [path], f"Transcribí {task} de arriba abajo como array JSON de tres cadenas. Respetá mayúsculas y espacios. Solo JSON.", expected


def jobs(folder):
    for suffix, hint in [("ayuda", HELP), ("sola", "")]:
        for name, field in [("ambigua", "placa sin marca"), ("literal", LITERAL)]:
            yield name+"-"+suffix, cases.IMAGES, cases.QUESTION.replace("placa sin marca", field)+hint, cases.EXPECTED
    for source, files, prefix in [("imagen", cases.IMAGES[:1], ""),
                                  ("texto", [], "Segunda línea visible: RTX 5080 · Contexto de 128K. ")]:
        for name, field in [("ambigua", "placa sin marca"), ("literal", LITERAL)]:
            yield source+"-"+name, files, prefix+"Devolvé solo un array JSON con una cadena: "+field+".", ["RTX 5080"]
    yield "constantes", cases.CODE_IMAGES, cases.CODE_QUESTION, cases.CODE_EXPECTED
    yield from fixtures(folder)


def ask(base, key, model, files, prompt):
    parts = [dict(type="image_url", image_url=dict(url="data:image/png;base64,"+
             base64.b64encode(f.read_bytes()).decode())) for f in files]
    parts.append(dict(type="text", text=prompt))
    body = dict(model=bench.ALIASES[model], temperature=0, stream=True, max_tokens=6144,
                reasoning_effort="high", reasoning_budget_tokens=4096 if model=="qwen" else 0,
                stream_options={"include_usage": True}, messages=[dict(role="user", content=parts if files else prompt)])
    start = time.monotonic()
    answer, finish, usage = "", None, {}
    with bench.call(base, key, "/v1/chat/completions", body) as stream:
        for line in stream:
            if not line.startswith(b"data:"):
                continue
            if line[5:].strip() == b"[DONE]":
                break
            chunk = json.loads(line[5:])
            if "error" in chunk:
                raise RuntimeError(chunk["error"])
            usage = chunk.get("usage") or usage
            for choice in chunk.get("choices", []):
                answer += (choice.get("delta") or {}).get("content") or ""
                finish = choice.get("finish_reason") or finish
    return dict(answer=answer, finish=finish, seconds=round(time.monotonic()-start, 3), usage=usage)


def run(args):
    work = args.root.resolve()/f"{args.model}-{args.k}-{args.mode}"
    work.mkdir(parents=True)
    if args.pack:
        name, sha = bench.PACKS["glimmer"]
        bench.PACKS["glimmer"] = (args.pack.resolve()/Path(name).name, sha)
    opts = SimpleNamespace(model=args.model, data=args.data.resolve(), context=args.k*1024, wait=60,
                           work=work, serie_basalt=args.model=="qwen", checkpoint_mib=None,
                           paired_high=True, xhigh=False, image_cells=1344 if args.mode=="detalle" else None)
    def suite(base, key, model):
        cases_list = list(jobs(work))
        if args.mode=="preparado":
            with bench.call(base, key, "/vision/prepare", {}) as response:
                assert json.load(response)["status"]=="ok"
            time.sleep(2)
        with (work/"answers.jsonl").open("x", encoding="utf8") as out:
            for name, files, prompt, expected in cases_list:
                r = ask(base, key, model, files, prompt)
                try:
                    actual = json.loads(r["answer"])
                except ValueError:
                    actual = None
                ok = actual == expected and r["finish"]=="stop"
                r.update(case=name, expected=expected, ok=ok, prompt=prompt, sizes=[Image.open(f).size for f in files])
                print(json.dumps(r, ensure_ascii=False), file=out, flush=True)
                print(name, ok, r["seconds"], flush=True)
    bench.run(opts, suite)


if __name__=="__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("model", choices=["glimmer", "qwen"])
    parser.add_argument("k", type=int, choices=[96, 128])
    parser.add_argument("mode", choices=["normal", "preparado", "detalle"])
    parser.add_argument("--data", required=True, type=Path)
    parser.add_argument("--pack", type=Path)
    args = parser.parse_args()
    if args.model=="qwen" and args.mode!="normal":
        parser.error("Qwen4 usa visión dinámica")
    run(args)
