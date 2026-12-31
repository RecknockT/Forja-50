"""Agente v2 aislado. El intermediario solo fija el muestreo y registra metadatos."""
import base64
import difflib
import http.server
import json
import os
import secrets
import socket
import subprocess
import tempfile
import threading
import time
import urllib.request
import zipfile
from pathlib import Path

REV = "1cd11c78db27d55083018b6f1cdf6731775d9d0e"
BASALT = "5da01623425f8a602d93edf73fd7fd3ab6087c99"
QUESTION = """En el proyecto Basalt, leé el módulo Python que implementa logit_bias y su prueba de la API en serve/tests.
Sin ejecutar ni editar archivos, indicá en un único array JSON sin Markdown los cinco valores siguientes en orden.
Ruta relativa del módulo y ruta relativa de la prueba con /, valor de REQUEST_KEY, resultado textual exacto de engine_key(normalize({"12":1.25,"3":-99.99999},20)) incluyendo espacio inicial y mensaje de ValueError sin prefijos adicionales de normalize({"0":-100,"1":-100},2).
Usá solo glob, read y grep."""
EXPECTED = ["serve/api/logit_bias.py","serve/tests/test_logit_bias.py","_logit_bias",
            " logit_bias=3:-99.99999,12:1.25","logit_bias: it bans every token"]

def final_text(rows):
    """La API entrega los mensajes más recientes primero."""
    for row in rows:
        if row["type"]=="user":
            break
        if row["type"]=="assistant":
            return "".join(p.get("text","") for p in row.get("content",[]) if p["type"]=="text")
    return ""

def sessions(args,lab,base,key,out):
    model = lab.bench.ALIASES[args.model]
    class Relay(http.server.BaseHTTPRequestHandler):
        def log_message(self,*args):
            pass
        def do_POST(self):
            if self.path != "/v1/chat/completions" or self.headers.get("Authorization") != "Bearer "+key:
                return self.send_error(403)
            data = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
            data.pop("max_completion_tokens",None)
            data.update(temperature=0,reasoning_effort="xhigh",max_tokens=16384,reasoning_budget_tokens=0)
            with (out/"requests.jsonl").open("a") as log:
                print(json.dumps(dict(stream=data.get("stream"),messages=len(data["messages"]),
                      images=str(data["messages"]).count("data:image/"),tools=len(data.get("tools",[])))),file=log)
            try:
                response = lab.bench.call(base,key,self.path,data,timeout=240)
            except urllib.error.HTTPError as exc:
                response = exc
            with response:
                self.send_response(response.status)
                self.send_header("Content-Type",response.headers["Content-Type"])
                self.end_headers()
                for line in response:
                    self.wfile.write(line)

    with http.server.ThreadingHTTPServer(("127.0.0.1",0),Relay) as relay, tempfile.TemporaryDirectory(dir=out,ignore_cleanup_errors=True) as home:
        threading.Thread(target=relay.serve_forever,daemon=True).start()
        folder=Path(home)
        src=lab.ROOT.parent
        instruction=folder/"forja.md"
        text=(src/"src/MiIALocal.Core/AgentConfiguration.cs").read_text("utf8")
        instruction.write_text("\n".join(line.strip() for line in text.split('const string Instructions = """')[1].split('"""')[0].splitlines() if "ramas." not in line),encoding="utf8")
        permissions=[dict(action=a,resource="*",effect="deny" if a=="*" else "allow") for a in ("*","read","glob","grep","list","edit")]
        cfg=dict(model="local/"+model,default_agent="build",update="disable",share="disabled",
                 instructions=[str(instruction)],permissions=permissions,
                 policies=[dict(action="provider.use",resource="*",effect="deny"),dict(action="provider.use",resource="local",effect="allow")],
                 agents=dict(plan=dict(disabled=True),title=dict(model="local/"+model)),
                 providers=dict(local=dict(name="Forja 50",env=["FORJA_LOCAL_API_KEY"],
                 package="@opencode/ai/providers/openai-compatible",
                 settings=dict(baseURL=f"http://127.0.0.1:{relay.server_port}/v1"),
                 models={model:dict(name=model,modelID=model,capabilities=dict(tools=True,input=["text","image"],output=["text"]),
                                  limit=dict(context=98304,output=16384))})))
        env={k:v for k,v in os.environ.items() if k.upper() in ("PATH","SYSTEMROOT","COMSPEC","WINDIR","PATHEXT","PROCESSOR_ARCHITECTURE","NUMBER_OF_PROCESSORS")}
        for k in ("HOME","USERPROFILE","APPDATA","LOCALAPPDATA","TEMP","TMP","XDG_DATA_HOME","XDG_CACHE_HOME","XDG_CONFIG_HOME","XDG_STATE_HOME"):
            (folder/k).mkdir()
            env[k]=str(folder/k)
        password=secrets.token_hex(24)
        env.update(OPENCODE_PASSWORD=password,FORJA_LOCAL_API_KEY=key,OPENCODE_CONFIG_CONTENT=json.dumps(cfg),
                   OPENCODE_DISABLE_AUTOUPDATE="true",OPENCODE_DISABLE_DEFAULT_PLUGINS="true",OPENCODE_DISABLE_LSP_DOWNLOAD="true",
                   OPENCODE_DISABLE_SHARE="true",DO_NOT_TRACK="1",OTEL_SDK_DISABLED="true")
        with socket.socket() as sock:
            sock.bind(("127.0.0.1",0))
            port=sock.getsockname()[1]
        def api(route,payload=None):
            req=urllib.request.Request(f"http://127.0.0.1:{port}/api/"+route,None if payload is None else json.dumps(payload).encode(),
                {"Authorization":"Basic "+base64.b64encode(("opencode:"+password).encode()).decode(),"Content-Type":"application/json"})
            with urllib.request.build_opener(urllib.request.ProxyHandler({})).open(req,timeout=20) as r:
                return json.loads(r.read() or b"null")
        exe=args.data/"runtime/opencode-v2-2.6.7/opencode.exe"
        archive=out/"base.zip"
        subprocess.run(["git","archive","--format=zip","--output="+str(archive),REV],cwd=src,check=True)
        with zipfile.ZipFile(archive) as project, (out/"agent.log").open("wb") as log:
            with subprocess.Popen([exe,"serve","--hostname","127.0.0.1","--port",str(port)],cwd=folder,env=env,
                                  stdout=log,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW) as proc:
                try:
                    for i in range(90):
                        if proc.poll() is not None:
                            raise RuntimeError("Falló el agente")
                        try:
                            api("info")
                            break
                        except OSError:
                            time.sleep(.3)
                    for index,cases in enumerate([("historial","formatos"),("marcador","velocidad"),("vision",),("basalt",)]):
                        if args.only_basalt and cases != ("basalt",):
                            continue
                        root=out/f"proyecto{index}"
                        if cases == ("basalt",):
                            other=out/"basalt.zip"
                            subprocess.run(["git","archive","--format=zip","--output="+str(other),BASALT],
                                           cwd=lab.ROOT/"muse-src/third_party/basalt",check=True)
                            with zipfile.ZipFile(other) as archive2:
                                archive2.extractall(root)
                        else:
                            project.extractall(root)
                        route="session/"+api("session",dict(location=dict(directory=str(root)),title="Prueba de Forja"))["data"]["id"]
                        for case in cases:
                            if case=="basalt":
                                payload=dict(text=QUESTION)
                            elif case=="vision":
                                payload=dict(text=lab.QUESTION,files=[dict(name=p.name,uri="data:image/png;base64,"+base64.b64encode(p.read_bytes()).decode()) for p in lab.IMAGES])
                            else:
                                payload=dict(text=lab.EDITS[case][1]+" Aplicá el cambio con edit. Solo tenés read, glob, grep, list y edit. No ejecutes comandos ni cambies otros archivos. Cuando termines respondé LISTO.")
                            before=api(route+"/message?limit=1&order=desc")["data"]
                            start=time.monotonic()
                            api(route+"/prompt",payload)
                            rows=[]
                            timed_out=False
                            while time.monotonic()-start<240:
                                time.sleep(.5)
                                rows=api(route+"/message?limit=100&order=desc")["data"]
                                if rows and rows[0]["type"]=="idle" and rows[:1]!=before:
                                    break
                            else:
                                timed_out=True
                            parts=[]
                            for row in rows:
                                if row["type"]=="user":
                                    break
                                if row["type"]=="assistant":
                                    parts.extend(row.get("content",[]))
                            answer=final_text(rows)
                            tools=[(p.get("name"),p.get("state",{}).get("status")) for p in parts if p["type"]=="tool"]
                            result=dict(case=case,seconds=round(time.monotonic()-start,2),tools=tools,
                                        status="timeout" if timed_out else rows[0].get("outcome"),answer=answer[:600])
                            if case in ("vision","basalt"):
                                result["ok"]=lab.bench.score(answer,lab.EXPECTED if case=="vision" else EXPECTED)
                            else:
                                target=lab.EDITS[case][0]
                                old=project.read(target).decode("utf8").splitlines()
                                new=(root/target).read_text("utf8").splitlines()
                                patch="\n".join(difflib.unified_diff(old,new,target,target,lineterm=""))
                                (out/f"{case}.diff").write_text(patch,encoding="utf8")
                                result["changed"]=bool(patch)
                            (out/f"{case}.json").write_text(json.dumps(result,ensure_ascii=False),encoding="utf8")
                            print(case,result["seconds"],len(tools),result.get("changed",result.get("ok")),str(result["status"])[:90],flush=True)
                            if timed_out:
                                raise TimeoutError(case)
                finally:
                    proc.kill()
                    relay.shutdown()
