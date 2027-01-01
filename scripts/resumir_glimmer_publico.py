"""Comprueba el motor distribuido, los turnos A/B/A y las capturas de publicación."""
import argparse
import base64
import csv
import hashlib
import json
from pathlib import Path
import re
import sqlite3


def session(folder, expected_hash, *, base=False):
    folder = folder.resolve()
    exe = folder / "muse-optimized/muse.exe"
    with exe.open("rb") as stream:
        if hashlib.file_digest(stream, "sha256").hexdigest() != expected_hash:
            raise ValueError("La huella del motor difiere de la publicada")
    report = folder / "report"
    settings = json.loads((folder / "settings.json").read_bytes())
    k = settings["ContextTokens"] // 1024
    log, = (folder / "logs").glob("modelo*.err.log")
    text = log.read_text(encoding="utf8", errors="replace")
    if (k not in (96,128) or settings["ReasoningLevel"] != 2 or "CPU fallback" in text
            or f"context={k*1024} " not in text or json.loads((report/"resultado.json").read_bytes())["status"] != "PASS"):
        raise ValueError("Sesión incompleta o perfil incorrecto")
    real = (folder/"historial.txt").is_file()
    with (folder/"samples.csv").open(encoding="utf-8-sig") as stream:
        samples = list(csv.DictReader(stream))
    if float(samples[0]["motorMiB"].replace(",", ".")) != 0:
        raise ValueError("Falta la medición anterior al arranque")
    parts = text.split("[muse] images=3 hits=")[1:]
    if len(parts) != 3:
        raise ValueError("Se requieren tres lotes")
    path = (folder/"agent-data/v2/opencode/opencode.db").resolve()
    if not path.is_relative_to(folder):
        raise ValueError("Base externa")
    db = sqlite3.connect(path.as_uri()+"?mode=ro", uri=True)
    try:
        ids = db.execute("SELECT session_id FROM session_message WHERE type='user' "
                         "GROUP BY session_id ORDER BY min(time_created)").fetchall()
        for i, ((sid,), part) in enumerate(zip(ids,parts,strict=True)):
            read = json.loads((report/("lectura.json" if i == 0 else f"lectura-{i}.json")).read_bytes())
            visual = json.loads((report/f"historial-{i}.json").read_bytes())
            if not (read["exact"] and read["paired"] and read["tools"] == 1 and not read["errors"]
                    and visual["fresh"] and visual["exact"] and visual["context"] == k*1024):
                raise ValueError("Fallo de lectura o de visión")
            first, last = [json.loads(data) for data, in db.execute(
                "SELECT data FROM session_message WHERE session_id=? AND type='user' ORDER BY seq", (sid,))]
            value = 68721 if i == 1 else 42175
            block = f"const sample0 = {value};\n"
            if real:
                block += (folder/"historial.txt").read_text(encoding="utf8")
            else:
                block += "\n".join(f"const sample{n} = {10000+n};" for n in range(1,3072))
            if block not in first["text"] or len(last["files"]) != 3:
                raise ValueError("Falta el historial o las imágenes")
            images = [base64.b64decode(f["data"],validate=True) for f in last["files"]]
            fixtures = folder.parent/"vision-publico"
            vertical = "1080x1920-b.png" if i == 1 else "1080x1920.png"
            if images[0] != (fixtures/"1920x1080.png").read_bytes() or images[1] != (fixtures/vertical).read_bytes():
                raise ValueError("Las capturas no corresponden a la entrada")
            answer, = db.execute("SELECT p.data FROM session_part p JOIN session_message m ON p.message_id=m.id "
                                 "WHERE m.session_id=? AND m.type='assistant' AND p.type='text' "
                                 "ORDER BY m.seq DESC,p.ordinal DESC LIMIT 1", (sid,)).fetchone()
            expected = [value,[2048,16,65536],[896,8192,2048] if i == 1 else [8192,24576,8192],[3,131072,2048]]
            if json.dumps(json.loads(json.loads(answer)["text"])) != json.dumps(expected):
                raise ValueError("Respuesta incorrecta")
            hits = int(part.split()[0])
            retries = part.count("[muse] visual retry ")
            chunks = part.split("[muse] KV rows=")
            if base:
                prefix = 0
                if hits or retries or "prefix hit" in text or "mode=base" not in text:
                    raise ValueError("El motor de control tiene optimizaciones activas")
            else:
                prefix, = re.findall(r"prefix hit tokens=(\d+)", chunks[1])
                if hits != (0,2,3)[i] or retries > 1 or int(prefix) < 8192:
                    raise ValueError("Revisar invalidación o recuperación")
            yield dict(contexto=k,historial="real" if real else "mixto",paso=i+1,aciertos=10,
                       lectura_ms=read["elapsedMs"],visual_ms=visual["elapsedMs"],reintentos=retries,
                       prefijo=int(prefix),imagenes_reutilizadas=hits,
                       vram_libre_min_mib=min(int(s["freeMiB"]) for s in samples),
                       ram_libre_min_mib=min(int(s["ramFreeMiB"]) for s in samples),
                       rss_max_mib=max(float(s["motorMiB"].replace(",",".")) for s in samples),
                       lote_sha256=hashlib.sha256(b"".join(images)).hexdigest(),motor_sha256=expected_hash)
    finally:
        db.close()


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("folders", nargs=4, type=Path)
    args = parser.parse_args()
    installer = Path(__file__).with_name("Integrar-Glimmer.ps1").read_text(encoding="utf8")
    digest, = re.findall(r"Get-FileHash -LiteralPath \$exe\).Hash -ne '([0-9a-f]{64})'", installer)
    rows = [r for folder in args.folders for r in session(folder,digest)]
    if len({(r["contexto"],r["historial"]) for r in rows}) != 4:
        raise ValueError("Falta una combinación")
    if any(r["lote_sha256"] != rows[int(r["paso"] == 2)]["lote_sha256"] for r in rows):
        raise ValueError("Los lotes procesados cambiaron entre sesiones")
    with args.output.open("x", newline="", encoding="utf8") as f:
        writer = csv.DictWriter(f, fieldnames=rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
