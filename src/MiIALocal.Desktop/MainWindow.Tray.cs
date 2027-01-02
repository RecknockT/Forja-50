using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiIALocal.Core;
using Forms = System.Windows.Forms;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private Forms.NotifyIcon? tray;
    private void StartTray(object? sender, EventArgs e)
    {
        _ = Personal;
        Closed += (_, _) => personal?.Dispose();
        try
        {
            using var stream = Application.GetResourceStream(new Uri("Assets/app.ico", UriKind.Relative)).Stream;
            using var source = new System.Drawing.Icon(stream);
            var icon = new System.Drawing.Icon(source, Forms.SystemInformation.SmallIconSize);
            var menu = new Forms.ContextMenuStrip();
            tray = new Forms.NotifyIcon { Icon = icon, Text = AmdEdition.Enabled ? "Forja 50 AMD" : "Forja 50",
                ContextMenuStrip = menu, Visible = true };
            Closed += (_, _) =>
            {
                tray.Visible = false;
                tray.Dispose();
                menu.Dispose();
                icon.Dispose();
            };
            tray.MouseClick += (_, args) => { if (args.Button == Forms.MouseButtons.Left) RestoreForja(); };
            menu.Opening += (_, args) =>
            {
                args.Cancel = closing || exiting;
                if (args.Cancel) return;
                while (menu.Items.Count > 0) menu.Items[0].Dispose();
                PopulateTray(menu);
            };
            var minimize = new Button { Content = "\uE972", Width = 36, FontFamily = new FontFamily("Segoe MDL2 Assets"),
                ToolTip = "Minimizar a la bandeja" };
            System.Windows.Automation.AutomationProperties.SetName(minimize, "Minimizar a la bandeja");
            minimize.Click += (_, _) => MinimizeToTray();
            DockPanel.SetDock(minimize, Dock.Right);
            DeskBar.Children.Insert(DeskBar.Children.IndexOf(MinimizeButton), minimize);
        }
        catch (Exception error) { LogError(error); }
    }

    private long nextHiddenSample;

    private async Task RefreshDashboardAsync()
    {
        // Mantener el ritmo habitual cuando un motor necesita ajustar su perfil.
        var idle = (!IsVisible || WindowState==WindowState.Minimized) && !busy && ajaxStart == null && ajax is not { Alive: true, Suspended: false } &&
            lightChat == null && lightStart == null && !visualPane.IsActive && runtime.State == RuntimeState.Stopped;
        var now = Environment.TickCount64;
        if (idle && now < nextHiddenSample) return;
        nextHiddenSample = idle ? now + 30000 : 0;
        if (AmdEdition.Enabled) await RefreshAmdAsync();
        else await RefreshMemoryAsync();
    }

    private void RestoreForja()
    {
        if (closing || exiting) return;
        Show();
        if (WindowState == WindowState.Minimized) SystemCommands.RestoreWindow(this);
        Activate();
        nextHiddenSample=0;
        _ = RefreshDashboardAsync();
    }

    private void MinimizeToTray()
    {
        if (tray?.Visible == true && !closing && !exiting) Hide();
    }

    private void PopulateTray(Forms.ContextMenuStrip menu)
    {
        void Add(string text, Action click, bool enabled = true)
        {
            var item = menu.Items.Add(text);
            item.Enabled = enabled;
            item.Click += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!closing && !exiting) click();
            }));
        }
        Add("Abrir Forja", RestoreForja);
        Add("Minimizar a la bandeja", MinimizeToTray, IsVisible);
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Abrir chat de Ajax", () => { if (mini == null) ConfigureAssistant(false); ShowMini(); });
        Add("Agenda y ajustes personales", () => { if (mini == null) ConfigureAssistant(false); mini?.ShowPersonal(null); });
        Add(mascot?.IsVisible == true ? "Ocultar avatar" : "Mostrar avatar", () =>
        {
            if (mini == null) ConfigureAssistant(false);
            AssistantToggle_Click(this, new());
        });
        var running = ajax?.Alive == true;
        var pendingAjaxStart = ajaxStart;
        Add(stoppingAjax ? "Deteniendo Ajax…" : pendingAjaxStart != null ? "Cancelar inicio de Ajax" : running ? "Detener Ajax" : "Iniciar Ajax", () =>
        {
            if (mini == null) ConfigureAssistant(false);
            UpdateAssistant();
            if ((ajax?.Alive == true) != running || ajaxStart != pendingAjaxStart || stoppingAjax) return;
            if (!AssistantAction.IsEnabled || (!running && ajaxStart == null && AjaxAssistant.MissingBytes(paths, settings, companion.Mode) > 0))
            {
                RestoreForja();
                ConfigureAssistant(true);
                return;
            }
            AssistantAction_Click(this, new());
        }, !stoppingAjax);
        RefreshGromi();
        var pendingLightStart = lightStart;
        var light = pendingLightStart != null || lightChat != null;
        Add(changingGromi ? "Actualizando Gromi…" : pendingLightStart != null ? "Cancelar inicio de Gromi" : light ? "Detener chat de Gromi" : "Iniciar chat de Gromi", () =>
        {
            RefreshGromi();
            if (!GromiAction.IsEnabled || lightStart != pendingLightStart || light != (lightStart != null || lightChat != null)) return;
            if (!light && (settings.GromiVisionEnabled || GromiLight.NeedsDownload(paths, settings))) RestoreForja();
            GromiAction_Click(this, new());
        }, GromiAction.IsEnabled);
        if (!AmdEdition.Enabled)
        {
            var visual = settings.Mode == AppMode.Visual;
            var kind = visual ? "IA visual" : "IA de programación";
            var stop = StopButton.IsEnabled;
            var label = stop ? $"Detener {kind}" : $"Iniciar {kind}";
            if (!stop && !StartButton.IsEnabled)
                label = busy ? $"{kind} · Operación en curso" : $"{kind} · {StartButton.ToolTip ?? "No disponible"}";
            Add(label, () =>
            {
                if (visual != (settings.Mode == AppMode.Visual)) return;
                if (stop && StopButton.IsEnabled) Stop_Click(this, new());
                if (!stop && !StopButton.IsEnabled && StartButton.IsEnabled) Start_Click(this, new());
            }, stop || StartButton.IsEnabled);
        }
        menu.Items.Add(new Forms.ToolStripSeparator());
        Add("Buscar actualizaciones", () => { RestoreForja(); Update_Click(UpdateButton, new()); },
            AmdEdition.Enabled || UpdateButton.IsEnabled);
        Add("Salir", () => { RestoreForja(); Close(); });
    }
}
