"""Consolida episodios y latencias de servidor sin publicar respuestas ni rutas."""
import csv
import json
from pathlib import Path
import re
import runpy
import sys


def rows(folders, edits=False):
    scripts = Path(__file__).parent
    lab = runpy.run_path(str(scripts / "muse_proyectos.py"))
    score = runpy.run_path(str(scripts / "basalt_herramientas.py"))["score_values"]
    reference = None
    for folder in folders:
        engine = json.loads((folder / "engine.json").read_text())
        base = (folder / "base.sha256").read_text().strip()
        fingerprint = (engine["pack"], engine["context"], base)
        if reference is None:
            reference = fingerprint
        if fingerprint != reference:
            raise ValueError(f"{folder.name} usa otro paquete, contexto o proyecto")
        episodes = [json.loads(line) for line in (folder / "tools.jsonl").read_text("utf8").splitlines()]
        expected = ["historial", "velocidad", "formatos", "marcador"] if edits else ["memoria", "perfiles", "memoria"]
        if [e["case"] for e in episodes] != expected:
            raise ValueError(f"{folder.name} tiene episodios incompletos o en otro orden")
        log = (folder / "qwen.log").read_text("utf8", errors="replace")
        turns = re.findall(r"s1 done\s+pp=(\d+)/(\d+)c[^\n]*?tg=(\d+)\s", log)
        if len(turns) != 1 + sum(e["turns"] for e in episodes):
            raise ValueError(f"{folder.name} tiene turnos sin identificar")
        offset = 1  # calentamiento
        for i, episode in enumerate(episodes, 1):
            part = turns[offset:offset + episode["turns"]]
            offset += episode["turns"]
            if not part or sum(int(t[2]) for t in part) != episode["tokens"]:
                raise ValueError(f"{folder.name} tiene conteos incompatibles")
            if edits:
                target = folder / "qwen" / episode["case"]
                checks = json.loads(target.with_suffix(".test.json").read_text("utf-8-sig"))
                changed = bool(target.with_suffix(".diff").read_text("utf8").strip())
                if changed != episode["changed"]:
                    raise ValueError(f"{folder.name} tiene cambios sin identificar")
                valid = changed and checks["checks"] > 0 and not checks["failures"]
                metrics = [int(changed), checks["checks"], len(checks["failures"]), int(valid)]
            else:
                metrics = [int(episode["ok"]), int(score(episode, lab))]
            yield [folder.name, engine["sha"], engine["overrides"].get("prefill", "predeterminado"),
                   int(episode.get("json_estricto", False)), i, episode["case"], episode["seconds"],
                   episode["turns"], len(episode["calls"]), episode["tokens"], *part[-1][:2],
                   *metrics, episode["free_min"], episode["rss_max"]]


if __name__ == "__main__":
    edits = sys.argv[1:2] == ["--ediciones"]
    data = list(rows([Path(arg) for arg in sys.argv[2 if edits else 1:]], edits))
    fields = "cambio controles fallos valida" if edits else "json_correcto valores_correctos"
    out = csv.writer(sys.stdout, lineterminator="\n")
    out.writerow("serie motor_sha256 prefill refuerzo orden consulta segundos turnos llamadas tokens_salida "
                 f"entrada_final cache_final {fields} vram_libre_min_mib rss_max_mib".split())
    out.writerows(data)
