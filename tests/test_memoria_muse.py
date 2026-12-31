import hashlib
import io
import json
import runpy
import tempfile
from types import SimpleNamespace
import unittest
from pathlib import Path
from unittest.mock import patch


memory = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/memoria_muse.py"))
verify = memory["verify_high_cache"]
phases = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_memoria_muse.py"))["context_phases"]


class ReservasDeGeneracion(unittest.TestCase):
    def test_dos_lotes_con_cache_de_imagenes_en_glimmer(self):
        metrics = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_chat_vision.py"))["muse_double_metrics"]
        release = "[muse] vision released draft rings MiB=41.2\n"
        a = "[muse] images=3 hits=0 cells=935 media_ms=798.9\n"
        b = "[muse] images=6 hits=3 cells=2500 media_ms=456.7\n"
        self.assertEqual(metrics(a + b, False)["reutilizadas"], 3)
        self.assertEqual(metrics(release + a + release + b, True)["preparacion_codigo_ms"], 456.7)
        for invalid in (release * 2 + a + b, a + b, release + a + release + b.replace("hits=3", "hits=4")):
            with self.assertRaises(ValueError):
                metrics(invalid, True)

    def test_segunda_tanda_visual_y_rechazo_de_memoria(self):
        metrics = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_chat_vision.py"))["double_metrics"]
        first = "images=3 videos=0 media_ms=266.0\ns1 done pp=4594/3310c\n"
        both = first + "images=6 videos=0 media_ms=1703.0\ns1 done pp=11947/5628c\n"
        error = "deferred vision admission refused\ninsufficient RAM or commit"
        self.assertEqual(metrics(both, "", False)["kv_codigo"], 5628)
        self.assertIsNone(metrics(first, error, True)["preparacion_codigo_ms"])
        self.assertIsNone(metrics("", error, True, True)["preparacion_ms"])
        for invalid in (("", "", True, True), (first, error, True, True), ("", error, False, True)):
            with self.assertRaises(ValueError):
                metrics(*invalid)
        for args in ((first, "", True), (both, error, False), (first, "", False),
                     (both.replace("images=6", "images=3"), "", False),
                     (both.replace("5628c", "12000c"), "", False), (both + "s1 done pp=23/2c", "", False)):
            with self.assertRaises(ValueError):
                metrics(*args)

    def test_lectura_fija_compara_operaciones_sin_depender_de_la_carpeta(self):
        history = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_chat_vision.py"))["paired_history"]
        def signature(folder, token="acf618409eda", count=1, extra=""):
            path = str(folder / "workspace" / "prueba-0fa2e6bbadb2402099244f4c8112b69c.txt")
            state = dict(status="completed", input={"path": path}, content=[{"text": f"{path}{extra}\n1: {token}"}])
            return history([dict(name="read", state=state)], folder, count)
        self.assertEqual(signature(Path("uno")), signature(Path("dos")))
        self.assertNotEqual(signature(Path("uno")), signature(Path("dos"), extra="cambio"))
        with self.assertRaises(ValueError):
            signature(Path("uno"), token="distinto")
        with self.assertRaises(ValueError):
            signature(Path("uno"), count=2)

    def test_ram_del_chat_con_ambos_separadores_decimales(self):
        peak = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_chat_vision.py"))["resident_peak"]
        self.assertEqual(peak([{"motor": v} for v in ("0", "3331,8", "3331.2")], "motor"), 3331.8)
        for invalid in ([], [{"motor": "0"}], [{"motor": "NaN"}], [{"motor": "1,2.3"}]):
            with self.assertRaises(ValueError):
                peak(invalid, "motor")

    def test_liberacion_de_anillos_solo_en_primer_lote(self):
        check = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_kv_diario.py"))["check_draft_release"]
        release = "vision released draft rings MiB=41.2\n"
        batches = "images=3 hits=0\nimages=3 hits=3\n"
        self.assertEqual(check(release + batches, True), 41.2)
        self.assertEqual(check(batches, False), 0.0)
        for log in (batches, release * 2 + batches, batches + release, release + batches[::-1]):
            with self.assertRaises(ValueError):
                check(log, True)
        with self.assertRaises(ValueError):
            check(release + batches, False)

    def test_un_lote_visual_en_el_chat(self):
        media = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_chat_vision.py"))["media_metrics"]
        a = "[muse] images=3 hits=0 cells=935 media_ms=785.2"
        b = "[server] images=3 videos=0 image_tokens=1121 vision_mode=dynamic media_ms=312.0"
        self.assertEqual(media(a), 785.2)
        self.assertEqual(media(b), 312.0)
        for invalid in ("", a + "\n" + b, a.replace("images=3", "images=2")):
            with self.assertRaises(ValueError):
                media(invalid)

    def test_campos_visuales_de_chat(self):
        score = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_chat_vision.py"))["score_fields"]
        expected = [[1, "RTX 5080"], [["JPG", "PNG"], 20]]
        self.assertEqual(score(expected, expected), 4)
        self.assertEqual(score([["1", "5080"], [["JPG", "PNG"], 20]], expected), 2)
        self.assertEqual(score([[True, "RTX 5080"], [["PNG", "JPG"], 20.0]], expected), 1)
        for malformed in ([], [1, 2], [[1], [["JPG", "PNG"], 20]]):
            with self.assertRaises(ValueError):
                score(malformed, expected)

    def test_capacidad_kv_ignora_prestamos_de_lectura(self):
        metrics = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_serie_basalt.py"))["elastic_metrics"]
        log = ("elastic KV: 8600 -> 4096 cells backed, the expert cache 6269 -> 6269 slots\n"
               "a read lends 800 MiB, the expert cache 6269 -> 5000 slots\n"
               "elastic KV: 91952 cells backed (+1014 MiB), the expert cache 6269 -> 5680 slots\n")
        self.assertEqual(metrics(log), dict(kv_celdas_max=91952, slots_kv_min=5680))
        self.assertEqual(metrics(""), dict(kv_celdas_max=None, slots_kv_min=None))

    def test_consigna_json_enviada_con_acentos(self):
        # El SHA del plan no cubre la instrucción que añade el cliente HTTP.
        expected = "código\nRespond\u00e9 solo con el valor JSON pedido, sin Markdown ni explicaci\u00f3n."
        for model in ("qwen", "glimmer"):
            with self.subTest(model=model), patch("urllib.request.build_opener") as opener:
                send = opener.return_value.open
                send.side_effect = InterruptedError("petición capturada")
                with self.assertRaises(InterruptedError):
                    memory["bench"].measure("http://127.0.0.1", "test", model, "código",
                                            effort="high" if model == "glimmer" else None)
                body = json.loads(send.call_args.args[0].data)
                self.assertEqual(body["messages"], [{"role": "user", "content": expected}])

    def test_expertos_archivo_excluye_calentamiento_y_distingue_ausencia_de_cero(self):
        metrics = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_serie_basalt.py"))["expert_file_metrics"]
        log = "s1 done  pp=47/0c ssd=85.0%\ns1 done  pp=91642/0c hit=95.0%"
        self.assertIsNone(metrics(log)["expertos_ssd_pct_max"])
        self.assertEqual(metrics(log + " ssd=0.0%")["expertos_ssd_pct_max"], 0)
        self.assertEqual(metrics(log + " ssd=1.3%")["expertos_ssd_pct_max"], 1.3)
        with self.assertRaises(ValueError):
            metrics(log + " ssd=101.0%")

    def test_serie_basalt_suma_continuaciones_sin_calentamiento(self):
        metrics = runpy.run_path(str(Path(__file__).resolve().parents[1] / "scripts/resumir_serie_basalt.py"))["generation_metrics"]
        def line(prompt):
            return (f"prompt {prompt} tokens = 0 reused + {prompt} read in 5 ms (pp), "
                    "10 generated in 12 ms (tg), drafts accepted 6 of 8, 1 checkpoint\n")
        sample = line(47) + (line(91642) + line(93706)) * 4 + line(91185) * 2
        self.assertEqual(metrics(sample), dict(lectura_motor_ms=50, generacion_motor_ms=120,
                                              tokens_motor=100, dflash_aceptados=60,
                                              dflash_propuestos=80, continuaciones=4))
        for bad in (sample + line(91642), sample.replace("6 of 8", "9 of 8"),
                    sample.replace("93706 read", "93705 read"), sample + "prompt 94000 tokens ="):
            with self.assertRaises(ValueError):
                metrics(bad)

    def test_cache_serie_qwen_limitada(self):
        configure = memory["configure_qwen_cache"]
        options = dict(serie_basalt=True, model="qwen", basalt_contexto_k=96, ampliado=None, alto=False)
        for k in (96, 128):
            args = SimpleNamespace(**(options | dict(basalt_contexto_k=k)))
            configure(args)
            self.assertEqual((args.expertos_gib, args.cache_conversaciones_mib, args.cache_min_tokens), (7, 512, 1024))
            args.perfil_6g, args.basalt_lab = True, Path("artifacts/vision12/src")
            args.checkpoint_mib, args.prefill = 384, "auto:32768"
            configure(args)
            self.assertEqual((args.expertos_gib, args.cache_conversaciones_mib, args.cache_min_tokens), (6, 512, 1024))
            args.perfil_6g, args.perfil_625 = False, True
            configure(args)
            self.assertEqual((args.expertos_gib, args.cache_conversaciones_mib, args.cache_min_tokens), (6.25, 512, 1024))
            for change in (dict(basalt_lab=None), dict(checkpoint_mib=256), dict(prefill="auto:16384")):
                with self.assertRaises(ValueError):
                    configure(SimpleNamespace(**(vars(args) | change)))
        for change in (dict(serie_basalt=False), dict(model="glimmer"), dict(basalt_contexto_k=None),
                       dict(ampliado=192), dict(alto=True)):
            with self.assertRaises(ValueError):
                configure(SimpleNamespace(**(options | change)))

    def test_reservas_efectivas(self):
        check = runpy.run_path(str(Path(__file__).resolve().parents[1] /
                                   "scripts/resumir_kv_diario.py"))["check_reservations"]
        for k, control, reduced in ((96, 162, 135), (128, 180, 144)):
            first = f"decode KV resident extra MiB={control}.0\n"
            second = f"decode KV resident extra MiB={reduced}.0\n"
            self.assertEqual(check(first * 2, k, "stage96"), [f"{control}.0"] * 2)
            self.assertEqual(check(second * 2, k, "kv144"), [f"{reduced}.0"] * 2)
            for invalid in (first, first + second, first * 2, second * 3):
                with self.assertRaises(ValueError):
                    check(invalid, k, "kv144")


class PerfilHerramientas(unittest.TestCase):
    def test_perfiles_y_compatibilidad(self):
        lab = memory["lab"]
        for model, diario, effort, budget in (
            ("qwen", True, None, 2048), ("glimmer", True, "high", 0),
            ("qwen", False, "xhigh", 0), ("glimmer", False, "xhigh", 0)
        ):
            with patch.object(lab["bench"], "call", return_value=io.BytesIO(b"{}")) as call:
                lab["ask"]("local", "test", model, [], [], perfil_diario=diario)
                body = call.call_args.args[3]
                self.assertEqual(body.get("reasoning_effort"), effort)
                self.assertEqual(body["reasoning_budget_tokens"], budget)
                if effort is None:
                    self.assertNotIn("reasoning_effort", body)


class FasesDeContexto(unittest.TestCase):
    def test_limites_y_origen(self):
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            (root/"glimmer").mkdir()
            result = root/"glimmer/edicion-high-inicial.json"
            (root/"glimmer-mem.csv").write_text(
                "s,fase,vram_libre_mib\n"
                "1.9,edicion-high-inicial,40\n"
                "2.2,edicion-high-inicial,1100\n"
                "3.0,edicion-high-inicial,1000\n"
                "4.0,edicion-high-inicial,50\n"
            )
            result.write_text('{"start_s":2,"first_s":1,"seconds":2}')
            phase, = phases(root)
            self.assertFalse(phase["origen_estimado"])
            self.assertEqual((phase["lectura_mib"], phase["generacion_mib"]), (1100, 1000))
            result.write_text('{"first_s":1,"seconds":2}')
            phase, = phases(root)
            self.assertTrue(phase["origen_estimado"])
            self.assertEqual(phase["lectura_mib"], 40)


class MotorDeLaboratorio(unittest.TestCase):
    def test_ruta_aislada(self):
        bench = memory["bench"]
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp).resolve() / "artifacts"
            lab = root / "prueba"
            lab.mkdir(parents=True)
            with patch.object(bench, "ROOT", root):
                self.assertEqual(bench.muse_binary(), root / "muse-optimized/muse.exe")
                with self.assertRaises(ValueError):
                    bench.muse_binary(lab)
                (lab / "muse.exe").touch()
                self.assertEqual(bench.muse_binary(lab), lab / "muse.exe")
                (root.parent / "muse.exe").touch()
                with self.assertRaises(ValueError):
                    bench.muse_binary(lab / "../..")


class CacheEnAlto(unittest.TestCase):
    def test_eventos_de_prefijo_se_cotejan_con_registro(self):
        verify_events = phases.__globals__["verify_short_prefixes"]
        save = "[muse] prefix save tokens=2048 bytes=89456640\n"
        hit = save.replace("save", "hit")
        batch = [dict(guardados=2048, reutilizados=0), dict(guardados=0, reutilizados=2048)]
        verify_events(save + hit, batch)
        for log in (hit + save, save, save + hit.replace("2048", "4096")):
            with self.assertRaises(ValueError):
                verify_events(log, batch)

    def test_orden_exige_mismo_plan_y_texto_reordenado(self):
        check = runpy.run_path(str(Path(__file__).resolve().parents[1] /
                                   "scripts/resumir_kv_diario.py"))["check_order_plan"]
        ref = dict(revision="rev", end=11, tokens=10, sha="a")
        moved = ref | dict(sha="b", sha_original="a")
        check(ref, ref, "final")
        check(moved, ref, "inicio")
        for change in (dict(end=12), dict(tokens=9), dict(revision="otra"), dict(sha_original="c"), dict(sha="a")):
            with self.assertRaises(ValueError):
                check(moved | change, ref, "inicio")

    def test_orden_conserva_cabecera_y_codigo(self):
        move = memory["move_instruction"]
        code = "\n// archivo\nvar a = 1;\n\nFIN DE LAS FUENTES\n"
        original = "Cabecera\n" + code + "Tarea\n"
        self.assertEqual(move(original, "Tarea\n"), "Cabecera\nTarea\n" + code)
        with self.assertRaises(ValueError):
            move(original, "Otra\n")

    def test_cambios_antes_y_despues_del_prefijo(self):
        files = {"BasaltProfile.cs": '["spec"] = 8', "QwenPlannerProfile.cs": "const int Context = 98304;"}
        jobs = memory["short_jobs"](files, invalidate=True)
        self.assertEqual(jobs[::-1], memory["short_jobs"](files, True, True))
        self.assertEqual([(e[0], e[2]) for _, _, e in jobs],
                         [(98304, 8), (97304, 8), (98304, 6), (97304, 6)])
        for _, text, (context, _, spec) in jobs:
            self.assertLess(text.index(f"Context = {context};"), text.index(f'["spec"] = {spec}'))
        self.assertEqual(files["QwenPlannerProfile.cs"], "const int Context = 98304;")

    def test_resumen_lectura_corta(self):
        summarize = phases.__globals__["short_rows"]
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            (folder/"glimmer").mkdir()
            (folder/"muse-engine.json").write_text('{"context":98304,"sha":"test"}')
            (folder/"glimmer-mem.csv").write_text("fase,vram_libre_mib,rss_mib\nfinal-8,1290,1200\nfinal-8,1190,1300\n")
            jobs = [("final-8", "texto", [8])]
            entry = dict(sha=hashlib.sha256(b"texto").hexdigest(), answer="[8]", ok=True,
                         finish="stop", cached=2816, saved=0, prompt=5437, tokens=10,
                         first_s=1, visible_s=2, seconds=3)
            path = folder/"glimmer/final-8.json"
            path.write_text(json.dumps(entry))
            row, = summarize(folder, jobs)
            self.assertEqual((row["libre_min_mib"], row["rss_max_mib"], row["exacta"]), (1190, 1300, 1))
            for change in (dict(sha="otro"), dict(cached=9999), dict(answer="[6]")):
                path.write_text(json.dumps(entry | change))
                with self.assertRaises(ValueError):
                    list(summarize(folder, jobs))

    def test_orden_de_lectura_con_cambio_local(self):
        files = {"BasaltProfile.cs": '["spec"] = 8', "QwenPlannerProfile.cs": "clase"}
        jobs = memory["short_jobs"](files)
        self.assertEqual(jobs[::-1], memory["short_jobs"](files, True))
        self.assertEqual(jobs[0][1], memory["short_read"](files))
        self.assertEqual([job[2][-1] for job in jobs], [8, 8, 6, 6])
        self.assertIn('["spec"] = 6', jobs[3][1])
        self.assertEqual(files["BasaltProfile.cs"], '["spec"] = 8')
        with self.assertRaises(ValueError):
            memory["short_jobs"](dict(files, **{"BasaltProfile.cs": "otro"}))

    def test_resumen_intercalado_rechaza_respuesta_incorrecta(self):
        check = runpy.run_path(str(Path(__file__).resolve().parents[1] /
                                   "scripts/resumir_kv_diario.py"))["check_probe"]
        probe = dict(ok=True, finish="stop", answer="[98304,131072,8]", checkpoint=2048,
                     prompt=5300, seconds=3.0, sha="abc", limit=8192, tokens=3021)
        self.assertEqual(check(probe)["sonda_entrada"], 5300)
        for change in (dict(answer="[98304,131072,1]"), dict(checkpoint=1792),
                       dict(checkpoint=2304), dict(finish="length"), dict(limit=2048),
                       dict(tokens=8193), dict(answer="[98304,131072,8.0]")):
            with self.assertRaises(ValueError):
                check(probe | change)

    def test_lectura_suficiente_para_competir_por_cache(self):
        checkpoint = memory["short_checkpoint"]
        self.assertEqual(checkpoint(5183, 256), 1792)
        self.assertEqual(checkpoint(5184, 256), 2048)
        self.assertEqual(checkpoint(5271, 256), 2048)
        self.assertEqual(checkpoint(5271, 384), 1920)
        self.assertEqual(checkpoint(11328, 256), 8192)

    def test_intercalada_conserva_prefijo_largo(self):
        check = memory["verify_interleaved_cache"]
        first = "KV host layers=13 MiB=351\nprefix save tokens=78336 bytes=385302528\ndecode KV resident extra MiB=135\n"
        second = first.replace("save", "hit")
        check(first + "KV rows=8192\n" + second)
        for bad in (first + second.replace("78336", "78335"),
                    first + second.replace("385302528", "100"),
                    first + "prefix save tokens=2816 bytes=102555648\n" + second,
                    (first + second).replace("78336", "2816")):
            with self.assertRaises(ValueError):
                check(bad)

    def test_vision_entre_ediciones(self):
        check = memory["verify_visual_interval"]
        first = "KV host layers=13 MiB=351\nprefix save tokens=78336 bytes=385302528\ndecode KV resident extra MiB=135\n"
        second = first.replace("save", "hit")
        batch = "vision CUDA cells=100 free_MiB=1045.4\n" * 3 + "images=3 hits=0 cells=300 media_ms=813.0\n"
        repeat = "images=3 hits=3 cells=300 media_ms=2.3\n"
        self.assertEqual(check(first + batch + repeat + second), [(0, 813, 1045.4), (3, 2.3, None)])
        for log in (first + batch + second + repeat, first + batch*2 + second, first + repeat + batch + second):
            with self.assertRaises(ValueError):
                check(log)

    def test_memoria_en_reposo_sin_corregir_el_minimo(self):
        idle = runpy.run_path(str(Path(__file__).resolve().parents[1] /
                                  "scripts/resumir_kv_diario.py"))["idle_memory"]
        phases = ["antes", "reposo-high", "reposo-intercalado", "reposo-texto", "despues"]
        samples = [dict(fase=p, vram_libre_mib=str(v)) for p in phases for v in (1300, 1290, 1500)]
        self.assertEqual(idle(samples)["reposo_intercalado_libre_mib"], 1300)
        with self.assertRaises(ValueError):
            idle(samples[:-3])

    def test_resumen_visual_valida_capturas_y_muestras(self):
        summarize = runpy.run_path(str(Path(__file__).resolve().parents[1] /
                                       "scripts/resumir_kv_diario.py"))["visual_interval"]
        with tempfile.TemporaryDirectory() as tmp:
            folder = Path(tmp)
            (folder/"glimmer").mkdir()
            images = [folder/str(i) for i in range(3)]
            for image in images:
                image.write_bytes(image.name.encode())
            hashes = [hashlib.sha256(p.read_bytes()).hexdigest() for p in images]
            (folder/"capturas.json").write_text(json.dumps(hashes))
            for i in range(2):
                turn = dict(turns=1, calls=[], finish="stop", answer="[1]", ok=True, seconds=8)
                (folder/"glimmer"/f"vision-{i}.json").write_text(json.dumps(turn))
            sample = [dict(fase=f"vision-{i}", rss_mib="3100", vram_libre_mib=str(1100+i)) for i in range(2)]
            data = dict(bench=memory["bench"], lab=dict(IMAGES=images, EXPECTED=[1]),
                        verify_visual_interval=lambda _: [(0, 800, 1045), (3, 2, None)])
            with patch("runpy.run_path", return_value=data):
                result = summarize(folder, "", sample)
                self.assertEqual(result["vision_cuda_libre_mib"], 1045)
                self.assertEqual(result["vision_1_libre_mib"], 1101)
                with self.assertRaises(ValueError):
                    summarize(folder, "", sample[:1])
                images.reverse()
                with self.assertRaises(ValueError):
                    summarize(folder, "", sample)

    def test_dos_consultas(self):
        reading = "[muse] KV host layers=13 MiB=387.6\n"
        decode = "[muse] decode KV resident extra MiB=178.9\n"
        first = reading + "[muse] prefix save tokens=88320\n" + decode
        second = reading + "[muse] prefix hit tokens=88320\n" + decode
        verify(first + second)
        for bad in (first, first + first, second + first, first + second.replace(reading, ""),
                    first.replace("layers=13", "layers=12") + second, first + second.replace(decode, "")):
            with self.assertRaises(ValueError):
                verify(bad)
