"""Comparación local de conversaciones y lecturas intercaladas. No ejecuta respuestas."""
import argparse
import base64
import hashlib
import json
from pathlib import Path
import sys
import time
from types import SimpleNamespace

sys.path.insert(0,str(Path(__file__).resolve().parent))
import comparar_alto as pair
import vision_adaptativa as vision

bench=vision.lab.bench


def turns(folder):
    q=next(q for _,t,q,_ in pair.jobs() if t=="control")
    sources=q.split("FIN DE LAS FUENTES")[0]
    at=sources.index("\n",int(.74*len(sources)))
    code=sources[:at]+"\n// RevisionVista = 7319\n"+sources[at:]
    a=code+"\nFIN DE LAS FUENTES\nRespondé solo un array JSON con dos enteros, QwenPlannerProfile.PlaybackReserveMiB y el número del comentario RevisionVista."
    b="Otra revisión del repositorio.\n"+sources[:73000].replace("PlaybackReserveMiB = 512","PlaybackReserveMiB = 617",1)+"\nFIN DE LAS FUENTES\nDevolvé solo el entero JSON de QwenPlannerProfile.PlaybackReserveMiB."
    assert "PlaybackReserveMiB = 617" in b
    def user(text):
        return dict(role="user",content=text)
    def assistant(text):
        return dict(role="assistant",content=text)
    yield "a",[user(a)],[512,7319]
    history=[user(a),assistant("[512,7319]"),user("Repetí solo el segundo entero, como número JSON.")]
    yield "a-seguir",history,7319
    yield "b",[user(b)],617
    yield "a-volver",history,7319
    yield "a-editar",[user(a.replace("RevisionVista = 7319","RevisionVista = 8462",1))],[512,8462]
    yield "b-volver",[user(b),assistant("617"),user("Repetí ese valor como entero JSON.")],617
    cases=list(vision.jobs(folder))
    for name,files,prompt,expected in [cases[0],cases[2],cases[0],cases[11],cases[2],cases[11]]:
        parts=[dict(type="image_url",image_url=dict(url="data:image/png;base64,"+base64.b64encode(f.read_bytes()).decode())) for f in files]
        yield name,[user(parts+[dict(type="text",text=prompt)])],expected


def ask(base,key,messages):
    body=dict(model=bench.ALIASES["glimmer"],temperature=0,stream=True,reasoning_effort="high",
              reasoning_budget_tokens=0,max_tokens=6144,stream_options=dict(include_usage=True),messages=messages)
    start=time.perf_counter()
    first=finish=usage=None
    answer=""
    with bench.call(base,key,"/v1/chat/completions",body,timeout=480) as stream:
        for line in stream:
            if not line.startswith(b"data:"):
                continue
            if line[5:].strip()==b"[DONE]":
                break
            chunk=json.loads(line[5:])
            if "error" in chunk:
                raise RuntimeError(chunk["error"])
            usage=chunk.get("usage") or usage
            for choice in chunk.get("choices",[]):
                finish=choice.get("finish_reason") or finish
                d=choice.get("delta") or {}
                answer+=d.get("content") or ""
                if answer or d.get("reasoning_content") or d.get("reasoning"):
                    first=first or time.perf_counter()
    return dict(answer=answer,finish=finish,first=round(first-start,4),seconds=round(time.perf_counter()-start,4),
                tokens=usage["prompt_tokens"],output=usage["completion_tokens"])


def main(args):
    work=args.root.resolve()/str(args.k)
    work.mkdir(parents=True)
    name,sha=bench.PACKS["glimmer"]
    bench.PACKS["glimmer"]=(args.pack.resolve()/name,sha)
    opts=SimpleNamespace(model="glimmer",context=args.k*1024,data=args.data.resolve(),work=work,
                         wait=60,xhigh=False,paired_high=True,muse_lab=args.binary)
    meter=vision.Meter()
    binary=bench.muse_binary(args.binary)
    (work/"engine.sha").write_text(hashlib.sha256(binary.read_bytes()).hexdigest())
    def suite(base,key,model):
        proc=bench.psutil.Process(next(p.pid for p in bench.psutil.Process().children() if p.name().lower()=="muse.exe"))
        counts={}
        with (work/"answers.jsonl").open("x",encoding="utf8") as out:
            for name,msg,expected in turns(work):
                if name=="marca" and name not in counts:
                    meter.stage="preparacion"
                    with bench.call(base,key,"/vision/prepare",{}) as resp:
                        assert json.load(resp)["status"]=="ok"
                    time.sleep(2)
                counts[name]=counts.get(name,0)+1
                meter.stage=name+"-"+str(counts[name])
                sha=hashlib.sha256(json.dumps(msg,sort_keys=True).encode()).hexdigest()
                r=ask(base,key,msg)
                mem=proc.memory_info()
                r.update(case=meter.stage,sha=sha,ok=bench.score(r["answer"],expected) and r["finish"]=="stop",
                         rss=round(mem.rss/2**20,1),private=round(mem.private/2**20,1))
                print(json.dumps(r),file=out,flush=True)
                print(r["case"],r["tokens"],r["ok"],r["first"],r["seconds"],r["private"],flush=True)
        meter.stage="cierre"
    meter.run(work,opts,suite)


if __name__=="__main__":
    p=argparse.ArgumentParser()
    p.add_argument("root",type=Path)
    p.add_argument("k",type=int,choices=[96,128])
    for name in ("data","pack","binary"):
        p.add_argument("--"+name,type=Path,required=True)
    main(p.parse_args())
