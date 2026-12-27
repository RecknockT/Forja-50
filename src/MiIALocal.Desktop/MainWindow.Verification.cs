using System.Windows;
using System.Windows.Threading;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class MainWindow
{
    private readonly DispatcherTimer verificationTimer = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool verifying;

    private void VerifyChanges_Click(object sender, RoutedEventArgs e)
    {
        settings.VerifyChanges = VerifyChanges.IsChecked == true;
        if (!settings.VerifyChanges) VerificationStatus.Visibility = Visibility.Collapsed;
        paths.SaveSettings(settings);
    }

    private async Task<bool> VerifyCurrentTurnAsync()
    {
        if (!settings.VerifyChanges || !ReleaseProfile.AgentV2 || closing || busy || !ChatHost.IsVisible
            || runtime.History is not { } history || CurrentSession() is not { } id) return false;
        if (verifying) return true;
        bool Active() => !closing && !busy && runtime.History == history && runtime.ProcessesHealthy
            && ChatHost.IsVisible && CurrentSession() == id && settings.VerifyChanges;
        verifying = true;
        try
        {
            var result = await history.VerifyTurnAsync(id, Active, memoryLifetime.Token);
            if (!Active()) return true;
            VerificationStatus.Text = result.Status;
            VerificationStatus.ToolTip = result.Status;
            VerificationStatus.Foreground = history.VerificationPassed(id)
                ? System.Windows.Media.Brushes.Aquamarine : System.Windows.Media.Brushes.Orange;
            VerificationStatus.Visibility = result.Status.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            return result.Sent;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException
            or InvalidOperationException or System.Text.Json.JsonException or KeyNotFoundException or System.Text.RegularExpressions.RegexMatchTimeoutException)
        {
            if (!closing && Active())
            {
                VerificationStatus.Text = "Verificación no disponible. Revisá el último turno.";
                VerificationStatus.ToolTip = VerificationStatus.Text;
                VerificationStatus.Foreground = System.Windows.Media.Brushes.Orange;
                VerificationStatus.Visibility = Visibility.Visible;
            }
            return false;
        }
        finally { verifying = false; }
    }
}
