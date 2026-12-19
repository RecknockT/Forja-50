namespace MiIALocal.Core;

public static partial class VisualWorkflows
{
    public static Dictionary<string, object> Build(VisualRequest r, string prefix, string? reference = null, string? preparedPrompt = null, string? referenceTitle = null)
    {
        Validate(r, prefix, reference);
        if (preparedPrompt is not null && (string.IsNullOrWhiteSpace(preparedPrompt) || preparedPrompt.Length > 12000))
            throw new InvalidDataException("La descripción revisada debe contener entre 1 y 12000 caracteres.");
        var graph = new Dictionary<string, object>();
        Dictionary<string, object> Node(string id, string type, params (string, object)[] inputs)
        { var values = inputs.ToDictionary(x => x.Item1, x => x.Item2); graph[id] = new { class_type = type, inputs = values }; return values; }
        object[] Link(string id, int slot = 0) => [id, slot];
        var animation = r.Task == VisualTask.Animation;
        var photo = !r.Fibo && VisualPrompts.IsPhotoConversion(r);
        // Let Gemma see the drawing, but never condition the reconstructed face on its pixels.
        var reconstruct = photo && r.EnhancePrompt;
        if (reference is not null && (!reconstruct || preparedPrompt is null)) Node("20", "LoadImage", ("image", reference));
        if (r.Ltx)
        {
            Node("1", "UNETLoader", ("unet_name", VisualCatalog.LtxTransformer.Asset.FileName), ("weight_dtype", "default"));
            Node("2", "CLIPLoader", ("clip_name", VisualCatalog.LtxText.Asset.FileName), ("type", "ltxv"), ("device", "default"));
            Node("3", "VAELoader", ("vae_name", VisualCatalog.LtxVideo.Asset.FileName));
            Node("30", "VAELoader", ("vae_name", VisualCatalog.LtxAudio.Asset.FileName));
            Node("4", "CLIPTextEncode", ("clip", Link("2")), ("text", VisualAnimation.Prompt(preparedPrompt ?? r.Prompt, true)));
            Node("5", "CLIPTextEncode", ("clip", Link("2")), ("text", VisualAnimation.NegativePrompt));
            Node("6", "LTXVConditioning", ("positive", Link("4")), ("negative", Link("5")), ("frame_rate", 24.0));
            Node("7", "LTXVDualCFGGuider", ("model", Link("1")), ("positive", Link("6")), ("negative", Link("6", 1)), ("video_cfg", 1.0), ("audio_cfg", 1.0));
            // Preserve the requested framing before the VAE reduces the reference to the native canvas.
            Node("21", "ImageScale", ("image", Link("20")), ("width", r.Width * 8 / 5), ("height", r.Height * 8 / 5),
                ("upscale_method", "lanczos"), ("crop", "center"));
            Node("22", "LTXVPreprocess", ("image", Link("21")), ("img_compression", 18));
            Node("23", "EmptyLTXVLatentVideo", ("width", r.Width), ("height", r.Height), ("length", r.Frames), ("batch_size", 1));
            Node("24", "LTXVImgToVideoInplace", ("vae", Link("3")), ("image", Link("22")), ("latent", Link("23")), ("strength", 0.7), ("bypass", false));
            Node("25", "LTXVEmptyLatentAudio", ("audio_vae", Link("30")), ("frames_number", r.Frames), ("frame_rate", 24), ("batch_size", 1));
            Node("26", "LTXVConcatAVLatent", ("video_latent", Link("24")), ("audio_latent", Link("25")));
            Node("8", "ManualSigmas", ("sigmas", "1.0, 0.99375, 0.9875, 0.98125, 0.975, 0.909375, 0.725, 0.421875, 0.0"));
            Node("9", "KSamplerSelect", ("sampler_name", "euler_ancestral"));
            Node("10", "RandomNoise", ("noise_seed", r.Seed));
            Node("11", "SamplerCustomAdvanced", ("noise", Link("10")), ("guider", Link("7")), ("sampler", Link("9")), ("sigmas", Link("8")), ("latent_image", Link("26")));
            Node("27", "LTXVSeparateAVLatent", ("av_latent", Link("11")));
            Node("12", "VAEDecodeTiled", ("samples", Link("27")), ("vae", Link("3")), ("tile_size", 384), ("overlap", 64), ("temporal_size", 32), ("temporal_overlap", 8));
            Node("28", "LTXVAudioVAEDecode", ("samples", Link("27", 1)), ("audio_vae", Link("30")));
        }
        else if (!animation && r.Fibo)
            return BuildFibo(r, prefix, reference, preparedPrompt ?? FiboCaption(null, r.Prompt, reference is not null, VisualPrompts.IsPhotoConversion(r)));
        else if (!animation)
        {
            Node("1", "CheckpointLoaderSimple", ("ckpt_name", VisualCatalog.HiDreamFull.Asset.FileName));
            if (reference is not null && !reconstruct)
                Node("21", "ForjaFitReference", ("image", Link("20")), ("width", r.Width), ("height", r.Height));
            if (preparedPrompt is not null)
                // The person already reviewed the assistant text: the diffusion stage receives it verbatim.
                Node("4", "CLIPTextEncode", ("clip", Link("1", 1)), ("text", preparedPrompt));
            else
            {
                var instruction = Instruction(r, reference is not null);
                object prepared = instruction;
                if (r.EnhancePrompt)
                {
                    AddAssistant(graph, AssistantInput(r, referenceTitle), SystemPrompt(r, reference is not null), reference is not null, r.Seed, VisualCatalog.Assistant(r.LargeAssistant).Asset.FileName);
                    prepared = Link("31");
                }
                Node("32", "ForjaPreparedPrompt", ("text", prepared));
                Node("4", "CLIPTextEncode", ("clip", Link("1", 1)), ("text", Link("32")));
            }
            Node("5", "CLIPTextEncode", ("clip", Link("1", 1)),
                ("text", reconstruct ? "cel shading, anime illustration, ink outlines, oversized cartoon eyes, doll face, plastic skin, CGI render" : ""));
            Node("6", "EmptyHiDreamO1LatentImage", ("width", r.Width), ("height", r.Height), ("batch_size", 1));
            var positive = Link("4"); var negative = Link("5");
            if (reference is not null && !reconstruct)
            {
                Node("23", "HiDreamO1ReferenceImages", ("positive", positive), ("negative", negative), ("images.image_1", Link("21")));
                positive = Link("23"); negative = Link("23", 1);
            }
            Node("7", "ModelNoiseScale", ("model", Link("1")), ("noise_scale", 8.0));
            Node("10", "HiDreamO1PatchSeamSmoothing", ("model", Link("7")), ("start_percent", 0.8), ("end_percent", 1.0),
                ("pattern", "single_shift"), ("passes", "ramp_2_4"), ("blend", "median"), ("strength", 1.0));
            var model = Link("10");
            Node("8", "BasicScheduler", ("model", model), ("scheduler", "normal"), ("steps", VisualCatalog.HiDreamSteps), ("denoise", 1.0));
            Node("9", "KSamplerSelect", ("sampler_name", "dpmpp_2m_sde_gpu"));
            Node("11", "SamplerCustom", ("model", model), ("positive", positive), ("negative", negative), ("latent_image", Link("6")),
                ("add_noise", true), ("noise_seed", r.Seed), ("cfg", 5.0), ("sampler", Link("9")), ("sigmas", Link("8")));
        }
        else
        {
            foreach (var (id, high) in new[] { ("1", true), ("40", false) })
            {
                if (r.AnimationGguf)
                {
                    Node(id + "00", "UnetLoaderGGUFAdvanced", ("unet_name", (high ? VisualCatalog.WanGguf : VisualCatalog.WanGgufLow).Asset.FileName),
                        ("dequant_dtype", "bfloat16"), ("patch_dtype", "bfloat16"), ("patch_on_device", true));
                    Node(id, "LoraLoaderModelOnly", ("model", Link(id + "00")), ("lora_name", (high ? VisualCatalog.WanLora : VisualCatalog.WanLoraLow).Asset.FileName), ("strength_model", 1.0));
                }
                else Node(id, "UNETLoader", ("unet_name", (high ? VisualCatalog.Wan : VisualCatalog.WanLow).Asset.FileName), ("weight_dtype", "default"));
            }
            Node("2", "ForjaWanTextLoader", ("clip_name", VisualCatalog.WanText.Asset.FileName));
            Node("3", "VAELoader", ("vae_name", VisualCatalog.WanVae.Asset.FileName));
            Node("4", "CLIPTextEncode", ("clip", Link("2")), ("text", VisualAnimation.Prompt(preparedPrompt ?? r.Prompt, true)));
            Node("5", "CLIPTextEncode", ("clip", Link("2")), ("text", VisualAnimation.NegativePrompt));
            Node("21", "ForjaFitReference", ("image", Link("20")), ("width", r.Width), ("height", r.Height), ("fit_mode", "animation"));
            Node("6", "WanImageToVideo", ("positive", Link("4")), ("negative", Link("5")), ("vae", Link("3")),
                ("start_image", Link("21")), ("width", r.Width), ("height", r.Height), ("length", r.Frames), ("batch_size", 1));
            Node("7", "ModelSamplingSD3", ("model", Link("1")), ("shift", r.AnimationGguf ? 5.0 : 7.0));
            Node("41", "ModelSamplingSD3", ("model", Link("40")), ("shift", r.AnimationGguf ? 5.0 : 7.0));
            foreach (var (id, model, start, end) in new[] { ("10", "7", 0, 2), ("11", "41", 2, 4) })
                Node(id, "ForjaWanStage", ("model", Link(model)), ("sol", !r.AnimationGguf && r.AnimationSol), ("nvfp4", !r.AnimationGguf),
                    ("add_noise", start == 0 ? "enable" : "disable"), ("noise_seed", r.Seed), ("steps", 4), ("cfg", 1.0),
                    ("sampler_name", "euler"), ("scheduler", "simple"), ("positive", Link("6")), ("negative", Link("6", 1)),
                    ("latent_image", start == 0 ? Link("6", 2) : Link("10")), ("start_at_step", start), ("end_at_step", end),
                    ("return_with_leftover_noise", start == 0 ? "enable" : "disable"));
        }
        if (!r.Ltx) Node("12", "VAEDecode", ("samples", Link("11")), ("vae", animation ? Link("3") : Link("1", 2)));
        if (!animation) Node("13", "SaveImage", ("images", Link("12")), ("filename_prefix", prefix));
        else
        {
            var video = Node("13", "CreateVideo", ("images", Link("12")), ("fps", 24.0));
            if (r.Ltx) video["audio"] = Link("28");
            // ComfyUI's API accepts flattened DynamicCombo inputs; nesting silently drops format.
            Node("14", "SaveVideo", ("video", Link("13")), ("filename_prefix", prefix), ("format", "mp4"), ("format.codec", "h264"));
            Node("15", "ForjaSaveGif", ("images", Link("12")), ("filename_prefix", prefix), ("fps", 24));
        }
        return graph;
    }

    /// <summary>Assistant-only graph: the description is ready before any diffusion component loads.</summary>
    public static Dictionary<string, object> BuildPrepare(VisualRequest r, string? reference, string? referenceTitle = null)
    {
        Validate(r, null, reference);
        if (!r.EnhancePrompt) throw new InvalidDataException("El asistente de descripción está desactivado.");
        var graph = new Dictionary<string, object>();
        void Node(string id, string type, params (string, object)[] inputs)
        { var values = inputs.ToDictionary(x => x.Item1, x => x.Item2); graph[id] = new { class_type = type, inputs = values }; }
        object[] Link(string id, int slot = 0) => [id, slot];
        if (reference is not null)
        {
            Node("20", "LoadImage", ("image", reference));
            Node("21", "ForjaFitReference", ("image", Link("20")), ("width", r.Width), ("height", r.Height));
        }
        AddAssistant(graph, AssistantInput(r, referenceTitle), SystemPrompt(r, reference is not null), reference is not null, r.Seed, VisualCatalog.Assistant(r.LargeAssistant).Asset.FileName);
        Node("32", "ForjaPreparedPrompt", ("text", Link("31")));
        return graph;
    }

    public static Dictionary<string, object> BuildReferenceAnalysis(ReferenceAnalysis task, string input, long seed)
    {
        if (!Enum.IsDefined(task) || string.IsNullOrWhiteSpace(input) || input.Length > 12000 || seed < 0 || seed > 9007199254740991L)
            throw new InvalidDataException("Pedido de referencia inválido.");
        var system = task == ReferenceAnalysis.Plan ? VisualReferenceReasoning.PlanInstruction : VisualReferenceReasoning.RankInstruction;
        var graph = new Dictionary<string, object>();
        var generation = AddAssistant(graph, input, system, false, seed, VisualCatalog.PromptAssistant12B.Asset.FileName);
        generation["max_length"] = 512; generation["sampling_mode.temperature"] = 0.1;
        graph["32"] = new { class_type = "ForjaPreparedPrompt", inputs = new { text = new object[] { "31", 0 } } };
        return graph;
    }

    private static Dictionary<string, object> AddAssistant(Dictionary<string, object> graph, string instruction, string systemPrompt, bool hasReference, long seed, string assistantFile)
    {
        void Node(string id, string type, params (string, object)[] inputs)
        { var values = inputs.ToDictionary(x => x.Item1, x => x.Item2); graph[id] = new { class_type = type, inputs = values }; }
        object[] Link(string id, int slot = 0) => [id, slot];
        Node("30", "ForjaAssistantLoader", ("clip_name", assistantFile));
        var preparation = AddTextGenerate(graph, instruction, systemPrompt, seed);
        if (hasReference)
        {
            // The assistant only needs a bounded preview; keep the detailed
            // reference in node 21 for HiDream without doubling vision memory.
            Node("22", "ForjaFitReference", ("image", Link("20")), ("width", 1024), ("height", 1024));
            preparation["image"] = Link("22");
        }
        return preparation;
    }

    private static Dictionary<string, object> AddTextGenerate(Dictionary<string, object> graph, string instruction, string systemPrompt, long seed)
    {
        object[] Link(string id, int slot = 0) => [id, slot];
        var preparation = new Dictionary<string, object>
        {
            ["clip"] = Link("30"), ["prompt"] = instruction, ["system_prompt"] = systemPrompt,
            ["max_length"] = 2048, ["sampling_mode"] = "on", ["sampling_mode.temperature"] = 0.5, ["sampling_mode.top_k"] = 64, ["sampling_mode.top_p"] = 0.9,
            ["sampling_mode.min_p"] = 0.02, ["sampling_mode.repetition_penalty"] = 1.05, ["sampling_mode.seed"] = seed, ["sampling_mode.presence_penalty"] = 0.0,
            ["thinking"] = false, ["use_default_template"] = true, ["mtp"] = "auto"
        };
        graph["31"] = new { class_type = "TextGenerate", inputs = preparation };
        return preparation;
    }

    // The assistant reads the person's request verbatim, in its own language. The English
    // wrapper stays only in the fallback text HiDream receives when the assistant is off.
    private static string AssistantInput(VisualRequest r, string? referenceTitle)
    {
        var title = referenceTitle?.Trim();
        return string.IsNullOrEmpty(title) ? r.Prompt : "Referencia elegida: " + title + "\n" + r.Prompt;
    }

    private static string SystemPrompt(VisualRequest r, bool hasReference) => r.Task switch
    {
        VisualTask.Animation => VisualPrompts.Animation,
        VisualTask.Edit when VisualPrompts.IsPhotoConversion(r) => r.Fibo ? VisualPrompts.PhotoEdit : VisualPrompts.PhotoReconstruction,
        VisualTask.Edit => VisualPrompts.Edit,
        _ => hasReference ? VisualPrompts.NewScene : VisualPrompts.Create
    };

    private static string Instruction(VisualRequest r, bool hasReference) => r.Task == VisualTask.Image && hasReference
        ? "Create a new scene featuring the subject from the reference image. Preserve their identity and characteristic appearance. Scene request: " + r.Prompt
        : VisualPrompts.IsPhotoConversion(r) ? "Change only the art style of this exact image into a live-action photograph of the same person with natural human facial proportions. Keep every hairstyle, accessory, color, expression and background detail unchanged. " + r.Prompt : r.Prompt;

    private static void Validate(VisualRequest r, string? prefix, string? reference)
    {
        r.Validate();
        if (prefix is not null && (prefix.Length != 32 || !prefix.All(Uri.IsHexDigit))) throw new InvalidDataException("Destino visual inválido.");
        if (reference is not null && (Path.GetFileName(reference) != reference || reference.IndexOfAny(['/', '\\', ':']) >= 0)) throw new InvalidDataException("Referencia visual inválida.");
        if (r.Task == VisualTask.Animation && reference is null) throw new InvalidDataException("Elegí una imagen inicial para animar.");
        if (r.Task == VisualTask.Edit && reference is null) throw new InvalidDataException("Seleccioná una imagen para editar.");
    }
}
