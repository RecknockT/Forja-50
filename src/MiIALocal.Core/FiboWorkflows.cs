using System.Text.Json;
using System.Text.Json.Nodes;

namespace MiIALocal.Core;

public static partial class VisualWorkflows
{
    public static Dictionary<string, object> BuildVgl(VisualRequest r, string description, bool reference)
    {
        var graph = new Dictionary<string, object>();
        var system = """
            Convert the user's request to a compact English BRIA Fibo VGL caption. Output one valid JSON object only.
            Include short_description (a complete scene description), objects (array of objects with description, location),
            background_setting, lighting (object), style_medium, and text_render (array of objects with text, location, appearance).
            Preserve counts, colors, positions, names and quoted text verbatim in its original language. No extra lettering.
            Use an empty text_render array if no lettering was requested. No markdown. Under 350 words.
            """;
        if (reference)
            system = """
                Translate the image editing instruction to English. Return ONLY a JSON object with two strings:
                edit_instruction (literal translation as an imperative) and short_description (the requested result in one short phrase).
                Mention only the part to change. Never add any setting, background, props or other people.
                Keep quoted text verbatim. Example: {"edit_instruction":"Turn the shoe blue.","short_description":"A blue shoe."}
                """;
        var options = AddAssistant(graph, description, system, false, r.Seed, VisualCatalog.FiboEncoder.Asset.FileName);
        options["max_length"] = 768;
        options["sampling_mode.temperature"] = 0.2;
        graph["32"] = new { class_type = "ForjaPreparedPrompt", inputs = new { text = new object[] { "31", 0 } } };
        return graph;
    }

    private static readonly JsonSerializerOptions JsonOptions = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string FiboCaption(string? raw, string fallback, bool reference)
    {
        JsonObject? caption = null;
        string? instruction = null;
        if (raw is { Length: <= 12000 } && raw.IndexOf('{') is var start && start >= 0 && raw.LastIndexOf('}') is var end && end > start)
        {
            try
            {
                var parsed = JsonNode.Parse(raw[start..(end + 1)]) as JsonObject;
                if (parsed?["edit_instruction"] is JsonValue value) value.TryGetValue(out instruction);
                var data = parsed?["structured_caption"] as JsonObject ?? parsed;
                if (data?["short_description"] is JsonValue title && title.TryGetValue<string>(out var text) && !string.IsNullOrWhiteSpace(text))
                {
                    caption = new() { ["short_description"] = text };
                    if (!reference)
                    {
                        foreach (var key in new[] { "objects", "background_setting", "lighting", "style_medium", "text_render" })
                            if (data[key] is JsonNode node && (key is not ("objects" or "text_render") || node is JsonArray))
                                caption[key] = node.DeepClone();
                    }
                }
            }
            catch (Exception e) when (e is JsonException or ArgumentException) { }
        }
        caption ??= new() { ["short_description"] = fallback };
        if (!reference) return caption.ToJsonString(JsonOptions);
        // An expanded scene description can repaint unrelated parts of a reference.
        // Only the translated change is allowed through for image edits.
        if (!string.IsNullOrWhiteSpace(instruction)) caption["short_description"] = instruction;
        return new JsonObject { ["edit_instruction"] = string.IsNullOrWhiteSpace(instruction) ? fallback : instruction,
            ["structured_caption"] = caption }.ToJsonString(JsonOptions);
    }

    private static Dictionary<string, object> BuildFibo(VisualRequest r, string prefix, string? reference, string caption)
    {
        var graph = new Dictionary<string, object>();
        object[] Node(string id, string type, object inputs)
        {
            graph[id] = new { class_type = type, inputs };
            return [id, 0];
        }
        // Fibo works near 1 MP. Keep the chosen aspect ratio and exact output dimensions.
        var upscale = (long)r.Width * r.Height > 1024 * 1024;
        int width = upscale ? r.Width / 2 : r.Width, height = upscale ? r.Height / 2 : r.Height;
        var model = Node("1", "UNETLoader", new { unet_name = VisualCatalog.FiboDev.Asset.FileName, weight_dtype = "default" });
        var clip = Node("2", "CLIPLoader", new { clip_name = VisualCatalog.FiboEncoder.Asset.FileName, type = "fibo2", device = "default" });
        var vae = Node("3", "VAELoader", new { vae_name = VisualCatalog.FluxVae.Asset.FileName });
        var inputs = new Dictionary<string, object>
        {
            ["clip"] = clip, ["vae"] = vae, ["prompt"] = caption, ["width"] = width, ["height"] = height, ["batch_size"] = 1,
            ["negative_prompt"] = """{"short_description":"","objects":[{"description":"main subject","texture":"plastic, waxy, overly smooth","appearance_details":"distorted anatomy, blurred edges"}],"aesthetics":{"artifacts":["motion blur","oversaturation","haze","noise"]}}"""
        };
        if (reference is not null) inputs["images.image_1"] = Node("20", "LoadImage", new { image = reference });
        var positive = Node("4", "TextEncodeFibo2", inputs);
        var samples = Node("5", "KSampler", new { model, positive, negative = new object[] { "4", 1 }, latent_image = new object[] { "4", 2 },
            seed = r.Seed, steps = 50, cfg = 5.0, sampler_name = "euler", scheduler = "simple", denoise = 1.0 });
        var image = Node("12", "VAEDecode", new { samples, vae });
        if (upscale)
        {
            var scaler = Node("15", "UpscaleModelLoader", new { model_name = VisualCatalog.Upscaler.Asset.FileName });
            image = Node("16", "ImageUpscaleWithModel", new { upscale_model = scaler, image });
        }
        Node("13", "SaveImage", new { images = image, filename_prefix = prefix });
        return graph;
    }
}
