import importlib.util
import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location("lab", Path(__file__).resolve().parents[1] / "scripts/muse_proyectos.py")
lab = importlib.util.module_from_spec(spec)
spec.loader.exec_module(lab)


class Herramientas(unittest.TestCase):
    def test_edicion_acotada(self):
        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            for path in ("uno", "dos"):
                (root/path).write_text("abc\nxyz\nabc")
            read = set()

            def invoke(name, path, **args):
                return lab.invoke(root, ["uno", "dos"], "uno", name, dict(ruta=path, **args), read)

            with self.assertRaises(ValueError):
                invoke("leer", "../uno")
            with self.assertRaises(ValueError):
                invoke("editar", "uno", antes="xyz", despues="Z")
            for path in ("uno", "dos"):
                invoke("leer", path)
            with self.assertRaises(ValueError):
                invoke("editar", "dos", antes="xyz", despues="Z")
            with self.assertRaises(ValueError):
                invoke("editar", "uno", antes="abc", despues="Z")
            invoke("editar", "uno", antes="xyz", despues="Z")
            self.assertEqual(invoke("leer", "uno"), "abc\nZ\nabc")
            self.assertEqual(invoke("leer", "dos"), "abc\nxyz\nabc")

    def test_consulta_requiere_las_dos_lecturas(self):
        def response(calls):
            return dict(choices=[dict(message=dict(content=json.dumps(lab.READS["memoria"][1]),
                                                  tool_calls=calls), finish_reason="stop")],
                        usage=dict(completion_tokens=3))

        with TemporaryDirectory() as tmp:
            root = Path(tmp)
            calls = []
            for path in (lab.BASALT, lab.PLANNER):
                (root/path).parent.mkdir(parents=True, exist_ok=True)
                (root/path).write_text("perfil")
                calls.append(dict(id=path, function=dict(name="leer", arguments=json.dumps(dict(ruta=path)))))
                trace = dict(turns=0, tokens=0, calls=[])
                with patch.object(lab, "ask", side_effect=[response(calls), response([])]):
                    lab.episode("", "", "qwen", "memoria", root, trace)
                self.assertEqual(trace["ok"], len(calls) == 2)


if __name__ == "__main__":
    unittest.main()
