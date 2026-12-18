using Microsoft.Win32;
using MiIALocal.Core;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace MiIALocal.Desktop;

public sealed partial class VisualPane
{
    bool H3 => settings().Visual.H3(gpu());
    bool H3Ready => !H3 || PrivateH3.RegionAllowed && PrivateH3.Accepted;
    bool Consent => H3Ready && settings().Visual.HiDreamLicenseAccepted;
    readonly ComboBox engineChoice = new() { ItemsSource = new[] { "MiniMax-H3-Image · W4A8", "HiDream-O1 Full" }, Margin=new(0,0,0,10) };
    readonly Button conditions = new() {Margin=new(0,0,8,8)};
    readonly Button report = new() {Content="Informar uso indebido", Margin=new(0,0,8,8)};
    readonly TextBlock notice = new() {TextWrapping=TextWrapping.Wrap, Foreground=Brushes.LightGray, Margin=new(0,0,0,8)};
    bool syncingProfile;
    bool? shownH3;
    void BuildPrivateOptions(StackPanel panel)
    {
        panel.Children.Add(engineChoice);
        panel.Children.Add(notice);
        var buttons=new WrapPanel();
        buttons.Children.Add(conditions); buttons.Children.Add(report); panel.Children.Add(buttons);
        report.Click += (_,_)=> ReportIssue();
        conditions.Click += (_,_)=> ShowTerms();
        engineChoice.SelectionChanged += (_,_) =>
        {
            if(syncingProfile || engineChoice.SelectedIndex<0 || IsActive || !available) return;
            settings().Visual.UseMiniMax=engineChoice.SelectedIndex==0;
            settings().Visual.HiDreamLicenseAccepted=false;
            license.IsChecked=false;
            if (H3 && onlineReference!=null) clear.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Save(); UpdatePackage(); Refresh();
        };
    }
    void SyncProfile()
    {
        syncingProfile=true;
        engineChoice.Visibility=VisualCatalog.SupportsMx(gpu()) ? Visibility.Visible : Visibility.Collapsed;
        engineChoice.IsEnabled=available && !IsActive && !preparing;
        engineChoice.SelectedIndex=H3 ? 0 : 1;
        syncingProfile=false;
        notice.Visibility=conditions.Visibility=report.Visibility=H3?Visibility.Visible:Visibility.Collapsed;
        conditions.Content=PrivateH3.Accepted ? "Consultar licencia" : "Revisar condiciones de H3";
        conditions.IsEnabled=available && !IsActive;
        notice.Text=!PrivateH3.RegionAllowed ? "H3 solo está disponible en Argentina. No pudimos confirmar Argentina en la región de Windows. Podés usar HiDream." :
            "Uso personal en Argentina. Imágenes generadas por IA. Usá solo material propio o autorizado. No publiques resultados en territorios excluidos.";
        if (shownH3!=H3) { shownH3=H3; UpdatePackage(); }
        if(H3)
        {
            imageModel.Content="MiniMax-H3-Image · W4A8 · 29,41 GB con codificador y VAE";
            mxMode.Visibility=enhancePrompt.Visibility=reviewPreparedPrompt.Visibility=Visibility.Collapsed;
            webReferences.Visibility=onlineOptions.Visibility=sampling.Visibility=Visibility.Collapsed;
            importModels.IsEnabled=false;
            if(task.SelectedIndex==1) taskHelp.Text="Indicá dónde está el detalle y qué debe quedar intacto. Por ejemplo, cambiá solo la capa detrás del hombro y conservá la camisa blanca.";
            if(!H3Ready)
            {
                setupStatus.Visibility=Visibility.Visible;
                setupStatus.Text="Abrí Modelos y descargas para revisar las condiciones de MiniMax-H3-Image.";
                prepare.IsEnabled=generate.IsEnabled=false;
                if (!wasH3Blocked) downloads.IsExpanded=true;
            }
        }
        else enhancePrompt.Visibility=Visibility.Visible;
        wasH3Blocked=H3 && !H3Ready;
    }
    bool wasH3Blocked;
    void ShowTerms()
    {
        try
        {
            var body = PrivateH3.ReadTerms();
            var dialog = new Window { Title="MiniMax-H3-Image · Argentina", Owner=Window.GetWindow(this), Width=720, Height=650, MinHeight=450, MinWidth=540,
                MaxHeight=SystemParameters.WorkArea.Height, WindowStartupLocation=WindowStartupLocation.CenterOwner, Background=new SolidColorBrush(Color.FromRgb(23,26,30)), Foreground=Brushes.White };
            var stack=new DockPanel {Margin=new(22)};
            var top=new TextBlock {TextWrapping=TextWrapping.Wrap, Margin=new(0,0,0,12),Text="Edición privada para uso personal en Argentina. No ofrezcas el modelo a terceros ni lo uses para entrenar otra IA. La licencia excluye EE. UU., la Unión Europea, Reino Unido y Corea del Sur, incluidos los resultados. Si compartís material dentro del territorio permitido, identificalo como generado por IA. Respetá los derechos de autor, la privacidad y el consentimiento de las personas."};
            DockPanel.SetDock(top,Dock.Top); stack.Children.Add(top);
            var bottom=new StackPanel(); DockPanel.SetDock(bottom,Dock.Bottom); stack.Children.Add(bottom);
            var local=new CheckBox {Content=new TextBlock {TextWrapping=TextWrapping.Wrap,Text="Estoy en Argentina y lo usaré solo en esta PC, sin servicios para terceros. Mis ingresos anualizados y los de mis afiliadas no superan el millón de USD."}, Margin=new(0,12,0,8)};
            var agree=new CheckBox {Content=new TextBlock {TextWrapping=TextWrapping.Wrap,Text="Leí y acepto el acuerdo de MiniMax-H3-Image y su política de uso (Anexo A). Tengo autorización para utilizar las referencias."}};
            var ok=new Button {Content="Aceptar para esta sesión", IsEnabled=false,Margin=new(0,12,0,0)};
            bottom.Children.Add(local); bottom.Children.Add(agree); bottom.Children.Add(ok);
            if(!PrivateH3.RegionAllowed) ok.Content="H3 requiere región Argentina y presencia en el país";
            local.Click+=Check; agree.Click+=Check;
            void Check(object sender,RoutedEventArgs e) => ok.IsEnabled=local.IsChecked==true && agree.IsChecked==true && PrivateH3.RegionAllowed;
            ok.Click+=(_,_)=>dialog.DialogResult=true;
            stack.Children.Add(new TextBox {Text=body,TextWrapping=TextWrapping.Wrap,IsReadOnly=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,FontSize=13});
            dialog.Content=stack;
            if(dialog.ShowDialog()!=true) return;
            PrivateH3.Accept(local.IsChecked==true,agree.IsChecked==true); Refresh(); changed();
        }
        catch(Exception ex) { status("No se pudo habilitar MiniMax. "+ex.Message); }
    }
    void ReportIssue()
    {
        var save=new SaveFileDialog{Title="Guardar reporte para enviar por privado a quien te dio Forja",FileName="Reporte-Forja.txt",Filter="Texto|*.txt"};
        if(save.ShowDialog(Window.GetWindow(this))!=true)return;
        try
        {
            if (!save.FileName.EndsWith(".txt",StringComparison.OrdinalIgnoreCase)) { status("Elegí un archivo .txt para el reporte."); return; }
            System.IO.File.WriteAllText(save.FileName,"Forja 50 Argentina · MiniMax-H3-Image\nFecha "+DateTimeOffset.Now.ToString("u")+"\nDescribí lo ocurrido sin incluir datos privados, imágenes ni material sensible.\n\n");
            var editor = new System.Diagnostics.ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory,"notepad.exe")) { UseShellExecute=false };
            editor.ArgumentList.Add(save.FileName);
            System.Diagnostics.Process.Start(editor);
            status("Completá el reporte y envialo por el mismo canal privado en que recibiste Forja. No se envió nada automáticamente.");
        }
        catch(Exception ex){status("No se pudo abrir el reporte. "+ex.Message);}
    }
}
