using System.Text.Json;

namespace MiIALocal.Desktop;

internal static class OpenCodeStartup
{
    // Let the native Plan/Build request continue once the selected engine is ready.
    internal const string Script = """
        (() => {
            if (window !== window.top || location.hostname !== '127.0.0.1' || !window.chrome?.webview) return;
            try {
                const settings = JSON.parse(localStorage.getItem('settings.v3') || '{}');
                settings.general = { ...settings.general, showCustomAgents: true, agentVisibilityInitialized: true };
                localStorage.setItem('settings.v3', JSON.stringify(settings));
            } catch {}
            const bridge = window.chrome.webview;
            const pending = new Map();
            bridge.addEventListener('message', ({ data }) => {
                if (data?.kind === 'forja-model-result') pending.get(data.id)?.(data.error);
            });
            const send = window.fetch.bind(window);
            window.fetch = async (input, init) => {
                const url = new URL(input instanceof Request ? input.url : input, location.href);
                const submit = /^\/session\/ses_[a-zA-Z0-9_-]{1,96}\/(prompt_async|command|summarize)$/.test(url.pathname);
                const method = init?.method ?? (input instanceof Request ? input.method : 'GET');
                if (!submit || url.origin !== location.origin || method.toUpperCase() !== 'POST') return send(input, init);
                const id = crypto.randomUUID();
                const error = await new Promise(resolve => {
                    pending.set(id, message => { pending.delete(id); resolve(message); });
                    bridge.postMessage({ kind: 'forja-start-model', id });
                });
                if (error) return new Response(JSON.stringify({ name: 'UnknownError', data: { message: error } }),
                    { status: 409, headers: { 'Content-Type': 'application/json' } });
                return send(input, init);
            };
        })();
        """;

    internal static bool TryRead(JsonElement message, out Guid id)
    {
        id = default;
        return message.ValueKind == JsonValueKind.Object && message.TryGetProperty("kind", out var kind)
            && kind.ValueKind == JsonValueKind.String && kind.GetString() == "forja-start-model"
            && message.TryGetProperty("id", out var value) && value.ValueKind == JsonValueKind.String
            && Guid.TryParseExact(value.GetString(), "D", out id);
    }
}
