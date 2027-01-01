"""Serie finita. El motor solo recibe resultados de pruebas externas revisadas."""
import argparse
import csv
import difflib
import hashlib
import json
from pathlib import Path
import runpy
import subprocess
import time
from types import SimpleNamespace

HERE = Path(__file__).resolve().parent
pair = runpy.run_path(str(HERE / "comparar_alto.py"))
bench, lab = pair["bench"], pair["mem"]["lab"]
REV = pair["kv"]["code"]["REV"]
COUNTS = dict(historial=6, velocidad=19, formatos=28, marcador=32, largo=19)


def save(path, data):
    temporary = path.with_suffix(".tmp")
    temporary.write_text(json.dumps(data, ensure_ascii=False), encoding="utf8")
    temporary.replace(path)


def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def attempt(base, key, model, case, work, prev, feedback, prompt, expected, k):
    long = case == "largo"
    target = "candidate.js" if long else lab["EDITS"][case][0]
    source = work / target
    if not long:
        for path in {lab["CHAT"],lab["BASALT"],lab["PLANNER"],*(item[0] for item in lab["EDITS"].values())}:
            (work/path).parent.mkdir(parents=True,exist_ok=True)
            (work/path).write_bytes(subprocess.check_output(["git","show",REV+":"+path],cwd=HERE.parent))
        original = source.read_bytes()
        source.write_bytes(original if prev is None else (prev / target).read_bytes())
    note = ("\nCorregí el intento anterior. Diagnóstico de la verificación: " + feedback) if feedback else ""
    start = time.perf_counter()
    errors = []
    if long:
        r = bench.measure(base,key,model,prompt+note,effort="high",budget=4096 if model=="qwen" else None,
                          output_limit=6144, timeout=480)
        if r["prompt"]+6144 > k*1024:
            raise ValueError("Entrada demasiado extensa")
        checks, shape = pair["evaluate"](r,"edicion",expected)
        errors = [f"campo {i}" for i,ok in enumerate(checks,1) if not ok]
        if shape:
            source.write_text(json.loads(r["answer"])[5],encoding="utf8",newline="\n")
        else:
            errors.append("Se requieren seis elementos y la función en el sexto")
    else:
        r = dict(turns=0,tokens=0,calls=[],ok=None)
        edits = lab["episode"].__globals__["EDITS"]
        original_task = edits[case]
        edits[case] = (target, original_task[1]+note)
        try:
            lab["episode"](base,key,model,case,work,r,alto=True)
        finally:
            edits[case] = original_task
        if source.read_bytes() == original:
            errors.append("Falta un cambio efectivo")
    elapsed = time.perf_counter()-start
    save(work/"response.json",r)
    testing = source.exists() and (long or source.read_bytes()!=original)
    if testing:
        before = [] if long else original.decode("utf8").splitlines()
        diff = difflib.unified_diff(before,source.read_text(encoding="utf8").splitlines(),n=1)
        (work/"review.diff").write_text("\n".join(diff),encoding="utf8")
        sha = digest(source)
        save(work/"pending.json",dict(file=target,sha=sha,case=case))
        print("Revisar",work.name,round(elapsed,2),errors,flush=True)
        limit = time.monotonic()+900
        while not (work/"result.json").exists():
            if time.monotonic()>limit:
                raise TimeoutError(work)
            time.sleep(.25)
        test=json.loads((work/"result.json").read_bytes())
        if digest(source)!=sha or test["sha"]!=sha:
            raise ValueError("Candidato modificado")
        errors.extend(test["failures"])
        if test["checks"]!=COUNTS[case] and not test["failures"]:
            raise ValueError("Número de pruebas incorrecto")
    else:
        test=dict(seconds=0,checks=0,failures=[])
    calls=r.get("calls",[])
    return dict(modelo=model,k=k,tarea=case,motor_s=round(elapsed,4),test_s=test["seconds"],
                turnos=r.get("turns",1),llamadas=len(calls),errores=sum(not c["ok"] for c in calls),
                entrada=r.get("prompt",""),salida=r["tokens"],fin=r["finish"],
                pruebas=test["checks"],fallos_test=len(test["failures"]),exito=int(not errors),
                diagnostico=" | ".join(errors)[:1200])


def run(model,k,data,root,optimized=False, *, binary_dir=None, edits_only=False):
    root=root.resolve()
    if not root.is_relative_to(bench.ROOT.resolve()):
        raise ValueError("Usar artifacts")
    folder=root/f"{model}-{k}"
    folder.mkdir(parents=True)
    args=SimpleNamespace(model=model,data=data.resolve(),context=k*1024,wait=60,work=folder,
                         serie_basalt=model=="qwen",checkpoint_mib=None,paired_high=True,xhigh=False,
                         muse_lab=binary_dir or bench.ROOT/("muse-optimized" if optimized else "muse-direct-tools"))
    engine=bench.muse_binary(args.muse_lab) if model=="glimmer" else bench.basalt_launcher(data/"runtime")[0]/"bin/basalt.exe"
    _,_,prompt,expected=next(j for j in pair["jobs"]() if j[0]=="edicion-high-inicial")
    save(folder/"profile.json",dict(rev=REV,engine=digest(engine),pack=bench.PACKS[model][1],effort="high",
                                    sha=hashlib.sha256(prompt.encode()).hexdigest(),context=k*1024))

    def suite(base,key,model):
        tasks = [case for case in COUNTS if not edits_only or case != "largo"]
        for case in tasks:
            prev, feedback, total = None,"",0
            for n in range(1,4):
                work=folder/f"{case}-{n}"
                work.mkdir()
                row=attempt(base,key,model,case,work,prev,feedback,prompt,expected,k)
                total+=row["motor_s"]+row["test_s"]
                row.update(intento=n,acumulado_s=round(total,4))
                save(work/"row.json",row)
                print(case,n,row["acumulado_s"],row["exito"],row["diagnostico"][:110],flush=True)
                if row["exito"]:
                    break
                feedback=row["diagnostico"][:200 if case=="largo" else 1200]
                prev=work
        save(folder/"complete.json",tasks)
    bench.run(args,suite)


def report(root,out):
    rows=[]
    engines={}
    prompt=next(j for j in pair["jobs"]() if j[0]=="edicion-high-inicial")[2]
    for model in ("qwen","glimmer"):
        for k in (96,128):
            folder=root/f"{model}-{k}"
            profile=json.loads((folder/"profile.json").read_bytes())
            if (profile["sha"]!=hashlib.sha256(prompt.encode()).hexdigest() or profile["rev"]!=REV
                    or profile["pack"]!=bench.PACKS[model][1] or profile["context"]!=k*1024
                    or profile["effort"]!="high" or engines.setdefault(model,profile["engine"])!=profile["engine"]):
                raise ValueError("Perfil inesperado")
            if json.loads((folder/"complete.json").read_bytes())!=list(COUNTS):
                raise ValueError(folder)
            for case in COUNTS:
                total=0
                for n in range(1,4):
                    work=folder/f"{case}-{n}"
                    row=json.loads((work/"row.json").read_bytes())
                    total+=row["motor_s"]+row["test_s"]
                    if (row["modelo"],row["k"],row["tarea"],row["intento"],row["acumulado_s"])!=(
                            model,k,case,n,round(total,4)):
                        raise ValueError(work)
                    if (work/"pending.json").exists():
                        pending=json.loads((work/"pending.json").read_bytes())
                        test=json.loads((work/"result.json").read_bytes())
                        if (digest(work/pending["file"])!=pending["sha"] or test["sha"]!=pending["sha"]
                                or test["seconds"]!=row["test_s"] or len(test["failures"])!=row["fallos_test"]):
                            raise ValueError(work)
                    if row["exito"] and (row["diagnostico"] or row["pruebas"]!=COUNTS[case] or row["fallos_test"]):
                        raise ValueError(work)
                    rows.append(row)
                    if row["exito"]:
                        break
    with out.open("x",encoding="utf8",newline="") as f:
        w=csv.DictWriter(f,fieldnames=rows[0],lineterminator="\n")
        w.writeheader()
        w.writerows(rows)


if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("root",type=Path)
    parser.add_argument("--data",type=Path)
    parser.add_argument("--report",type=Path)
    parser.add_argument("--optimized",action="store_true")
    parser.add_argument("--model",choices=["glimmer","qwen"])
    parser.add_argument("--k",type=int,choices=[96,128])
    args=parser.parse_args()
    if args.report:
        report(args.root,args.report)
    else:
        run(args.model,args.k,args.data,args.root,args.optimized)
