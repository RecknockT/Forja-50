#Requires -Version 7
# Revisar review.diff antes de pasar la huella del candidato.
param([Parameter(Mandatory)][string]$Work,[Parameter(Mandatory)][string]$Sha)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$dir=(Resolve-Path -LiteralPath $Work).Path
$pending=Get-Content "$dir/pending.json" -Raw|ConvertFrom-Json
$file=Join-Path $dir $pending.file
if ((Test-Path "$dir/result.json") -or $pending.sha -ne $Sha -or
    (Get-FileHash -LiteralPath $file).Hash -ne $Sha) {throw 'Revisar la copia y su huella'}
$case=$pending.case
$clock=[Diagnostics.Stopwatch]::StartNew()
$result=$null
if ($case -in 'historial','velocidad','largo') {
    $mode=if($case -eq 'largo'){'velocidad'}else{$case}
    $output=& node "$root/tests/muse-chat.cjs" $file $mode 2>&1
} elseif ($case -in 'formatos','marcador') {
    $sdk="$root/.tools/dotnet"
    $compiler=(Get-ChildItem "$sdk/sdk/10.*/Roslyn/bincore/csc.dll"|Sort-Object FullName|Select-Object -Last 1).FullName
    $refs=(Get-ChildItem "$sdk/packs/Microsoft.NETCore.App.Ref/10.*/ref/net10.0" -Directory|Sort-Object FullName|Select-Object -Last 1).FullName
    $libs=Get-ChildItem $refs -Filter '*.dll'|ForEach-Object {"/r:$($_.FullName)"}
    $output=& "$sdk/dotnet.exe" $compiler /nologo /noconfig /nostdlib /target:exe /nullable:enable "/define:$($case.ToUpperInvariant())" "/out:$dir/check.dll" @libs "$root/tests/MuseCore.cs" $file 2>&1
    $output|Set-Content "$dir/build.log"
    if (!$LASTEXITCODE) {
        '{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content "$dir/check.runtimeconfig.json"
        $output=& "$sdk/dotnet.exe" "$dir/check.dll" 2>&1
    }
} else {throw 'Caso desconocido'}
if ($LASTEXITCODE) {
    $message=(($output -join ' ') -replace [regex]::Escape($dir),'') -replace [regex]::Escape($root),''
    $result=@{checks=0;failures=@($message.Substring(0,[Math]::Min(200,$message.Length)))}
} else {
    $result=$output|ConvertFrom-Json -AsHashtable
}
$result.seconds=[Math]::Round($clock.Elapsed.TotalSeconds,4)
$result.sha=$pending.sha
$result|ConvertTo-Json -Compress|Set-Content "$dir/result.tmp" -Encoding utf8NoBOM
Rename-Item -LiteralPath "$dir/result.tmp" -NewName result.json
Get-Content "$dir/result.json"
