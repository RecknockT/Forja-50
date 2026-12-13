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
    internal static string InsertDictation(Uri page, string text, bool submit = false) => $$"""
        (() => {
            if (location.href !== {{JsonSerializer.Serialize(page.AbsoluteUri)}}) return false;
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
