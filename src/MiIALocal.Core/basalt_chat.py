"""Adaptador local para el servidor de Basalt 0.10.0. No modifica el motor instalado."""
from collections import OrderedDict
import ctypes as c
import json
import os
from pathlib import Path
import re
import runpy
import tempfile
import time
from threading import Lock

from serve.handler_chat import ChatRoutes

original = ChatRoutes._openai
root = Path(os.environ["FORJA_PREFIX_DIR"])
last = None


class Blob(c.Structure):
    _fields_ = [("size", c.c_uint32), ("data", c.c_void_p)]


def protect(data, decrypt=False):
    # DPAPI del usuario actual, sin diálogo ni clave persistida por Forja.
    buffer = c.create_string_buffer(data)
    source = Blob(len(data), c.addressof(buffer))
    output = Blob()
    api = c.windll.crypt32
    convert = api.CryptUnprotectData if decrypt else api.CryptProtectData
    if not convert(c.byref(source), None, None, None, None, 1, c.byref(output)):
        raise OSError("DPAPI")
    try:
        return c.string_at(output.data, output.size)
    finally:
        c.windll.kernel32.LocalFree(c.c_void_p(output.data))


def remember(path, req):
    # Solo la plantilla del agente. Nunca guardar mensajes de usuario o asistente.
    messages = req.get("messages", [])
    if not req.get("tools") or not messages or messages[0].get("role") != "system":
        return
    template = {"system": messages[0], "tools": req["tools"], "model": req["model"]}
    data = json.dumps(template, ensure_ascii=False).encode()
    if len(data) > 262144:
        return
    root.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=root, delete=False) as tmp:
        tmp.write(protect(data))
    os.replace(tmp.name, path)
    for old in sorted(root.glob("ses_*.bin"), key=lambda p: p.stat().st_mtime, reverse=True)[32:]:
        old.unlink(missing_ok=True)


profiles = json.loads(os.environ.get("FORJA_REASONING", "[]"))
turns = OrderedDict()
turn_lock = Lock()


def selected_profile():
    # Forja sustituye el archivo de ajustes de forma atómica.
    try:
        with open(os.environ["FORJA_SETTINGS"], encoding="utf-8-sig") as stream:
            index = json.load(stream).get("ReasoningLevel", 1)
        if type(index) is int and 0 <= index < len(profiles):
            return profiles[index]
    except (OSError, KeyError, ValueError, AttributeError):
        pass
    return profiles[1] if profiles else None


def generate(handler, req, sid=None):
    profile = selected_profile()
    # Conservar el nivel durante las llamadas a herramientas del mismo turno.
    # No guardar contenido, títulos ni solicitudes de precarga.
    if sid and req.get("tools") and req.get("messages"):
        with turn_lock:
            if req["messages"][-1].get("role") != "user":
                profile = turns.get(sid, profile)
            turns[sid] = profile
            turns.move_to_end(sid)
            if len(turns) > 128:
                turns.popitem(last=False)
    if profile:
        req = dict(req, reasoning_budget_tokens=profile["Budget"])
        if profile["Effort"]:
            req["reasoning_effort"] = profile["Effort"]
    return original(handler, req)


def chat(handler, req):
    global last
    sid = handler.headers.get("x-opencode-session-id", "")
    warm = handler.headers.get("X-Forja-Preload") == "1"
    if not re.fullmatch(r"ses_[A-Za-z0-9_-]{1,96}", sid):
        if warm:
            return handler._json(400, {"status": "invalid"})
        return generate(handler, req)
    path = root / (sid + ".bin")
    if warm:
        if last == sid or not path.is_file():
            return handler._json(409, {"status": "skip"})
        try:
            if time.time() - path.stat().st_mtime > 86400 or path.stat().st_size > 270000:
                return handler._json(409, {"status": "expired"})
            template = json.loads(protect(path.read_bytes(), True))
            if template["model"] != req["model"]:
                return handler._json(409, {"status": "changed"})
            req = dict(model=req["model"], tools=template["tools"],
                       messages=[template["system"], *req["messages"]],
                       max_tokens=1, stream=False, temperature=0)
        except (OSError, ValueError, KeyError, TypeError):
            return handler._json(409, {"status": "skip"})
    else:
        try:
            remember(path, req)
        except Exception:
            pass
    result = generate(handler, req, None if warm else sid)
    last = sid
    return result


ChatRoutes._openai = chat
runpy.run_module("serve.server", run_name="__main__")
