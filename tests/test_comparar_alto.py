import io
import json
from pathlib import Path
import runpy
import unittest
from unittest.mock import patch


comparison = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/comparar_alto.py"))


class ComparacionAlta(unittest.TestCase):
    def test_mismas_consultas_y_repeticiones(self):
        jobs = list(comparison["jobs"]())
        self.assertEqual(len(jobs), 22)
        self.assertEqual(len(set(job[0] for job in jobs)), 22)
        self.assertEqual(jobs[16][2], jobs[17][2])
        self.assertEqual(jobs[18][2], jobs[19][2])
        self.assertEqual(jobs[20][2].replace("PlaybackReserveMiB = 512", "PlaybackReserveMiB = 617", 1), jobs[21][2])

    def test_nivel_de_herramientas(self):
        lab = comparison["mem"]["lab"]
        for model, budget in (("qwen", 4096), ("glimmer", 0)):
            with patch.object(lab["bench"], "call", return_value=io.BytesIO(b"{}")) as call:
                lab["ask"]("local", "", model, [], lab["TOOLS"], alto=True)
            request = call.call_args.args[3]
            self.assertEqual(request["reasoning_budget_tokens"], budget)
            self.assertEqual(request["reasoning_effort"], "high")
            self.assertEqual(request["max_tokens"], 6144)

    def test_formato_estricto(self):
        evaluate = comparison["evaluate"]
        checks, valid = evaluate(dict(finish="stop", answer='[1,2,"fuera de lugar"]'), "edicion", [1, 2])
        self.assertEqual(checks, [True, True])
        self.assertFalse(valid)
        self.assertEqual(evaluate(dict(finish="stop", answer='"42"'), "razonamiento", [42])[0], [False])
        self.assertEqual(evaluate(dict(finish="length", answer=json.dumps(42)), "razonamiento", [42])[0], [False])
