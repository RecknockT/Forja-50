"""Adaptador local para el servidor de Basalt 0.10.0. No modifica el motor instalado."""
import ctypes as c
import json
import os
from pathlib import Path
import re
import runpy
import tempfile
import time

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


def chat(handler, req):
    global last
    sid = handler.headers.get("x-opencode-session-id", "")
    warm = handler.headers.get("X-Forja-Preload") == "1"
    if not re.fullmatch(r"ses_[A-Za-z0-9_-]{1,96}", sid):
        if warm:
            return handler._json(400, {"status": "invalid"})
        return original(handler, req)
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
    result = original(handler, req)
    last = sid
    return result


ChatRoutes._openai = chat
runpy.run_module("serve.server", run_name="__main__")
