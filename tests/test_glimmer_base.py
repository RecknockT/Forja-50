"""Verifica que la matriz detecte una recaída aunque la respuesta final sea exacta."""
from pathlib import Path
import runpy
import unittest


validate = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/comparar_glimmer_base.py"))["validate"]


class VisualRegression(unittest.TestCase):
    def setUp(self):
        self.rows = [
            dict(variante=v, contexto=k, paso=i, historial=h, reintentos=int(v == "publico"),
                 temporal_mib=36.6 if v in ("corregido", "publico") and h == "real" else 0,
                 reubicacion=int(v == "corregido" and h == "real"))
            for v in ("corregido", "base", "publico", "sin_prestamo")
            for h in (("real", "mixto") if v == "corregido" else ("real",))
            for k in (96, 128) for i in (1, 2, 3)]

    def test_matrix(self):
        validate(self.rows)
        for rows in (self.rows[1:], self.rows + self.rows[:1]):
            with self.assertRaises(ValueError):
                validate(rows)

    def test_retry_or_missing_overlap(self):
        for key, value in (("reintentos", 1), ("reubicacion", 0), ("temporal_mib", 0)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                validate([{**self.rows[0], key: value}] + self.rows[1:])

    def test_control_must_not_reuse_scratch(self):
        self.rows[-1]["temporal_mib"] = 36.6
        with self.assertRaises(ValueError):
            validate(self.rows)
