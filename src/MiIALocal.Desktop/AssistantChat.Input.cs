using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MiIALocal.Core;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace MiIALocal.Desktop;

public partial class AssistantChat
{
    private CancellationTokenSource? recording;
    private dynamic? speaker;
    private bool speaking;
    private int speechGeneration;
    private dynamic Voice => speaker ??= Activator.CreateInstance(Type.GetTypeFromProgID("SAPI.SpVoice",true)!)!;

    private string[] VoiceNames()
    {
        try
        {
            var names = new List<string>();
            foreach (dynamic token in Voice.GetVoices()) names.Add(token.GetDescription());
            return names.ToArray();
        }
        catch { return []; }
    }

    private void StopVoice()
    {
        speechGeneration++;
        if (speaking)
            try { speaker?.Speak("",19); } catch { }
        speaking=false;
    }

    private async void ReadAloud(string reply,bool preview=false)
    {
        if (hub == null || (!preview && !hub.Data.Speak && recording == null) ||
            (hub.Data.QuietGame && AjaxPersonal.Playing())) return;
        StopVoice();
        var generation = speechGeneration;
        try
        {
            if (hub.Data.Voice.Length > 0)
            {
                foreach(dynamic token in Voice.GetVoices())
                    if(token.GetDescription()==hub.Data.Voice){ Voice.Voice=token;break; }
            }
            else if (speaker != null) speaker = null;
            Voice.Rate=Math.Clamp(hub.Data.Rate,-4,4);
            speaking=true;
            Voice.Speak(reply[..Math.Min(reply.Length,3000)],19);
            while(generation==speechGeneration && !(bool)Voice.WaitUntilDone(0)) await Task.Delay(100);
        }
        catch { Notice.Text="No pude reproducir la voz de Windows."; }
        finally { if(generation==speechGeneration) speaking=false; }
    }

    private void StopListening() => recording?.Cancel();

    private async void MicClick(object sender,RoutedEventArgs e)
    {
        if(recording!=null || speaking){StopListening();StopVoice();return;}
        if(sending==null) await Listen(false);
    }

    private async Task Listen(bool continuous)
    {
        if(localPaths==null || hub==null || recording!=null || !IsVisible || sending!=null) return;
        using var cancel=recording=CancellationTokenSource.CreateLinkedTokenSource(personalLifetime.Token);
        var ct=cancel.Token;
        var original=MicButton.Content;
        MicButton.Content="\uE71A";
        MicButton.ToolTip="Detener micrófono y voz";
        try
        {
            var model=VoiceTurn.ModelPath(localPaths);
            Notice.Text="Comprobando dictado local…";
            if(!await VerifiedDownloader.MatchesAsync(model,VoiceTurn.Model,ct))
            {
                if(privateChat || MessageBox.Show(this,"El dictado local requiere Whisper (574 MB). ¿Descargarlo ahora? El micrófono seguirá apagado.","Dictado local",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)
                { Notice.Text="El dictado requiere preparar Whisper fuera del chat privado.";return; }
                using var http=new HttpClient { Timeout=TimeSpan.FromMinutes(15) };
                await new VerifiedDownloader(http).DownloadAsync(VoiceTurn.Model,model,null,ct);
                Notice.Text="Dictado listo. Tocá el micrófono para empezar.";
                return;
            }
            do
            {
                ct.ThrowIfCancellationRequested();
                if (!IsVisible || (continuous && engine?.Alive!=true)) return;
                while(speaking || sending!=null) await Task.Delay(150,ct);
                var wake=continuous ? hub.Data.WakeWord.Trim() : "";
                Notice.Text=wake.Length>0 ? $"Micrófono activo · Empezá con «{wake}»" : "Micrófono activo · Tocá para detener";
                float[] samples;
                try { samples=await LocalDictation.CaptureAsync(ct); }
                catch(TimeoutException) when(continuous){continue;}
                Notice.Text="Transcribiendo localmente…";
                var phrase=(await LocalDictation.TranscribeAsync(model,samples,ct)).Trim();
                ct.ThrowIfCancellationRequested();
                if(!IsVisible || sending!=null) return;
                if(wake.Length>0)
                {
                    if(!phrase.StartsWith(wake,StringComparison.CurrentCultureIgnoreCase) ||
                        phrase.Length>wake.Length && char.IsLetterOrDigit(phrase[wake.Length])) continue;
                    phrase=phrase[wake.Length..].TrimStart(',',' ',':','.');
                }
                if(phrase.Length==0)continue;
                if(continuous && (attachment!=null || !string.IsNullOrWhiteSpace(Prompt.Text)))
                {Notice.Text="Conservé tu borrador. Enviá el mensaje manualmente.";return;}
                Prompt.Text=(Prompt.Text+" "+phrase).Trim();
                Prompt.CaretIndex=Prompt.Text.Length;
                if(!continuous){Sync();Prompt.Focus();return;}
                Send_Click(this,new RoutedEventArgs());
                await Task.Delay(200,ct);
            }while(continuous);
        }
        catch(OperationCanceledException){ Sync(); }
        catch(Exception){ Notice.Text="No pude completar el dictado. Revisá el micrófono, los permisos y Whisper."; }
        finally
        {
            recording=null; MicButton.Content=original; MicButton.ToolTip="Dictar o interrumpir voz";
            if(Notice.Text.StartsWith("Micrófono activo") || Notice.Text.StartsWith("Transcribiendo")) Sync();
        }
    }

    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window,out NativeRect bounds);
    [StructLayout(LayoutKind.Sequential)] private struct NativeRect { public int Left,Top,Right,Bottom; }

    private void CaptureClick(object sender,RoutedEventArgs e)
    {
        if(!allowImages || sending!=null || reading)return;
        var menu=new ContextMenu { PlacementTarget=ScreenButton };
        void Add(string label,Func<Task> capture)
        {
            var item=new MenuItem{Header=label};
            item.Click+=async (_,_)=>{menu.IsOpen=false;await capture();};
            menu.Items.Add(item);
        }
        Add("Seleccionar región · Recortes de Windows",async ()=>{
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-screenclip:"){UseShellExecute=true});
                Notice.Text="Seleccioná la región y pegala con Ctrl+V. Windows usa el portapapeles.";
            }
            catch { Notice.Text="Usá Win+Shift+S y pegá el recorte con Ctrl+V."; }
            await Task.CompletedTask;
        });
        Add("Ventana visible en 3 s · Cambiá a ella",()=>CaptureAsync(null));
        foreach(var screen in Forms.Screen.AllScreens)
        {
            var bounds=screen.Bounds;
            Add($"Monitor {menu.Items.Count-1} · {bounds.Width} × {bounds.Height}",()=>CaptureAsync(bounds));
        }
        menu.IsOpen=true;
    }

    private static Drawing.Rectangle CheckedArea(Drawing.Rectangle area, Drawing.Rectangle desktop)
    {
        var clipped=Drawing.Rectangle.Intersect(desktop,area);
        if (clipped.Width is <1 or >8192 || clipped.Height is <1 or >8192 ||
            (long)clipped.Width*clipped.Height>34000000) throw new InvalidDataException();
        return clipped;
    }

    private async Task CaptureAsync(Drawing.Rectangle? area)
    {
        if(reading || sending!=null || !allowImages)return;
        reading=true;
        Hide();
        try
        {
            await Task.Delay(area==null ? 3000 : 300,personalLifetime.Token);
            if(area==null)
            {
                if(!GetWindowRect(GetForegroundWindow(),out var r))throw new IOException();
                area=Drawing.Rectangle.Intersect(Forms.SystemInformation.VirtualScreen,
                    Drawing.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom));
            }
            var bounds=CheckedArea(area.Value,Forms.SystemInformation.VirtualScreen);
            using var bitmap=new Drawing.Bitmap(bounds.Width,bounds.Height,Drawing.Imaging.PixelFormat.Format24bppRgb);
            using(var graphics=Drawing.Graphics.FromImage(bitmap))
                graphics.CopyFromScreen(bounds.Location,Drawing.Point.Empty,bounds.Size);
            var pixels=bitmap.LockBits(new Drawing.Rectangle(Drawing.Point.Empty,bounds.Size),Drawing.Imaging.ImageLockMode.ReadOnly,bitmap.PixelFormat);
            try
            {
                var shot=BitmapSource.Create(bounds.Width,bounds.Height,96,96,PixelFormats.Bgr24,null,pixels.Scan0,pixels.Stride*bounds.Height,pixels.Stride);
                attachment=EncodeImage(shot,"Captura local.jpg");
            }
            finally {bitmap.UnlockBits(pixels);}
        }
        catch(OperationCanceledException) { }
        catch(Exception){Bubble("No pude capturar esa pantalla. Probá con un recorte.",false);}
        finally
        {
            reading=false;
            if(!personalLifetime.IsCancellationRequested){Show();Activate();Sync();Prompt.Focus();}
        }
    }
}
