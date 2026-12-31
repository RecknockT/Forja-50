"""Comparación local de detalle, lectura por regiones y margen de memoria."""
import argparse
import ctypes as ct
import json
import os
import sys
import threading
import time
from pathlib import Path
from types import SimpleNamespace

from PIL import Image, ImageDraw, ImageFont

sys.path.insert(0, str(Path(__file__).resolve().parent))
import diagnostico_vision as lab

HELP = "\n\n[Forja · Lectura visual] Transcribí literalmente los identificadores con sus letras, cifras, espacios y signos. Si se pide omitir la marca, quitá solo el fabricante y conservá los prefijos de serie y los sufijos del modelo. Respetá el formato solicitado."
TILES = "\nLas cuatro imágenes adicionales amplían la primera por regiones, de izquierda a derecha y de arriba abajo. Evitá duplicar datos del solapamiento."


def jobs(folder):
    c = lab.cases
    for name, field in [("marca", "placa sin marca"), ("literal", lab.LITERAL)]:
        yield name, c.IMAGES, c.QUESTION.replace("placa sin marca", field)+HELP, c.EXPECTED
    yield "constantes", c.CODE_IMAGES, c.CODE_QUESTION+HELP, c.CODE_EXPECTED
    for name, files, prompt, expected in lab.fixtures(folder):
        yield name, files, prompt+HELP, expected
    font = ImageFont.truetype(str(Path(os.environ["WINDIR"])/"Fonts/consola.ttf"), 18)
    expected = ["QT-83B", "RX_7A1", "V2.4-p9", "CB-04Z"]
    prompt = "Leé los cuatro códigos después del signo igual en orden de lectura. Solo array JSON de cuatro cadenas."
    for w, h in [(1344,896), (3840,2160)]:
        im = Image.new("RGB", (w,h), "#202328")
        draw = ImageDraw.Draw(im)
        for i, value in enumerate(expected):
            x, y = w//8 + i%2*(w//2), h//8 + i//2*(h//2)
            draw.text((x,y), f"item{i+1} = {value}", font=font, fill="#ffffff")
        path = folder/f"{w}.png"
        im.save(path)
        yield str(w), [path], prompt+HELP, expected
    files = [path]
    for i in range(4):
        tile = folder/f"zona{i}.png"
        x, y = i%2*(w//2), i//2*(h//2)
        im.crop((max(0,x-32), max(0,y-32), min(w,x+w//2+32), min(h,y+h//2+32))).save(tile)
        files.append(tile)
    yield "regiones", files, prompt+HELP+TILES, expected
    yield "reuso", c.IMAGES, c.QUESTION.replace("placa sin marca", lab.LITERAL)+HELP, c.EXPECTED


def controls(folder):
    # Dos rutas en la misma sesión, seguidas de un hit y una solicitud de texto.
    flat = folder/"azul.png"
    Image.new("RGB",(1920,1080),"#0000ff").save(flat)
    color = "Devolvé el color dominante como array JSON de una cadena en minúsculas en español."+HELP
    yield "suave",[flat],color,["azul"]
    yield next(row for row in lab.fixtures(folder) if row[0]=="codigo-14")
    yield "cache",[flat],color,["azul"]
    yield "texto",[],"Devolvé solo el resultado de 137 + 89 como entero JSON.",226


class Meter:
    def __init__(self):
        self.lib = ct.WinDLL("nvml.dll")
        self.dev = ct.c_void_p()
        if self.lib.nvmlInit_v2() or self.lib.nvmlDeviceGetHandleByIndex_v2(0,ct.byref(self.dev)):
            raise RuntimeError("NVML")
        self.stage = "inicio"
        self.rows = []
        self.stop = threading.Event()

    def loop(self):
        info = (ct.c_ulonglong*3)()
        while not self.stop.is_set():
            stage = self.stage
            code = self.lib.nvmlDeviceGetMemoryInfo(self.dev,ct.byref(info))
            self.rows.append((time.perf_counter(),stage,info[1] if not code else -1))
            self.stop.wait(.005)

    def run(self, work, opts, suite):
        thread = threading.Thread(target=self.loop)
        opts.on_start = lambda p: thread.start()
        try:
            lab.bench.run(opts,suite)
        finally:
            self.stop.set()
            if thread.ident is not None:
                thread.join()
            self.lib.nvmlShutdown()
            with (work/"vram.csv").open("w") as f:
                print("tiempo,etapa,libre_bytes",file=f)
                for row in self.rows:
                    print(*row,sep=",",file=f)
        if not self.rows or min(v for _,_,v in self.rows)<0:
            raise RuntimeError("Falló el muestreo de VRAM")


def run(args):
    model = "qwen" if args.mode=="qwen" else "glimmer"
    work = args.root.resolve()/f"{args.mode}-{args.k}"
    work.mkdir(parents=True)
    if args.pack:
        name, sha = lab.bench.PACKS["glimmer"]
        lab.bench.PACKS["glimmer"] = (args.pack.resolve()/Path(name).name, sha)
    opts = SimpleNamespace(model=model, data=args.data.resolve(), context=args.k*1024, wait=60,
                           work=work, serie_basalt=model=="qwen", checkpoint_mib=None,
                           paired_high=True, xhigh=False, image_cells=1536 if args.mode=="fijo" else None,
                           muse_lab=args.binary)
    meter = Meter()

    def suite(base, key, model):
        plan = list(controls(work) if args.mode=="control" else jobs(work))
        meter.stage = "preparacion"
        if model=="glimmer":
            with lab.bench.call(base,key,"/vision/prepare",{}) as response:
                if json.load(response)["status"]!="ok":
                    raise RuntimeError("Preparación rechazada")
            time.sleep(2)
        with (work/"answers.jsonl").open("x", encoding="utf8") as out:
            for name, files, prompt, expected in plan:
                meter.stage = name
                r = lab.ask(base,key,model,files,prompt)
                r.update(case=name, expected=expected, prompt=prompt)
                print(json.dumps(r,ensure_ascii=False),file=out,flush=True)
                print(name, lab.bench.score(r["answer"],expected),r["seconds"],flush=True)
        meter.stage = "cierre"
    meter.run(work,opts,suite)


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    parser.add_argument("mode", choices=["qwen","fijo","auto","control"])
    parser.add_argument("k", type=int, choices=[96,128])
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--pack", type=Path)
    parser.add_argument("--binary", type=Path)
    run(parser.parse_args())
