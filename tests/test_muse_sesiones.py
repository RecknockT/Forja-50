import runpy
import unittest
from pathlib import Path

final_text = runpy.run_path(str(Path(__file__).resolve().parents[1]/"scripts/muse_opencode.py"))["final_text"]

class Sesiones(unittest.TestCase):
    def test_separa_avances(self):
        rows = [{"type":"idle"},
                {"type":"assistant","content":[{"type":"text","text":"["},{"type":"text","text":"1]"}]},
                {"type":"assistant","content":[{"type":"text","text":"Buscando"},{"type":"tool"}]},
                {"type":"user"}]
        self.assertEqual(final_text(rows),"[1]")

    def test_no_recicla_respuestas(self):
        self.assertEqual(final_text([{"type":"idle"},{"type":"user"},
                        {"type":"assistant","content":[{"type":"text","text":"anterior"}]}]),"")

if __name__=="__main__":
    unittest.main()
