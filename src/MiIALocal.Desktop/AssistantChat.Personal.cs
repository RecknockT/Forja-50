using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MiIALocal.Core;

namespace MiIALocal.Desktop;

public partial class AssistantChat
{
    private PersonalHub? hub;
    private AppPaths? localPaths;
    private bool privateChat;
    private Guid previousChat;
    private Window? dashboard;
    private readonly CancellationTokenSource personalLifetime = new();
    internal void ConnectPersonal(PersonalHub service, AppPaths paths)
    {
        hub = service;
        localPaths = paths;
        Closed += (_, _) => { personalLifetime.Cancel(); StopListening(); StopVoice(); dashboard?.Close(); };
        IsVisibleChanged += (_,_) => { if (!IsVisible) { StopListening(); StopVoice(); } };
    }

    private void PrivateClick(object sender, RoutedEventArgs e)
    {
        if (sending != null || reading || !SavePending()) return;
        StopListening();
        StopVoice();
        if (!privateChat) previousChat = current;
        privateChat = !privateChat;
        PrivateButton.Content = privateChat ? "Salir de privado" : "Privado";
        ResetChat(Guid.NewGuid());
        Prompt.IsUndoEnabled = false;
        Prompt.IsUndoEnabled = true;
        if (!privateChat && archive != null && File.Exists(ChatFile(previousChat))) OpenChat(previousChat);
    }

    private void SuggestPreference(string text)
    {
        if (privateChat || hub is not {Available:true} || !hub.Data.SuggestPreferences || recording!=null ||
            AssistantRequests.Preference(text) is not {} note || hub.Data.Notes.Contains(note,StringComparer.OrdinalIgnoreCase)) return;
        var chat=current;
        var button=new Button {Content="Recordar para otros chats",ToolTip=note,Margin=new(10,0,10,8),HorizontalAlignment=HorizontalAlignment.Left};
        button.Click+=(_,_)=>{
            if(privateChat || chat!=current || !hub.Available)return;
            var msg=hub.Data.Local("Recordá que "+note,DateTime.Now,out var changed);
            try { if(changed)hub.Save(); button.Content=changed?"Guardado en Personal":"No se guardó";button.ToolTip=msg;button.IsEnabled=false; }
            catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException){button.Content="No se pudo guardar";}
        };
        Messages.Children.Add(button);
    }

    private async Task<bool> PersonalReplyAsync(string question)
    {
        if (hub == null) return false;
        var normalized = AjaxContext.Normalize(question.Trim()).Trim('¿','?','!','.');
        var utility=AssistantRequests.Utility(question);
        var scan = AjaxMaintenance.IsRequest(question);
        var errors = normalized is "errores de windows" or "errores del sistema" or "que errores tuvo mi pc";
        var engines=Regex.IsMatch(normalized,@"^(?:(?:mostrame|decime|medi) (?:el |la )?)?(?:consumo|memoria|ram|vram|cuant[oa]s? (?:ram |vram |memoria )?(?:consumen?|usan?|ocupan?))\b") &&
            Regex.IsMatch(normalized,@"\b(motores|cada ia|las ias|ajax|gromi|forja|glimmer|qwen4)\b");
        var sample = engines || errors || normalized is "estado de mi pc" or "salud de mi pc" or "medir mi pc";
        var command = Regex.IsMatch(normalized, @"^(recorda que|recuerda que|guarda en |recordame|avisame|recuerdame|recordarme|mis recuerdos|mis recordatorios|que recordas de mi|que sabes de mi|agenda|mi agenda|que tengo pendiente|que tengo hoy)\b");
        if (utility==null && !scan && !sample && !command) return false;
        if (scan && !web) { Bubble("Activá la búsqueda web para consultar los sitios oficiales.",false); return true; }
        if (privateChat || !hub.Available)
        {
            Bubble(privateChat ? "Salí del modo privado para usar datos personales y mantenimiento." : "No pude abrir tu perfil local. No se sobrescribió.",false);
            return true;
        }
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(personalLifetime.Token);
        try
        {
            string? reply;
            if (utility!=null)
            {
                if (recording!=null) {StopListening();reply="Para abrir una aplicación, escribí la solicitud y confirmala.";}
                else if(MessageBox.Show(this,$"¿Abrir {utility} en este equipo?","Forja 50",MessageBoxButton.YesNo,
                    MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                {
                    using var process=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
                        Path.Combine(Environment.SystemDirectory,utility)){UseShellExecute=false});
                    reply="Solicité a Windows que abra "+utility+".";
                }
                else reply="Cancelado.";
            }
            else if (MatchAlert.Parse(question) is {} match)
            {
                if (!web) reply="Activá la búsqueda web para consultar el calendario.";
                else if (hub.Data.Matches.Any(m=>m.Team==match.Team)) reply="Ya estás siguiendo ese partido. Podés cancelar el aviso en Personal → Agenda.";
                else
                {
                    sending=cancel;
                    Sync();
                    StateLabel.Text="Consultando el calendario…";
                    var current=await match.RefreshAsync(cancel.Token);
                    cancel.Token.ThrowIfCancellationRequested();
                    if (!web) return true;
                    if (current.Kickoff is {} at && at.AddMinutes(-current.Minutes)<=DateTimeOffset.Now)
                        reply="Ya pasó el margen solicitado. "+current.Display;
                    else
                    {
                        hub.Data.Matches.Add(current);
                        hub.Save();
                        reply=current.Display+"\nVoy a revisar el calendario de ESPN con Forja abierta y la web habilitada.";
                    }
                }
            }
            else if (scan || sample)
            {
                sending = cancel;
                Sync();
                StateLabel.Text = scan ? "Verificando actualizaciones…" : "Midiendo recursos…";
                reply = scan ? (await hub.ScanAsync(cancel.Token)).Summary : engines ? await hub.EnginesAsync(cancel.Token) : errors ? await AjaxMaintenance.RecentErrorsAsync(cancel.Token) : await hub.SampleAsync(cancel.Token);
            }
            else
            {
                reply = hub.Data.Local(question,DateTime.Now,out var changed);
                if (reply == null) return false;
                if (changed)
                {
                    hub.Save();
                    if (hub.Data.Reactions && (!hub.Data.QuietGame || !AjaxPersonal.Playing())) motion.Jump();
                }
            }
            if (Prompt.Text.Trim() == question) Prompt.Clear();
            Bubble(question,true);
            Bubble(reply,false);
            motion.Speak(reply.Length);
            if (!scan) ReadAloud(reply);
        }
        catch (OperationCanceledException) { Bubble("Consulta cancelada.",false); }
        catch (Exception) { Bubble("No pude completar la consulta. Revisá los permisos y si hay otra tarea o un juego activo.",false); }
        finally { if (sending == cancel) { sending = null; Sync(); } }
        return true;
    }

    private void PersonalClick(object sender, RoutedEventArgs e) => ShowPersonal(this);
    internal void ShowPersonal(Window? owner)
    {
        if (hub == null) return;
        if (privateChat || !hub.Available)
        {
            MessageBox.Show(privateChat ? "Salí del chat privado antes de abrir Personal." : "No pude leer el perfil cifrado. Conservé el archivo original.","Forja 50");
            return;
        }
        if (dashboard != null) { dashboard.Activate(); return; }
        StopListening();
        var window = dashboard = new Window
        {
            Title = "Forja 50 · Personal", Width = 640, Height = 600, MinWidth = 480, MinHeight = 420,
            MaxHeight = SystemParameters.WorkArea.Height, MaxWidth = SystemParameters.WorkArea.Width,
            WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true,
            Foreground = Brushes.WhiteSmoke, Background = new SolidColorBrush(Color.FromRgb(32,31,38))
        };
        if (owner?.IsVisible == true) window.Owner = owner;
        window.Closed += (_,_) => dashboard = null;
        var layout = new DockPanel { Margin = new Thickness(20) };
        var nav = new WrapPanel();
        var panel = new StackPanel();
        var statusLine = new TextBlock { Foreground = Brushes.Aquamarine, TextWrapping = TextWrapping.Wrap, Margin = new(0,10,0,0) };
        DockPanel.SetDock(nav,Dock.Top); DockPanel.SetDock(statusLine,Dock.Bottom);
        layout.Children.Add(nav); layout.Children.Add(statusLine);
        layout.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = panel });
        window.Content = layout;
        var page = "Agenda";
        AjaxPersonal Data() => hub.Data;
        TextBlock Label(string value,bool title = false)
        {
            var text = new TextBlock { Text=value, TextWrapping=TextWrapping.Wrap, FontSize=title ? 19 : 13,
                FontWeight=title ? FontWeights.SemiBold : FontWeights.Normal, Margin=new(0, title ? 14 : 7,8,5) };
            panel.Children.Add(text);
            return text;
        }
        TextBox Input(string hint,string value="", int limit=320)
        {
            Label(hint);
            var box = new TextBox { Text=value, MaxLength=limit, Padding=new(8), Margin=new(0,2,8,5),TextWrapping=TextWrapping.Wrap };
            panel.Children.Add(box);
            return box;
        }
        void Save(string msg="Guardado")
        {
            hub.Save();
            statusLine.Text = msg;
        }
        void Toggle(string text,bool value, Action<bool> setter)
        {
            var cb=new CheckBox {Content=text,IsChecked=value,Foreground=Brushes.WhiteSmoke,Margin=new(0,9,0,5)};
            cb.Click += (_,_) => { try { setter(cb.IsChecked == true); Save(); } catch { statusLine.Text="No se guardó el cambio."; Render(); } };
            panel.Children.Add(cb);
        }
        void Choice(string title, string[] options,int index,Action<int> set)
        {
            Label(title);
            var list = new ComboBox {ItemsSource=options,SelectedIndex=Math.Max(0,index),Margin=new(0,2,8,5),Padding=new(7)};
            list.SelectionChanged += (_,_) => { try { set(list.SelectedIndex); Save(); } catch { statusLine.Text="No se guardó la opción."; Render(); } };
            panel.Children.Add(list);
        }
        void ButtonFor(Panel host,string text,Func<Task> run,bool accent=false)
        {
            var b = new Button { Content=text,Padding=new(11,7,11,7),Margin=new(0,4,6,4),HorizontalAlignment=HorizontalAlignment.Left,
                Background = new SolidColorBrush(accent ? Color.FromRgb(96,70,146) : Color.FromRgb(58,56,67)), Foreground=Brushes.White };
            b.Click += async (_,_) =>
            {
                b.IsEnabled=false;
                try { await run(); }
                catch (OperationCanceledException) { statusLine.Text="Cancelado."; }
                catch (Exception) { statusLine.Text="No se pudo completar. Revisá los permisos y las tareas activas."; }
                finally { b.IsEnabled=true; }
            };
            host.Children.Add(b);
        }
        void Act(string text,Action run,Panel? parent=null) =>
            ButtonFor(parent ?? panel,text,()=>{run();return Task.CompletedTask;});
        bool Confirm(string message) => MessageBox.Show(window,message,"Forja 50",MessageBoxButton.YesNo,
            MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes;
        void Render()
        {
            nav.Children.Clear(); panel.Children.Clear();
            foreach (var name in new[]{"Agenda","Memoria","Voz","Web","Equipo","Actualizaciones","Avisos"})
                ButtonFor(nav,name,()=>{page=name;statusLine.Text="";Render();return Task.CompletedTask;},name==page);
            var data=Data();
            switch(page)
            {
                case "Agenda":
                    Label("Recordatorios",true);
                    Label("Se ejecutan con Forja abierta, incluso en bandeja. Los avisos vencidos se recuperan al volver a abrirla.");
                    var reminder=Input("Probá «Recordame mañana a las 15:30 que tengo dentista» o «Avisame todos los viernes a las 18 hacer la copia».");
                    Act("Crear aviso",()=>{
                        var parsed=PersonalReminder.Parse(reminder.Text,DateTime.Now);
                        if(parsed==null){ statusLine.Text="Revisá la fecha y la hora. Usá formato de 24 horas.";return; }
                        var result=data.Local(reminder.Text,DateTime.Now,out var changed);
                        if(changed){Save(result!);Render();} else statusLine.Text=result;
                    });
                    Toggle("Mostrar un resumen diario desde las 8",data.Morning,v=>data.Morning=v);
                    Toggle("Silenciar avisos y voz durante partidas detectadas",data.QuietGame,v=>data.QuietGame=v);
                    Label("Desde el chat podés pedir «Avisame 30 minutos antes del próximo partido de River» o de la selección argentina. Se revisa ESPN cada dos horas y cada 15 minutos cerca del partido, fuera de juegos.");
                    foreach(var match in data.Matches)
                    {
                        Label(match.Display);
                        Act("Dejar de seguir el partido",()=>{data.Matches.RemoveAll(m=>m.Team==match.Team);Save();Render();});
                    }
                    foreach(var r in data.Agenda.OrderBy(r=>r.Due))
                    {
                        Label(r.Display);
                        Act("Cancelar aviso",()=>{data.Agenda.Remove(r);Save();Render();});
                    }
                    break;
                case "Memoria":
                    Label("Preferencias y recuerdos",true);
                    Label("Solo se guarda lo que agregás o pedís con «Recordá que…». Los recuerdos recientes se usan en conversaciones locales. No guardes claves ni datos sensibles.");
                    var nickname=Input("Cómo querés que te llame",data.Nickname,40);
                    Act("Guardar nombre",()=>{data.Nickname=nickname.Text.Trim();Save();});
                    Toggle("Reacciones del avatar al recibir avisos y guardar recuerdos",data.Reactions,v=>data.Reactions=v);
                    Toggle("Sugerir guardar preferencias escritas después de responder",data.SuggestPreferences,v=>data.SuggestPreferences=v);
                    Label("Podés pedir abrir la calculadora, el bloc de notas o el administrador de tareas. Cada apertura requiere confirmación.");
                    string[] styles=["Natural","Breve","Detallado","Cercano"];
                    Choice("Estilo",styles,Array.IndexOf(styles,data.Style),i=>data.Style=styles[i]);
                    var note=Input("Nuevo recuerdo","",200);
                    Act("Agregar",()=>{
                        if(note.Text.Trim().Length==0)return;
                        var msg=data.Local("Recordá que "+note.Text.Trim(),DateTime.Now,out var changed);
                        if(changed){Save(msg!);Render();}else statusLine.Text=msg;
                    });
                    for(int i=0;i<data.Notes.Count;i++)
                    {
                        var n=i;
                        var edit=Input($"Recuerdo {n+1}",data.Notes[n],200);
                        var actions=new WrapPanel();panel.Children.Add(actions);
                        Act("Guardar",()=>{if(edit.Text.Trim().Length>0){data.Notes[n]=edit.Text.Trim();Save();}},actions);
                        Act("Olvidar",()=>{data.Notes.RemoveAt(n);Save();Render();},actions);
                    }
                    break;
                case "Voz":
                    Label("Conversación local",true);
                    Label("Tocá el micrófono para dictar y revisar el texto. En conversación continua se envía cada frase mientras el chat esté visible. Volvé a tocar para detener.");
                    Toggle("Leer respuestas en voz alta",data.Speak,v=>{data.Speak=v;if(!v)StopVoice();});
                    var voices=new[]{"Predeterminada de Windows"}.Concat(VoiceNames()).ToArray();
                    Choice("Voz",voices,Array.IndexOf(voices,data.Voice),i=>data.Voice=i==0?"":voices[i]);
                    Choice("Velocidad",["Pausada","Normal","Rápida"],1+Math.Sign(data.Rate),i=>data.Rate=(i-1)*2);
                    var wake=Input("Palabra inicial opcional para conversación continua",data.WakeWord,24);
                    Act("Guardar palabra",()=>{data.WakeWord=wake.Text.Trim();Save();});
                    Act("Probar voz",()=>ReadAloud("Hola. ¿En qué te puedo ayudar?",true));
                    ButtonFor(panel,"Iniciar conversación continua",async ()=>{
                        if(!IsVisible || engine?.Alive!=true){statusLine.Text="Abrí el mini chat con Ajax activo.";return;}
                        if(!Confirm("Se usará el micrófono y se enviarán las frases detectadas al chat hasta que lo detengas o cierres la ventana. ¿Empezar?"))return;
                        window.Close();await Listen(true);
                    });
                    break;
                case "Web":
                    Label("Seguimiento web",true);
                    Label("Cada seis horas con Forja abierta y la búsqueda web habilitada. Se avisa si cambian los titulares o extractos. Puede haber cambios de redacción sin cambios de precio o de fecha.");
                    var term=Input("Tema público · Precio, clima, resultados, noticias o próximos partidos","",160);
                    Act("Seguir tema",()=>{
                        string query=term.Text.Trim();
                        if(!web||AjaxMaintenance.IsRequest(query)||query.Length<3||data.Watches.Count>=8||AjaxContext.Intent("/web "+query)!=AjaxIntent.Web){statusLine.Text="Revisá la búsqueda web y el tema. Hasta ocho temas públicos.";return;}
                        if(!Confirm($"Se enviará esta consulta periódicamente al buscador externo. ¿Continuar?\n\n{query}"))return;
                        data.Watches.Add(new(query));Save();Render();
                    });
                    foreach(var w in data.Watches){
                        Label(w.Query,true);Label(w.Last.Length==0?"Sin resultados verificados.":w.Last);
                        Act("Dejar de seguir",()=>{data.Watches.RemoveAll(current=>current.Query==w.Query);Save();Render();});
                    }
                    break;
                case "Equipo":
                    Label("Estado del equipo",true);
                    Toggle("Medir recursos cada cinco minutos y avisar si queda poco margen",data.Health,v=>data.Health=v);
                    Label("Las alertas se activan por debajo de 2 GiB de RAM, 512 MiB de VRAM o 10 GiB en el disco de Windows, o con CPU al 95 % o más en dos muestras consecutivas. Se guardan hasta 288 muestras locales.");
                    ButtonFor(panel,"Consumo por motor",async ()=>{statusLine.Text=await hub.EnginesAsync(personalLifetime.Token);});
                    ButtonFor(panel,"Medir ahora",async ()=>{statusLine.Text=await hub.SampleAsync(personalLifetime.Token);Render();});
                    ButtonFor(panel,"Errores del sistema · últimas 24 h",async ()=>{statusLine.Text=await AjaxMaintenance.RecentErrorsAsync(personalLifetime.Token);});
                    foreach(var s in data.Samples.TakeLast(12).Reverse())
                        Label($"{s.At:dd/MM HH:mm} · CPU {s.Cpu?.ToString("N0") ?? "s/d"} % · Libres en MiB · RAM {s.FreeRam:N0} · VRAM {(s.FreeVideo<0?"s/d":s.FreeVideo.ToString("N0"))} · Disco {s.FreeDisk:N0}");
                    Act("Borrar muestras",()=>{data.Samples.Clear();Save();Render();});
                    break;
                case "Actualizaciones":
                    Label("Programas y controladores",true);
                    Label("Solo fuentes oficiales. Si falta una coincidencia, revisá el sitio del fabricante. Controladores, BIOS y firmware son informativos. La instalación desde Ajax está disponible para Edge estable, Node.js y GitHub CLI x64 cerrados. Solo Edge permite autorización automática.");
                    Choice("Permisos para programas",["Solo informar","Confirmar cada instalación","Automático solo para autorizados"],(int)data.Mode,i=>{data.Mode=(MaintenanceMode)i;if(data.Mode!=MaintenanceMode.Selected)data.Allowed.Clear();});
                    Toggle("Comprobar semanalmente con Forja abierta",data.Weekly,v=>data.Weekly=v);
                    Label("Para automatizar, elegí el tercer modo y autorizá cada programa. Se requiere la revisión semanal. Las instalaciones pueden cerrar aplicaciones y pedir permisos de Windows.");
                    ButtonFor(panel,"Buscar actualizaciones",async ()=>{
                        statusLine.Text="Comprobando…";await hub.ScanAsync(personalLifetime.Token);statusLine.Text="Comprobación terminada.";Render();
                    },true);
                    foreach(var id in data.Allowed.ToArray()) Act("Revocar · "+id,()=>{data.Allowed.Remove(id);Save();Render();});
                    if(hub.Report is {} report){
                        Label(report.Programs);
                        Label(report.Drivers);
                        foreach(var app in report.Apps.OrderByDescending(a=>a.Available.Length>0 && a.Available!=a.Installed)){
                            Label(app.ToString());
                            var actions=new WrapPanel();panel.Children.Add(actions);
                            if(app.Site.Length>0)Act("Sitio oficial",()=>System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(app.Site){UseShellExecute=true}),actions);
                            if(app.Eligible)ButtonFor(actions,"Actualizar",async ()=>{
                                if(data.Mode==MaintenanceMode.Report){statusLine.Text="Elegí un modo que permita instalar.";return;}
                                if(!Confirm($"¿Actualizar {app.Id} de {app.Installed} a {app.Available} desde el fabricante? Guardá tu trabajo antes de continuar."))return;
                                statusLine.Text="Actualizando…";statusLine.Text=await hub.InstallAsync(app,true,personalLifetime.Token);
                            });
                            if(app.Automatic&&!data.Allowed.Contains(app.Id))Act("Autorizar automático",()=>{
                                if(data.Mode!=MaintenanceMode.Selected){statusLine.Text="Activá el modo automático solo para autorizados.";return;}
                                if(!Confirm($"¿Permitir futuras actualizaciones de {app.Id} sin confirmación en la revisión semanal?"))return;
                                data.Allowed.Add(app.Id);Save();Render();
                            },actions);
                        }
                    }
                    break;
                case "Avisos":
                    Label("Avisos e historial de mantenimiento",true);
                    if(data.Notices.Count==0)Label("No hay avisos guardados.");
                    foreach(var notice in data.Notices)Label(notice);
                    Act("Borrar avisos",()=>{data.Notices.Clear();Save();Render();});
                    break;
            }
        }
        Render();
        window.ShowDialog();
    }
}
