"""Prueba de ambos motores y del agente instalado sobre copias independientes."""
import argparse
import importlib.util
import json
from pathlib import Path
import threading
import time
import urllib.error

def module(name):
    spec = importlib.util.spec_from_file_location(name, Path(__file__).with_name(name+".py"))
    mod = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(mod)
    return mod

lab = module("muse_proyectos")
bench = lab.bench

def suite(base, key, model):
    out = args.work/model
    out.mkdir()
    samples = []
    stop = threading.Event()
    def monitor():
        while not stop.is_set():
            samples.append(bench.gpu_free())
            stop.wait(.8)
    worker = threading.Thread(target=monitor)
    worker.start()
    try:
        if args.only_basalt:
            return module("muse_opencode").sessions(args,lab,base,key,out)
        if model == "glimmer":
            with bench.call(base,key,"/v1/models") as response:
                assert "image" in json.load(response)["data"][0]["architecture"]["input_modalities"]
            for url in ["file:///test.png","https://example.invalid/image","data:image/png;base64,%%%%",
                        "data:image/png;base64,QUJDREVGR0hJSktM"]:
                try:
                    lab.ask(base,key,model,[dict(role="user",content=[dict(type="image_url",image_url=dict(url=url))])],[])
                except urllib.error.HTTPError as exc:
                    assert exc.code == 400
                else:
                    raise ValueError("Imagen inválida aceptada")
        for i in range(3):
            result = dict(tokens=0,turns=0,calls=[])
            start = time.monotonic()
            try:
                lab.episode(base,key,model,"vision",out,result)
            except urllib.error.HTTPError as exc:
                result.update(error=exc.read(300).decode(),ok=False)
            result.update(seconds=round(time.monotonic()-start,3))
            (out/f"vision{i}.json").write_text(json.dumps(result,ensure_ascii=False),encoding="utf8")
            print("vision",i,result["seconds"],result["ok"],result.get("error",""),flush=True)
        if args.kv_probe:
            probes=[]
            for limit, padding in [(64,0),(90000,0)]+([(256,91000)] if args.long_context else [])+[(64,0)]:
                prompt="Respondé solo con el número 42."
                if padding:
                    prompt="El identificador inicial es 735291. Ignorá el relleno."+" x"*padding+" Devolvé solo el identificador inicial."
                body=dict(model=bench.ALIASES[model],temperature=0,reasoning_effort="none",
                          messages=[dict(role="user",content=prompt)],
                          max_tokens=limit,stream=False)
                before=bench.gpu_free()
                first_sample=len(samples)
                start=time.monotonic()
                with bench.call(base,key,"/v1/chat/completions",body,timeout=360) as response:
                    reply=json.load(response)
                answer=reply["choices"][0]["message"].get("content") or ""
                count=reply["usage"]["prompt_tokens"]
                result=dict(limit=limit,input=count,seconds=round(time.monotonic()-start,3),
                            free_before=before,free_min=min(samples[first_sample:],default=None),
                            free_after=bench.gpu_free(),answer=answer.strip()[:64],
                            ok=answer.strip()==("735291" if padding else "42") and (not padding or count>=91000))
                print("KV",result,flush=True)
                probes.append(result)
                (out/"kv.json").write_text(json.dumps(probes),encoding="utf8")
            if not all(p["ok"] for p in probes):
                print("Revisar prueba de contexto",flush=True)
        if not args.vision_only:
            module("muse_opencode").sessions(args,lab,base,key,out)
    finally:
        stop.set()
        worker.join()
        (out/"vram.json").write_text(json.dumps(samples))
        print("VRAM libre inicial y mínima",samples[0],min(samples),flush=True)

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("model",choices=["glimmer","qwen"])
    parser.add_argument("--data",type=Path,required=True)
    parser.add_argument("--work",type=Path,default=bench.ROOT/"muse-sesiones")
    parser.add_argument("--only-basalt",action="store_true",help="Repetir solo la consulta en el repositorio grande")
    parser.add_argument("--kv-probe",action="store_true")
    parser.add_argument("--long-context",action="store_true",help="Incluye una entrada sintética de unos 91K tokens")
    parser.add_argument("--vision-only",action="store_true")
    args = parser.parse_args()
    args.kv_probe = args.kv_probe or args.long_context
    args.work = args.work.resolve()
    args.xhigh, args.wait = True, 600
    if (args.work/args.model).exists():
        raise FileExistsError("Elegí otra carpeta con --work")
    bench.run(args,suite)
