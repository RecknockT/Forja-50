"""Ensayos locales de Forja. Solo se aplican ediciones en copias desechables."""
import argparse
import base64
import difflib
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import time
import urllib.error
import zipfile

spec = importlib.util.spec_from_file_location("bench", Path(__file__).with_name("comparar_muse.py"))
bench = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bench)
ROOT = bench.ROOT
WORK = ROOT / "muse-proyectos"
IMAGES = [ROOT / f for f in ("load-preview/carga.png", "profile-preview/menu.png", "profile-preview/perfil.png")]
QUESTION = """Analizá estas tres capturas de la interfaz en orden. Respondé solo con un array JSON de tres arrays, sin Markdown ni explicación. Respetá mayúsculas y acentos.
1. [número de paso, total de pasos, modelo de IA, placa sin marca, contexto con sufijo K, porcentaje entero, texto del botón].
2. [inicial del avatar, opción con engranaje, segunda opción, última opción].
3. [inicial del avatar, array de extensiones de imagen en orden sin puntos, límite en MB como entero, texto del botón a la derecha, texto del botón a su izquierda].
No transcribas nombres completos."""
EXPECTED = [[2, 3, "Qwen4", "RTX 5080", "128K", 63, "Cancelar"],
            ["Á", "Configuración", "Preferencias del chat", "Ayuda"],
            ["M", ["JPG", "PNG", "BMP"], 20, "Guardar cambios", "Cancelar"]]


def vision_cli(args):
    name, sha = bench.PACKS["glimmer"]
    pack = ROOT / name
    with pack.open("rb") as f:
        if hashlib.file_digest(f, "sha256").hexdigest() != sha:
            raise ValueError("SHA incorrecto")
    if bench.gpu_free() < 14100:
        raise RuntimeError("GPU ocupada")
    prompt = WORK / "vision.txt"
    prompt.write_text("<|start|>system<|message|>Reasoning strength: 512.\n"
                      'Use "self" for reasoning and "user" for the final answer.<|eot|>'
                      "<|start|>user<|message|>" + "<|patch|>\n" * len(IMAGES) +
                      QUESTION + "<|eot|><|start|>assistant", encoding="utf-8")
    env = os.environ.copy()
    env["PATH"] = str(args.data / "runtime/llama-inkling-cuda") + os.pathsep + env["PATH"]
    cmd = [ROOT / "muse-optimized/muse.exe", pack, "--ctx", "98304", "--spec", "15",
           "--temp", "0", "--max-tokens", "16384", "--prompt-file", prompt]
    for image in IMAGES:
        cmd.extend(["--image", image])
    with (WORK / "vision-cli.log").open("wb") as log:
        proc = subprocess.run(cmd, env=env, stdout=subprocess.PIPE, stderr=log,
                              timeout=600, creationflags=subprocess.CREATE_NO_WINDOW)
    proc.check_returncode()
    text = proc.stdout.decode("utf-8", "replace")
    marker = "<|start|>assistant to=user<|message|>"
    if marker not in text and not text.startswith(" to=user<|message|>"):
        raise ValueError("Sin respuesta final de visión")
    answer = text.split(marker)[-1].removeprefix(" to=user<|message|>").split("<|eot|>")[0].strip()
    (WORK / "vision-cli.json").write_text(json.dumps(answer, ensure_ascii=False), encoding="utf-8")
    print("Visión CLI", bench.score(answer, EXPECTED))

CHAT = "src/MiIALocal.Desktop/Workspace/Chat.js"
CORE = "src/MiIALocal.Core/"
EDITS = {
    "historial": (CHAT, """En Chat.js modificá solamente versionKeys. Aceptá hashes hexadecimales
de 64 caracteres tanto en minúsculas como en mayúsculas. Normalizá a mayúsculas y eliminá duplicados
conservando el orden de primera aparición. Mantené el filtro estricto de strings y longitud sin recortar,
la selección de sesión y el soporte legacy. No alteres la entrada."""),
    "velocidad": (CHAT, """En Chat.js modificá solo generationRate. Para que la tasa no cuente el
primer token, usá (output + reasoning - 1) / segundos. Si hay menos de dos tokens totales devolvé null.
Aceptá output=0 si hay al menos dos tokens de razonamiento. Ambos contadores deben ser enteros
seguros no negativos, reasoning ausente sigue valiendo 0. Si streamed existe pero no es finito o no
supera firstToken, intentá con completed. Conservá etiqueta, descripción con conteos originales y formato."""),
    "formatos": (CORE+"VisualAnimation.cs", """En VisualAnimation.cs cambiá solo Dimensions. Agregá
formatos 3 (4:3) y 4 (3:4). Buscá la mayor escala entera de la proporción exacta con ambos lados
múltiplos del step, sin superar limit ni budget de ForReference según perfil. Conservá todos los demás
resultados y prioridad de ltx sobre highDetail. No cambies ForReference."""),
    "marcador": (CORE+"Scoreboard.cs", """En Scoreboard.cs agregá a Classify y Summary comparaciones
inclusivas para 'al menos N de daño' y 'como máximo N de daño', también sin tilde, en mayúsculas,
con damage y con de opcional antes de daño. Conservá el soporte actual de miles. Agregá Mode.DamageAtLeast
y Mode.DamageAtMost con el límite original, incluidos 0 e int.MaxValue, y hacé que DamageOnly los reconozca.
Mantené orden y formato, sin incluir el total, validalo igualmente. No cambies los otros modos ni sus valores."""),
}
BASALT, PLANNER = CORE+"BasaltProfile.cs", CORE+"QwenPlannerProfile.cs"
READS = {
    "memoria": ("""Consultá BasaltProfile.cs y QwenPlannerProfile.cs. Para el contexto normal de
QwenPlannerProfile y 13499 MiB libres, calculá ReserveFor de Basalt. Para su contexto extendido
calculá MinimumFreeFor. Respondé solo el array JSON [contexto normal, reserva, contexto extendido, mínimo].""",
                [98304,1536,131072,13600]),
    "perfiles": ("""Consultá BasaltProfile.cs y QwenPlannerProfile.cs. BasaltProfile.Configuration
usa un alias de QwenPlannerProfile. Respondé solo un array JSON con ese alias, el nombre de archivo
del modelo Basalt principal (sin ruta), sus bytes y la cantidad de borradores 'spec' de Configuration.""",
                 ["qwen4-planner","Qwen4-35B-A3B-NVFP4.basalt",34384266513,8]),
}


def tool(name, description, *fields):
    props = {k: {"type":"string"} for k in fields}
    return {"type":"function", "function":{"name":name,"description":description,
            "parameters":{"type":"object","properties":props,"required":list(fields),"additionalProperties":False}}}


TOOLS = [tool("buscar", "Busca texto literal sin distinguir mayúsculas, en rutas y líneas. Devuelve rutas con números de línea.", "texto"),
         tool("leer", "Devuelve el archivo de la copia, sin números de línea. Usá una ruta de la lista.", "ruta"),
         tool("editar", "Reemplaza un fragmento literal único. Se requieren exactamente los espacios y saltos de línea del original.", "ruta","antes","despues")]


def invoke(root, files, target, name, args, read):
    if name == "buscar":
        text = args["texto"].casefold()
        hits = []
        for path in files:
            if text in path.casefold():
                hits.append(path)
            for i, line in enumerate((root/path).read_text("utf-8").splitlines(), 1):
                if text in line.casefold():
                    hits.append(f"{path}:{i}: {line[:250]}")
        return "\n".join(hits[:35]) or "Sin resultados."
    path = args["ruta"]
    if path not in files:
        raise ValueError("Ruta no disponible")
    source = (root/path).read_text("utf-8")
    if name == "leer":
        read.add(path)
        return source
    if name != "editar" or path != target or path not in read:
        raise ValueError("Primero leé el archivo solicitado. Solo se edita ese archivo.")
    old, new = args["antes"], args["despues"]
    if not old or source.count(old) != 1 or old == new:
        raise ValueError("El fragmento debe aparecer una sola vez y el cambio ser efectivo.")
    if len(new) > 12000 or "\x00" in new or "code"+"x" in new.casefold():
        raise ValueError("Contenido no admitido")
    (root/path).write_text(source.replace(old,new), encoding="utf-8", newline="\n")
    return "Cambio aplicado en la copia."


def request_hashes(data):
    """Comparar solicitudes locales sin guardar mensajes ni cabeceras."""
    def digest(obj):
        return hashlib.sha256(json.dumps(obj).encode()).hexdigest()

    ids = {}
    def mapped(value):
        return ids.setdefault(value, f"call_{len(ids)}")

    messages = []
    for source in data["messages"]:
        message = source.copy()
        if source.get("tool_calls"):
            message["tool_calls"] = [
                dict(call, id=mapped(call["id"])) if call.get("id") else call
                for call in source["tool_calls"]]
        if source.get("tool_call_id"):
            message["tool_call_id"] = mapped(source["tool_call_id"])
        messages.append(message)
    return dict(body=digest(data), normalized=digest(dict(data, messages=messages)))


CODE_IMAGES = [ROOT / "vision-codigo" / f"{size}.png" for size in ("1920x1080", "1080x1920", "3840x2160")]
CODE_QUESTION = ("Leé las tres capturas de código en orden. Devolvé únicamente un array JSON de tres arrays. "
                 "En cada uno escribí los tres enteros asignados a las constantes de esa captura, "
                 "en orden de arriba abajo. Sin Markdown ni explicaciones.")
CODE_EXPECTED = [[13600, 13500, 1050], [131072, 512, 98304], [1050, 13600, 13500]]


def vision_format():
    def array(*fields):
        return dict(type="array", prefixItems=list(fields), items=False)
    number, text = dict(type="integer"), dict(type="string")
    schema = array(array(number, number, text, text, text, number, text),
                   array(text, text, text, text),
                   array(text, dict(type="array", items=text), number, text, text))
    schema = dict(type="object", properties=dict(capturas=schema), required=["capturas"], additionalProperties=False)
    return dict(type="json_schema", json_schema=dict(name="capturas", schema=schema, strict=True))


def unwrap_vision(raw):
    try:
        obj = json.loads(raw)
    except ValueError:
        return ""
    if not isinstance(obj, dict) or set(obj) != {"capturas"} or not isinstance(obj["capturas"], list):
        return ""
    return json.dumps(obj["capturas"], ensure_ascii=False)


def ask(base, key, model, messages, tools, *, perfil_diario=False, hashes=None, esquema_visual=False, alto=False):
    data = dict(model=bench.ALIASES[model], messages=messages, temperature=0, max_tokens=16384,
                reasoning_effort="xhigh", reasoning_budget_tokens=0, stream=False)
    if alto:
        data.update(reasoning_effort="high", reasoning_budget_tokens=4096 if model == "qwen" else 0, max_tokens=6144)
    elif perfil_diario:
        if model == "glimmer":
            data["reasoning_effort"] = "high"
        elif model == "qwen":
            del data["reasoning_effort"]
            data["reasoning_budget_tokens"] = 2048
        else:
            raise ValueError(model)
    if tools:
        data["tools"] = tools
    if esquema_visual:
        if tools or model != "qwen" or not perfil_diario:
            raise ValueError("Esquema reservado para capturas en Qwen4 estándar")
        data["response_format"] = vision_format()
    if hashes is not None:
        hashes.append(request_hashes(data))
    with bench.call(base,key,"/v1/chat/completions",data,timeout=240) as resp:
        return json.load(resp)


def episode(base, key, model, case, root, result, *, perfil_diario=False, respuesta_completa=False, alto=False):
    target = EDITS[case][0] if case in EDITS else None
    files = [CHAT, CORE+"VisualAnimation.cs", CORE+"Scoreboard.cs", BASALT, PLANNER]
    read = set()
    if case == "vision":
        code_images = result.get("capturas_codigo", False)
        images = CODE_IMAGES if code_images else IMAGES
        parts = [{"type":"image_url","image_url":{"url":"data:image/png;base64,"+
                 base64.b64encode(p.read_bytes()).decode()}} for p in images]
        question = CODE_QUESTION if code_images else QUESTION
        if result.get("esquema_visual"):
            question = question.replace("un array JSON de tres arrays", 'un objeto JSON con la única clave "capturas" cuyo valor es un array de tres arrays')
        parts.append({"type":"text","text":question})
        messages = [{"role":"user","content":parts}]
        tools = []
    else:
        instruction = EDITS[case][1] if target else READS[case][0]
        task = ("Leé primero el archivo, aplicá el cambio con editar y luego respondé LISTO. No pegues código en el mensaje final."
                if target else "Debés consultar ambos archivos con leer antes de contestar.")
        messages = [{"role":"user","content":instruction+"\n"+task+
                     "\nTenés hasta 9 turnos. Rutas disponibles:\n"+"\n".join(files)}]
        tools = TOOLS if target else TOOLS[:2]
    for _ in range(9):
        reply = ask(base,key,model,messages,tools,perfil_diario=perfil_diario,
                    hashes=result.get("request_hashes"), alto=alto,
                    esquema_visual=case == "vision" and result.get("esquema_visual", False))
        choice = reply["choices"][0]
        msg = choice["message"]
        result["tokens"] += reply["usage"]["completion_tokens"]
        result["turns"] += 1
        result["finish"] = choice["finish_reason"]
        calls = msg.get("tool_calls") or []
        if not calls:
            answer = msg.get("content") or ""
            if case == "vision" and result.get("esquema_visual"):
                result["respuesta_original"] = answer
                answer = unwrap_vision(answer)
            result["answer"] = answer if respuesta_completa else answer[:600]
            result["answer_chars"] = len(answer)
            if case in READS:
                result["ok"] = {BASALT, PLANNER} <= read and bench.score(answer,READS[case][1])
            elif case == "vision":
                result["ok"] = bench.score(answer, CODE_EXPECTED if code_images else EXPECTED)
            return
        messages.append({"role":"assistant","content":msg.get("content") or "", "tool_calls":calls})
        for call in calls:
            fn = call["function"]
            trace = {"name":fn["name"]}
            result["calls"].append(trace)
            try:
                args = json.loads(fn["arguments"])
                trace["file"] = args.get("ruta","")
                content = invoke(root,files,target,fn["name"],args,read)
                trace["ok"] = True
            except (KeyError,ValueError,TypeError,AttributeError) as error:
                trace["ok"] = False
                content = "Error: "+str(error)[:200]
            messages.append({"role":"tool","tool_call_id":call["id"],"content":content})
    result["finish"] = "turn_limit"


def projects(base,key,model):
    out = WORK/model
    out.mkdir(exist_ok=False)
    with zipfile.ZipFile(WORK/"base.zip") as archive, (out/"results.jsonl").open("w",encoding="utf-8") as log:
        for i in range(1,4):
            for case in [*EDITS,*READS,"vision"]:
                root = out/f"{i}-{case}"
                if case != "vision":
                    archive.extractall(root)
                result = dict(model=model,run=i,case=case,turns=0,tokens=0,calls=[],ok=None)
                start = time.monotonic()
                try:
                    episode(base,key,model,case,root,result)
                except urllib.error.HTTPError as e:
                    result.update(finish="http"+str(e.code),error=e.read(500).decode("utf-8","replace"),ok=False)
                except (OSError,ValueError,KeyError,IndexError,TypeError) as e:
                    result.update(finish="error",error=str(e)[:200],ok=False)
                result["seconds"] = round(time.monotonic()-start,3)
                if case in EDITS:
                    path = EDITS[case][0]
                    old = archive.read(path).decode("utf-8").splitlines()
                    new = (root/path).read_text("utf-8").splitlines()
                    patch = "\n".join(difflib.unified_diff(old,new,path,path,lineterm=""))
                    (out/f"{i}-{case}.diff").write_text(patch,encoding="utf-8")
                    result["changed"] = bool(patch)
                print(json.dumps(result,ensure_ascii=False),file=log,flush=True)
                print(i,case,result["finish"],len(result["calls"]),result["seconds"],result["ok"],flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("model", choices=["glimmer", "qwen", "vision"])
    parser.add_argument("--data", type=Path, required=True)
    args = parser.parse_args()
    WORK.mkdir(exist_ok=True)
    if args.model == "vision":
        vision_cli(args)
    else:
        args.wait, args.xhigh = 600, True
        bench.run(args, suite=projects)
