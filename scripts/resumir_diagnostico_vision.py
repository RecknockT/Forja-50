"""Consolida casos verificados sin publicar las respuestas libres ni datos del equipo."""
import csv
import json
import re
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

sys.path.insert(0, str(Path(__file__).resolve().parent))
from diagnostico_vision import jobs


def summary(root):
    with TemporaryDirectory() as folder:
        plan = list(jobs(Path(folder)))
    for name in ("qwen-96-normal", "glimmer-96-normal", "glimmer-96-preparado",
                 "qwen-128-normal", "glimmer-128-normal", "glimmer-128-preparado", "glimmer-128-detalle"):
        model, k, mode = name.split("-")
        path = root/name
        rows = (path/"answers.jsonl").read_text(encoding="utf8").splitlines()
        log = (path/(model+".log")).read_text(encoding="utf8", errors="replace")
        media = iter(re.findall(r"images=(\d+) (?:hits=\d+ cells|videos=0 image_tokens)=(\d+).*?media_ms=([\d.]+)", log))
        for raw, (case, files, prompt, expected) in zip(rows, plan, strict=True):
            r = json.loads(raw)
            if (r["case"], r["prompt"], r["expected"], r["finish"]) != (case, prompt, expected, "stop"):
                raise ValueError((name, case))
            tokens = ms = ""
            if files:
                count, tokens, ms = next(media)
                if int(count) != len(files):
                    raise ValueError(case)
            answer = json.loads(r["answer"])
            full = case.startswith(("ambigua-", "literal-"))
            values = [answer[0][3]] if full else answer
            targets = [expected[0][3]] if full else expected
            if case=="constantes":
                values = sum(values, [])
                targets = sum(targets, [])
            score = sum(type(x) is type(y) and x==y for x, y in zip(values, targets, strict=True))
            yield dict(motor=model, k=k, modo=mode, caso=case, aciertos=score, campos=len(targets),
                       respuesta_completa_exacta=int(r["ok"]), segundos=r["seconds"], tokens_visuales=tokens,
                       proceso_visual_ms=ms, valores=json.dumps(values, ensure_ascii=False))
        if next(media, None):
            raise ValueError(name)


if __name__=="__main__":
    results = list(summary(Path(sys.argv[1])))
    with Path(sys.argv[2]).open("x", encoding="utf8", newline="") as f:
        writer = csv.DictWriter(f, fieldnames=results[0].keys(), lineterminator="\n")
        writer.writeheader()
        writer.writerows(results)
