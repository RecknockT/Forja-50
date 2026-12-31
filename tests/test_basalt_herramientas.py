import hashlib
import json
from pathlib import Path
import runpy
import tempfile
import unittest
from unittest.mock import patch


scripts = Path(__file__).resolve().parents[1] / "scripts"
lab = runpy.run_path(str(scripts / "muse_proyectos.py"))
runner = runpy.run_path(str(scripts / "basalt_herramientas.py"))
score_values = runner["score_values"]
daily_rows = runpy.run_path(str(scripts / "resumir_perfil_diario.py"))["rows"]


class ComparacionDiaria(unittest.TestCase):
    def test_esquema_de_capturas_sin_valores_esperados(self):
        shape = daily_rows.__globals__["visual_shape"]
        schema = lab["vision_format"]()["json_schema"]["schema"]
        self.assertEqual(schema["type"], "object")
        schema = schema["properties"]["capturas"]
        values = json.loads(json.dumps(lab["EXPECTED"]))
        unwrap = lab["unwrap_vision"]
        self.assertEqual(json.loads(unwrap(json.dumps(dict(capturas=values)))), values)
        for invalid in ("[]", "mal", '{"capturas":[],"extra":1}'):
            self.assertEqual(unwrap(invalid), "")
        self.assertTrue(shape(json.dumps(values), schema))
        values[0][3] = "otra placa"
        self.assertTrue(shape(json.dumps(values), schema))
        for value in ("2", True, None):
            values[0][0] = value
            self.assertFalse(shape(json.dumps(values), schema))
        self.assertFalse(shape(json.dumps(values[:2]), schema))
        self.assertFalse(shape("sin JSON", schema))

    def test_compara_solicitudes_visuales(self):
        digest = daily_rows.__globals__["visual_request_digest"]
        def image(value):
            return dict(case="vision", turns=1, request_hashes=[dict(body=value*64, normalized=value*64)])
        self.assertEqual(digest([image("a"), image("a")]), "a"*64)
        self.assertIsNone(digest([dict(case="vision")]))
        for bad in ([image("a")], [image("a"), image("b")], [image("a"), dict(case="vision", turns=1)]):
            with self.assertRaises(ValueError):
                digest(bad)

    def test_ciclo_visual_exige_una_carga_por_periodo(self):
        validate = daily_rows.__globals__["verify_media_sequence"]
        def events(count, idle):
            return dict(cargas=count, liberaciones=[["idle", "300.2"]] if idle else [])
        data = [dict(protocolo="completa", perfil="qwen", case=case, antes=events(a, i >= 4),
                     despues=events(b, i >= 4)) for i, (case, a, b) in enumerate([
                         ("memoria", 0, 0), ("vision", 0, 1), ("vision", 1, 1),
                         ("memoria", 1, 1), ("vision", 1, 2), ("memoria", 2, 2)])]
        icon = scripts.parent/"src/MiIALocal.Desktop/Assets/logo.png"
        with self.assertRaises(ValueError):
            validate(data, events(2, True))
        data[4]["icono_sha"] = hashlib.sha256(icon.read_bytes()).hexdigest()
        validate(data, events(2, True))
        for bad in (data[:-1], [dict(data[0], despues=events(1, False)), *data[1:]],
                    [*data[:4], dict(data[4], antes=events(1, False)), data[-1]]):
            with self.assertRaises(ValueError):
                validate(bad, events(2, True))

    def test_vision_diferida_rechaza_precarga_reinicio_y_expiracion_temprana(self):
        with tempfile.TemporaryDirectory() as tmp:
            work = Path(tmp)
            log = work/".cache/basalt/ensayo/engine.log"
            log.parent.mkdir(parents=True)
            start = "vision deferred until first image\n"
            ready = "deferred vision ready: 864 MiB in 599.4 ms\n"
            release = "deferred vision released: idle after 300.1 s\n"
            log.write_text(start + ready + release + ready)
            events = runner["media_events"](work)
            self.assertEqual(events["memoria_mib"], [864, 864])
            self.assertEqual(events["liberaciones"], [("idle", "300.1")])
            log.write_text(start + ready + release.replace("idle after 300.1", "RAM pressure after 4.1"))
            self.assertEqual(runner["media_events"](work)["liberaciones"], [("RAM pressure", "4.1")])
            for invalid in ("", start * 2, start + "image encoder staged:", start + ready + release.replace("300", "299")):
                log.write_text(invalid)
                with self.assertRaises(ValueError):
                    runner["media_events"](work)

    def test_residencia_y_vision_de_arranque(self):
        parse = daily_rows.__globals__["basalt_startup"]
        vision = "image encoder staged: 864 MiB of weights in pinned memory, an image borrows slots (1.8 s)\n"
        experts = "resident RAM mode: 7.15 GiB of experts in RAM (page-locked), 6282 in the GPU cache"
        self.assertEqual(parse(vision + experts, "dynamic"), (864, 1.8, 7.15, 6282))
        self.assertEqual(parse(experts, "off"), (0, None, 7.15, 6282))
        for log, mode in ((vision + experts, "off"), (experts, "dynamic"), (vision, "dynamic"),
                          (vision.replace("pinned", "otro") + experts, "off")):
            with self.assertRaises(ValueError):
                parse(log, mode)

    def test_control_sin_codificador_solo_en_texto_qwen(self):
        base = ["ensayo", "--data", ".", "--work", ".", "--sin-codificador", "--perfil-diario"]
        for options in (["qwen"], ["glimmer", "--repeticion-inmediata"],
                        ["qwen", "--repeticion-inmediata", "--con-vision"]):
            with patch("sys.argv", base + options), patch("sys.stderr"), self.assertRaises(SystemExit) as error:
                runner["main"]()
            self.assertEqual(error.exception.code, 2)

    def test_inversa_tres_motores(self):
        verify = daily_rows.__globals__["verify_reverse"]
        with tempfile.TemporaryDirectory() as root:
            folders = [Path(root)/str(i) for i in range(6)]
            for folder, name in zip(folders, "abccba"):
                folder.mkdir()
                (folder/"engine.json").write_text(json.dumps(dict(sha=name, overrides={})))
            verify(folders)
            for invalid in (folders[:5], folders[:3] * 2, folders[:3] + folders[4:] + folders[3:4]):
                with self.assertRaises(ValueError):
                    verify(invalid)
            for folder in folders[2:4]:
                (folder/"engine.json").write_text(json.dumps(dict(sha="b", overrides={})))
            with self.assertRaises(ValueError):
                verify(folders)

    def test_inversa_exige_cuatro_series_y_mismos_ajustes(self):
        verify = daily_rows.__globals__["verify_reverse"]
        with tempfile.TemporaryDirectory() as root:
            folders = [Path(root)/str(i) for i in range(4)]
            for folder, name in zip(folders, "abba"):
                folder.mkdir()
                (folder/"engine.json").write_text(json.dumps(dict(sha=name, overrides={})))
            verify(folders)
            for invalid in (folders[:2], folders[:2]*2, folders[:2]+folders[3:]+folders[2:3]):
                with self.assertRaises(ValueError):
                    verify(invalid)
            (folders[3]/"engine.json").write_text(json.dumps(dict(sha="a", overrides={"spec": 6})))
            with self.assertRaises(ValueError):
                verify(folders)

    def test_reserva_real_incluye_bloque_de_guardado(self):
        parse = daily_rows.__globals__["checkpoint_pool"]
        line = "checkpoint pool: 5 checkpoints of 63.2 MiB and one for a save, 379 MiB page-locked\n"
        self.assertEqual(parse(line, 384), (5, 379, "page-locked"))
        for text, limit in ((line, 256), (line * 2, 384), ("", None), (line.replace("379", "189"), 384)):
            with self.assertRaises(ValueError):
                parse(text, limit)

    def test_presupuesto_anunciado(self):
        check = daily_rows.__globals__["verify_ram_budget"]
        options = {"conversation-cache-mib": 768}
        check("ctx=98304", {})
        check("ram-cache=768MiB ctx=98304", options)
        check("resident-budget=7GiB", {"resident-budget-gib": 7})
        check("resident-budget=6.25GiB", {"resident-budget-gib": 6.25})
        with self.assertRaises(ValueError):
            check("resident-budget=6GiB", {"resident-budget-gib": 6.25})
        for log in ("", "resident-budget=8GiB"):
            with self.assertRaises(ValueError):
                check(log, {"resident-budget-gib": 7})
        filtered = options | {"conversation-cache-min-tokens": 1024}
        check("ram-cache=768MiB conversation-cache-min-tokens=1024", filtered)
        check("checkpoint-pool=256MiB", {"checkpoint-pool-mib": 256})
        with self.assertRaisesRegex(ValueError, "checkpoints"):
            check("checkpoint-pool=384MiB", {"checkpoint-pool-mib": 256})
        with self.assertRaisesRegex(ValueError, "mínimo"):
            check("ram-cache=768MiB", filtered)
        for text, flags in (("", options), ("ram-cache=768MiB", {}), ("ram-cache=512MiB", options)):
            with self.assertRaisesRegex(ValueError, "presupuesto"):
                check(text, flags)

    def test_guardado_y_restauracion_por_episodio(self):
        parse = daily_rows.__globals__["parked_conversations"]
        end = "prompt 471 tokens = 467 reused + 4 read in 1 ms\n"
        store = "conversation cache: the outgoing conversation of 6889 tokens went to RAM (267 MiB) in 17 ms\n"
        load = "conversation cache: restored 467 tokens (checkpoint) in 23.1 ms; parked=1\n"
        refused = ("conversation cache: parking refused for 6913 tokens (snapshot 343 MiB): "
                   "commit charge (RAM plus page file) free 2900 MiB < required 2903 MiB\n")
        retry = "conversation cache: RAM admission short, shed 1 parked conversation\n"
        drop = "conversation cache: dropped a parked conversation of 6841 tokens (267 MiB): the host is short of free RAM\n"
        text = store + end + store + drop + end + load + drop + retry + end + refused + end + load + drop
        episodes = [dict(turns=2), dict(turns=1)]
        self.assertEqual(parse(text, episodes), [(267, 17, 467, 23.1, 0, 1, 534, None), (0, 0, 0, 0, 1, 0, 0, 3)])
        self.assertEqual(parse(text.replace(refused, refused + refused.replace("2900", "2800")), episodes)[1][-1], 103)
        for bad in (text + end, text.replace("(checkpoint)", "otro"), text.replace("267 MiB):", "?:"),
                    text.replace("2900", "3000"), text.replace("2900", "?")):
            with self.assertRaises(ValueError):
                parse(bad, episodes)

    def test_instalado_solo_como_control_visual(self):
        base = ["ensayo", "--data", ".", "--work", str(scripts.parent/"artifacts"/"test-control"),
                "--perfil-diario", "qwen", "--con-vision",
                "--cache-conversaciones-mib", "512", "--cache-min-tokens", "1024", "--vision-diferida"]
        for mode in ("breve", "completa"):
            with patch("sys.argv", base + [mode]), patch("sys.stderr"), self.assertRaises(SystemExit) as error:
                runner["main"]()
            self.assertEqual(error.exception.code, 2)
        with patch("sys.argv", base + ["control", "--esquema-visual", "--expertos-gib", "7"]), patch.object(
                Path, "mkdir", side_effect=FileExistsError("control")) as mkdir:
            with self.assertRaisesRegex(FileExistsError, "control"):
                runner["main"]()
            mkdir.assert_called_once()

    def test_presupuesto_solo_en_alternancia_qwen(self):
        base = ["ensayo", "--data", ".", "--work", ".", "--cache-conversaciones-mib"]
        for options in (["0", "--cache-min-tokens", "1024", "--perfil-diario", "qwen", "--repeticion-inmediata"],
                        ["768", "--perfil-diario", "glimmer", "--repeticion-inmediata"],
                        ["768", "--perfil-diario", "qwen"],
                        ["999", "--perfil-diario", "qwen", "--repeticion-inmediata"]):
            with patch("sys.argv", base + options), patch("sys.stderr"), self.assertRaises(SystemExit) as error:
                runner["main"]()
            self.assertEqual(error.exception.code, 2)

    def test_prefijos_por_turno(self):
        parse = daily_rows.__globals__["muse_prefixes"]
        start = "OpenAI-compatible server listening\n"
        kv = "[muse] KV rows=5120 MiB=106.0\n"
        save = "[muse] prefix save tokens=2816 bytes=102555648\n"
        text = start + kv * 3 + save + kv * 2 + save.replace("save", "hit")
        episodes = [dict(turns=2)] * 2
        self.assertEqual(parse(text, episodes), [(2816, 0, 102555648), (0, 2816, 102555648)])
        for bad in (text + kv, text.replace("hit", "unknown"), text.replace(start, start + save)):
            with self.assertRaises(ValueError):
                parse(bad, episodes)

    def test_huellas_de_la_repeticion(self):
        compare = daily_rows.__globals__["repeated_requests"]
        self.assertEqual(compare([{}, {}, {}]), (None, None))
        first = dict(body="a"*64, normalized="b"*64)
        data = [dict(turns=2, request_hashes=[first, first.copy()]) for _ in range(3)]
        self.assertEqual(compare(data), (1, 1))
        data[2]["request_hashes"][1]["body"] = "c"*64
        self.assertEqual(compare(data), (0, 1))
        data[2]["request_hashes"][1]["normalized"] = "d"*64
        self.assertEqual(compare(data), (0, 0))
        data[1].pop("request_hashes")
        with self.assertRaisesRegex(ValueError, "incompletas"):
            compare(data)

    def test_huellas_normalizan_solo_identificadores(self):
        def request(first, second, result, text="dato"):
            data = dict(messages=[dict(role="assistant", tool_calls=[dict(id=first), dict(id=second)]),
                                  dict(role="tool", tool_call_id=result, content=text)])
            original = json.dumps(data)
            hashes = lab["request_hashes"](data)
            self.assertEqual(json.dumps(data), original)
            return hashes
        a = request("a", "b", "b")
        b = request("x", "y", "y")
        self.assertNotEqual(a["body"], b["body"])
        self.assertEqual(a["normalized"], b["normalized"])
        self.assertNotEqual(a["normalized"], request("a", "b", "a")["normalized"])
        self.assertNotEqual(a["normalized"], request("a", "b", "b", "otro")["normalized"])

    def test_fases_basalt_contrasta_dos_registros(self):
        parse = daily_rows.__globals__["basalt_phases"]
        line = ("prompt 42 tokens = 2 reused + 40 read in 12 ms (3333 tok/s), "
                "9 generated in 14 ms (643 tok/s), drafts accepted 6 of 8, 3 checkpoints\n")
        episodes = [dict(turns=2, tokens=18)]
        prompts = [(84, 4)]
        self.assertEqual(parse(line * 3, episodes, prompts), [(24, 28, 12, 16, 3)])
        for bad in (line * 2, line * 2 + line.replace("40 read", "42 read"),
                    line * 2 + line.replace("6 of", "9 of")):
            with self.assertRaises(ValueError):
                parse(bad, episodes, prompts)

    def test_basalt_separa_calentamiento_y_suma_turnos(self):
        parse = daily_rows.__globals__["basalt_samples"]
        log = "".join(f"[server] s1 done  pp={p}/{c}c 0.1s  tg={t} 300t/s hit=97%\n"
                      for p, c, t in [(47, 0, 90), (42, 0, 2), (400, 38, 9), (54, 50, 7)])
        episodes = [dict(turns=2, tokens=11), dict(turns=1, tokens=7)]
        self.assertEqual(parse(log, episodes), [(442, 38), (54, 50)])
        for bad in (log + log, log.replace("tg=9 ", "tg=8 "), log.replace("50c", "60c")):
            with self.assertRaises(ValueError):
                parse(bad, episodes)

    def test_capturas_codigo_sin_respuestas_en_la_pregunta(self):
        def ask(base, key, model, messages, tools, **kwargs):
            parts = messages[0]["content"]
            self.assertEqual(len(parts), 4)
            self.assertEqual(parts[-1]["text"], lab["CODE_QUESTION"])
            for row in lab["CODE_EXPECTED"]:
                for value in row:
                    self.assertNotIn(str(value), parts[-1]["text"])
            return dict(usage=dict(completion_tokens=30), choices=[
                dict(finish_reason="stop", message=dict(content=json.dumps(lab["CODE_EXPECTED"])))])
        result = dict(tokens=0, turns=0, calls=[], capturas_codigo=True)
        with patch.dict(lab["episode"].__globals__, ask=ask, CODE_IMAGES=[Path(__file__)] * 3):
            lab["episode"]("", "", "glimmer", "vision", None, result, perfil_diario=True)
        self.assertTrue(result["ok"])
        self.assertEqual(runner["score_images"](result["answer"], dict(lab, EXPECTED=lab["CODE_EXPECTED"])), 3)
        self.assertEqual(runner["score_images"](result["answer"], lab), 0)

    def test_cache_no_hereda_minimo_cuda(self):
        parse = daily_rows.__globals__["vision_samples"]
        first = "vision CUDA cells=20 free_MiB=900.0\n" * 3
        batches = "images=3 hits=0 cells=60 media_ms=200.1\nimages=3 hits=3 cells=60 media_ms=1.1"
        self.assertEqual(parse(first + batches), [(0, 200.1, 900.0), (3, 1.1, None)])
        with self.assertRaises(ValueError):
            parse(batches)
        third = "\nvision CUDA cells=12 free_MiB=1150.0\nimages=1 hits=0 cells=12 media_ms=21.0"
        self.assertEqual(parse(first + batches + third, reopen=True)[-1], (0, 21.0, 1150.0))
        metrics = daily_rows.__globals__["code_image_metrics"]
        full = "vision CUDA stage_ms=124.7\n" + first + batches + third
        self.assertEqual(metrics(full), (124.7, [20, 20, 20, 12]))
        for invalid in (first + batches + third, full.replace("124.7", "201.2"), full + "\nvision CUDA stage_ms=1.0"):
            with self.assertRaises(ValueError):
                metrics(invalid)
        with self.assertRaises(ValueError):
            parse(first + batches + third)
        for bad in ("", third.replace("cells=12 media", "cells=11 media"), "\nimages=1 hits=1 cells=12 media_ms=0.0"):
            with self.assertRaises(ValueError):
                parse(first + batches + bad, reopen=True)

    def test_respuesta_larga_en_resultado_local(self):
        content = "a" * 700
        reply = {"usage": {"completion_tokens": 100},
                 "choices": [{"finish_reason": "stop", "message": {"content": content}}]}
        for full in (False, True):
            result = dict(tokens=0, turns=0, calls=[])
            with patch.dict(lab["episode"].__globals__, ask=lambda *a, **kw: reply):
                lab["episode"]("", "", "qwen", "memoria", None, result,
                               perfil_diario=True, respuesta_completa=full)
            self.assertEqual(result["answer_chars"], 700)
            self.assertEqual(len(result["answer"]), 700 if full else 600)

    def test_dos_modelos_y_capturas_en_orden(self):
        with tempfile.TemporaryDirectory() as tmp:
            folders = []
            for profile in ("qwen", "glimmer"):
                folder = Path(tmp) / profile
                folder.mkdir()
                folders.append(folder)
                (folder/"engine.json").write_text(json.dumps(dict(
                    pack=lab["bench"].PACKS[profile][1], context=131072, sha=profile)))
                (folder/"capturas.json").write_text(json.dumps(["a", "b", "c"]))
                (folder/"base.sha256").write_text("proyecto")
                if profile == "glimmer":
                    (folder/"glimmer.log").write_text("images=3 hits=3 cells=60 media_ms=1.1\n" * 2)
                episodes = []
                for case in ("memoria", "perfiles", "memoria", "vision", "vision"):
                    vision = case == "vision"
                    calls = [] if vision else [dict(name="leer", file=lab[k], ok=True)
                                               for k in ("BASALT", "PLANNER")]
                    answer = lab["EXPECTED"] if vision else lab["READS"][case][1]
                    episodes.append(json.dumps(dict(case=case, perfil=profile, calls=calls,
                        answer=json.dumps(answer), ok=True, values_ok=True, capturas_ok=3,
                        json_estricto=False, seconds=1, turns=1, tokens=10, finish="stop",
                        free_min=1100, rss_max=2000)))
                (folder/"tools.jsonl").write_text("\n".join(episodes))
            results = list(daily_rows(folders))
            self.assertEqual([r["aciertos"] for r in results], [1, 1, 1, 3, 3] * 2)
            self.assertEqual([r["refuerzo_json_lecturas"] for r in results], [0] * 10)
            invalid = episodes.copy()
            invalid[-1] = json.dumps(dict(json.loads(invalid[-1]), ok=False))
            (folders[1]/"tools.jsonl").write_text("\n".join(invalid))
            with self.assertRaisesRegex(ValueError, "respuesta exacta"):
                list(daily_rows(folders))
            modified = [json.dumps(dict(json.loads(e), spec_explicito=True)) for e in episodes]
            log = folders[1]/"tools.jsonl"
            log.write_text("\n".join(modified))
            with self.assertRaisesRegex(ValueError, "Difieren"):
                list(daily_rows(folders))
            modified[0] = episodes[0]
            log.write_text("\n".join(modified))
            with self.assertRaisesRegex(ValueError, "inconsistentes"):
                list(daily_rows(folders))
            log.write_text("\n".join(episodes))
            (folders[1]/"capturas.json").write_text(json.dumps(["b", "a", "c"]))
            with self.assertRaisesRegex(ValueError, "Difieren"):
                list(daily_rows(folders))
            (folders[1]/"tools.jsonl").write_text("\n".join(episodes[:-1]))
            with self.assertRaisesRegex(ValueError, "incompleta"):
                list(daily_rows(folders))
            four = [json.loads(e) for e in episodes[:3] + episodes[2:3]]
            for i, e in enumerate(four):
                e["request_hashes"] = [dict(body=str(i // 3)*64, normalized="a"*64)]
            (folders[1]/"glimmer.log").write_text("OpenAI-compatible server listening\n" +
                                                  "[muse] KV rows=5120 MiB=106.0\n" * 5)
            log.write_text("\n".join(map(json.dumps, four)))
            result = list(daily_rows([folders[1]]))
            self.assertEqual([r["solicitudes_identicas"] for r in result], [None, None, 1, 0])
            self.assertEqual(result[3]["iguales_sin_ids"], 1)
            with self.assertRaisesRegex(ValueError, "Difieren"):
                list(daily_rows(folders))


class Lectura(unittest.TestCase):
    def test_capturas_por_posicion(self):
        score = runner["score_images"]
        a, b, c = lab["EXPECTED"]
        self.assertEqual(score(json.dumps([a, b, c]), lab), 3)
        self.assertEqual(score(json.dumps([b, a, c]), lab), 1)
        self.assertEqual(score(json.dumps([a]), lab), 1)
        for invalid in ("", "null", "{}", "[false]"):
            self.assertEqual(score(invalid, lab), 0)

    def setUp(self):
        self.answer = json.dumps(lab["READS"]["memoria"][1])
        self.calls = [dict(name="leer", file=lab[k], ok=True) for k in ("BASALT", "PLANNER")]

    def score(self, answer):
        return score_values(dict(case="memoria", calls=self.calls, answer=answer), lab)

    def test_distingue_contenido_y_formato(self):
        wrapped = "Resultado de `ReserveFor`\n```json\n" + self.answer + "\n```"
        self.assertTrue(self.score(self.answer))
        self.assertTrue(self.score(wrapped))
        self.assertFalse(lab["bench"].score(wrapped, lab["READS"]["memoria"][1]))
        for wrong in (wrapped + wrapped, self.answer + wrapped, wrapped + " extra", "[]", ""):
            self.assertFalse(self.score(wrong))

    def test_necesita_dos_lecturas_correctas(self):
        self.calls[0]["ok"] = False
        self.assertFalse(self.score(self.answer))
        self.calls[0] = self.calls[1]
        self.assertFalse(self.score(self.answer))
