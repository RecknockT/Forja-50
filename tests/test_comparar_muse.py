"""Pruebas sin pesos, procesos de inferencia ni acceso de red."""
import importlib.util
import itertools
import json
import sqlite3
import tempfile
from pathlib import Path
import unittest
from unittest.mock import patch
from io import BytesIO

spec = importlib.util.spec_from_file_location("comparar", Path(__file__).resolve().parents[1] / "scripts/comparar_muse.py")
bench = importlib.util.module_from_spec(spec)
spec.loader.exec_module(bench)


class Comparacion(unittest.TestCase):
    def test_motor_aislado(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            runtime = root / "runtime"
            installed, default, options = bench.basalt_launcher(runtime)
            self.assertEqual(options, {})
            self.assertEqual(default[2:], ["-m", "serve.server"])
            self.assertTrue(installed.is_relative_to(runtime))
            lab = root / "artifacts" / "lab"
            (lab / "serve").mkdir(parents=True)
            (lab / "serve/server.py").touch()
            with patch.object(bench, "ROOT", lab.parent):
                cwd, command, extra = bench.basalt_launcher(runtime, lab)
                self.assertEqual(cwd, lab.resolve())
                self.assertEqual(default[0], command[0])
                self.assertEqual(extra, {"adapt-swaps": 24})
                self.assertNotIn("_remember", command[-1])
                _, measured, _ = bench.basalt_launcher(runtime, lab, measure_images=True)
                self.assertIn("visual_embedding_sha256=", measured[-1])
                compile(measured[-1], "prueba_vision", "exec")
                self.assertEqual(bench.basalt_launcher(runtime, measure_images=True)[1], default)
                with self.assertRaises(ValueError):
                    bench.basalt_launcher(runtime, runtime)
                with self.assertRaises(ValueError):
                    bench.basalt_launcher(runtime, lab / "missing")

    def test_niveles_con_contexto_largo(self):
        for effort in ("low", "medium", "high", "xhigh", None):
            with self.subTest(effort=effort), patch.object(bench, "call", return_value=BytesIO()) as call:
                with self.assertRaisesRegex(RuntimeError, "Flujo incompleto"):
                    bench.measure("url", "key", "glimmer" if effort else "qwen", "prueba",
                                  effort=effort, output_limit=16384, budget=None if effort else 2048)
                body = call.call_args.args[3]
                self.assertEqual(body["max_tokens"], 16384)
                self.assertEqual(body["reasoning_budget_tokens"], 0 if effort else 2048)
                if effort:
                    self.assertEqual(body["reasoning_effort"], effort)
                else:
                    self.assertNotIn("reasoning_effort", body)

    def test_xhigh_sin_limite_independiente(self):
        for model in bench.ALIASES:
            with patch.object(bench, "call", return_value=BytesIO()) as call:
                with self.assertRaises(RuntimeError):
                    bench.measure("url", "key", model, "prueba", xhigh=True)
                request = call.call_args.args[3]
                self.assertEqual(request["reasoning_effort"], "xhigh")
                self.assertEqual(request["reasoning_budget_tokens"], 0)
                self.assertEqual(request["max_tokens"], 16384)
                self.assertEqual(request["temperature"], 0)

    def test_ventanas(self):
        prompt, expected = bench.HARD["ventanas"]
        db = sqlite3.connect(":memory:")
        try:
            rows = db.execute(prompt.split("\n", 1)[1])
            self.assertEqual([list(row) for row in rows], expected)
        finally:
            db.close()

    def test_programa_minimo(self):
        # BFS con sucesores ordenados, sin ejecutar texto de los modelos.
        queue = [(1, 2, "")]
        for x, y, program in queue:
            if (x, y) == (37, 23):
                self.assertEqual(program, bench.HARD["bytecode"][1])
                return
            if len(program) < 7:
                for op, (a, b) in zip("ABCD", [(x+y, y), (x, x+y), (y, x), (2*x, y)]):
                    queue.append((a, b, program + op))
        self.fail("Sin programa")

    def test_restricciones(self):
        solutions = []
        for order in itertools.permutations("ABCDEFG"):
            a, b, c, d, e, f, g = map(order.index, "ABCDEFG")
            if a < d < f and abs(c-f) == 2 and e < b and c < g < b and abs(a-e) > 1 and e % 2 == 0:
                solutions.append("".join(order))
        self.assertEqual(solutions, bench.HARD["turnos"][1])
        costs = dict(zip("ABCDEFGHIJ", [6, 4, 7, 3, 8, 5, 6, 4, 5, 9]))
        gains = dict(zip(costs, [14, 9, 17, 10, 16, 13, 18, 12, 8, 22]))
        valid = {}
        for subset in itertools.combinations(costs, 4):
            s = set(subset)
            if {"A", "C"} <= s or not s.intersection("EH") or sum(map(costs.get, s)) > 22:
                continue
            if ("G" in s and "B" not in s) or ("D" in s and "I" not in s):
                continue
            valid["".join(subset)] = sum(map(gains.get, s))
        self.assertEqual([k for k in valid if valid[k] == max(valid.values())], bench.HARD["seleccion"][1])

    def test_conteo(self):
        strings = (format(i, "012b") for i in range(3, 4096, 7))
        total = sum(s.count("1") == 5 and "111" not in s and s[0] != s[-1] for s in strings)
        self.assertEqual(total, bench.HARD["conteo"][1])

    def test_exige_json_exacto(self):
        self.assertTrue(bench.score('{"b":1,"a":2}', {"a": 2, "b": 1}))
        for invalid in ('{"respuesta":2}', 'dos', '2\nNota', '"2"'):
            self.assertFalse(bench.score(invalid, 2))
        self.assertFalse(bench.score("true", 1))
        self.assertEqual(bench.CASES["log"][1], [-6, 7, 9])

    def test_mismo_prompt_y_sin_guardar_razonamiento(self):
        chunks = [
            {"choices": [{"delta": {"role": "assistant"}}]},
            {"choices": [{"delta": {"reasoning_content": "interno"}}]},
            {"choices": [{"delta": {"content": "42"}, "finish_reason": "stop"}]},
            {"usage": {"completion_tokens": 5, "prompt_tokens": 4}, "choices": []},
        ]
        stream = b"".join(b"data: " + json.dumps(c).encode() + b"\n\n" for c in chunks)
        bodies = []
        for model in bench.ALIASES:
            with patch.object(bench, "call", return_value=BytesIO(stream + b"data: [DONE]\n")) as call:
                with patch.object(bench.time, "perf_counter", side_effect=[1, 2, 3, 4]):
                    result = bench.measure("url", "key", model, "prueba")
                body = call.call_args.args[3].copy()
                del body["model"]
                bodies.append(body)
                self.assertEqual(result["answer"], "42")
                self.assertNotIn("interno", str(result))
                self.assertEqual((result["first_s"], result["visible_s"], result["seconds"]), (1, 2, 3))
        self.assertEqual(*bodies)

    def test_no_acepta_flujo_truncado(self):
        with patch.object(bench, "call", return_value=BytesIO(b"data: {}\n")):
            with self.assertRaises(RuntimeError):
                bench.measure("url", "key", "glimmer", "prueba")

    def test_rechaza_3090_y_portatiles(self):
        for gpu in ("3090", "5080 Laptop GPU", "5070"):
            with patch.object(bench.subprocess, "check_output", return_value=f"NVIDIA GeForce RTX {gpu}, 16000"):
                with self.assertRaises(RuntimeError):
                    bench.gpu_free()


if __name__ == "__main__":
    unittest.main()
