using System.Windows.Threading;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private void ShowTransition(string title, string detail)
    {
        StartupStep.Text = StartupMetrics.Text = "";
        StartupStage.Text = title;
        StartupDetail.Text = detail;
        StartupBar.IsIndeterminate = true;
    }

    private void ShowLoadProgress(ModelLoadProgress stage, double? gpuPercent)
    {
        var percent = stage.Step == 2 ? gpuPercent : stage.Percent;
        var metrics = percent is double value ? $"{Math.Floor(value)} %" : "";
        var step = $"Paso {stage.Step} de 3  ·  ";
        var bar = ModelStartup.IsVisible ? StartupBar : Progress;
        bar.IsIndeterminate = percent == null;
        if (percent is double current) bar.Value = current;
        if (ModelStartup.IsVisible)
        {
            StartupStep.Text = step;
            StartupStage.Text = stage.Title;
            StartupDetail.Text = stage.Detail;
            StartupMetrics.Text = metrics;
        }
        else
        {
            StatusLabel.Text = step + stage.Title;
            DetailLabel.Text = stage.Detail + (metrics.Length > 0 ? "  ·  " + metrics : "");
        }
    }

    private async Task<string> WithLoadProgressAsync(Func<Task<string>> start, CancellationToken ct)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        double? gpuPercent = null;
        Task<double?>? sample = null;
        long nextSample = 0;
        timer.Tick += (_, _) =>
        {
            if (closing || ct.IsCancellationRequested || runtime.LoadProgress is not { } stage) return;
            if (stage.Step == 2)
            {
                if (sample is { IsCompleted: true })
                {
                    gpuPercent = sample.IsCompletedSuccessfully ? sample.Result : null;
                    sample = null;
                }
                if (sample == null && Environment.TickCount64 >= nextSample)
                {
                    nextSample = Environment.TickCount64 + 750;
                    sample = runtime.ReadLoadPercentAsync(lifetime.Token);
                }
            }
            ShowLoadProgress(stage, gpuPercent);
        };
        timer.Start();
        try { return await start(); }
        finally
        {
            timer.Stop();
            lifetime.Cancel();
            if (!ModelStartup.IsVisible) DetailLabel.Text = "";
        }
    }
}
