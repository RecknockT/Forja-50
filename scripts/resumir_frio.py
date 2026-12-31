"""Verifica sesiones independientes desde copias locales en el mismo SSD."""
import argparse
import csv
import json
from pathlib import Path
import runpy

here = Path(__file__).resolve().parent
prep = runpy.run_path(str(here / "resumir_preparacion.py"))
lab = prep["lab"]


def measure(folder):
    def read(name):
        return json.loads((folder/name).read_bytes())

    settings = read("settings.json")
    disk = read("disk.json")
    vision = read("report/vision.json")
    glimmer = folder.name.startswith("smoke-glimmer-")
    if settings["ReasoningLevel"] != 2 or not read("report/lectura.json")["paired"]:
        raise ValueError("Falta lectura fija en alto")
    if glimmer:
        row = prep["session"](folder, True, True)
        size = 16738419272
    else:
        cfg = read("basalt.json")["models"][0]
        if cfg["reasoning-budget-tokens"] != 4096 or Path(cfg["model"]).parent != Path(settings["ModelDirectory"]):
            raise ValueError("Configuración de Basalt incorrecta")
        row = prep["chat"]["summarize"](folder, lab["EXPECTED"], lab["CODE_EXPECTED"])
        size = 34384266513
    if disk["volumeReadBytes"] < .95 * size:
        raise ValueError(f"Lectura insuficiente para acreditar arranque frío en {folder.name}")
    return dict(motor=row["motor"], k=row["contexto_k"], pausa=int(vision["beforeSendMs"] >= 2000),
                bytes_volumen=disk["volumeReadBytes"], bytes_modelo=size, inicio_ms=disk["chatMs"],
                operaciones=row["operaciones"], lectura_ms=row["lectura_ms"], lote_ms=row["vision_ms"],
                desde_envio_ms=row["vision_ms"]-vision["beforeSendMs"], campos=row["campos"],
                preparacion_ms=row["preparacion_ms"], codigo_ms=row["codigo_ms"], codigo=row["campos_codigo"],
                total_ms=disk["chatMs"]+row["total_ms"], libre_mib=row["vram_libre_mib"],
                ram_libre_mib=row["ram_libre_mib"], rss_mib=row["motor_rss_mib"],
                compromiso_libre_mib=row["compromiso_libre_mib"], historial=row["herramientas_sha256"])


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output",type=Path)
    parser.add_argument("folders",type=Path,nargs=8)
    args = parser.parse_args()
    rows = [measure(f) for f in args.folders]
    if {(r["motor"],r["k"],r["pausa"]) for r in rows} != {
            (m,k,p) for m in ("basalt10","glimmer") for k in (96,128) for p in (0,1)}:
        raise ValueError("Faltan combinaciones")
    with args.output.open("x",encoding="utf8",newline="") as out:
        writer = csv.DictWriter(out,fieldnames=rows[0],lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
