using System.Text.Json;

namespace MiIALocal.Desktop;

internal static class OpenCodePlan
{
    // OpenCode 1.19.3 posts this request from its native agent selector.
    internal const string Script = """
        (() => {
            if (window !== window.top || location.hostname !== '127.0.0.1' || !window.chrome?.webview) return;
            try {
                const settings = JSON.parse(localStorage.getItem('settings.v3') || '{}');
                settings.general = { ...settings.general, showCustomAgents: true, agentVisibilityInitialized: true };
                localStorage.setItem('settings.v3', JSON.stringify(settings));
            } catch {}
            const agentName = button => (button?.querySelector('span.capitalize')?.textContent ?? button?.textContent ?? '').trim().toLowerCase();
            const updateComposer = () => {
                for (const model of document.querySelectorAll('[data-action="prompt-model"]')) {
                    let agent;
                    for (let row = model.parentElement, depth = 0; row && depth < 5 && !agent; row = row.parentElement, depth++) {
                        agent = row.querySelector('[data-action="prompt-agent"]') ??
                            [...row.querySelectorAll('button[aria-label]')]
                                .find(button => /^(plan|build)$/.test(agentName(button)));
                    }
                    const planning = agentName(agent) === 'plan';
                    let label = model.previousElementSibling;
                    if (!label?.hasAttribute('data-forja-planner')) label = null;
                    if (!label && !planning) continue;
                    if (!label) {
                        label = document.createElement('span');
                        label.dataset.forjaPlanner = '';
                        label.className = 'truncate text-13-regular text-text-base';
                        label.textContent = 'Qwen4 · planificación';
                        model.before(label);
                    }
                    label.hidden = !planning;
                    if (planning) model.style.setProperty('display', 'none', 'important');
                    else model.style.removeProperty('display');
                }
            };
            new MutationObserver(updateComposer).observe(document, { subtree: true, childList: true, characterData: true });
            const bridge = window.chrome.webview;
            const pending = new Map();
            bridge.addEventListener('message', ({ data }) => {
                if (data?.kind === 'forja-plan-result') pending.get(data.id)?.(data.error);
            });
            const send = window.fetch.bind(window);
            window.fetch = async (input, init) => {
                const url = new URL(input instanceof Request ? input.url : input, location.href);
                const session = /^\/session\/(ses_[a-zA-Z0-9_-]{1,96})\/(prompt_async|command|shell)$/.exec(url.pathname);
                const method = init?.method ?? (input instanceof Request ? input.method : 'GET');
                if (!session || url.origin !== location.origin || method.toUpperCase() !== 'POST') return send(input, init);
                const request = new Request(input, init);
                const body = await request.clone().json().catch(() => null);
                if (!body) return send(request);
                const planning = body.agent === 'plan';
                const errorResponse = message => new Response(JSON.stringify({ name: 'UnknownError', data: { message } }),
                    { status: 409, headers: { 'Content-Type': 'application/json' } });
                if (planning && (session[2] !== 'prompt_async' || !Array.isArray(body.parts)
                    || body.parts.some(part => part?.type !== 'text' || typeof part.text !== 'string')))
                    return errorResponse('En Plan de Qwen4, enviá texto y describí los archivos por su ruta dentro del proyecto.');
                const id = crypto.randomUUID();
                const task = planning ? body.parts.map(part => part.text).join('\n').trim() : '';
                const error = await new Promise(resolve => {
                    pending.set(id, message => { pending.delete(id); resolve(message); });
                    bridge.postMessage({ kind: planning ? 'forja-plan' : 'forja-build', id, session: session[1], task });
                });
                if (error) return errorResponse(error);
                return planning ? new Response(null, { status: 204 }) : send(request);
            };
        })();
        """;

    internal static bool TryRead(JsonElement message, out Guid id, out bool planning, out string session, out string task)
    {
        id = default;
        planning = false;
        session = task = "";
        if (message.ValueKind != JsonValueKind.Object || ReadString(message, "kind") is not ("forja-plan" or "forja-build")
            || !Guid.TryParseExact(ReadString(message, "id"), "D", out id)) return false;
        planning = ReadString(message, "kind") == "forja-plan";
        session = ReadString(message, "session");
        task = ReadString(message, "task").Trim();
        return true;
    }

    private static string ReadString(JsonElement message, string name) =>
        message.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";
}
