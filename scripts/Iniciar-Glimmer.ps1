#Requires -Version 7.4
[CmdletBinding()]
param(
    [ValidateSet('96K','128K','192K','256K','auto')][string]$Contexto,
    [switch]$Comprobar
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'artifacts/muse-optimized/muse.exe'
$pack = Join-Path $root 'artifacts/Muse-Glimmer-1.5-30B.muse'
foreach ($file in $exe,$pack) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { throw "Falta el archivo local $file" }
}
$profiles = [ordered]@{
    '96K' = '96K    ·    Priorizar memoria libre'
    '128K' = '128K    ·    Predeterminado'
    '192K' = '192K    ·    Contexto ampliado'
    '256K' = '256K    ·    Experimental'
    'auto' = 'Automático    ·    96K o 128K según la memoria libre'
}
if (!$Contexto -and !$Comprobar) {
    Add-Type -AssemblyName PresentationFramework
    [xml]$layout = @'
<Window xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
        Title="Forja 50 · Glimmer" SizeToContent="Height" Width="510"
        WindowStartupLocation="CenterScreen" ResizeMode="NoResize"
        Background="#201E21" Foreground="#F5F2F3" FontFamily="Segoe UI">
  <StackPanel Margin="26">
    <TextBlock Text="Glimmer 1.5" FontSize="23" FontWeight="SemiBold"/>
    <TextBlock Text="Chat local  ·  Razonamiento alto" Foreground="#C9C4C8" Margin="0,5,0,22"/>
    <TextBlock Text="Contexto de la conversación" FontSize="15" FontWeight="SemiBold"/>
    <ComboBox Name="Context" AutomationProperties.Name="Contexto" Margin="0,10,0,12" Padding="9" FontSize="14"/>
    <TextBlock Text="La entrada, el historial y la respuesta comparten este espacio. Los contextos largos usan más RAM y VRAM. La elección se aplica solo a este chat." TextWrapping="Wrap" Foreground="#D2CDD0" FontSize="13"/>
    <StackPanel Orientation="Horizontal" HorizontalAlignment="Right" Margin="0,22,0,0">
      <Button Content="Cancelar" IsCancel="True" Padding="18,8" Margin="0,0,10,0"/>
      <Button Name="Start" Content="Abrir chat en consola" IsDefault="True" Padding="18,8"/>
    </StackPanel>
  </StackPanel>
</Window>
'@
    $window = [Windows.Markup.XamlReader]::Load([Xml.XmlNodeReader]::new($layout))
    $choice = $window.FindName('Context')
    foreach ($label in $profiles.Values) { [void]$choice.Items.Add($label) }
    $choice.SelectedIndex = 1
    $window.FindName('Start').Add_Click({ $window.DialogResult = $true })
    if ($window.ShowDialog() -ne $true) { return }
    $Contexto = @($profiles.Keys)[$choice.SelectedIndex]
}
if (!$Contexto) { $Contexto = '128K' }
$gpu = nvidia-smi --query-gpu=uuid,name,memory.free --format=csv,noheader,nounits |
    ConvertFrom-Csv -Header Id,Name,Free | Where-Object {
        $_.Name.Trim() -match '^NVIDIA GeForce RTX (5070 Ti|5080)$'
    } | Sort-Object { [int]$_.Free } -Descending | Select-Object -First 1
if (!$gpu) { throw 'Glimmer requiere una RTX 5070 Ti o 5080 de escritorio.' }
$size = if ($Contexto -eq 'auto') { 'auto' } else { $Contexto.ToUpperInvariant() }
if ($Comprobar) {
    [pscustomobject]@{ Contexto=$size; Placa=$gpu.Name.Trim(); LibreMiB=[int]$gpu.Free }
    return
}
if ([int]$gpu.Free -lt 14600) { throw 'Liberá la placa antes de iniciar Glimmer. Cerrá el otro motor si está activo.' }
$previous = $env:CUDA_VISIBLE_DEVICES
try {
    $env:CUDA_VISIBLE_DEVICES = $gpu.Id.Trim()
    & $exe $pack --ctx $size --reasoning-effort high --hide-reasoning
    if ($LASTEXITCODE) { throw "Glimmer terminó con código $LASTEXITCODE" }
} finally {
    $env:CUDA_VISIBLE_DEVICES = $previous
}
