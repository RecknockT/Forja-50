"""Cambios en caliente del adaptador sin cargar el modelo ni abrir un servidor."""
import json
import os
from pathlib import Path
import runpy
import tempfile
from types import SimpleNamespace
import unittest
from unittest.mock import patch


class ReasoningTest(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.settings = Path(folder.name) / "settings.json"
        profiles = [{"Effort": effort, "Budget": budget} for effort, budget in
                    [("low", 1024), ("", 2048), ("high", 4096), ("xhigh", 0)]]
        routes = SimpleNamespace(_openai=lambda handler, req: req)
        module = SimpleNamespace(ChatRoutes=routes)
        with patch.dict("sys.modules", {"serve.handler_chat": module}), patch("runpy.run_module"), \
                patch.dict(os.environ, FORJA_PREFIX_DIR=folder.name, FORJA_REASONING=json.dumps(profiles)):
            runpy.run_path(str(Path(__file__).parents[1] / "src/MiIALocal.Core/basalt_chat.py"))
        env = patch.dict(os.environ, FORJA_SETTINGS=str(self.settings))
        env.start()
        self.addCleanup(env.stop)
        self.chat = routes._openai

    def request(self, sid, role):
        handler = SimpleNamespace(headers={"x-opencode-session-id": sid})
        data = {"messages": [{"role": role, "content": "test"}], "tools": [{}]}
        result = self.chat(handler, data)
        self.assertNotIn("reasoning_effort", data)
        return result.get("reasoning_effort"), result["reasoning_budget_tokens"]

    def test_next_turn_and_independent_sessions(self):
        self.assertEqual(self.request("ses_A", "user"), (None, 2048))
        self.settings.write_text('{"ReasoningLevel":3}')
        self.assertEqual(self.request("ses_A", "tool"), (None, 2048))
        self.assertEqual(self.request("ses_B", "user"), ("xhigh", 0))
        self.assertEqual(self.request("ses_A", "user"), ("xhigh", 0))
        self.settings.write_text('{"ReasoningLevel":0}')
        self.assertEqual(self.request("ses_A", "user"), ("low", 1024))
        self.assertEqual(self.request("ses_B", "tool"), ("xhigh", 0))
        self.settings.write_text('{"ReasoningLevel":2}')
        self.assertEqual(self.request("", "user"), ("high", 4096))

    def test_invalid_settings_fall_back_to_standard(self):
        for value in ("{}", "{", "null", '{"ReasoningLevel":-1}', '{"ReasoningLevel":true}'):
            self.settings.write_text(value)
            self.assertEqual(self.request("ses_A", "user"), (None, 2048))


if __name__ == "__main__":
    unittest.main()
