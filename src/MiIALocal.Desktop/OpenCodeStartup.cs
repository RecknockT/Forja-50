using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace MiIALocal.Desktop;

internal static class OpenCodeStartup
{
    internal static void AuthenticateV2(CoreWebView2 browser, Func<(int Port, string Password)> server)
    {
        browser.AddWebResourceRequestedFilter("http://127.0.0.1:*/api/*", CoreWebView2WebResourceContext.All,
            CoreWebView2WebResourceRequestSourceKinds.All);
        browser.WebResourceRequested += (_, e) =>
        {
            var (port, password) = server();
            if (!Uri.TryCreate(e.Request.Uri, UriKind.Absolute, out var uri) || uri.Scheme != "http"
                || uri.Host != "127.0.0.1" || uri.Port != port || !uri.AbsolutePath.StartsWith("/api/", StringComparison.Ordinal)) return;
            var credential = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("opencode:" + password));
            e.Request.Headers.SetHeader("Authorization", "Basic " + credential);
        };
    }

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
                style.textContent = `
                  [data-component="prompt-agent-control"], div:has(> button > video[src*="introducing-tabs-"]) {display:none!important}
                  html:has(body[data-new-layout]),body[data-new-layout] #root,body[data-new-layout] #root > div:first-child {background:#202123!important}
                  body[data-new-layout] {
                    --v2-background-bg-base:#202123; --v2-background-bg-deep:#202123;
                    --v2-text-text-base:#f1f1f2; --v2-text-text-faint:#a7a9af;
                    background:#202123; font-family:"Segoe UI",sans-serif;
                  }
                  body:has([data-component="session-prompt-dock"]) [data-slot="titlebar-v2"] {
                    position:absolute; top:10px; left:8px; width:42px; z-index:55; background:transparent;
                  }
                  body:has([data-component="session-prompt-dock"]) [data-slot="titlebar-v2"] > div {
                    padding:0!important; overflow:visible; justify-content:center;
                  }
                  body:has([data-component="session-prompt-dock"]) [data-slot="titlebar-v2"] > div > :not(:has(#opencode-titlebar-right)) {display:none!important}
                  [data-session-title] [data-slot="session-title-child"] {display:none}
                  main div:has(> [data-component="session-prompt-dock"]) {box-shadow:none!important; background:#202123!important}
                  [data-component="session-prompt-dock"] {padding-bottom:14px!important}
                  [data-component="prompt-input-v2"] {border-radius:19px!important; background:#2d2e31!important; box-shadow:inset 0 0 0 1px #424347,0 4px 14px #0002}
                  [data-component="prompt-input-v2"]:focus-within {box-shadow:inset 0 0 0 1px #63646b}
                  [data-component="prompt-input"],[data-component="prompt-input"] + div {font:14px/21px "Segoe UI",sans-serif!important}
                  [data-action="prompt-submit"] {border-radius:50%!important}
                  [data-action="prompt-submit"]:not([disabled]) {background:#f3f4f5!important;color:#202123!important}
                  [data-component="message-part-text"] {font-size:15px;line-height:1.6}
                  #forja-start {position:absolute;inset:64px 16px 12px;display:flex;align-items:center;justify-content:center;flex-direction:column;gap:20px;pointer-events:none}
                  #forja-start strong {font:600 27px/1.2 "Segoe UI",sans-serif;letter-spacing:-.6px;text-align:center}
                  #forja-start div {display:flex;gap:8px;flex-wrap:wrap;justify-content:center}
                  #forja-start button {background:#27282b;border:1px solid #3b3d41;color:#d0d1d6;font:13px "Segoe UI",sans-serif;padding:9px 15px;cursor:pointer;border-radius:18px;pointer-events:auto}
                  #forja-start button:hover {background:#34363a;color:white}
                  @media(max-height:365px){#forja-start{display:none}}
                `;
                document.head.append(style);
                let queued = false;
                function sync() {
                    queued = false;
                    const timeline = document.querySelector('[data-timeline-virtual-content]');
                    const editor = document.querySelector('[data-component="prompt-input"]');
                    const hero = document.getElementById('forja-start');
                    if (!timeline || !editor || timeline.childElementCount || timeline.offsetHeight || editor.innerText.trim()) {
                        hero?.remove();
                        return;
                    }
                    if (hero) return;
                    const section = document.createElement('section');
                    section.id = 'forja-start';
                    const title = document.createElement('strong');
                    title.textContent = '¿Qué querés hacer en este proyecto?';
                    const actions = document.createElement('div');
                    for (const [label, text] of [
                        ['Explorar el código', 'Revisá la estructura del proyecto y explicame cómo funciona.'],
                        ['Revisar cambios', 'Revisá los cambios pendientes de Git y señalá posibles errores sin modificar archivos.'],
                        ['Planificar una tarea', 'Proponé un plan antes de modificar código para esta tarea: ']
                    ]) {
                        const button = document.createElement('button');
                        button.type = 'button';
                        button.textContent = label;
                        button.onclick = () => {
                            if (editor.innerText.trim()) return;
                            editor.focus();
                            document.execCommand('insertText', false, text);
                        };
                        actions.append(button);
                    }
                    section.append(title, actions);
                    timeline.parentElement.append(section);
                }
                function refresh() {
                    if (queued) return;
                    queued = true;
                    requestAnimationFrame(sync);
                }
                new MutationObserver(refresh).observe(document.body, {subtree:true, childList:true});
                document.addEventListener('input', refresh);
                refresh();
                document.addEventListener('keydown', e => {
                    if (!e.ctrlKey || e.altKey || e.shiftKey || e.repeat || !['k','n'].includes(e.key.toLowerCase())) return;
                    e.preventDefault();
                    e.stopPropagation();
                    window.chrome.webview.postMessage('forja-' + e.key.toLowerCase());
                }, true);
            }, { once: true });
        })();
        """;

    // El enrutador de OpenCode gestiona el cambio de chat sin reiniciar la aplicación web.
    internal static string SwitchSession(string url) => $$"""
        (() => {
            const target = new URL({{JsonSerializer.Serialize(url)}});
            if (target.origin !== location.origin || !document.querySelector('[data-slot="titlebar-v2"]')) return false;
            if (target.href === location.href) return true;
            history.pushState(null, '', target.pathname);
            window.dispatchEvent(new PopStateEvent('popstate', {state: null}));
            return true;
        })();
        """;

    // Let the chat request continue once the selected engine is ready.
    internal static string InsertDictation(Uri page, string text, bool submit = false) => $$"""
        (() => {
            if (location.href !== {{JsonSerializer.Serialize(page.AbsoluteUri)}}) return false;
            if (window.insertVoice) return window.insertVoice({{JsonSerializer.Serialize(text)}}, {{(submit ? "true" : "false")}});
            if ({{(MiIALocal.Core.ReleaseProfile.AgentV2 ? "true" : "false")}}) {
                const input = document.querySelector('textarea[enterkeyhint="send"]');
                if (!input || !document.querySelector('button[aria-multiline="true"]') ||
                    input.disabled || input.readOnly || document.querySelector('[role="dialog"]')) return false;
                const send = {{(submit ? "true" : "false")}};
                if (send && input.value.trim()) return false;
                input.focus();
                input.setSelectionRange(input.value.length, input.value.length);
                const prefix = input.value && !/\s$/.test(input.value) ? ' ' : '';
                if (!document.execCommand('insertText', false, prefix + {{JsonSerializer.Serialize(text)}})) return false;
                if (send) return !input.dispatchEvent(new KeyboardEvent('keydown', {
                    key:'Enter', code:'Enter', keyCode:13, which:13, bubbles:true, cancelable:true
                }));
                return true;
            }
            const editor = document.querySelector('[data-component="prompt-input"][contenteditable="true"]');
            if (!editor?.getClientRects().length || editor.classList.contains('font-mono!')) return false;
            if ({{(submit ? "true" : "false")}} && editor.textContent?.trim()) return false;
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
}
