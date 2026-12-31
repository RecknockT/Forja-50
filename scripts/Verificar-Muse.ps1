#Requires -Version 7
# Ejecutar únicamente sobre las copias revisadas. Los modelos no reciben esta herramienta.
param(
    [Parameter(Mandatory)][ValidateSet("qwen","glimmer")][string]$Model,
    [ValidateRange(1,3)][int]$Round=1,
    [string]$Sessions,
    [ValidateSet("historial","velocidad","formatos","marcador")]
    [string[]]$Cases=@("historial","velocidad","formatos","marcador")
)
$ErrorActionPreference='Stop'
$base=Split-Path $PSScriptRoot -Parent
$dir=Join-Path $base "artifacts/muse-proyectos/$Model"
if ($Sessions) { $dir=Join-Path (Resolve-Path $Sessions).Path $Model }
$dotnet=Join-Path $base '.tools/dotnet'
$compiler=Get-ChildItem "$dotnet/sdk/10.*/Roslyn/bincore/csc.dll" | Sort-Object FullName | Select-Object -Last 1
$refs=Get-ChildItem "$dotnet/packs/Microsoft.NETCore.App.Ref/10.*/ref/net10.0" -Directory | Sort-Object FullName | Select-Object -Last 1
if (!$compiler -or !$refs) {throw 'Falta SDK local 10'}
$libs=Get-ChildItem $refs.FullName -Filter '*.dll' | ForEach-Object {"/r:$($_.FullName)"}
foreach ($case in $Cases) {
    $id="$Round-$case"
    $source="$dir/$id/src"
    if ($Sessions) {
        $id=$case
        $project=if ($case -in 'historial','formatos') {0} else {1}
        $source="$dir/proyecto$project/src"
    }
    if (!(Test-Path "$dir/$id.diff")) {throw "Falta el diff $id"}
    if ($case -in 'historial','velocidad') {
        $result=& node "$base/tests/muse-chat.cjs" "$source/MiIALocal.Desktop/Workspace/Chat.js" $case
    } else {
        $dll="$dir/$id.dll"
        $file=if ($case -eq 'formatos') {'VisualAnimation.cs'} else {'Scoreboard.cs'}
        $symbol=$case.ToUpperInvariant()
        $built=& "$dotnet/dotnet.exe" $compiler.FullName /nologo /noconfig /nostdlib /target:exe /nullable:enable "/define:$symbol" "/out:$dll" @libs "$base/tests/MuseCore.cs" "$source/MiIALocal.Core/$file"
        Set-Content "$dir/$id.build.log" -Value ($built -join [Environment]::NewLine)
        if ($LASTEXITCODE) {
            '{"checks":0,"failures":["compile"]}' | Set-Content "$dir/$id.test.json"
            Write-Output "$id compile error"
            continue
        }
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$dir/$id.runtimeconfig.json"
        $result=& "$dotnet/dotnet.exe" $dll
    }
    if ($LASTEXITCODE) {throw "Error de ejecución $id"}
    $result | ConvertFrom-Json | Out-Null
    $result | Set-Content "$dir/$id.test.json"
    Write-Output "$id $result"
}
