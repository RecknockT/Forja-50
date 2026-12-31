using System.Text.Json;
using MiIALocal.Core;

internal static class DevelopmentEngineTests
{
    internal static void Check(AppPaths paths, AppSettings settings, GpuInfo gpu, GpuInfo other)
    {
        var original = JsonSerializer.Serialize(settings);
        var artifacts = Path.Combine(paths.Root, "artifacts");
        var candidate = new BasaltCandidate(artifacts);
        var isolated = new BasaltCandidate(artifacts, paths);
        foreach (var budget in new[] { 6m, 6.25m })
        {
            try { _ = new BasaltCandidate(artifacts, testBudgetGiB: budget); throw new Exception("Prueba sin aislamiento."); }
            catch (ArgumentException ex) when (ex.ParamName == "testProfile") { }
        }
        Directory.CreateDirectory(isolated.Data);
        if (isolated.Binary != candidate.Binary || isolated.Data == candidate.Data ||
            isolated.Data != Path.Combine(paths.Root, "basalt12"))
            throw new Exception("La prueba de lectura debe aislar los datos del candidato.");
        var glimmer = new GlimmerProfile(artifacts);
        var cold = new GlimmerProfile(artifacts, testPackDirectory: paths.Root);
        if (cold.Binary != glimmer.Binary || cold.Pack != Path.Combine(paths.Root, GlimmerProfile.Model.FileName))
            throw new Exception("La copia en frío solo debe cambiar la ubicación de los pesos.");
        var testVision = new GlimmerProfile(artifacts, testDraftVision: true);
        var direct = new GlimmerProfile(artifacts, testDraftVision: true, testDirectTools: true);
        var prepare = new GlimmerProfile(artifacts, testDraftVision: true, testDirectTools: true, testPrepare: true);
        if (!prepare.Binary.EndsWith(Path.Combine("muse-prepare", "muse.exe")) || prepare.Pack != direct.Pack ||
            !prepare.Arguments(131072, 1234).SequenceEqual(direct.Arguments(131072, 1234)))
            throw new Exception("La preparación visual debe mantener los pesos y parámetros de Glimmer.");
        if (!direct.Binary.EndsWith(Path.Combine("muse-direct-tools", "muse.exe")) ||
            !direct.Arguments(98304, 1234).SequenceEqual(testVision.Arguments(98304, 1234)))
            throw new Exception("Los ejemplos directos deben conservar el perfil de generación.");
        try { _ = new GlimmerProfile(artifacts, testDirectTools: true); throw new Exception("Falta el perfil de anillos."); }
        catch (ArgumentException ex) when (ex.ParamName == "testDirectTools") { }
        if (testVision.Binary == glimmer.Binary || testVision.Pack != glimmer.Pack ||
            !glimmer.Binary.EndsWith(Path.Combine("muse-optimized", "muse.exe")) ||
            !testVision.Arguments(98304, 1234).SequenceEqual(glimmer.Arguments(98304, 1234)))
            throw new Exception("La prueba de anillos solo debe cambiar el ejecutable de Glimmer.");
        if (candidate.Available || glimmer.Available || !BasaltCandidate.Supports(settings, gpu)
            || !BasaltCandidate.Supports(settings, other)
            || BasaltCandidate.Supports(settings, gpu with { Name = "NVIDIA GeForce RTX 3090", TotalMiB = 24576 }))
            throw new Exception("Selección de motor local incorrecta.");
        Directory.CreateDirectory(candidate.Data);
        foreach (var context in QwenPlannerProfile.Contexts)
        {
            var args = BasaltProfile.Arguments(paths, "test", 0, context, 1234, "test-key", 14500, candidate: candidate);
            var cmd = candidate.AdapterArguments("adapter.py", args);
            if (cmd[1] != "-c" || cmd[3] != "adapter.py" || cmd[5] != candidate.Binary || !cmd.Contains("127.0.0.1"))
                throw new Exception("El candidato no usa el ejecutable aislado.");
            using var cfg = JsonDocument.Parse(File.ReadAllText(Path.Combine(candidate.Data, "basalt.json")));
            var engine = cfg.RootElement.GetProperty("engine");
            if (engine.GetProperty("resident-budget-gib").GetInt32() != 7 ||
                engine.GetProperty("checkpoint-pool-mib").GetInt32() != 384 ||
                engine.GetProperty("conversation-cache-mib").GetInt32() != 512 ||
                engine.GetProperty("conversation-cache-min-tokens").GetInt32() != 1024 ||
                engine.GetProperty("prefill").GetString() != "auto:32768" ||
                cfg.RootElement.GetProperty("models")[0].GetProperty("vision").GetString() != "dynamic")
                throw new Exception("Parámetros del candidato incorrectos.");
            foreach (var budget in new[] { 6m, 6.25m })
            {
                var reduced = new BasaltCandidate(artifacts, paths, budget);
                BasaltProfile.Arguments(paths, "test", 0, context, 1234, "test-key", 14500, candidate: reduced);
                var reducedJson = File.ReadAllText(Path.Combine(reduced.Data, "basalt.json"));
                var expected = System.Text.Json.Nodes.JsonNode.Parse(cfg.RootElement.GetRawText())!;
                expected["engine"]!["resident-budget-gib"] = budget;
                if (!System.Text.Json.Nodes.JsonNode.DeepEquals(expected, System.Text.Json.Nodes.JsonNode.Parse(reducedJson)))
                    throw new Exception("La prueba debe cambiar solo el presupuesto de expertos.");
            }
            var server = glimmer.Arguments(context, 1234);
            var agent = AgentConfiguration.Build(1234, "test-key", "reglas.md", context,
                modelName: GlimmerProfile.Model.Name, modelId: GlimmerProfile.ModelId, vision: true);
            using var v2 = JsonDocument.Parse(AgentConfiguration.ForV2(agent));
            var capabilities = v2.RootElement.GetProperty("providers").GetProperty("local")
                .GetProperty("models").GetProperty(GlimmerProfile.ModelId).GetProperty("capabilities");
            if (!capabilities.GetProperty("tools").GetBoolean() ||
                !capabilities.GetProperty("input").EnumerateArray().Select(x => x.GetString()).SequenceEqual(["text", "image"]))
                throw new Exception("Capacidades de Glimmer incorrectas.");
            if (server[0] != glimmer.Pack || !server.Contains("--serve") || !server.Contains("127.0.0.1")
                || !server.Contains(context.ToString()) || !server.Contains("high") || !server.Contains(GlimmerProfile.ModelId))
                throw new Exception("Servidor de Glimmer incorrecto.");
        }
        if (JsonSerializer.Serialize(settings) != original) throw new Exception("Se modificó el perfil persistente.");
        foreach (var context in new[] { BasaltProfile.Large, BasaltProfile.Maximum })
        {
            try { glimmer.Arguments(context, 1234); throw new Exception("Contexto de desarrollo no validado."); }
            catch (InvalidOperationException) { }
            try { BasaltProfile.Configuration("test", 0, context, 14500, candidate: true); throw new Exception("Contexto de prueba no validado."); }
            catch (InvalidOperationException) { }
        }
    }
}
