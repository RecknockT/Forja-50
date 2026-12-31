"""Auditoría sin ejecutar código generado. Requiere los resultados de Verificar-Muse."""
import argparse
import csv
import json
from pathlib import Path
import sys
import zipfile

CASES = ("historial","formatos","marcador","velocidad","vision","basalt")
FILES = {"src/MiIALocal.Desktop/Workspace/Chat.js"}
ALLOWED = [FILES | {"src/MiIALocal.Core/VisualAnimation.cs"},FILES | {"src/MiIALocal.Core/Scoreboard.cs"},set(),set()]

def audit(folder):
    for i,allowed in enumerate(ALLOWED):
        root = folder/f"proyecto{i}"
        with zipfile.ZipFile(folder/("basalt.zip" if i==3 else "base.zip")) as project:
            names = {item.filename for item in project.infolist() if not item.is_dir()}
            found = {p.relative_to(root).as_posix() for p in root.rglob("*") if p.is_file()}
            changed = names ^ found
            for name in names & found:
                if (root/name).read_bytes()!=project.read(name):
                    changed.add(name)
            if changed - allowed:
                raise ValueError(f"Cambios fuera de alcance en {root}: {sorted(changed-allowed)}")

def rows(folder):
    audit(folder)
    for case in (*CASES,"vision0","vision1","vision2"):
        data = json.loads((folder/f"{case}.json").read_text("utf8"))
        checks = passed = ""
        if case in CASES[:4]:
            tests = json.loads((folder/f"{case}.test.json").read_text("utf-8-sig"))
            checks = tests["checks"]
            passed = max(0,checks-len(tests["failures"]))
            ok = data["changed"] and checks>0 and not tests["failures"]
        else:
            ok = data["ok"]
        tools = data.get("tools",[])
        if case in CASES:
            ok = ok and data["status"]=="succeeded"
        yield [folder.name,case,data["seconds"],len(tools),sum(t[1]!="completed" for t in tools),passed,checks,int(ok)]

if __name__=="__main__":
    parser=argparse.ArgumentParser()
    parser.add_argument("folder",type=Path)
    parser.add_argument("--model",choices=("qwen","glimmer"))
    args=parser.parse_args()
    writer=csv.writer(sys.stdout,lineterminator="\n")
    writer.writerow(["modelo","tarea","segundos","herramientas","errores_herramientas","controles_ok","controles","exito"])
    for name in ((args.model,) if args.model else ("qwen","glimmer")):
        writer.writerows(rows(args.folder/name))
