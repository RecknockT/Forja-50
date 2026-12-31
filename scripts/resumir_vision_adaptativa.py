"""Consolida tiempos, aciertos y memoria sin exportar los mensajes del ensayo."""
import csv
import json
import re
import statistics
import sys
from pathlib import Path
from tempfile import TemporaryDirectory

sys.path.insert(0, str(Path(__file__).resolve().parent))
import vision_adaptativa as lab


def score(value, expected):
    if isinstance(expected, list):
        if not isinstance(value,list):
            value = []
        return sum(score(value[i] if i<len(value) else None,v) for i,v in enumerate(expected))
    return int(type(value) is type(expected) and value==expected)


def summarize(root, profile, plan):
    folder = root/profile
    mode,k = profile.split("-")
    glimmer = mode!="qwen"
    log = (folder/("glimmer.log" if glimmer else "qwen.log")).read_text(encoding="utf8",errors="replace")
    marker = "limit=384" if mode=="control" else "vision CUDA cells=1536 "
    if glimmer and (marker not in log or "CPU fallback" in log or
                    "vision prefetch ready=1" not in log):
        raise ValueError("Verificar GPU, límite y precarga en "+profile)
    media = re.findall(r"images=(\d+) (?:hits=\d+ cells|videos=0 image_tokens)=(\d+).*?media_ms=([\d.]+)",log)
    if mode=="control":
        if "images=1 hits=1" not in log or "limit=1536" not in log:
            raise ValueError("Comprobar reutilización y cambio de resolución")
        media.append(("0","0","0"))
    with (folder/"vram.csv").open() as f:
        samples = list(csv.DictReader(f))
    times = [float(s["tiempo"]) for s in samples]
    gaps = [1000*(b-a) for a,b in zip(times,times[1:])]
    if min(gaps)<=0 or any(int(s["libre_bytes"])<=0 for s in samples):
        raise ValueError(profile)
    print(profile,len(samples),"muestras. Intervalo mediano y maximo (ms)",round(statistics.median(gaps),2),round(max(gaps),2))
    def memory(name):
        rows = [int(s["libre_bytes"]) for s in samples if s["etapa"]==name]
        return dict(muestras=len(rows),minimo_mib=round(min(rows)/2**20,3))
    answers = (folder/"answers.jsonl").read_text(encoding="utf8").splitlines()
    for stage in ["inicio","preparacion","cierre"]:
        if any(s["etapa"]==stage for s in samples):
            yield dict(modo=mode,k=k,caso=stage,**memory(stage))
    for raw, (name,files,prompt,expected), (count,tokens,ms) in zip(answers,plan,media,strict=True):
        row = json.loads(raw)
        if (row["case"],row["prompt"],row["expected"],row["finish"],int(count))!=(name,prompt,expected,"stop",len(files)):
            raise ValueError(profile+" "+name)
        for file in files:
            if file.parent==plan[-2][1][0].parent and (folder/file.name).read_bytes()!=file.read_bytes():
                raise ValueError(file.name)
        value=json.loads(row["answer"])
        yield dict(modo=mode,k=k,caso=name,**memory(name),segundos=row["seconds"],visual_ms=ms,
                   tokens_visuales=tokens,aciertos=score(value,expected),campos=score(expected,expected),
                   exacta=int(lab.lab.bench.score(row["answer"],expected)),
                   placa=value[0][3] if name in ("marca","literal","reuso") else "")


if __name__=="__main__":
    with TemporaryDirectory() as tmp:
        plan=list(lab.jobs(Path(tmp)))
        profiles=[f"{m}-{k}" for k in (96,128) for m in ("qwen","fijo","auto")]
        rows=[r for p in profiles for r in summarize(Path(sys.argv[1]),p,plan)]
        rows.extend(summarize(Path(sys.argv[1]),"control-128",list(lab.controls(Path(tmp)))))
    with Path(sys.argv[2]).open("x",encoding="utf8",newline="") as f:
        writer=csv.DictWriter(f,fieldnames=list(rows[-1]),lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)
