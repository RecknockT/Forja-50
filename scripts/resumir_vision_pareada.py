"""Compara una referencia visual guardada con una ejecución de Glimmer."""
import argparse
import csv
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

sys.path.insert(0, str(Path(__file__).resolve().parent))
import resumir_prefijo_regiones as regions
import resumir_vision_adaptativa as vision


def write(path, rows):
    with path.open("x", encoding="utf8", newline="") as out:
        fields = list(dict.fromkeys(key for row in rows for key in row))
        writer = csv.DictWriter(out, fieldnames=fields, lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    for arg in ("reference", "root", "visual_csv", "regions_csv"):
        parser.add_argument(arg, type=Path)
    args = parser.parse_args()
    profiles = [(args.reference, "qwen"), (args.root / "vision-ssd", "auto")]
    with TemporaryDirectory() as tmp:
        plan = list(vision.lab.jobs(Path(tmp)))
        visual = [row for k in (96, 128) for folder, mode in profiles
                  for row in vision.summarize(folder, f"{mode}-{k}", plan)]
    crops = [row for k in (96, 128)
             for row in regions.image_rows(args.root, k, "regiones-ssd")]
    write(args.visual_csv, visual)
    write(args.regions_csv, crops)
