"""Contrasta las sesiones locales con las respuestas que guardó el chat."""
import argparse
import csv
import json
from pathlib import Path
import re
import runpy

here = Path(__file__).resolve().parent
chat = runpy.run_path(str(here / "resumir_chat_vision.py"))
lab = runpy.run_path(str(here / "muse_proyectos.py"))


def session(folder, prepare, hint=False):
    r = chat["summarize"](folder, lab["EXPECTED"], lab["CODE_EXPECTED"])
    if r["motor"] not in ("directos","glimmer") or json.loads((folder/"settings.json").read_bytes())["ReasoningLevel"] != 2:
        raise ValueError("Se requiere la configuración alta con ejemplos directos")
    log = "\n".join(p.read_text(encoding="utf8", errors="replace") for p in (folder/"logs").glob("modelo*.err.log"))
    wait = re.findall(r"vision prefetch ready=(\d+) wait_ms=([\d.]+)", log)
    if len(wait) != int(prepare) or (prepare and wait[0][0] != "1") or "CPU fallback" in log:
        raise ValueError(f"Comprobar la preparación de {folder.name}")
    r.update(anticipada=int(prepare), transcripcion=int(hint), espera_ms=float(wait[0][1]) if wait else None)
    before = json.loads((folder/"report/vision.json").read_bytes()).get("beforeSendMs")
    r.update(antes_envio_ms=before, desde_envio_ms=r["vision_ms"]-before if before is not None else None)
    return r


if __name__ == "__main__":
    p = argparse.ArgumentParser()
    p.add_argument("output", type=Path)
    p.add_argument("--control", nargs="+", type=Path, required=True)
    p.add_argument("--preparar", nargs="+", type=Path, required=True)
    p.add_argument("--transcripcion", nargs="+", type=Path, default=[])
    args = p.parse_args()
    rows = [session(f, flag) for flag, folders in [(False,args.control),(True,args.preparar)] for f in folders]
    rows.extend(session(f, True, True) for f in args.transcripcion)
    if not all(r["herramientas_sha256"] for r in rows):
        raise ValueError("Falta la huella de la lectura previa")
    with args.output.open("x", encoding="utf8", newline="") as out:
        writer = csv.DictWriter(out, fieldnames=rows[0],lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
