using System.Net;
using System.Text;
using System.Text.Json;
using MiIALocal.Core;

static class VisualTests
{
    private sealed class ModelProgress : IProgress<PreparationProgress>
    {
        public List<PreparationProgress> Updates { get; } = [];
        public void Report(PreparationProgress update) => Updates.Add(update);
    }
    public static async Task RunAsync(string root, Action<bool, string> assert, Func<string, Func<Task>, Task> test)
    {
        await test("Referencias: personaje y estilo de los 90 se tratan por separado", () =>
        {
            const string request = "generame a frieren como si fuera anime de los 90s";
            var plan = JsonSerializer.SerializeToElement(VisualWorkflows.BuildReferenceAnalysis(ReferenceAnalysis.Plan, request, 42));
            assert(plan.GetProperty("31").GetProperty("inputs").GetProperty("prompt").GetString() == request
                && VisualReferenceReasoning.PlanInstruction.Contains("busca Frieren, no un anime"), "La búsqueda confunde el estilo con el personaje.");
            var generation = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, request, 2048, 2048, 42, EnhancePrompt: true), new string('a', 32), "frieren.png", referenceTitle: "Frieren (character)"));
            var assistant = generation.GetProperty("31").GetProperty("inputs");
            assert(assistant.GetProperty("prompt").GetString()!.Contains(request)
                && assistant.GetProperty("system_prompt").GetString()!.Contains("prioridad sobre el estilo de la referencia"), "Se pierde el estilo después de elegir la referencia.");
            return Task.CompletedTask;
        });
        await test("Referencias Gemma: planes acotados, estilos generales y selección existente", () =>
        {
            var plan = VisualReferenceReasoning.ParsePlan("{\"search\":true,\"subject\":\"Frieren\",\"query\":\"Frieren (character)\"}");
            assert(plan.Subject == "Frieren" && plan.Query == "Frieren (character)", "Se pierde el nombre o la consulta de Gemma.");
            assert(VisualReferenceReasoning.ParsePlan("{\"search\":false}").Query is null, "Un estilo general fuerza una búsqueda.");
            assert(VisualReferenceReasoning.ParsePlan("```json\n{\"search\":false}\n```").Subject is null, "No se acepta el JSON delimitado del asistente.");
            void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Se aceptó una salida de referencia inválida."); }
            Reject(() => VisualReferenceReasoning.ParsePlan("{\"search\":true,\"subject\":\"Frieren\",\"query\":\"https://evil.test/a\"}"));
            Reject(() => VisualReferenceReasoning.ParsePlan("{\"search\":\"true\"}"));
            Reject(() => VisualReferenceReasoning.ParseRank("{\"preferredIndex\":9}", 2));
            Reject(() => VisualReferenceReasoning.ParseRank("{\"preferredIndex\":\"0\"}", 2));
            assert(VisualReferenceReasoning.ParseRank("{\"preferredIndex\":1}", 2) == 1
                && VisualReferenceReasoning.ParseRank("{\"preferredIndex\":null}", 2) is null, "Se pierde una recomendación o la incertidumbre.");
            var choices = new[] { new VisualReference("Frieren (character)", "https://en.wikipedia.org/wiki/Frieren_(character)", "https://upload.wikimedia.org/x.png", "Frieren", 512, 768) };
            var payload = VisualReferenceReasoning.RankingInput("Una escena con Frieren al fondo", "Frieren", choices);
            assert(payload.Contains("Frieren (character)") && !payload.Contains("https://"), "Se omiten títulos o se delegan enlaces al modelo.");
            return Task.CompletedTask;
        });
        await test("Referencias Gemma: planificación local sin difusión y JSON sin posprocesar", async () =>
        {
            foreach (var task in new[] { ReferenceAnalysis.Plan, ReferenceAnalysis.Rank })
            {
                var graph = VisualWorkflows.BuildReferenceAnalysis(task, "Un paisaje con Frieren al fondo", 42);
                var doc = JsonSerializer.SerializeToElement(graph);
                assert(graph.Count == 3 && !doc.TryGetProperty("1", out _) && !doc.TryGetProperty("20", out _), "El análisis carga difusión o imágenes sin pedirlo.");
                assert(doc.GetProperty("30").GetProperty("inputs").GetProperty("clip_name").GetString() == VisualCatalog.PromptAssistant12B.Asset.FileName, "El análisis no reutiliza Gemma 12B.");
                assert(doc.GetProperty("31").GetProperty("inputs").GetProperty("max_length").GetInt32() == 512, "La planificación no está acotada.");
            }
            var expected = "{\"search\":true,\"subject\":\"Frieren\",\"query\":\"Frieren (character)\"}";
            var promptId = Guid.NewGuid().ToString(); var submitted = false;
            var nodes = new[] { "ForjaAssistantLoader", "TextGenerate", "ForjaPreparedPrompt" }.ToDictionary(x => x, _ => new { });
            using var http = new HttpClient(new AsyncHandler(async (message, _) =>
            {
                assert(message.RequestUri!.Host == "127.0.0.1" && message.Headers.Authorization?.Parameter == "fixture", "El análisis sale del motor local o pierde autenticación.");
                if (message.RequestUri.AbsolutePath == "/object_info") return Json(nodes);
                if (message.RequestUri.AbsolutePath == "/prompt")
                {
                    using var body = JsonDocument.Parse(await message.Content!.ReadAsStringAsync());
                    assert(body.RootElement.GetProperty("prompt").GetProperty("31").GetProperty("inputs").GetProperty("prompt").GetString() == "Un paisaje con Frieren al fondo", "Gemma no recibe el pedido completo.");
                    submitted = true; return Json(new { prompt_id = promptId });
                }
                return Json(new Dictionary<string, object> { [promptId] = new { status = new { completed = true, status_str = "success" }, outputs = new Dictionary<string, object> { ["32"] = new { text = new[] { expected } } } } });
            }));
            var client = new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture");
            var text = await client.AnalyzeReferenceAsync(ReferenceAnalysis.Plan, "Un paisaje con Frieren al fondo", 42, null, default, false);
            assert(submitted && text == expected && client.LastPreparedPrompt is null, "El JSON se transforma en descripción o se contamina con nombres antepuestos.");
        });
        await test("Animación: proporciones automáticas y más detalle sin aumentar pasos", () =>
        {
            assert(VisualAnimation.ForReference(2048, 1536) == (640, 480), "La referencia 4:3 no conserva su encuadre estándar.");
            assert(VisualAnimation.ForReference(2048, 1536, true) == (768, 576), "No se aplica el aumento de detalle para 4:3.");
            foreach (var (w, h) in new[] { (2048, 1536), (1536, 2048), (2560, 1440), (1440, 2560), (1024, 1024) })
            foreach (var high in new[] { false, true })
            {
                var canvas = VisualAnimation.ForReference(w, h, high);
                assert(canvas.Width % 16 == 0 && canvas.Height % 16 == 0 && canvas.Width <= 832 && canvas.Height <= 832
                    && canvas.Width * canvas.Height <= (high ? 460800 : 331776), "Lienzo fuera del presupuesto de animación.");
                assert(Math.Abs((double)canvas.Width / canvas.Height / ((double)w/h) - 1) < .02, "Se impone un formato distinto al de la referencia.");
                new VisualRequest(VisualTask.Animation, "camina", canvas.Width, canvas.Height, 42).Validate();
            }
            var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Animation, "Saluda", 768, 576, 42), new string('a', 32), "ref.png"));
            assert(graph.GetProperty("21").GetProperty("inputs").GetProperty("fit_mode").GetString() == "animation", "La animación mantiene franjas de relleno.");
            var still = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Edit, "rojo", 2048, 2048, 42), new string('a', 32), "ref.png"));
            assert(!still.GetProperty("21").GetProperty("inputs").TryGetProperty("fit_mode", out _), "La corrección de animación cambia el encuadre de edición.");
            return Task.CompletedTask;
        });
        await test("Preparación visual: los tres modelos vienen seleccionados sin aceptar licencias", () =>
        {
            var fresh = new VisualSettings();
            assert(fresh.FullEdit && fresh.EnhancePrompt && fresh.LargeAssistant && fresh.IncludeAnimation, "Los tres modelos no están seleccionados por defecto.");
            assert(!fresh.HiDreamLicenseAccepted && !fresh.LicenseAccepted, "Se aceptaron licencias automáticamente.");
            var previous = JsonSerializer.Deserialize<VisualSettings>("{\"EnhancePrompt\":false,\"IncludeAnimation\":false}")!;
            previous.Normalize();
            assert(!previous.EnhancePrompt && !previous.IncludeAnimation, "Se sobrescribió una selección explícita anterior.");
            return Task.CompletedTask;
        });
        await test("Editar: convertir en persona real usa la referencia y conserva rasgos en la descripción", () =>
        {
            var request = new VisualRequest(VisualTask.Edit, "Hacela una persona real. Mantené la bufanda.", 2048, 2048, 12, Fibo: true);
            foreach (var text in new[] { request.Prompt, "Hacelo un hombre real", "Que no parezca anime, hacela una persona real", "Humanizala", "Que parezca una persona real", "Pasá este personaje de anime a una foto realista", "Pasá este personaje de anime a una persona real", "Hacela como si fuera una mujer real", "Versión live action", "Turn her into a real person" })
                assert(VisualPrompts.IsPhotoConversion(request with { Prompt = text }), "Conversión no detectada: " + text);
            foreach (var text in new[] { "Cambiá solo la bufanda", "No la conviertas en una persona real", "Pasá esta persona real a anime", "Poné el texto «persona real»", "Un fondo realista", "Conservala como anime", "No la hagas una persona real", "Cambiá la ropa sin convertirla en una persona real", "Hacé solo el fondo más realista", "Hacelo realista, es un auto" })
                assert(!VisualPrompts.IsPhotoConversion(request with { Prompt = text }), "Cambio de estilo no solicitado: " + text);
            assert(!VisualPrompts.IsPhotoConversion(request with { Task = VisualTask.Animation }), "Se alteró la animación.");
            var vgl = JsonSerializer.SerializeToElement(VisualWorkflows.BuildVgl(request, request.Prompt, "ref.png"));
            assert(vgl.GetProperty("20").GetProperty("inputs").GetProperty("image").GetString() == "ref.png"
                && vgl.GetProperty("31").GetProperty("inputs").GetProperty("image")[0].GetString() == "22", "Qwen no recibe el personaje.");
            var raw = """{"edit_instruction":"Keep the scarf.","short_description":"Red scarf and blue eyes."}""";
            var caption = VisualWorkflows.FiboCaption(raw, request.Prompt, true, photo: true);
            var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(request, new string('b', 32), "ref.png", caption));
            var inputs = graph.GetProperty("4").GetProperty("inputs");
            using var decoded = JsonDocument.Parse(inputs.GetProperty("prompt").GetString()!);
            assert(decoded.RootElement.GetProperty("structured_caption").GetProperty("short_description").GetString()!.Contains("blue eyes")
                && decoded.RootElement.GetProperty("edit_instruction").GetString()!.Contains("Keep the scarf.")
                && inputs.GetProperty("negative_prompt").GetString()!.Contains("cel shading")
                && inputs.GetProperty("images.image_1")[0].GetString() == "20", "Se perdió la transformación o la referencia.");
            var plain = request with { Prompt = "Cambiá solo el color de la bufanda." };
            assert(!VisualWorkflows.BuildVgl(plain, plain.Prompt, "ref.png").ContainsKey("20"), "Se alteró una edición puntual.");
            var hi = request with { Fibo = false };
            assert(JsonSerializer.Serialize(VisualWorkflows.Build(hi, new string('a', 32), "ref.png")).Contains("live-action photograph"), "HiDream sin asistente perdió el pedido.");
            assert(JsonSerializer.Serialize(VisualWorkflows.BuildPrepare(hi with { EnhancePrompt = true }, "ref.png")).Contains("live-action photograph"), "Gemma no recibió la transformación.");
            return Task.CompletedTask;
        });
        await test("HiDream principal: migración, selección manual y reconstrucción de retrato", () =>
        {
            var gpu = new GpuInfo(0, "NVIDIA GeForce RTX 5080", 16384, 15000, "fixture");
            assert(VisualSizes.ForReference(2048, 1536) == (2304, 1728) && VisualSizes.ForReference(1536, 2048) == (1728, 2304), "Formato de máxima calidad incorrecto.");
            var old = JsonSerializer.Deserialize<VisualSettings>("""{"PreferHiDream":false,"FiboLicenseAccepted":true}""")!;
            assert(!old.Fibo(gpu) && !old.Accepted(gpu) && old.Ltx(gpu), "Migración de generador o licencia incorrecta.");
            old.PreferFibo = true;
            assert(JsonSerializer.Deserialize<VisualSettings>(JsonSerializer.Serialize(old))!.Fibo(gpu), "Se perdió la selección explícita de Fibo.");
            var r = new VisualRequest(VisualTask.Edit, "Hacela una persona real", 2048, 2048, 17, EnhancePrompt: true);
            var id = new string('a', 32);
            var stage = JsonSerializer.SerializeToElement(VisualWorkflows.BuildPrepare(r, "ref.png"));
            assert(stage.GetProperty("31").GetProperty("inputs").TryGetProperty("image", out _), "Gemma perdió la referencia.");
            var final = JsonSerializer.SerializeToElement(VisualWorkflows.Build(r, id, "ref.png", "A photographic portrait."));
            assert(!final.TryGetProperty("23", out _) && !final.TryGetProperty("20", out _)
                && final.GetProperty("5").GetProperty("inputs").GetProperty("text").GetString()!.Contains("cel shading"), "Se copiaron los píxeles de la ilustración.");
            var direct = JsonSerializer.SerializeToElement(VisualWorkflows.Build(r with { EnhancePrompt = false }, id, "ref.png"));
            assert(direct.TryGetProperty("23", out _) && direct.GetProperty("5").GetProperty("inputs").GetProperty("text").GetString() == "",
                "La conversión directa debe mantener la referencia y la guía negativa vacía.");
            assert(VisualWorkflows.Build(r with { Prompt = "Cambiá el color del pelo" }, id, "ref.png", "Change hair color.").ContainsKey("23"), "La edición puntual perdió su referencia.");
            return Task.CompletedTask;
        });
        await test("Fibo: selección por GPU, licencias independientes, VGL y escalado exacto", () =>
        {
            var settings = new VisualSettings { HiDreamLicenseAccepted = true, PreferFibo = true };
            foreach (var name in new[] { "RTX 5080", "RTX 5070 Ti", "RTX 3090" })
            {
                var gpu = new GpuInfo(0, "NVIDIA GeForce " + name, name.Contains("3090") ? 24576 : 16384, 15000, "fixture");
                var fibo = !gpu.IsRtx3090;
                assert(settings.Fibo(gpu) == fibo && settings.Accepted(gpu) != fibo, "Licencias heredadas o GPU incorrecta.");
                var files = VisualCatalog.For(false, gpu, false, fibo: true);
                assert(fibo ? files.SequenceEqual(VisualCatalog.FiboModels) : files.Single() == VisualCatalog.HiDreamFull, "Perfil cruzado.");
                var args = VisualRuntime.Arguments(new AppPaths(root), gpu, 8000, true);
                assert(args.Contains("3.6") == fibo && args.Contains("--lowvram") != fibo, "Reserva de VRAM incorrecta.");
                settings.PreferFibo = false;
                assert(!settings.Fibo(gpu) && settings.Accepted(gpu), "No se recupera HiDream.");
                settings.PreferFibo = true;
            }
            var request = new VisualRequest(VisualTask.Edit, "Cambiá el sombrero", 2048, 2048, 1, Fibo: true);
            var vgl = JsonSerializer.Serialize(VisualWorkflows.BuildVgl(request, request.Prompt, "test.png"));
            assert(vgl.Contains(VisualCatalog.FiboEncoder.Asset.FileName) && !vgl.Contains("gemma"), "VGL exige Gemma.");
            var safe = VisualWorkflows.FiboCaption("""{"edit_instruction":"Turn hat green","short_description":"invented room","background_setting":"invented room"}""", request.Prompt, true);
            assert(!safe.Contains("invented") && safe.Contains("Turn hat green"), "Una edición inventó un fondo.");
            var caption = VisualWorkflows.FiboCaption("invalid", request.Prompt, true);
            using var parsed = JsonDocument.Parse(caption);
            assert(parsed.RootElement.GetProperty("edit_instruction").GetString() == request.Prompt, "Se perdió la edición.");
            var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(request, new string('a', 32), "test.png", caption));
            var inputs = graph.GetProperty("4").GetProperty("inputs");
            assert(inputs.GetProperty("width").GetInt32() == 1024 && inputs.GetProperty("images.image_1")[0].GetString() == "20", "Tamaño o referencia incorrectos.");
            assert(graph.GetProperty("16").GetProperty("class_type").GetString() == "ImageUpscaleWithModel", "Falta escalado.");
            assert(!VisualWorkflows.Build(request with { Width = 1024, Height = 1024 }, new string('b', 32), "test.png", caption).ContainsKey("16"), "Se amplió dos veces.");
            return Task.CompletedTask;
        });
        await test("HiDream: flujo nativo, referencias reales y asistente opcional por etapas", () =>
        {
            foreach (var kind in new[] { VisualTask.Image, VisualTask.Edit })
            foreach (var assistant in new[] { false, true })
            {
                var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(kind, "El brazo rojo", 1024, 1024, 42, EnhancePrompt: assistant), new string('a', 32), "reference.png"));
                File.WriteAllText(Path.Combine(root, $"hidream-{kind}-{assistant}-graph.json"), graph.GetRawText());
                assert(graph.GetProperty("1").GetProperty("class_type").GetString() == "CheckpointLoaderSimple", "No se carga el checkpoint integrado.");
                assert(graph.GetProperty("8").GetProperty("inputs").GetProperty("steps").GetInt32() == 50, "Full no usa su calendario de 50 pasos.");
                assert(graph.GetProperty("23").GetProperty("inputs").GetProperty("images.image_1")[0].GetString() == "21", "La referencia no llega a HiDream.");
                assert(graph.TryGetProperty("31", out _) == assistant, "Asistente obligatorio o ignorado.");
                if (assistant) assert(graph.GetProperty("31").GetProperty("inputs").GetProperty("image")[0].GetString() == "22"
                    && graph.GetProperty("22").GetProperty("inputs").GetProperty("width").GetInt32() == 1024, "El asistente no ve una referencia acotada.");
                if (assistant) assert(graph.GetProperty("30").GetProperty("class_type").GetString() == "ForjaAssistantLoader", "La carga genérica puede enviar el asistente a CPU.");
                assert(graph.GetProperty("4").GetProperty("inputs").GetProperty("text")[0].GetString() == "32", "No se registra el pedido utilizado.");
            }
            var plain = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, "Robot", 2048, 2048, 1), new string('a', 32)));
            File.WriteAllText(Path.Combine(root, "hidream-Create-graph.json"), plain.GetRawText());
            assert(!plain.TryGetProperty("20", out _), "Se heredó una referencia.");
            assert(!new VisualSettings { LicenseAccepted = true }.HiDreamLicenseAccepted, "Se aceptan licencias durante la migración.");
            return Task.CompletedTask;
        });
        await test("HiDream: la descripción preparada se revisa y el asistente no se repite", () =>
        {
            var request = new VisualRequest(VisualTask.Image, "El brazo rojo", 1024, 1024, 42, EnhancePrompt: true);
            var reviewed = JsonSerializer.SerializeToElement(VisualWorkflows.Build(request, new string('a', 32), "reference.png", "Descripción corregida por la persona"));
            assert(!reviewed.TryGetProperty("31", out _) && !reviewed.TryGetProperty("30", out _) && !reviewed.TryGetProperty("32", out _), "El asistente se ejecutó de nuevo tras la revisión.");
            assert(reviewed.GetProperty("4").GetProperty("inputs").GetProperty("text").GetString() == "Descripción corregida por la persona", "No se envía el texto revisado.");
            assert(reviewed.GetProperty("23").GetProperty("inputs").GetProperty("images.image_1")[0].GetString() == "21", "La revisión perdió la referencia.");
            var prepare = JsonSerializer.SerializeToElement(VisualWorkflows.BuildPrepare(new(VisualTask.Edit, "Cambiá el brazo", 1024, 1024, 42, EnhancePrompt: true), "reference.png"));
            File.WriteAllText(Path.Combine(root, "hidream-prepare-graph.json"), prepare.GetRawText());
            assert(prepare.GetProperty("31").GetProperty("class_type").GetString() == "TextGenerate", "La preparación no usa el asistente.");
            assert(prepare.GetProperty("31").GetProperty("inputs").GetProperty("image")[0].GetString() == "22", "La preparación no analiza la referencia.");
            assert(!prepare.TryGetProperty("1", out _) && !prepare.TryGetProperty("11", out _) && !prepare.TryGetProperty("13", out _), "La preparación carga la difusión o escribe resultados.");
            assert(VisualWorkflows.BuildPrepare(new(VisualTask.Image, "Robot", 1024, 1024, 1, EnhancePrompt: true), null).Values.Count == 3, "La preparación sin referencia ejecuta nodos de más.");
            try { VisualWorkflows.BuildPrepare(new(VisualTask.Image, "Robot", 1024, 1024, 1), null); throw new Exception("Se preparó una descripción con el asistente desactivado."); } catch (InvalidDataException) { }
            var movement = JsonSerializer.SerializeToElement(VisualWorkflows.BuildPrepare(new(VisualTask.Animation, "que camine", 768, 448, 1, EnhancePrompt: true), "start.png"));
            assert(movement.GetProperty("31").GetProperty("class_type").GetString() == "TextGenerate" && movement.GetProperty("31").GetProperty("inputs").GetProperty("system_prompt").GetString()!.Contains("movimiento"), "La animación no prepara el movimiento en inglés.");
            assert(movement.GetProperty("31").GetProperty("inputs").GetProperty("prompt").GetString() == "que camine", "La animación no recibe el pedido textual.");
            assert(movement.GetProperty("31").GetProperty("inputs").GetProperty("image")[0].GetString() == "22" && !movement.TryGetProperty("1", out _), "La preparación de animación no ve el marco inicial o carga difusión.");
            var animated = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Animation, "que camine", 768, 448, 1, EnhancePrompt: true), new string('a', 32), "start.png", "The character walks slowly forward."));
            assert(animated.GetProperty("4").GetProperty("inputs").GetProperty("text").GetString()!.Contains("The character walks slowly forward."), "La animación descarta el movimiento preparado.");
            assert(!animated.TryGetProperty("31", out _), "La animación vuelve a ejecutar el asistente.");
            return Task.CompletedTask;
        });
        await test("HiDream Full: crear y editar conservan la receta y el encuadre", () =>
        {
            var prefix = new string('a', 32);
            assert(VisualSizes.ForReference(1024, 1024) == (2048, 2048) && VisualSizes.ForReference(1024, 576) == (2560, 1440)
                && VisualSizes.ForReference(1024, 1536) == (1664, 2496) && VisualSizes.ForReference(3000, 2000) == (2496, 1664),
                "El tamaño con referencia no usa el régimen entrenado ni su encuadre.");
            assert(VisualSizes.ForReference(4000, 1000) == (3104, 1312) && VisualSizes.ForReference(0, 0) == (2048, 2048), "Falta el encuadre más cercano o el valor por defecto.");
            new VisualRequest(VisualTask.Image, "x", 2560, 1440, 1).Validate();
            try { new VisualRequest(VisualTask.Image, "x", 2112, 2048, 1).Validate(); throw new Exception("Se aceptó un presupuesto de píxeles mayor al entrenado."); } catch (InvalidDataException) { }
            var edit = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Edit, "Cambiá solo el brazo", 1024, 1024, 42), prefix, "reference.png"));
            assert(edit.GetProperty("9").GetProperty("class_type").GetString() == "KSamplerSelect", "La edición conserva el muestreador destilado.");
            assert(edit.GetProperty("9").GetProperty("inputs").GetProperty("sampler_name").GetString() == "dpmpp_2m_sde_gpu", "La edición no usa el muestreador Full.");
            assert(!edit.GetProperty("9").GetProperty("inputs").TryGetProperty("noise_clip_std", out _), "La edición reinyecta ruido por paso.");
            assert(edit.GetProperty("7").GetProperty("inputs").GetProperty("noise_scale").GetDouble() == 8.0, "La edición pierde la escala de ruido de Full.");
            assert(edit.GetProperty("8").GetProperty("inputs").GetProperty("steps").GetInt32() == 50 && edit.GetProperty("11").GetProperty("inputs").GetProperty("cfg").GetDouble() == 5.0, "La edición cambió el calendario o la guía.");
            var personalized = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, "Frieren volando", 1024, 1024, 42), prefix, "wiki-reference.png"));
            assert(personalized.GetProperty("9").GetProperty("class_type").GetString() == "KSamplerSelect", "Una referencia única no usa el programador de edición.");
            var create = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, "Robot", 1024, 1024, 42), prefix));
            assert(create.GetProperty("9").GetProperty("inputs").GetProperty("sampler_name").GetString() == "dpmpp_2m_sde_gpu"
                && create.GetProperty("5").GetProperty("class_type").GetString() == "CLIPTextEncode", "Crear Full no usa su muestreador ni una rama negativa real.");
            return Task.CompletedTask;
        });
        await test("Asistente: entiende el pedido, conserva los nombres y usa muestreo fiel", () =>
        {
            var prefix = new string('a', 32);
            var create = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, "quiero generar una imagen de frieren de anime", 1024, 1024, 42, EnhancePrompt: true), prefix));
            var assistant = create.GetProperty("31").GetProperty("inputs");
            var createPrompt = assistant.GetProperty("system_prompt").GetString()!;
            assert(assistant.GetProperty("prompt").GetString() == "quiero generar una imagen de frieren de anime", "El asistente no recibe el pedido textual.");
            assert(createPrompt.Contains("nombre propio") && createPrompt.Contains("textualmente"), "El asistente no conserva los nombres escritos.");
            assert(createPrompt.Contains("idioma"), "El asistente no entiende el pedido en su idioma.");
            assert(createPrompt.Contains("de los 90"), "Se perdió la regla de estilos generales.");
            assert(createPrompt.Contains("no inventes un paisaje"), "El asistente puede inventar un paisaje que nadie pidió.");
            assert(assistant.GetProperty("max_length").GetInt32() == 2048 && assistant.GetProperty("sampling_mode.temperature").GetDouble() == 0.5
                && assistant.GetProperty("sampling_mode.top_p").GetDouble() == 0.9 && assistant.GetProperty("sampling_mode.min_p").GetDouble() == 0.02, "El muestreo del asistente pierde fidelidad.");
            var scene = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, "la elfa volando de noche", 1024, 1024, 42, EnhancePrompt: true), prefix, "ref.png", null, "Frieren (character)"));
            assert(scene.GetProperty("31").GetProperty("inputs").GetProperty("system_prompt").GetString()!.Contains("referencia elegida"), "La escena con referencia no pide el título de la referencia.");
            assert(scene.GetProperty("31").GetProperty("inputs").GetProperty("system_prompt").GetString()!.Contains("paisaje"), "Una referencia amplia puede convertirse en el tema.");
            assert(scene.GetProperty("31").GetProperty("inputs").GetProperty("prompt").GetString()!.Contains("Frieren (character)"), "Se pierde el nombre de la referencia elegida.");
            var prepared = JsonSerializer.SerializeToElement(VisualWorkflows.BuildPrepare(new(VisualTask.Edit, "cambiá el brazo a rojo", 1024, 1024, 42, EnhancePrompt: true), "ref.png"));
            assert(prepared.GetProperty("31").GetProperty("inputs").GetProperty("system_prompt").GetString()!.Contains("conocimiento implícito"), "Editar no resuelve el conocimiento implícito del pedido.");
            assert(prepared.GetProperty("31").GetProperty("inputs").GetProperty("system_prompt").GetString()!.Contains("permanecer igual"), "Editar no usa la instrucción de edición.");
            return Task.CompletedTask;
        });
        await test("Asistente: el nombre pedido sobrevive a la descripción preparada", async () =>
        {
            assert(VisualPrompts.EnsureNamedSubject("An anime elf in a forest.", "la elfa del anime frieren", null).Contains("frieren"), "Se perdió el nombre detectado.");
            assert(VisualPrompts.EnsureNamedSubject("An elf.", "una elfa", "Frieren (character)") == "Featuring Frieren. An elf.", "No se impuso el título de la referencia.");
            assert(VisualPrompts.EnsureNamedSubject("Frieren in a forest.", "frieren", null) == "Frieren in a forest.", "Se duplicó un nombre ya presente.");
            assert(VisualPrompts.EnsureNamedSubject("A robot.", "un robot caminando", null) == "A robot.", "Se agregó un nombre inexistente.");
            var request = new VisualRequest(VisualTask.Image, "la elfa del anime frieren", 1024, 1024, 42, EnhancePrompt: true);
            var prepared = VisualWorkflows.BuildPrepare(request, null, "Frieren (character)");
            var nodes = prepared.Values.Select(n => JsonSerializer.SerializeToElement(n).GetProperty("class_type").GetString()!).Distinct().ToDictionary(x => x, _ => new { });
            var promptId = Guid.NewGuid().ToString();
            using var http = new HttpClient(new AsyncHandler((message, _) => Task.FromResult(message.RequestUri!.AbsolutePath switch
            {
                "/object_info" => Json(nodes),
                "/prompt" => Json(new { prompt_id = promptId }),
                _ => Json(new Dictionary<string, object> { [promptId] = new { status = new { completed = true, status_str = "success" }, outputs = new Dictionary<string, object> { ["32"] = new { text = new[] { "A generic elf in a forest." } } } } })
            })));
            var text = await new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture").PreparePromptAsync(request, null, null, default, false, null, "Frieren (character)");
            assert(text.Contains("Frieren") && text.Contains("A generic elf"), "La descripción preparada perdió el nombre pedido.");
        });
        await test("HiDream: editar con el modelo Full usa la receta oficial", () =>
        {
            var prefix = new string('a', 32);
            var full = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Edit, "Cambiá el brazo", 2048, 2048, 42, FullEdit: true), prefix, "reference.png"));
            assert(full.GetProperty("1").GetProperty("inputs").GetProperty("ckpt_name").GetString() == VisualCatalog.HiDreamFull.Asset.FileName, "La edición con Full no carga su checkpoint.");
            assert(full.GetProperty("8").GetProperty("inputs").GetProperty("steps").GetInt32() == 50 && full.GetProperty("11").GetProperty("inputs").GetProperty("cfg").GetDouble() == 5.0, "La edición con Full no usa 50 pasos y CFG 5.");
            assert(full.GetProperty("9").GetProperty("inputs").GetProperty("sampler_name").GetString() == "dpmpp_2m_sde_gpu", "La edición con Full no usa el muestreador oficial.");
            assert(full.GetProperty("5").GetProperty("class_type").GetString() == "CLIPTextEncode", "La edición con Full necesita rama negativa para CFG.");
            assert(full.GetProperty("10").GetProperty("class_type").GetString() == "HiDreamO1PatchSeamSmoothing"
                && full.GetProperty("10").GetProperty("inputs").GetProperty("passes").GetString() == "ramp_2_4"
                && full.GetProperty("8").GetProperty("inputs").GetProperty("model")[0].GetString() == "10"
                && full.GetProperty("11").GetProperty("inputs").GetProperty("model")[0].GetString() == "10", "La edición con Full no suaviza costuras.");
            assert(full.GetProperty("7").GetProperty("inputs").GetProperty("noise_scale").GetDouble() == 8.0, "La edición con Full no usa la escala de ruido del modelo.");
            foreach (var task in new[] { VisualTask.Image, VisualTask.Edit })
            foreach (var historicalFlag in new[] { false, true })
            {
                var unified = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(task, "Robot", 2048, 2048, 42, FullEdit: historicalFlag, HighPrecision: historicalFlag), prefix, task == VisualTask.Edit ? "reference.png" : null));
                assert(unified.GetProperty("1").GetProperty("inputs").GetProperty("ckpt_name").GetString() == VisualCatalog.HiDreamFull.Asset.FileName
                    && unified.GetProperty("8").GetProperty("inputs").GetProperty("steps").GetInt32() == 50
                    && unified.GetProperty("11").GetProperty("inputs").GetProperty("cfg").GetDouble() == 5
                    && unified.GetProperty("10").GetProperty("class_type").GetString() == "HiDreamO1PatchSeamSmoothing", "Los ajustes heredados reactivan Dev o pierden la receta Full.");
            }
            assert(VisualCatalog.For(false, null, false, true).SequenceEqual(VisualCatalog.For(false, null, false, false)), "Full se descarga dos veces por una opción antigua.");
            assert(VisualCatalog.For(true, null, true, true).Count(m => m == VisualCatalog.HiDreamFull) == 1, "Preparar con animaciones duplica Full.");
            return Task.CompletedTask;
        });
        await test("Asistente: Gemma 12B es único y los ajustes heredados no reactivan E4B", () =>
        {
            var prefix = new string('a', 32);
            var small = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, "frieren", 1024, 1024, 42, EnhancePrompt: true), prefix));
            assert(small.GetProperty("30").GetProperty("inputs").GetProperty("clip_name").GetString() == VisualCatalog.PromptAssistant12B.Asset.FileName, "El asistente predeterminado no es 12B.");
            var large = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Image, "frieren", 1024, 1024, 42, EnhancePrompt: true, LargeAssistant: true), prefix));
            assert(large.GetProperty("30").GetProperty("inputs").GetProperty("clip_name").GetString() == VisualCatalog.PromptAssistant12B.Asset.FileName, "El asistente grande no llega al grafo.");
            var prepare = JsonSerializer.SerializeToElement(VisualWorkflows.BuildPrepare(new(VisualTask.Image, "frieren", 1024, 1024, 42, EnhancePrompt: true, LargeAssistant: true), null));
            assert(prepare.GetProperty("30").GetProperty("inputs").GetProperty("clip_name").GetString() == VisualCatalog.PromptAssistant12B.Asset.FileName, "La preparación del asistente grande usa el archivo chico.");
            var profile = VisualCatalog.For(false, null, true, false, true);
            assert(profile.Contains(VisualCatalog.PromptAssistant12B) && !profile.Contains(VisualCatalog.PromptAssistant), "El perfil no cambia de asistente.");
            assert(VisualCatalog.DownloadBytes(false, null, true, true, true) == VisualCatalog.DownloadBytes(false, null, true, true, false), "Un ajuste antiguo altera la descarga del único asistente.");
            var oldSettings = new VisualSettings { FullEdit = false, LargeAssistant = false }; oldSettings.Normalize();
            assert(oldSettings.FullEdit && oldSettings.LargeAssistant, "Los ajustes heredados no migran al perfil único.");
            assert(VisualCatalog.Legacy.Contains(VisualCatalog.PromptAssistant) && VisualCatalog.Legacy.Contains(VisualCatalog.HiDream) && VisualCatalog.Legacy.Contains(VisualCatalog.HiDreamBf16), "No se pueden limpiar modelos retirados.");
            return Task.CompletedTask;
        });
        await test("HiDream: perfil de descarga por GPU e importación inválida conserva el original", async () =>
        {
            var card = new GpuInfo(0, "NVIDIA GeForce RTX 3090", 24576, 24576, "fixture");
            assert(VisualCatalog.For(false, card, false).Single() == VisualCatalog.HiDreamFull, "La 3090 no usa Full.");
            assert(VisualCatalog.For(false, null, false).Single() == VisualCatalog.HiDreamFull, "Se descargan variantes innecesarias.");
            var paths = new AppPaths(Path.Combine(root, "hidream-import")); var wrong = Path.Combine(paths.Root, VisualCatalog.HiDream.Asset.FileName); File.WriteAllText(wrong, "invalid");
            try { await new VisualProvisioner(paths, null!).ImportModelsAsync([wrong], null, default); throw new Exception("Se importó un modelo incorrecto."); } catch (InvalidDataException) { }
            assert(!File.Exists(VisualCatalog.PathFor(paths, VisualCatalog.HiDream)) && File.Exists(wrong), "Una importación fallida cambió los archivos.");
        });
        await test("Visual: referencias en línea detectan Frieren y distinguen personaje de serie", () =>
        {
            foreach (var idea in new[] { "anime de los 90", "generar una imagen de anime de los 90", "estética anime noventera", "un paisaje con estilo retro", "1990s anime style", "un robot caminando" })
                assert(VisualReferenceSearch.AutomaticSubject(idea) is null, "Un concepto general se convierte en una obra: " + idea);
            assert(VisualReferenceSearch.AutomaticSubject("Frieren volando con estilo anime de los 90") == "Frieren", "Se perdió el personaje al pedir un estilo.");
            foreach (var prompt in new[] { "frieren la elfa del anime, volando con su baston magico", "frieren del anime, volando con su baston magico", "Frieren the elf flying with her staff" })
                assert(VisualReferenceSearch.AutomaticSubject(prompt)!.Equals("Frieren", StringComparison.OrdinalIgnoreCase), "Se confunde el nombre con su descripción: " + prompt);
            assert(VisualReferenceSearch.SuggestSubject("Sailor Moon la guerrera, volando") == "Sailor Moon", "Se recorta un nombre compuesto.");
            assert(VisualReferenceSearch.SuggestSubject("generar una imagen de frieren volando") == "frieren", "La búsqueda incluye la acción.");
            assert(VisualReferenceSearch.SuggestSubject("Create an image of Frieren flying") == "Frieren", "La sugerencia en inglés incluye el pedido.");
            foreach (var phrase in new[] { "frieren (la elfa del anime)", "la elfa del anime frieren", "quiero a frieren, la elfa del anime", "una elfa del anime llamada frieren", "frieren anime frieren (la elfa del anime)" })
                assert(VisualReferenceSearch.AutomaticSubject(phrase)?.Equals("frieren", StringComparison.OrdinalIgnoreCase) == true, "Se pierde el nombre en: " + phrase);
            assert(VisualReferenceSearch.AutomaticSubject("una elfa genérica en un bosque") is null, "Una descripción sin nombre se convierte en referencia.");
            assert(VisualReferenceSearch.SuggestSubject("") == "", "El pedido vacío falla.");
            var series = new VisualReference("Frieren", "https://en.wikipedia.org/wiki/Frieren", "https://upload.wikimedia.org/series.jpg", "Frieren");
            var character = series with { Title = "Frieren (character)" };
            assert(VisualReferenceSearch.AutomaticMatch([series, character], "frieren") == character, "Se usa la portada de la serie en lugar del personaje.");
            assert(!VisualReferenceSearch.AllowedImage("http://127.0.0.1/file") && !VisualReferenceSearch.AllowedImage("https://upload.wikimedia.org.evil.test/a.png") && !VisualReferenceSearch.AllowedImage("https://user@upload.wikimedia.org/a.png"), "Referencia externa insegura.");
            return Task.CompletedTask;
        });
        await test("Visual: animación conserva marco, orientación, estilo y pedido de movimiento", () =>
        {
            foreach (var format in new[] { 0, 1, 2 })
            {
                var (width, height) = VisualAnimation.Dimensions(format);
                var request = new VisualRequest(VisualTask.Animation, "que transite por el camino", width, height, 42);
                request.Validate();
                var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(request, new string('a', 32), "car.png"));
                var prompt = graph.GetProperty("4").GetProperty("inputs").GetProperty("text").GetString()!;
                assert(prompt.Contains(request.Prompt) && prompt.Contains("visual style"), "Se pierde el movimiento original o el estilo.");
                assert(graph.GetProperty("5").GetProperty("class_type").GetString() == "CLIPTextEncode", "Wan recibe un negativo vacío.");
                assert(graph.GetProperty("21").GetProperty("class_type").GetString() == "ForjaFitReference", "La referencia se recorta en el nodo Wan.");
                assert(graph.GetProperty("6").GetProperty("inputs").GetProperty("start_image")[0].GetString() == "21", "No se usa el marco ajustado.");
                assert(width * height <= 768 * 448, "El nuevo formato aumenta el presupuesto de píxeles.");
            }
            try { VisualWorkflows.Build(new(VisualTask.Animation, "car moving", 768, 448, 1), new string('a', 32)); throw new Exception("Wan I2V aceptó una animación sin referencia."); }
            catch (InvalidDataException) { }
            return Task.CompletedTask;
        });
        await test("Visual: búsqueda real del protocolo, imagen acotada y procedencia persistente", async () =>
        {
            var sawQuery = false;
            using var search = new VisualReferenceSearch(new AsyncHandler((request, _) =>
            {
                if (request.RequestUri!.Host == "en.wikipedia.org")
                {
                    sawQuery = request.RequestUri.Query.Contains("gsrsearch=Frieren") && request.RequestUri.Query.Contains("pithumbsize=1024") && request.RequestUri.Query.Contains("pageprops") && request.Headers.Authorization is null;
                    var pages = new object[]
                    {
                        new { title = "Frieren (character)", fullurl = "https://en.wikipedia.org/wiki/Frieren_(character)", thumbnail = new { source = "https://upload.wikimedia.org/frieren.png", width = 800, height = 1000 } },
                        new { title = "Casa", fullurl = "https://en.wikipedia.org/wiki/Casa", thumbnail = new { source = "https://upload.wikimedia.org/casa.png", width = 1600, height = 900 }, pageprops = new Dictionary<string, string> { ["disambiguation"] = "" } },
                        new { title = "Frieren", fullurl = "https://en.wikipedia.org/wiki/Frieren", thumbnail = new { source = "https://upload.wikimedia.org/series.png", width = 1600, height = 900 } },
                        new { title = "frieren", fullurl = "https://en.wikipedia.org/wiki/frieren", thumbnail = new { source = "https://upload.wikimedia.org/portrait.png", width = 700, height = 900 } }
                    };
                    return Task.FromResult(Json(new { query = new { pages } }));
                }
                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([137, 80, 78, 71, 13, 10, 26, 10]) }; response.Content.Headers.ContentType = new("image/png"); return Task.FromResult(response);
            }));
            var choices = await search.SearchAsync("Frieren", default);
            assert(choices[0].Title == "Frieren (character)" && choices[0].Width == 800 && choices[0].Height == 1000, "No se leyeron las dimensiones de la referencia o se eligió otra página.");
            assert(choices[1].Title == "frieren" && !VisualReferenceSearch.LooksLikeScene(choices[1]) && VisualReferenceSearch.LooksLikeScene(choices[2]), "Una escena horizontal se prefiere sobre una imagen del personaje.");
            var reference = choices[0];
            var file = await search.DownloadAsync(reference, Path.Combine(root, "web-references"), default);
            assert(sawQuery && File.Exists(file), "No se obtuvo la referencia por el protocolo previsto.");
            var paths = new AppPaths(Path.Combine(root, "web-provenance")); var store = new VisualJobStore(paths); store.Save(new() { OnlineReference = reference });
            assert(store.Read().Single().OnlineReference == reference, "Se perdió el origen de la referencia.");
        });
        await test("Visual: formatos falsos, redirecciones y cancelación no se convierten en referencias", async () =>
        {
            var reference = new VisualReference("Fixture", "https://en.wikipedia.org/wiki/Fixture", "https://upload.wikimedia.org/a.png", "Fixture");
            using var invalid = new VisualReferenceSearch(new AsyncHandler((_, _) => Task.FromResult(Json(new { error = "not an image" }))));
            try { await invalid.DownloadAsync(reference, root, default); throw new Exception("Se aceptó texto como imagen."); } catch (InvalidDataException) { }
            using var redirected = new VisualReferenceSearch(new AsyncHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect))));
            try { await redirected.SearchAsync("Fixture", default); throw new Exception("Se aceptó una redirección."); } catch (HttpRequestException) { }
            using var waiting = new VisualReferenceSearch(new AsyncHandler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return Json(new { }); }));
            using var cancel = new CancellationTokenSource(50);
            try { await waiting.SearchAsync("Fixture", cancel.Token); throw new Exception("Se ignoró la cancelación."); } catch (OperationCanceledException) { }
        });
        await test("Visual: exportación MP4 usa DynamicCombo plano y errores distinguen memoria", () =>
        {
            var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Animation, "Robot", 768, 448, 1), new string('a', 32), "ref.png"));
            var inputs = graph.GetProperty("14").GetProperty("inputs");
            assert(inputs.GetProperty("format").GetString() == "mp4" && inputs.GetProperty("format.codec").GetString() == "h264", "Formato incompatible con la API dinámica.");
            using var typeError = JsonDocument.Parse("{\"messages\":[[\"execution_error\",{\"node_type\":\"SaveVideo\",\"exception_type\":\"TypeError\",\"exception_message\":\"missing format\"}]]}");
            var message = ComfyClient.DescribeFailure(typeError.RootElement);
            assert(message.Contains("SaveVideo") && message.Contains("missing format") && !message.Contains("sin memoria"), "Se atribuye un error de exportación a VRAM.");
            using var oom = JsonDocument.Parse("{\"messages\":[[\"execution_error\",{\"exception_type\":\"torch.OutOfMemoryError\"}]]}");
            assert(ComfyClient.DescribeFailure(oom.RootElement).Contains("sin memoria"), "Se perdió el diagnóstico de memoria.");
            AppPaths.AtomicWrite(Path.Combine(root, "video-export-graph.json"), graph.GetRawText());
            return Task.CompletedTask;
        });
        await test("Visual: extracción 7z real y rechazo previo de rutas que escapan", () =>
        {
            var destination = Path.Combine(root, "visual-7z");
            VisualProvisioner.ExtractSevenZip(Path.Combine(AppContext.BaseDirectory, "Fixtures", "empty-stream.7z"), destination, default);
            // The pinned portable archive uses LZMA2 property 0x23. A small fixture
            // alone cannot detect a regression to the library's 64 MiB limit.
            assert(SharpCompress.Common.DictionarySizeLimits.Lzma2 == (3L << 28),
                "El límite de historial LZMA2 no coincide con el diccionario de ComfyUI 0.49.0.");
            assert(File.Exists(Path.Combine(destination, "000")) && Directory.Exists(Path.Combine(destination, "NewFolder")), "No se extrajo el archivo 7z.");
            var archive = Path.Combine(root, "visual-malicious.7z");
            using (var zip = System.IO.Compression.ZipFile.Open(archive, System.IO.Compression.ZipArchiveMode.Create)) { zip.CreateEntry("valid.txt"); zip.CreateEntry("../outside.txt"); }
            var rejected = Path.Combine(root, "visual-rejected");
            try { VisualProvisioner.ExtractSevenZip(archive, rejected, default); throw new Exception("Se aceptó un paquete que escapa."); } catch (InvalidDataException) { }
            assert(!File.Exists(Path.Combine(rejected, "valid.txt")), "Se escribieron entradas antes de validar todo el paquete.");
            return Task.CompletedTask;
        });
        await test("Visual: modos y ajustes independientes conservan configuración anterior", () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-settings"));
            File.WriteAllText(paths.SettingsFile, "{\"ContextTokens\":65536,\"EngineMode\":1,\"LastProject\":\"C:\\\\proyecto\"}");
            var settings = paths.LoadSettings();
            assert(settings.Mode == AppMode.Programming && settings.Visual.Width == 2048, "La migración alteró el modo inicial.");
            settings.Mode = AppMode.Visual; settings.Visual.IncludeAnimation = true; paths.SaveSettings(settings);
            var loaded = paths.LoadSettings();
            assert(loaded.Mode == AppMode.Visual && loaded.EngineMode == EngineMode.Qwen4
                && loaded.ContextTokens == QwenPlannerProfile.Context && loaded.LastProject == settings.LastProject
                && loaded.Visual.IncludeAnimation, "Se mezclaron ajustes de los modos.");
            return Task.CompletedTask;
        });
        await test("Visual: catálogo completo fijado, animación opcional y sin Qwen/OpenCode", () =>
        {
            assert(VisualCatalog.Images.Length == 2 && VisualCatalog.For(true).Length == 6 && VisualCatalog.Legacy.Length == 7, "Faltan asistente, codificadores, VAE o gestión de modelos anteriores.");
            assert(VisualCatalog.For(false, null, true, true).Length == 2 && VisualCatalog.For(true, null, true, true).Length == 6, "El modelo Full para editar no se agrega al perfil.");
            foreach (var model in VisualCatalog.All)
            {
                assert(model.Asset.Bytes > 0 && model.Asset.Sha256.Length == 64 && !model.Asset.Url.Contains("/main/"), "Modelo sin integridad o revisión fija.");
                assert(!model.Asset.FileName.EndsWith(".ninfer"), "Se requiere el Qwen de programación.");
            }
            assert(VisualCatalog.Runtime.Url.Contains("v0.49.0") && VisualCatalog.DownloadBytes(false) < VisualCatalog.DownloadBytes(true), "Se descarga todo obligatoriamente.");
            var paths = new AppPaths(Path.Combine(root, "visual-config"));
            new VisualProvisioner(paths, null!).WriteConfiguration();
            assert(!File.Exists(paths.AgentExe) && !File.Exists(paths.ActiveModelPath(new())), "La preparación visual exige programación.");
            var guard = File.ReadAllText(Path.Combine(paths.ComfyRoot, "ComfyUI", "custom_nodes", "forja_guard", "__init__.py"));
            assert(guard.Contains("hmac.compare_digest") && guard.Contains("Authorization") && guard.Contains("Origin"), "Motor sin protección local.");
            return Task.CompletedTask;
        });
        await test("Visual: editar transmite la referencia y crear imagen nueva la omite", () =>
        {
            var edit = JsonSerializer.Serialize(VisualWorkflows.Build(new(VisualTask.Edit, "Solo el brazo izquierdo rojo", 1024, 768, 42), new string('a', 32), "referencia.png"));
            var create = JsonSerializer.Serialize(VisualWorkflows.Build(new(VisualTask.Image, "Robot", 1024, 1024, 42), new string('b', 32)));
            assert(edit.Contains("HiDreamO1ReferenceImages") && edit.Contains("referencia.png") && edit.Contains("Solo el brazo"), "No se pasó la edición condicionada.");
            assert(edit.Contains("ForjaFitReference") && !edit.Contains("ImageScale"), "La referencia de imagen se deforma para llenar el formato de salida.");
            assert(!create.Contains("HiDreamO1ReferenceImages") && !create.Contains("LoadImage"), "Imagen nueva hereda la anterior.");
            var referenced = JsonSerializer.Serialize(VisualWorkflows.Build(new(VisualTask.Image, "Frieren flying", 1024, 1024, 42), new string('b', 32), "wiki-reference.png"));
            assert(referenced.Contains("wiki-reference.png") && referenced.Contains("Create a new scene featuring the subject") && referenced.Contains("Frieren flying"), "No se aplica la referencia de identidad al crear la escena.");
            return Task.CompletedTask;
        });
        await test("Visual: animación produce MP4 y GIF con una única difusión", () =>
        {
            var graph = VisualWorkflows.Build(new(VisualTask.Animation, "Saluda", 768, 448, 42), new string('c', 32), "ref.png");
            var json = JsonSerializer.Serialize(graph);
            assert(json.Contains("WanImageToVideo") && json.Contains("ForjaSaveGif") && json.Contains("SaveVideo") && json.Contains("start_image"), "Falta un formato o referencia.");
            assert(graph.Values.Count(n => JsonSerializer.Serialize(n).Contains("\"class_type\":\"ForjaWanStage\"")) == 2, "Se requieren exactamente dos expertos para ambos formatos.");
            var normal = JsonSerializer.SerializeToElement(VisualWorkflows.Build(new(VisualTask.Animation, "Saluda", 576, 576, 42, AnimationSol: false), new string('c', 32), "ref.png"));
            var rapid = JsonSerializer.SerializeToElement(graph);
            File.WriteAllText(Path.Combine(root, "wan-normal-graph.json"), normal.GetRawText());
            File.WriteAllText(Path.Combine(root, "wan-sol-graph.json"), rapid.GetRawText());
            foreach (var id in new[] { "1", "40", "3" })
                assert(normal.GetProperty(id).GetProperty("inputs").ToString() == rapid.GetProperty(id).GetProperty("inputs").ToString(), "Sol duplica o cambia los modelos.");
            foreach (var id in new[] { "10", "11" })
            {
                var input = rapid.GetProperty(id).GetProperty("inputs");
                assert(input.GetProperty("sol").GetBoolean() && !normal.GetProperty(id).GetProperty("inputs").GetProperty("sol").GetBoolean(), "El selector Sol no llega a ambos expertos.");
                assert(input.GetProperty("steps").GetInt32() == 4 && input.GetProperty("cfg").GetDouble() == 1, "Receta destilada incorrecta.");
            }
            assert(rapid.GetProperty("10").GetProperty("inputs").GetProperty("return_with_leftover_noise").GetString() == "enable"
                && rapid.GetProperty("11").GetProperty("inputs").GetProperty("add_noise").GetString() == "disable", "Se reinicia el ruido entre expertos.");
            assert(!VisualCatalog.Animations.Contains(VisualCatalog.LegacyWan) && !VisualCatalog.Animations.Contains(VisualCatalog.LegacyWanVae)
                && VisualCatalog.Legacy.Contains(VisualCatalog.LegacyWan) && VisualCatalog.Animations.Contains(VisualCatalog.WanLow), "Catálogo de animación o limpieza anterior incorrecto.");
            var settings = new VisualSettings { AnimationSteps = 30 }; settings.Normalize();
            assert(settings.AnimationSteps == 4 && settings.AnimationSol, "No se migran pasos antiguos ni se activa Sol por defecto.");
            return Task.CompletedTask;
        });
        await test("Visual: rechazar parámetros, rutas e identificadores ajenos", () =>
        {
            void Reject(Action action) { try { action(); } catch (InvalidDataException) { return; } throw new Exception("Se aceptó una solicitud inválida."); }
            Reject(() => VisualWorkflows.Build(new(VisualTask.Edit, "x", 1024, 1024, 1), new string('a', 32)));
            Reject(() => VisualWorkflows.Build(new(VisualTask.Edit, "x", 1024, 1024, 1), new string('a', 32), "../secret.png"));
            Reject(() => VisualWorkflows.Build(new(VisualTask.Animation, "x", 1024, 1024, 1), new string('a', 32)));
            Reject(() => VisualWorkflows.Build(new(VisualTask.Image, "x", 1024, 1024, 1), "../../proyecto"));
            Reject(() => new VisualRequest(VisualTask.Animation, "x", 768, 448, 1, Frames: 120).Validate());
            Reject(() => VisualWorkflows.Build(new(VisualTask.Image, "Robot", 1024, 1024, 1), new string('a', 32), preparedPrompt: " "));
            Reject(() => VisualWorkflows.Build(new(VisualTask.Image, "Robot", 1024, 1024, 1), new string('a', 32), preparedPrompt: new string('x', 12001)));
            try { _ = new ComfyClient(new(), new("http://example.com/"), "secret"); throw new Exception("Se admitió un motor externo."); } catch (ArgumentException) { }
            return Task.CompletedTask;
        });
        await test("LTX-2.5: descarga exclusiva, lienzo nativo, audio y reserva de VRAM", () =>
        {
            var settings = new VisualSettings { FiboLicenseAccepted = true };
            assert(!settings.LtxLicenseAccepted, "La licencia de imágenes habilitó LTX.");
            foreach (var name in new[] { "RTX 5080", "RTX 5070 Ti", "RTX 3090" })
            {
                var gpu = new GpuInfo(0, "NVIDIA GeForce " + name, name.Contains("3090") ? 24576 : 16384, 15000, "fixture");
                var models = VisualCatalog.For(true, gpu, false, fibo: true);
                assert(settings.Ltx(gpu) == !gpu.IsRtx3090 && !models.Contains(VisualCatalog.Wan), "Perfil de animación incorrecto.");
                assert(models.Intersect(VisualCatalog.LtxModels).Count() == (gpu.IsRtx3090 ? 0 : 4), "Descarga LTX incorrecta.");
                var args = VisualRuntime.Arguments(new AppPaths(root), gpu, 8000, ltx: true);
                assert(args.Contains("5.5") != gpu.IsRtx3090 && args.Contains("--lowvram") == gpu.IsRtx3090, "Perfil de memoria incorrecto.");
            }
            assert(VisualAnimation.ForReference(2048, 2048, ltx: true) == (960, 960), "Lienzo cuadrado incorrecto.");
            var request = new VisualRequest(VisualTask.Animation, "Llueve", 960, 960, 42, Steps: 8, Fibo: true, Ltx: true);
            foreach (var shape in new[] { (960, 960), (1920, 1080), (600, 1200) })
            {
                var (w, h) = VisualAnimation.ForReference(shape.Item1, shape.Item2, ltx: true);
                (request with { Width = w, Height = h, Frames = 121 }).Validate();
            }
            foreach (var bad in new[] { request with { Frames = 77 }, request with { Width = 992 }, request with { AnimationGguf = true }, request with { Steps = 4 } })
            {
                try { bad.Validate(); throw new Exception("Perfil LTX inválido aceptado."); } catch (InvalidDataException) { }
            }
            var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(request, new string('a', 32), "ref.png"));
            assert(graph.GetProperty("23").GetProperty("inputs").GetProperty("width").GetInt32() == 960
                && graph.GetProperty("13").GetProperty("inputs").TryGetProperty("audio", out _)
                && graph.GetProperty("15").GetProperty("class_type").GetString() == "ForjaSaveGif"
                && !graph.GetRawText().Contains("Wan"), "Flujo audiovisual incorrecto.");
            return Task.CompletedTask;
        });
        await test("Animación: interrumpir ante presión de VRAM después de enviar la tarea", async () =>
        {
            var request = new VisualRequest(VisualTask.Animation, "Llueve", 960, 960, 42, Steps: 8, Ltx: true);
            var id = new string('a', 32);
            var graph = VisualWorkflows.Build(request, id, "ref.png");
            var nodes = graph.Values.Select(n => JsonSerializer.SerializeToElement(n).GetProperty("class_type").GetString()!).Distinct().ToDictionary(x => x, _ => new { });
            using var http = new HttpClient(new AsyncHandler((message, _) => Task.FromResult(message.RequestUri!.AbsolutePath switch
            {
                "/object_info" => Json(nodes), "/prompt" => Json(new { prompt_id = Guid.NewGuid().ToString() }), _ => Json(new { })
            })));
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var client = new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture", freeVram: _ => Task.FromResult(700L));
            try { await client.GenerateAsync(request, id, "ref.png", root, null, timeout.Token, false); throw new Exception("Se ignoró la reserva."); }
            catch (IOException ex) { assert(ex.Message.Contains("768 MiB"), "Se perdió la causa de la interrupción."); }
        });
        await test("Wan 14B: perfiles por GPU, GGUF sin Sol y descarga sin pesos duplicados", () =>
        {
            foreach (var name in new[] { "RTX 3090", "RTX 5080", "RTX 5070 Ti" })
            {
                var gpu = new GpuInfo(0, "NVIDIA GeForce " + name, name.Contains("3090") ? 24576 : 16384, 16000, "fixture");
                var models = VisualCatalog.For(true, gpu, preferWan: true);
                assert(VisualCatalog.SupportsAnimation(gpu) && !models.Contains(VisualCatalog.LegacyWan), "GPU sin perfil o heredó Wan 5B.");
                assert(models.Contains(VisualCatalog.WanGguf) == gpu.IsRtx3090 && models.Contains(VisualCatalog.Wan) != gpu.IsRtx3090, "Se descargan ambos formatos de pesos.");
                var request = new VisualRequest(VisualTask.Animation, "Saluda", 576, 576, 42, AnimationSol: !gpu.IsRtx3090, AnimationGguf: gpu.IsRtx3090);
                var graph = JsonSerializer.SerializeToElement(VisualWorkflows.Build(request, new string('a', 32), "ref.png"));
                if (gpu.IsRtx3090)
                {
                    assert(graph.GetProperty("100").GetProperty("class_type").GetString() == "UnetLoaderGGUFAdvanced" && graph.GetProperty("1").GetProperty("class_type").GetString() == "LoraLoaderModelOnly", "Falta el cargador o LoRA del experto inicial.");
                    assert(graph.GetProperty("4000").GetProperty("class_type").GetString() == "UnetLoaderGGUFAdvanced", "Falta el experto final.");
                    assert(graph.GetProperty("7").GetProperty("inputs").GetProperty("shift").GetDouble() == 5, "Shift de GGUF incorrecto.");
                    assert(!graph.GetProperty("10").GetProperty("inputs").GetProperty("sol").GetBoolean() && !graph.GetProperty("11").GetProperty("inputs").GetProperty("nvfp4").GetBoolean(), "La 3090 recibe NVFP4/Sol.");
                    File.WriteAllText(Path.Combine(root, "wan-3090-graph.json"), graph.GetRawText());
                }
            }
            assert(GgufRuntime.Assets.All(a => a.Sha256.Length == 64 && a.Bytes > 0), "Dependencias GGUF sin integridad.");
            assert(!new GgufRuntime(new AppPaths(Path.Combine(root, "gguf-missing")), new VerifiedDownloader(new HttpClient())).IsPrepared, "GGUF se anuncia listo sin instalar el cargador.");
            return Task.CompletedTask;
        });
        await test("Visual: perfiles RTX 30/50, solo proceso local y sin aceleraciones obligatorias FP8/FP4", () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-profiles"));
            foreach (var (name, memory) in new[] { ("RTX 3090", 24576), ("RTX 5080", 16384), ("RTX 5070 Ti", 16384) })
            {
                var arguments = VisualRuntime.Arguments(paths, new(2, "NVIDIA GeForce " + name, memory, memory, "fixture"), 12345);
                assert(arguments.Contains("127.0.0.1") && arguments.Contains("--offline") && arguments.Contains("--lowvram") && !arguments.Contains("--fast"), "Arranque incompatible o externo.");
                assert(arguments[Array.IndexOf(arguments, "--cuda-device") + 1] == "2" && arguments.Contains("forja_guard"), "GPU o protección incorrecta.");
            }
            return Task.CompletedTask;
        });
        await test("Visual: recuperación conserva resultados, referencias y errores de trabajos", () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-jobs")); var store = new VisualJobStore(paths);
            var job = new VisualJob { Status = "Generando", Request = new(VisualTask.Image, "Robot á", 1024, 1024, 42) }; store.Save(job);
            File.WriteAllText(Path.Combine(paths.VisualJobs, "invalid.json"), "{bad");
            store.RecoverInterrupted(); assert(store.Read().Single().Status == "Interrumpido", "Se relanzó o perdió un trabajo interrumpido.");
            return Task.CompletedTask;
        });
        await test("Visual: galería sigue a los datos al mover la edición portable", () =>
        {
            var before = new AppPaths(Path.Combine(root, "visual-portable-before")); Directory.CreateDirectory(before.VisualOutputs);
            var file = Path.Combine(before.VisualOutputs, "resultado.png"); File.WriteAllText(file, "conservar");
            new VisualJobStore(before).Save(new VisualJob { Status = "Completado", Files = [file] });
            var target = Path.Combine(root, "visual-portable-after"); Directory.Move(before.Root, target);
            var after = new AppPaths(target); var loaded = new VisualJobStore(after).Read().Single();
            assert(loaded.Files.Single() == Path.Combine(after.VisualOutputs, "resultado.png") && File.Exists(loaded.Files.Single()), "La galería guardó rutas absolutas de otra ubicación.");
            return Task.CompletedTask;
        });
        await test("Visual: limpiar modelos e historial conserva imágenes y referencias", () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-cleanup"));
            Directory.CreateDirectory(paths.VisualOutputs); Directory.CreateDirectory(paths.VisualInputs); Directory.CreateDirectory(paths.VisualJobs);
            File.WriteAllText(Path.Combine(paths.VisualOutputs, "obra.png"), "conservar"); File.WriteAllText(Path.Combine(paths.VisualInputs, "ref.png"), "conservar");
            foreach (var model in VisualCatalog.All) { var file = VisualCatalog.PathFor(paths, model); Directory.CreateDirectory(Path.GetDirectoryName(file)!); File.WriteAllText(file, "model"); File.WriteAllText(file + ".part", "partial"); }
            new StorageCleanup(paths, new()).Delete(Enum.GetValues<StorageCategory>());
            assert(File.Exists(Path.Combine(paths.VisualOutputs, "obra.png")) && File.Exists(Path.Combine(paths.VisualInputs, "ref.png")), "Se borraron creaciones del usuario.");
            assert(VisualCatalog.All.All(m => !File.Exists(VisualCatalog.PathFor(paths, m)) && !File.Exists(VisualCatalog.PathFor(paths, m) + ".part")), "Quedaron pesos o parciales conocidos.");
            return Task.CompletedTask;
        });
        await test("Almacenamiento: los modelos anteriores se borran sin tocar los actuales", () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-legacy-cleanup"));
            foreach (var model in VisualCatalog.All)
            {
                var file = VisualCatalog.PathFor(paths, model);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllText(file, "model");
            }
            new StorageCleanup(paths, new()).Delete([StorageCategory.Legacy]);
            assert(VisualCatalog.Legacy.All(m => !File.Exists(VisualCatalog.PathFor(paths, m))), "Los modelos anteriores no se borraron.");
            assert(VisualCatalog.All.Except(VisualCatalog.Legacy).All(m => File.Exists(VisualCatalog.PathFor(paths, m))), "El borrado de anteriores tocó los modelos actuales.");
            return Task.CompletedTask;
        });
        await test("Visual: contrato HTTP, autenticación y resultado de trabajo sin GPU", async () =>
        {
            var id = new string('d', 32); var promptId = Guid.NewGuid().ToString(); var output = Path.Combine(root, "visual-http"); Directory.CreateDirectory(output);
            var file = Path.Combine(output, id + "_00001_.png"); File.WriteAllText(file, "fixture"); var submitted = false;
            var graph = VisualWorkflows.Build(new(VisualTask.Image, "Robot", 1024, 1024, 42), id);
            var nodes = graph.Values.Select(n => JsonSerializer.SerializeToElement(n).GetProperty("class_type").GetString()!).Distinct().ToDictionary(x => x, _ => new { });
            using var http = new HttpClient(new AsyncHandler(async (request, _) =>
            {
                assert(request.Headers.Authorization?.Parameter == "private-fixture", "Falta autenticación por solicitud.");
                if (request.RequestUri!.AbsolutePath == "/object_info") return Json(nodes);
                if (request.RequestUri.AbsolutePath == "/prompt")
                {
                    using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync());
                    assert(body.RootElement.GetProperty("prompt").GetProperty("32").GetProperty("inputs").GetProperty("text").GetString() == "Robot", "Se perdió el pedido.");
                    submitted = true; return Json(new { prompt_id = promptId });
                }
                return Json(new Dictionary<string, object> { [promptId] = new { status = new { completed = true, status_str = "success" }, outputs = new Dictionary<string, object> { ["32"] = new { text = new[] { "A white robot in a workshop." } }, ["final"] = new { images = new[] { new { filename = Path.GetFileName(file), subfolder = "", type = "output" } } } } } });
            }));
            var files = await new ComfyClient(http, new("http://127.0.0.1:12345/"), "private-fixture").GenerateAsync(new(VisualTask.Image, "Robot", 1024, 1024, 42), id, null, output, null, default, false);
            assert(submitted && files.Single() == file, "Se perdió la salida.");
        });
        await test("Visual: preparar la descripción no genera archivos y devuelve el texto del asistente", async () =>
        {
            var request = new VisualRequest(VisualTask.Image, "Robot", 1024, 1024, 42, EnhancePrompt: true);
            var prepared = VisualWorkflows.BuildPrepare(request, "reference.png");
            var nodes = prepared.Values.Select(n => JsonSerializer.SerializeToElement(n).GetProperty("class_type").GetString()!).Distinct().ToDictionary(x => x, _ => new { });
            var promptId = Guid.NewGuid().ToString(); var submitted = false;
            using var http = new HttpClient(new AsyncHandler(async (message, token) =>
            {
                if (message.RequestUri!.AbsolutePath == "/object_info") return Json(nodes);
                if (message.RequestUri.AbsolutePath == "/prompt")
                {
                    using var body = JsonDocument.Parse(await message.Content!.ReadAsStringAsync());
                    var prompt = body.RootElement.GetProperty("prompt");
                    assert(prompt.TryGetProperty("31", out _) && !prompt.TryGetProperty("1", out _), "La preparación cargó el modelo de difusión.");
                    assert(prompt.GetProperty("20").GetProperty("inputs").GetProperty("image").GetString() == "reference.png", "La preparación perdió la referencia.");
                    submitted = true; return Json(new { prompt_id = promptId });
                }
                return Json(new Dictionary<string, object> { [promptId] = new { status = new { completed = true, status_str = "success" }, outputs = new Dictionary<string, object> { ["32"] = new { text = new[] { "Un robot blanco en un taller." } } } } });
            }));
            var client = new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture");
            var text = await client.PreparePromptAsync(request, "reference.png", null, default, false);
            assert(submitted && text == "Un robot blanco en un taller." && client.LastPreparedPrompt == text, "Se perdió la descripción preparada.");
        });
        await test("Visual: el texto revisado viaja a HiDream y queda en el historial", async () =>
        {
            var request = new VisualRequest(VisualTask.Image, "Robot", 1024, 1024, 42, EnhancePrompt: true);
            var id = new string('a', 32); var promptId = Guid.NewGuid().ToString(); var output = Path.Combine(root, "visual-prepared"); Directory.CreateDirectory(output);
            var file = Path.Combine(output, id + "_00001_.png"); File.WriteAllText(file, "fixture");
            var graph = VisualWorkflows.Build(request, id, null, "Texto revisado");
            var nodes = graph.Values.Select(n => JsonSerializer.SerializeToElement(n).GetProperty("class_type").GetString()!).Distinct().ToDictionary(x => x, _ => new { });
            var submitted = false;
            using var http = new HttpClient(new AsyncHandler(async (message, token) =>
            {
                if (message.RequestUri!.AbsolutePath == "/object_info") return Json(nodes);
                if (message.RequestUri.AbsolutePath == "/prompt")
                {
                    using var body = JsonDocument.Parse(await message.Content!.ReadAsStringAsync());
                    var prompt = body.RootElement.GetProperty("prompt");
                    assert(prompt.GetProperty("4").GetProperty("inputs").GetProperty("text").GetString() == "Texto revisado" && !prompt.TryGetProperty("31", out _), "El motor no recibió el texto revisado.");
                    submitted = true; return Json(new { prompt_id = promptId });
                }
                return Json(new Dictionary<string, object> { [promptId] = new { status = new { completed = true, status_str = "success" }, outputs = new Dictionary<string, object> { ["13"] = new { images = new[] { new { filename = Path.GetFileName(file), subfolder = "", type = "output" } } } } } });
            }));
            var client = new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture");
            var files = await client.GenerateAsync(request, id, null, output, null, default, false, "Texto revisado");
            assert(submitted && files.Single() == file && client.LastPreparedPrompt == "Texto revisado", "Se perdió el texto revisado en el historial.");
        });
        await test("Visual: espera del asistente acotada y caída del motor detectada sin esperar 45 minutos", async () =>
        {
            var request = new VisualRequest(VisualTask.Image, "Robot", 1024, 1024, 1, EnhancePrompt: true);
            var graph = VisualWorkflows.BuildPrepare(request, null);
            var nodes = graph.Values.Select(n => JsonSerializer.SerializeToElement(n).GetProperty("class_type").GetString()!).Distinct().ToDictionary(x => x, _ => new { });
            using var http = new HttpClient(new AsyncHandler((message, _) => Task.FromResult(message.RequestUri!.AbsolutePath switch { "/object_info" => Json(nodes), "/prompt" => Json(new { prompt_id = Guid.NewGuid().ToString() }), _ => Json(new { }) })));
            try { await new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture").PreparePromptAsync(request, null, null, default, false, TimeSpan.FromMilliseconds(100)); throw new Exception("La espera no terminó."); }
            catch (IOException ex) { assert(ex.Message.Contains("tiempo de preparación"), "El timeout se confunde con cancelación."); }
            try { await new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture", () => false).PreparePromptAsync(request, null, null, default, false); throw new Exception("No se detectó el cierre del proceso."); }
            catch (IOException ex) { assert(ex.Message.Contains("se cerró"), "Falta el diagnóstico de cierre del motor."); }
        });
        await test("Visual: respaldo único, cierre previo y reutilización durante la sesión", async () =>
        {
            var steps = new List<string>();
            Task Start(bool fallback, TimeSpan timeout)
            {
                steps.Add((fallback ? "respaldo" : "normal") + timeout.TotalMinutes);
                if (!fallback) throw new IOException("Motor cerrado");
                return Task.CompletedTask;
            }
            Task Stop() { steps.Add("cerrar"); return Task.CompletedTask; }
            var used = await VisualRuntime.StartWithFallbackAsync(true, false, Start, Stop, default);
            assert(used && steps.SequenceEqual(new[] { "normal3", "cerrar", "respaldo5" }), "Orden o duración de reintento incorrectos.");
            steps.Clear();
            used = await VisualRuntime.StartWithFallbackAsync(true, true, Start, Stop, default);
            assert(used && steps.SequenceEqual(new[] { "respaldo8" }), "Se volvió a intentar DynamicVRAM en la sesión.");
            steps.Clear();
            try { await VisualRuntime.StartWithFallbackAsync(false, false, Start, Stop, default); throw new Exception("Se repitió un perfil sin DynamicVRAM."); }
            catch (IOException) { assert(steps.SequenceEqual(new[] { "normal8" }), "Intento extra en un perfil estático."); }
            used = await VisualRuntime.StartWithFallbackAsync(true, false, (backup, _) =>
            {
                assert(!backup, "Se forzó el respaldo en un inicio correcto.");
                return Task.CompletedTask;
            }, () => throw new Exception("Se cerró un motor sano."), default);
            assert(!used, "Se anunció respaldo sin haber fallado.");
        });
        await test("Visual: cancelación y fallo doble no relanzan el motor", async () =>
        {
            int attempts = 0;
            Task Fail(bool backup, TimeSpan timeout) { attempts++; throw new IOException("Inicio fallido"); }
            using var cancel = new CancellationTokenSource();
            try
            {
                await VisualRuntime.StartWithFallbackAsync(true, false, Fail, () => { cancel.Cancel(); return Task.CompletedTask; }, cancel.Token);
                throw new Exception("Se ignoró la cancelación.");
            }
            catch (OperationCanceledException) { assert(attempts == 1, "Se inició un respaldo tras cancelar."); }
            attempts = 0;
            try
            {
                await VisualRuntime.StartWithFallbackAsync(true, false, Fail, () => Task.CompletedTask, default);
                throw new Exception("Se ocultó un fallo doble.");
            }
            catch (IOException ex) { assert(attempts == 2 && ex.InnerException is AggregateException { InnerExceptions.Count: 2 }, "No se conservaron ambos errores."); }
        });
        await test("Visual: respaldo de Fibo y LTX mantiene aislamiento y reserva por modelo", () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-fallback"));
            foreach (var name in new[] { "RTX 5070 Ti", "RTX 5080", "RTX 3090" })
            foreach (var ltx in new[] { true, false })
            {
                var gpu = new GpuInfo(0, "NVIDIA GeForce " + name, name.Contains("3090") ? 24576 : 16384, 15000, "fixture");
                var args = VisualRuntime.Arguments(paths, gpu, 8000, !ltx, ltx, fallback: true);
                assert(args.Count(x => x == "--disable-dynamic-vram") == 1 && args.Contains("--lowvram") && args.Contains("--disable-pinned-memory"), "Respaldo inválido.");
                assert(args.Contains("--offline") && args.Contains("127.0.0.1") && args.Contains("forja_guard"), "Se perdió el aislamiento.");
                assert(args[Array.IndexOf(args, "--reserve-vram") + 1] == (gpu.IsRtx3090 ? "2" : ltx ? "5.5" : "3.6"), "Reserva incorrecta.");
            }
            return Task.CompletedTask;
        });
        await test("Visual: progreso acumulado, cancelación y modelos alterados", async () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-check"));
            var provisioner = new VisualProvisioner(paths, null!);
            var data = new byte[1024 * 1024 + 1];
            var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data));
            var models = new[] { "a", "b" }.Select(name => new VisualModel(new(name, name, "https://example.org", sha, name, data.Length), "vae")).ToArray();
            foreach (var model in models)
            {
                var file = VisualCatalog.PathFor(paths, model);
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                File.WriteAllBytes(file, data);
            }
            var progress = new ModelProgress();
            await provisioner.VerifyFilesAsync(models, progress, default);
            assert(progress.Updates.First().Percentage == 0 && progress.Updates.Last().Percentage == 100
                && progress.Updates.Any(u => u.Done == data.Length && u.Total == data.Length * 2), "Progreso acumulado incorrecto.");
            data[^1] = 1;
            File.WriteAllBytes(VisualCatalog.PathFor(paths, models[1]), data);
            try { await provisioner.VerifyFilesAsync(models, null, default); throw new Exception("Se ignoró una alteración al final del archivo."); }
            catch (InvalidDataException) { }
            try { await provisioner.VerifyFilesAsync(models, null, new CancellationToken(true)); throw new Exception("No se canceló la lectura."); }
            catch (OperationCanceledException) { }
        });
        await test("Visual: la app informa qué modelo falta para iniciar", () =>
        {
            var paths = new AppPaths(Path.Combine(root, "visual-missing"));
            var provisioner = new VisualProvisioner(paths, null!);
            assert(provisioner.RuntimeMissing && !provisioner.IsPrepared(false), "Sin motor no debe figurar preparado.");
            Directory.CreateDirectory(Path.Combine(paths.ComfyRoot, "ComfyUI"));
            Directory.CreateDirectory(Path.GetDirectoryName(paths.ComfyPython)!);
            File.WriteAllText(paths.ComfyPython, "x");
            File.WriteAllText(Path.Combine(paths.ComfyRoot, "ComfyUI", "main.py"), "x");
            File.WriteAllText(Path.Combine(paths.ComfyRoot, ".forja-" + VisualCatalog.Runtime.Sha256[..16]), VisualCatalog.Runtime.Sha256);
            assert(!provisioner.RuntimeMissing && !provisioner.IsPrepared(false), "Sin modelos no debe figurar preparado.");
            var missing = provisioner.Missing(false, null, true, true);
            assert(missing.Length == 2 && missing.Contains(VisualCatalog.HiDreamFull) && missing.Contains(VisualCatalog.PromptAssistant12B), "No se informa qué falta descargar.");
            assert(provisioner.Missing(false, null, true, false).Length == 2 && provisioner.Missing(false, null, true, false).Contains(VisualCatalog.HiDreamFull), "Los ajustes antiguos no deben quitar Full del perfil.");
            assert(provisioner.Missing(true, null, true, true).Contains(VisualCatalog.Wan), "La animación debe informar su modelo propio.");
            var report = provisioner.Report(false, null, true, true);
            assert(report.Contains("FALTA") && report.Contains("HiDream-O1 Full") && report.Contains("Puede iniciar: no"), "El informe no describe el estado real.");
            return Task.CompletedTask;
        });
        await test("Visual: el rechazo del motor informa el nodo y el motivo", () =>
        {
            var body = "{\"error\":{\"type\":\"prompt_outputs_failed_validation\",\"message\":\"Prompt outputs failed validation\"},\"node_errors\":{\"21\":{\"errors\":[{\"type\":\"value_bigger_than_max\",\"message\":\"height: 2496 not in range [256, 2048]\"}]}}}";
            var text = ComfyClient.DescribeRejection(body);
            assert(text.Contains("nodo 21") && text.Contains("2496"), "El rechazo no informa el nodo y el valor: " + text);
            assert(ComfyClient.DescribeRejection("{\"error\":{\"message\":\"x\"}}").Contains("x"), "Se perdió el mensaje del motor.");
            assert(ComfyClient.DescribeRejection("no es json") == "", "Un cuerpo no válido no debe romper el mensaje.");
            return Task.CompletedTask;
        });
        await test("Visual: no aceptar salidas fuera de la carpeta o de otro trabajo", () =>
        {
            var output = Path.Combine(root, "visual-escape"); Directory.CreateDirectory(output); var id = new string('e', 32);
            foreach (var name in new[] { "../secret.png", "otro_00001_.png" })
            {
                using var json = JsonDocument.Parse(JsonSerializer.Serialize(new { outputs = new { final = new { images = new[] { new { filename = name, type = "output" } } } } }));
                try { ComfyClient.ReadFiles(json.RootElement, output, id); throw new Exception("Salida inválida aceptada."); } catch (InvalidDataException) { }
            }
            return Task.CompletedTask;
        });
        await test("Visual: un motor incompleto rechaza el trabajo antes de generar", async () =>
        {
            var submitted = false;
            using var http = new HttpClient(new AsyncHandler((request, _) => { if (request.Method == HttpMethod.Post) submitted = true; return Task.FromResult(Json(new { })); }));
            try { await new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture").GenerateAsync(new(VisualTask.Image, "Robot", 1024, 1024, 1), new string('a', 32), null, root, null, default, false); throw new Exception("Se aceptó un motor incompleto."); }
            catch (InvalidDataException) { }
            assert(!submitted, "Se inició una generación sin los nodos requeridos.");
        });
        await test("Visual: cancelación interrumpe la espera de generación sin inventar resultados", async () =>
        {
            var request = new VisualRequest(VisualTask.Image, "Robot", 1024, 1024, 1); var id = new string('a', 32);
            var graph = VisualWorkflows.Build(request, id);
            var nodes = graph.Values.Select(n => JsonSerializer.SerializeToElement(n).GetProperty("class_type").GetString()!).Distinct().ToDictionary(x => x, _ => new { });
            using var http = new HttpClient(new AsyncHandler((message, _) => Task.FromResult(message.RequestUri!.AbsolutePath switch { "/object_info" => Json(nodes), "/prompt" => Json(new { prompt_id = Guid.NewGuid().ToString() }), _ => Json(new { }) })));
            using var timeout = new CancellationTokenSource(150);
            try { await new ComfyClient(http, new("http://127.0.0.1:12345/"), "fixture").GenerateAsync(request, id, null, root, null, timeout.Token, false); throw new Exception("Se ignoró la cancelación."); }
            catch (OperationCanceledException) { }
        });
    }
    private static HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json") };
    private sealed class AsyncHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => handler(request, cancellationToken); }
}
