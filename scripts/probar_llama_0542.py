"""Prueba local de los servidores de Gromi. Usa solo pesos existentes."""
import argparse
import json
import os
from pathlib import Path
import secrets
import socket
import subprocess
import time
import urllib.request


def run(root, data, device, name, version):
    gpu = device == "cuda"
    server = root / (f"llama-{version}-bin-win-" + ("cuda-13.5" if gpu else "cpu") + "-x64/llama-server.exe")
    weights = data / "models" / name
    if not weights.is_file():
        raise FileNotFoundError(weights)
    env = os.environ.copy()
    if gpu:
        env["PATH"] = str(data / "runtime/llama-inkling-cuda") + os.pathsep + env["PATH"]
    key = secrets.token_hex(24)
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    url = f"http://127.0.0.1:{port}"
    headers = {"Authorization": "Bearer " + key, "Content-Type": "application/json"}
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    args = [server, "--model", weights, "--alias", "gromi-chat", "--host", "127.0.0.1",
            "--port", str(port), "--api-key", key, "--no-ui", "--ctx-size", "8192", "--parallel", "1",
            "--no-repack", "--batch-size", "256", "--ubatch-size", "128", "--cache-ram", "0",
            "--temp", "0.7", "--top-p", "0.8", "--top-k", "20", "--threads", "4", "--threads-batch", "4",
            "--poll", "0", "--poll-batch", "0", "--n-gpu-layers", "99" if gpu else "0", "--reasoning", "off"]
    if gpu:
        args.extend(["--device", "CUDA0"])
    with (root / f"{name}-{device}.log").open("wb") as log:
        process = subprocess.Popen(args, env=env, stdout=log, stderr=log)
        try:
            deadline = time.monotonic() + 120
            while True:
                try:
                    with opener.open(urllib.request.Request(url + "/health", headers=headers), timeout=3):
                        break
                except OSError:
                    if process.poll() is not None or time.monotonic() >= deadline:
                        raise
                    time.sleep(.5)
            history = []
            for question, expected in [("Mi equipo se llama Bruma. Respondé solo el nombre.", "Bruma"),
                                       ("Respondé solo el resultado de 8 + 9.", "17"),
                                       ("¿Cómo se llama mi equipo? Solo el nombre.", "Bruma")]:
                history.append(dict(role="user", content=question))
                body = json.dumps(dict(model="gromi-chat", messages=history, temperature=0, max_tokens=64)).encode()
                with opener.open(urllib.request.Request(url + "/v1/chat/completions", body, headers), timeout=60) as r:
                    item = json.load(r)["choices"][0]
                answer = item["message"]["content"].strip()
                history.append(dict(role="assistant", content=answer))
                print(device, name, item["finish_reason"], answer == expected, repr(answer), flush=True)
        finally:
            if process.poll() is None:
                process.terminate()
                process.wait(timeout=15)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("data", type=Path)
    parser.add_argument("root", type=Path)
    parser.add_argument("device", choices=["cpu", "cuda"])
    parser.add_argument("--version", choices=["b13815","b13880","b13895"], default="b13880")
    args = parser.parse_args()
    for model in ("Qwen3-1.7B-Q4_K_M.gguf", "Qwen3-4B-Instruct-2507-Q4_K_M.gguf"):
        run(args.root.resolve(), args.data.resolve(), args.device, model, args.version)
