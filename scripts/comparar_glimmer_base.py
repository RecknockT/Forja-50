"""Compara sesiones del chat con el control nativo y el motor optimizado."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import re
import runpy

session = runpy.run_path(str(Path(__file__).with_name("resumir_glimmer_publico.py")))["session"]


def sha(path):
    with path.open("rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


def measure(folder, engines, reference):
    digest = sha(folder / "muse-optimized/muse.exe")
    label = engines[digest]
    log, = (folder / "logs").glob("modelo*.err.log")
    text = log.read_text(encoding="utf8", errors="replace")
    blocks = text.split("[muse] images=3 hits=")[1:]
    history = folder / "historial.txt"
    start = json.loads((folder / "disk.json").read_bytes())["chatMs"]
    results = session(folder, digest, base=label == "base")
    for row, block in zip(results, blocks, strict=True):
        key = (str(row["contexto"]), row["historial"], str(row["paso"]))
        if row["lote_sha256"] != reference[key]:
            raise ValueError("Cambió el lote de entrada")
        if history.exists() and sha(history) != "549ce9f492655991139cf7f95fd77f6a923e8f87050f4ce49eb5c4bad2cfe8bb":
            raise ValueError("El código no coincide con el ensayo público")
        if not re.search(r"\bcells=4524 ", block.splitlines()[0]):
            raise ValueError("Cambió el presupuesto de visión")
        # Another text request may follow before the next batch of images.
        first = block.split("visual retry")[0].split("decode KV resident extra")[0]
        first = "[muse] KV rows=".join(first.split("[muse] KV rows=")[:2])
        scratch = re.search(r"decode KV scratch MiB=([0-9.]+)", first)
        yield dict(variante=label, inicio_ms=start, **row,
                   temporal_mib=scratch[1] if scratch else 0,
                   reubicacion=int("draft activation relocated" in first))


def validate(rows):
    expected = {(variant, context, "real", step)
                for variant in ("base", "publico", "corregido", "sin_prestamo")
                for context in (96, 128) for step in (1, 2, 3)}
    expected.update(("corregido", k, "mixto", i) for k in (96, 128) for i in (1, 2, 3))
    actual = {(r["variante"], r["contexto"], r["historial"], r["paso"]) for r in rows}
    if actual != expected or len(actual) != len(rows):
        raise ValueError("Matriz incompleta o duplicada")
    for r in rows:
        if r["variante"] == "sin_prestamo" and (float(r["temporal_mib"]) or r["reintentos"]):
            raise ValueError("El control reutilizó memoria temporal")
        if r["variante"] == "corregido":
            if r["reintentos"]:
                raise ValueError("Reapareció el reintento visual")
            if r["historial"] == "real" and not (r["reubicacion"] and float(r["temporal_mib"]) > 0):
                raise ValueError("No se ejercitó el solapamiento original")


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("folders", nargs="+", type=Path)
    parser.add_argument("--motor", action="append", required=True, help="variante=ruta del ejecutable")
    args = parser.parse_args()
    engines = {}
    for entry in args.motor:
        label, path = entry.split("=", 1)
        digest = sha(Path(path))
        if digest in engines or label in engines.values() or label not in {"base","publico","corregido","sin_prestamo"}:
            raise ValueError("Revisar los motores de comparación")
        engines[digest] = label
    source = Path(__file__).resolve().parents[1] / "docs/glimmer-publico-0539.csv"
    with source.open(encoding="utf8") as f:
        reference = {(r["contexto"], r["historial"], r["paso"]): r["lote_sha256"] for r in csv.DictReader(f)}
    rows = [r for folder in args.folders for r in measure(folder, engines, reference)]
    validate(rows)
    with args.output.open("x", newline="", encoding="utf8") as f:
        writer = csv.DictWriter(f, fieldnames=rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


if __name__ == "__main__":
    main()
