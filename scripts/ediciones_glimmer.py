"""Compara las cuatro ediciones con herramientas en copias desechables."""
import argparse
import csv
import json
from pathlib import Path
import runpy

suite = runpy.run_path(str(Path(__file__).with_name("tiempo_correcto.py")))
bench = suite["bench"]
tasks = {case: count for case, count in suite["COUNTS"].items() if case != "largo"}


def rows(root):
    engines = {}
    for variant in ("actual", "paquete", "publico"):
        for k in (96, 128):
            folder = root/variant/f"glimmer-{k}"
            info = json.loads((folder/"profile.json").read_bytes())
            if (info["context"] != k*1024 or info["effort"] != "high" or info["rev"] != suite["REV"]
                    or info["pack"] != bench.PACKS["glimmer"][1]
                    or engines.setdefault(variant, info["engine"]) != info["engine"]
                    or json.loads((folder/"complete.json").read_bytes()) != list(tasks)):
                raise ValueError(f"Perfil o tareas inconsistentes en {folder}")
            for case, count in tasks.items():
                total = 0
                for attempt in range(1, 4):
                    work = folder/f"{case}-{attempt}"
                    row = json.loads((work/"row.json").read_bytes())
                    total += row["motor_s"] + row["test_s"]
                    if (row["modelo"], row["k"], row["tarea"], row["intento"], row["acumulado_s"]) != (
                            "glimmer", k, case, attempt, round(total, 4)):
                        raise ValueError(work)
                    sha = ""
                    if (work/"pending.json").exists():
                        pending = json.loads((work/"pending.json").read_bytes())
                        test = json.loads((work/"result.json").read_bytes())
                        target = suite["lab"]["EDITS"][case][0]
                        sha = suite["digest"](work/target)
                        if (pending["file"] != target or pending["case"] != case or pending["sha"] != sha
                                or test["sha"] != sha or test["seconds"] != row["test_s"]
                                or test["checks"] != row["pruebas"] or len(test["failures"]) != row["fallos_test"]):
                            raise ValueError(work)
                    if row["exito"] and (not sha or row["diagnostico"] or row["fallos_test"]
                                         or row["pruebas"] != count or not row["llamadas"]):
                        raise ValueError(work)
                    row.pop("diagnostico")
                    yield dict(variante=variant, **row, archivo_sha256=sha, motor_sha256=info["engine"])
                    if row["exito"]:
                        break
    if len(set(engines.values())) != 3:
        raise ValueError("Se comparó el mismo ejecutable")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("root", type=Path)
    for field in ("data", "ssd", "actual", "paquete", "publico", "report"):
        parser.add_argument("--"+field, type=Path)
    args = parser.parse_args()
    if args.report:
        results = list(rows(args.root))
        with args.report.open("x", newline="", encoding="utf8") as f:
            writer = csv.DictWriter(f, fieldnames=results[0], lineterminator="\n")
            writer.writeheader()
            writer.writerows(results)
    else:
        if not all((args.data, args.ssd, args.actual, args.paquete, args.publico)):
            parser.error("Faltan datos, SSD o carpetas de los ejecutables")
        name, sha = bench.PACKS["glimmer"]
        bench.PACKS["glimmer"] = (args.ssd.resolve()/name, sha)
        for mode, contexts in (("paquete", (96, 128)), ("actual", (128, 96)), ("publico", (128, 96))):
            for k in contexts:
                suite["run"]("glimmer", k, args.data, args.root/mode,
                             binary_dir=getattr(args, mode).resolve(), edits_only=True)
