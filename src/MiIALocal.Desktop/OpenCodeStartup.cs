using System.Text.Json;

namespace MiIALocal.Desktop;

internal static class OpenCodeStartup
{
    internal const string ChatAppearance = """
        (() => {
            if (window !== window.top || location.hostname !== '127.0.0.1') return;
            try {
                localStorage.setItem('opencode-color-scheme', 'dark');
                const settings = JSON.parse(localStorage.getItem('settings.v3') || '{}');
                settings.general = { ...settings.general, showCustomAgents: false, agentVisibilityInitialized: true };
                localStorage.setItem('settings.v3', JSON.stringify(settings));
            } catch {}
            document.addEventListener('DOMContentLoaded', () => {
                const style = document.createElement('style');
                style.textContent = '[data-component="prompt-agent-control"] { display: none !important; }';
                document.head.append(style);
            }, { once: true });
        })();
        """;

    // Let the chat request continue once the selected engine is ready.
    internal const string Script = """
        (() => {
            if (window !== window.top || location.hostname !== '127.0.0.1' || !window.chrome?.webview) return;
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

    internal static string InsertDictation(Uri page, string text, bool submit = false) => $$"""
        (() => {
            if (location.href !== {{JsonSerializer.Serialize(page.AbsoluteUri)}}) return false;
            const editor = document.querySelector('[data-component="prompt-input"][contenteditable="true"]');
            if (!editor?.getClientRects().length || editor.classList.contains('font-mono!')) return false;
            editor.focus();
            const range = document.createRange();
            range.selectNodeContents(editor);
            range.collapse(false);
            const selection = window.getSelection();
            if (!selection) return false;
            selection.removeAllRanges();
            selection.addRange(range);
            const prefix = editor.textContent?.trim() && !editor.innerText.match(/\s$/) ? ' ' : '';
            if (!document.execCommand('insertText', false, prefix + {{JsonSerializer.Serialize(text)}})) return false;
            if ({{(submit ? "true" : "false")}}) {
                const enter = new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true });
                if (editor.dispatchEvent(enter)) {
                    editor.closest('form')?.querySelector('button[type="submit"]:not([disabled])')?.click();
                }
            }
            return true;
        })()
        """;

    internal static string FocusComposer(Uri page) => $$"""
        (() => {
            if (location.href !== {{JsonSerializer.Serialize(page.AbsoluteUri)}}) return false;
            const editor = document.querySelector('[data-component="prompt-input"][contenteditable="true"]');
            if (!editor?.getClientRects().length || editor.classList.contains('font-mono!')) return false;
            editor.focus();
            return document.activeElement === editor;
        })()
        """;

    internal static string StartVoiceSubmitWatcher(Uri page, int silenceMs = 1800) => $$"""
        (() => {
            window.__forjaStopVoiceWatch?.();
            if (location.href !== {{JsonSerializer.Serialize(page.AbsoluteUri)}}) return false;
            const editor = document.querySelector('[data-component="prompt-input"][contenteditable="true"]');
            if (!editor?.getClientRects().length || editor.classList.contains('font-mono!')) return false;
            editor.focus();
            let timer = null;
            let lastText = editor.textContent ?? '';
            const cleanup = () => {
                if (timer) { clearTimeout(timer); timer = null; }
                observer.disconnect();
                editor.removeEventListener('input', onChange);
                if (window.__forjaStopVoiceWatch === cleanup) delete window.__forjaStopVoiceWatch;
            };
            const submit = () => {
                const text = (editor.textContent ?? '').trim();
                if (!text) return;
                cleanup();
                const enter = new KeyboardEvent('keydown', { key: 'Enter', code: 'Enter', keyCode: 13, which: 13, bubbles: true, cancelable: true });
                if (editor.dispatchEvent(enter)) {
                    editor.closest('form')?.querySelector('button[type="submit"]:not([disabled])')?.click();
                }
                window.chrome?.webview?.postMessage({ kind: 'forja-voice-submitted' });
            };
            const onChange = () => {
                const current = editor.textContent ?? '';
                if (current === lastText && !current.trim()) return;
                lastText = current;
                if (timer) clearTimeout(timer);
                if (current.trim().length > 0) timer = setTimeout(submit, {{silenceMs}});
            };
            const observer = new MutationObserver(onChange);
            observer.observe(editor, { childList: true, subtree: true, characterData: true });
            editor.addEventListener('input', onChange);
            window.__forjaStopVoiceWatch = cleanup;
            return true;
        })()
        """;

    internal const string StopVoiceSubmitWatcher = "window.__forjaStopVoiceWatch?.();";

    internal static bool IsVoiceSubmitted(JsonElement message) =>
        message.ValueKind == JsonValueKind.Object && message.TryGetProperty("kind", out var kind)
        && kind.ValueKind == JsonValueKind.String && kind.GetString() == "forja-voice-submitted";

    internal static bool TryRead(JsonElement message, out Guid id)
    {
        id = default;
        return message.ValueKind == JsonValueKind.Object && message.TryGetProperty("kind", out var kind)
            && kind.ValueKind == JsonValueKind.String && kind.GetString() == "forja-start-model"
            && message.TryGetProperty("id", out var value) && value.ValueKind == JsonValueKind.String
            && Guid.TryParseExact(value.GetString(), "D", out id);
    }
}
