"""Pruebas del adaptador sin motor ni GPU."""
import importlib.util
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch


class AdapterTest(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        path = Path(__file__).resolve().parents[1] / "src/MiIALocal.Core/basalt_chat.py"
        spec = importlib.util.spec_from_file_location("adapter", path)
        self.module = importlib.util.module_from_spec(spec)
        routes = SimpleNamespace(_openai=lambda _, req: req)
        fake = SimpleNamespace(ChatRoutes=routes)
        with patch.dict(sys.modules, {"serve.handler_chat": fake}), patch("runpy.run_module"), patch.dict(
            "os.environ", {"FORJA_PREFIX_DIR": tmp.name}
        ):
            spec.loader.exec_module(self.module)
        self.module.protect = lambda data, decrypt=False: data
        self.handler = SimpleNamespace(headers={"x-opencode-session-id": "ses_one"},
                                       _json=lambda code, data: code)
        self.request = dict(model="qwen4", tools=[{"name": "read"}], messages=[
            {"role": "system", "content": "instrucciones"},
            {"role": "user", "content": "¿Entendés bien el español?"}], reasoning_budget_tokens=2048)

    def test_greeting(self):
        response = self.module.chat(self.handler, self.request)
        self.assertNotIn("tools", response)
        self.assertEqual(response["reasoning_budget_tokens"], 2048)
        self.assertEqual(response["messages"], self.request["messages"])
        self.assertIn("tools", self.request)

    def test_preserve_tools(self):
        self.assertFalse(self.module.brief_greeting(dict(self.request, tool_choice="required")))
        for content in ("Hola, corregí el archivo", "¿Hablás español? Leé mi proyecto", [{"type": "image_url"}]):
            self.request["messages"][-1]["content"] = content
            self.assertIn("tools", self.module.chat(self.handler, self.request))
        self.request["messages"].append({"role": "user", "content": "hola"})
        self.assertIn("tools", self.module.chat(self.handler, self.request))

    def test_template(self):
        self.module.chat(self.handler, self.request)
        self.handler.headers.update({"x-opencode-session-id": "ses_two", "X-Forja-Preload": "1",
                                     "X-Forja-Template": "ses_one"})
        empty = dict(model="qwen4", messages=[{"role": "user", "content": "."}])
        warm = self.module.chat(self.handler, empty)
        self.assertEqual(warm["messages"], [self.request["messages"][0], *empty["messages"]])
        self.assertEqual(warm["tools"], self.request["tools"])
        self.assertEqual(warm["max_tokens"], 1)
        self.handler.headers["X-Forja-Template"] = "../ses_one"
        self.assertEqual(self.module.chat(self.handler, empty), 400)
        del self.handler.headers["X-Forja-Preload"]
        self.assertEqual(self.module.chat(self.handler, empty), empty)


if __name__ == "__main__":
    unittest.main()
