"""Prueba local de dos perfiles de Forja. No descarga ni ejecuta respuestas."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import secrets
import socket
import statistics
import subprocess
import tempfile
import time
import urllib.error
import urllib.request

import psutil

ROOT = Path(__file__).resolve().parents[1] / "artifacts"
PACKS = {
    "glimmer": ("Muse-Glimmer-1.5-30B.muse", "e0b81b8b2c1afbb273586f0991643aee34af4b06611a611734d6c5dd0f441c77"),
    "qwen": ("Qwen4-35B-A3B-NVFP4.basalt", "09bc931b1a7b8e2544fcc2b9d8c567f72e778fd4b4cbad0d7c21f7a74e3d07c0"),
}
ALIASES = {"glimmer": "muse-glimmer-1.5-30b", "qwen": "qwen4-planner"}
# Las respuestas se interpretan como datos. Nunca se evalúa código generado.
CASES = {
    "python": ("""¿Qué imprime Python 3?
a = [[0]] * 3
b = a[:]
a[1] += [2]
b[2] = [7]
a[0][0] = 4
print([a,b])""", [[[4, 2]] * 3, [[4, 2], [4, 2], [7]]]),
    "sql": ("""En SQL, A(id) contiene 1,2,3,4. B(aid,v) contiene (1,7),(1,NULL),(2,0),(4,2),(4,2).
Devolvé las filas como arrays en orden.
SELECT A.id, COUNT(*), COUNT(B.v), COALESCE(SUM(B.v),0)
FROM A LEFT JOIN B ON A.id=B.aid AND B.v>0 GROUP BY A.id ORDER BY A.id""",
            [[1, 1, 1, 7], [2, 1, 0, 0], [3, 1, 0, 0], [4, 2, 2, 4]]),
    "inventario": ("""Pedido A: 15 unidades a 230 pesos. Pedido B: 7 unidades a 410 pesos.
Se devuelven 3 unidades de A. Aplicá 10% de descuento a la mercadería restante,
sumá 350 de envío sin descuento. Devolvé {"unidades":entero,"pesos":entero}.""",
                   {"unidades": 19, "pesos": 5417}),
    "agenda": ("""Una máquina procesa tareas sin interrupciones. A dura 3 min, B 4, C 2, D 5, E 1.
Hay dos máquinas iguales. C y D requieren A, E requiere B y C. Todo empieza en minuto 0 o después.
Devolvé únicamente el mínimo número de minutos para terminar todas.""", 8),
    "ruta": ("""Grafo dirigido con aristas y costos AB=5, AC=2, CB=1, BD=2, CD=6, DE=4, BE=9, CE=10.
Podés reducir a cero el costo de exactamente una arista de la ruta.
Devolvé el mínimo costo de A a E como entero.""", 2),
    "fechas": ("""El viernes 27 de febrero de 2026 a las 23:40 UTC-3 arranca una tarea.
Dura 50 horas y 35 minutos. Devolvé {"fecha":"AAAA-MM-DD","hora":"HH:MM"} en UTC+1 sin cambios de horario.""",
               {"fecha": "2026-03-02", "hora": "06:15"}),
    "extraccion": ("""Extraé solo tickets abiertos, sin duplicados y en orden numérico descendente.
El último evento manda. Registro: #12 abre, #9 abre, #12 cierra, #17 abre, #9 cierra, #12 abre,
#23 abre, #17 cierra, #2 abre, #2 abre. Devolvé un array de enteros.""", [23, 12, 2]),
    "intervalos": ("""Cada intervalo [inicio,fin) excluye el final. Para [1,5),[2,4),[4,8),[5,9),[6,8),[8,10)
devolvé {"pico":máxima cantidad simultánea,"duracion":tiempo total en el pico}.""",
                   {"pico": 3, "duracion": 2}),
    "csharp": ("""En C# con LINQ, ¿qué enteros contiene r al final?
var xs = new List<int>{1,2,3,4};
int k=2;
var q=xs.Where(x=>x%k==0).Select(x=>x+k);
var p=q.ToList();
xs.Add(6); k=3;
var r=p.Concat(q).ToArray();
Devolvé el array.""", [4, 6, 6, 9]),
    "log": ("Aplicá los cambios en orden. Devolvé los saldos finales de las cuentas 7, 81 y 139 como array. "
            "Todas empiezan en cero.\n" + "\n".join(
                f"Cuenta {i*53%149}: {i%23-11:+d}" for i in range(900)),
            [sum(i % 23 - 11 for i in range(900) if i*53 % 149 == n) for n in (7, 81, 139)]),
}


HARD = {
    "microtareas": ("""En un navegador moderno, ¿qué array imprime el temporizador?
const r=[]; let n=1;
async function f(i){
  r.push(i+n); await 0;
  r.push(i+(++n)); await Promise.resolve();
  r.push(i*n);
}
f(2);
Promise.resolve().then(()=>{r.push(n++); queueMicrotask(()=>r.push(++n))})
 .then(()=>r.push(n*10));
f(5);
queueMicrotask(()=>{n*=2; r.push(n)});
setTimeout(()=>console.log(JSON.stringify(r)),0);""",
                     [3,6,4,2,9,8,16,9,90,45]),
    "ventanas": ("""Devolvé el resultado de SQLite como array de filas, cada fila un array.
WITH t(i,k,v) AS (VALUES (1,'a',4),(2,'b',2),(3,'a',4),(4,'a',1),
(5,'b',5),(6,'a',7),(7,'b',2),(8,'b',3),(9,'a',4)),
w AS (SELECT i,k,v,DENSE_RANK() OVER(PARTITION BY k ORDER BY v DESC) d,
SUM(v) OVER(PARTITION BY k ORDER BY i ROWS BETWEEN 1 PRECEDING AND 1 FOLLOWING) s,
LAG(v,1,0) OVER(PARTITION BY k ORDER BY i) p FROM t)
SELECT i,d,s,s-p FROM w WHERE d<=2 AND s>7 ORDER BY s-p DESC,i""",
                 [[6,1,12,11],[1,2,8,8],[5,1,9,7],[3,2,9,5],[9,2,11,4]]),
    "bytecode": ("""Generá un programa mínimo para una máquina de dos registros enteros (x,y).
Parte de (1,2) y debe llegar exactamente a (37,23). Cada instrucción cuesta 1.
A reemplaza x por x+y, B reemplaza y por x+y, C intercambia x e y, D duplica x.
El otro registro se conserva en A, B y D. Devolvé como cadena JSON solo las letras del
programa más corto. Si hay empate, elegí el primero en orden lexicográfico A<B<C<D.""", "AAABDBA"),
    "seleccion": ("""Elegí exactamente cuatro proyectos distintos, costo total máximo 22.
Cada par es costo/beneficio. A 6/14, B 4/9, C 7/17, D 3/10, E 8/16,
F 5/13, G 6/18, H 4/12, I 5/8, J 9/22. A y C son incompatibles.
G exige B, D exige I y hay que elegir E o H o ambos. Devolvé TODAS las selecciones
de máximo beneficio como array de cadenas ordenadas alfabéticamente, con las letras
de cada cadena en orden alfabético y sin separadores.""", ["BCGH","BFHJ"]),
    "turnos": ("""Ordená A,B,C,D,E,F,G, una vez cada uno, en posiciones de 1 a 7.
A va antes de D y D antes de F. Entre C y F hay exactamente una persona.
B va después de E y de G. G va después de C. A y E no pueden ser consecutivos.
E ocupa posición impar. Devolvé todas las ordenaciones posibles como array de cadenas
de siete letras ordenado lexicográficamente.""", ["ACDFEGB","ADECGFB"]),
    "conteo": ("""¿Cuántas cadenas binarias de longitud 12 tienen exactamente cinco unos,
no contienen 111, tienen primer y último bit distintos, y al leerse en base 2 con el bit
más significativo a la izquierda dan resto 3 al dividir por 7? Se admiten ceros iniciales.
Devolvé un entero.""", 42),
}


def score(answer, expected):
    try:
        actual = json.loads(answer)
    except ValueError:
        return False
    return json.dumps(actual, sort_keys=True) == json.dumps(expected, sort_keys=True)


def call(base, key, route, body=None, timeout=180):
    req = urllib.request.Request(base + route, None if body is None else json.dumps(body).encode(),
                                 {"Authorization": "Bearer " + key, "Content-Type": "application/json"})
    return urllib.request.build_opener(urllib.request.ProxyHandler({})).open(req, timeout=timeout)


def measure(base, key, model, prompt, xhigh=False, *, output_limit=None, timeout=180, budget=None, effort=None):
    body = dict(model=ALIASES[model], temperature=0, stream=True, max_tokens=output_limit or (16384 if xhigh else 4096),
                stream_options={"include_usage": True},
                messages=[dict(role="user", content=prompt + "\nRespondé solo con el valor JSON pedido, sin Markdown ni explicación.")])
    if xhigh or effort:
        body.update(reasoning_effort=effort or "xhigh", reasoning_budget_tokens=0)
    if budget is not None:
        body["reasoning_budget_tokens"] = budget
    start = time.perf_counter()
    first = visible = finish = usage = None
    answer = ""
    with call(base, key, "/v1/chat/completions", body, timeout=timeout) as response:
        for line in response:
            if not line.startswith(b"data:"):
                continue
            data = line[5:].strip()
            if data == b"[DONE]":
                break
            chunk = json.loads(data)
            if "error" in chunk:
                raise RuntimeError(chunk["error"])
            usage = chunk.get("usage") or usage
            for item in chunk.get("choices", []):
                finish = item.get("finish_reason") or finish
                delta = item.get("delta") or {}
                if delta.get("content"):
                    visible = visible or time.perf_counter()
                    answer += delta["content"]
                if visible or delta.get("reasoning_content") or delta.get("reasoning"):
                    first = first or time.perf_counter()
    end = time.perf_counter()
    if not usage or not finish or not first:
        raise RuntimeError(f"Flujo incompleto: {usage}, {finish}")
    count = usage["completion_tokens"]
    return dict(answer=answer, finish=finish, tokens=count, prompt=usage["prompt_tokens"],
                first_s=round(first-start, 4), visible_s=round(visible-start, 4) if visible else None,
                seconds=round(end-start, 4), tps=round((count-1)/(end-first), 2) if count > 1 else None)


def gpu_free():
    rows = subprocess.check_output(["nvidia-smi", "--query-gpu=name,memory.free",
                                    "--format=csv,noheader,nounits"], text=True).strip().splitlines()
    name, free = rows[0].split(", ")
    if len(rows) != 1 or name not in ("NVIDIA GeForce RTX 5080", "NVIDIA GeForce RTX 5070 Ti"):
        raise RuntimeError("Se requiere una única RTX 5080 o 5070 Ti de escritorio.")
    return int(free)


def basalt_launcher(runtime, lab=None, *, measure_images=False):
    installed = runtime / "basalt-0.10.0/basalt-v0.10.0-windows-x64"
    if lab is None:
        return installed, [installed / "python.exe", "-B", "-m", "serve.server"], {}
    lab = lab.resolve()
    if not lab.is_relative_to(ROOT.resolve()) or not (lab / "serve/server.py").is_file():
        raise ValueError("Se requiere un árbol de Basalt de laboratorio en artifacts")
    # El Python embebido ignora PYTHONPATH. Cargar el servidor que acompaña al binario.
    boot = "import os,runpy,sys; sys.path.insert(0,os.getcwd())\n"
    if measure_images:
        # Solo en el servidor temporal. Registrar la huella de los vectores que recibe Qwen4.
        boot += """from serve.engine.vision import EngineVision
import hashlib
remember = EngineVision._remember
def observe(self, *args, **kwargs):
    result = remember(self, *args, **kwargs)
    print('visual_embedding_sha256=' + hashlib.sha256(result[0]).hexdigest(), flush=True)
    return result
EngineVision._remember = observe
"""
    boot += "runpy.run_module('serve.server',run_name='__main__',alter_sys=True)"
    return lab, [installed / "python.exe", "-B", "-c", boot], {"adapt-swaps": 24}


def muse_binary(lab=None):
    if lab is None:
        return ROOT / "muse-optimized/muse.exe"
    binary = (lab / "muse.exe").resolve()
    if not binary.is_relative_to(ROOT.resolve()) or not binary.is_file():
        raise ValueError("Se requiere muse.exe de laboratorio dentro de artifacts")
    return binary


def run(args, suite=None):
    model = args.model
    context = getattr(args, "context", 98304)
    work = getattr(args, "work", None) or ROOT / ("muse-proyectos" if suite else "muse-xhigh" if args.xhigh else "muse-comparacion")
    cases = CASES | HARD if args.xhigh else CASES
    work.mkdir(exist_ok=True)
    runtime = args.data / "runtime"
    name, sha = PACKS[model]
    pack = (ROOT if model == "glimmer" else args.data / "models") / name
    with pack.open("rb") as f:
        if hashlib.file_digest(f, "sha256").hexdigest() != sha:
            raise ValueError("SHA-256 del modelo incorrecto")
    deadline = time.monotonic() + args.wait
    while True:
        free = gpu_free()
        ram = psutil.virtual_memory().available // 1024**2
        if free >= (14600 if model == "glimmer" else 13600 if context >= 131072 else 13500) and ram >= 19 * 1024:
            break
        if time.monotonic() >= deadline:
            raise RuntimeError(f"Memoria insuficiente: VRAM {free} MiB, RAM {ram} MiB")
        print("Esperando memoria libre (MiB)", free, ram, flush=True)
        time.sleep(5)
    key = secrets.token_hex(32)
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = str(sock.getsockname()[1])
    base = "http://127.0.0.1:" + port
    env = os.environ.copy()
    env["PATH"] = str(runtime / "llama-inkling-cuda") + os.pathsep + env["PATH"]
    opts = ["--host", "127.0.0.1", "--port", port]
    with tempfile.TemporaryDirectory(dir=work) as tmp, (work / (model+".log")).open("wb") as log:
        if model == "qwen":
            lab = getattr(args, "basalt_lab", None)
            cwd, launcher, extra = basalt_launcher(runtime, lab, measure_images=bool(getattr(args, "vision_diferida", None)))
            if getattr(args, "serie_basalt", False):
                extra.pop("adapt-swaps", None)
                env["USERPROFILE"] = str(work)
                if getattr(args, "expertos_gib", None):
                    extra["resident-budget-gib"] = args.expertos_gib
                if args.checkpoint_mib:
                    extra["checkpoint-pool-mib"] = args.checkpoint_mib
                if getattr(args, "cache_conversaciones_mib", None) is not None:
                    extra["conversation-cache-mib"] = args.cache_conversaciones_mib
                if getattr(args, "cache_min_tokens", None):
                    extra["conversation-cache-min-tokens"] = args.cache_min_tokens
            if (lab or getattr(args, "serie_basalt", False)) and getattr(args, "prefill", None):
                extra["prefill"] = args.prefill
            engine = cwd / "bin/basalt.exe"
            if lab:
                env["USERPROFILE"] = str(work)
            with engine.open("rb") as f:
                engine_sha = hashlib.file_digest(f, "sha256").hexdigest()
            vision_mode = "off" if getattr(args, "sin_codificador", False) else "dynamic"
            metadata = {"vision": "off"} if vision_mode == "off" else {}
            (work / "engine.json").write_text(json.dumps(dict(sha=engine_sha, pack=sha, context=context,
                                                             overrides=extra, **metadata), indent=2))
            config = Path(tmp) / "config.json"
            config.write_text(json.dumps({
                "version": 2,
                "engine": {"resident-budget-gib": 8, "vram-reserve-mib": 1050, "ple-io": "direct",
                           "drafter": "dflash2", "spec": 8, **extra},
                "models": [{"model": str(pack), "alias": ALIASES[model], "gpu": "0",
                            "max-context": context, "kv": "int8", "reasoning-budget-tokens": 0 if args.xhigh else 4096 if getattr(args, "paired_high", False) else 2048,
                            "vision": vision_mode}]}), encoding="utf-8")
            command = [*launcher, "--engine-bin",
                       engine, "--health-loading", "503", "--config", config,
                       "--api-key", key, *opts]
        else:
            binary = muse_binary(getattr(args, "muse_lab", None))
            cwd = binary.parent
            env["FORJA_MUSE_KEY"] = key
            command = [binary, pack, "--serve", "--ctx", str(context), "--spec", "15", *opts]
            if getattr(args, "image_cells", None):
                command.extend(["--image-max-tokens", str(args.image_cells)])
            if getattr(args, "paired_high", False):
                command.extend(["--reasoning-effort", "high"])
            if getattr(args, "prompt_chunk", None):
                command.extend(["--prompt-chunk", str(args.prompt_chunk)])
        start = time.perf_counter()
        p = psutil.Popen(command, cwd=cwd, env=env, stdout=log, stderr=subprocess.STDOUT,
                         creationflags=subprocess.CREATE_NO_WINDOW)
        try:
            if getattr(args, "on_start", None):
                args.on_start(p)
            while time.perf_counter() - start < 300:
                if p.poll() is not None:
                    raise RuntimeError(f"Motor finalizado ({p.returncode}). Ver {log.name}")
                try:
                    with call(base, key, "/health", timeout=3) as response:
                        health = json.load(response)
                except (OSError, urllib.error.URLError):
                    time.sleep(.5)
                    continue
                if model == "qwen" and health.get("loaded") is False:
                    with call(base, key, "/load", {}) as response:
                        response.read()
                    continue
                break
            else:
                raise TimeoutError("El motor no respondió")
            ready_free = gpu_free()
            if getattr(args, "serie_basalt", False):
                (work/"ready.json").write_text(json.dumps(dict(seconds=time.perf_counter()-start, free=ready_free)))
            print("Listo", model, round(time.perf_counter()-start, 2), "s. MiB libres", ready_free, flush=True)
            if model == "glimmer" and ready_free < 512:
                raise RuntimeError("Menos de 512 MiB libres tras cargar Muse. Ensayo cancelado por falta de margen.")
            if model == "glimmer":
                for url, payload in [("/health", None), ("/v1/chat/completions", {})]:
                    try:
                        with call(base, "invalid", url, payload):
                            raise RuntimeError("Autenticación omitida")
                    except urllib.error.HTTPError as e:
                        if e.code != 401:
                            raise
            warmup = {}
            if getattr(args, "paired_high", False):
                warmup = dict(effort="high", budget=4096 if model == "qwen" else None)
            measure(base, key, model, "Respondé con el entero 42.", args.xhigh, **warmup)
            if suite:
                return suite(base, key, model)
            results = []
            with (work / (model + ".jsonl")).open("w", encoding="utf-8") as out:
                for i in range(args.runs):
                    for case, (prompt, expected) in cases.items():
                        r = measure(base, key, model, prompt, args.xhigh)
                        r.update(case=case, run=i+1, ok=r["finish"] == "stop" and score(r["answer"], expected))
                        results.append(r)
                        print(json.dumps(r, ensure_ascii=False), file=out, flush=True)
                        print(case, r["ok"], r["seconds"], r["tokens"], r["tps"], flush=True)
            print(sum(r["ok"] for r in results), "/", len(results),
                  "Mediana (s)", statistics.median(r["seconds"] for r in results))
        finally:
            if p.poll() is None:
                children = p.children(recursive=True)
                p.kill()
                for child in children:
                    try:
                        child.kill()
                    except psutil.NoSuchProcess:
                        pass
                p.wait(15)
                psutil.wait_procs(children, timeout=15)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("model", choices=PACKS)
    parser.add_argument("--xhigh", action="store_true", help="16 casos, razonamiento máximo y 16.384 tokens de salida")
    parser.add_argument("--data", type=Path, required=True)
    parser.add_argument("--runs", type=int, default=3, choices=range(1, 11))
    parser.add_argument("--wait", type=int, default=0, help="Segundos para esperar memoria libre")
    run(parser.parse_args())
