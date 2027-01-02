#Requires -Version 7.4
param([Parameter(Mandatory)][string]$Informe)
$ErrorActionPreference = 'Stop'
$before = @(
    'internal static uint CpuLimit(int game) => game == 0 ? 0u : 180u;',
    'internal static int ThreadBudget(int processors, bool gaming) => Math.Clamp(processors / 2, 1, gaming ? 2 : 8);'
)
$after = @($before[0].Replace('180u','150u'), $before[1].Replace('? 2 : 8','? 1 : 8'))
$names = 'GromiGame.cs','VoiceTurn.cs'
$reference = foreach ($i in 0,1) {
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot "../src/MiIALocal.Core/$($names[$i])"))
    if ($text.Split($before[$i], [StringSplitOptions]::None).Count -ne 2) { throw "Revisar $($names[$i])." }
    $text
}
# Solo se compilan las dos constantes de referencia, nunca la respuesta del modelo.
$spec = Add-Type -PassThru -TypeDefinition @"
using System;
public static class LimitesDePrueba {
    $($after[0])
    $($after[1])
    public static bool Validar() => CpuLimit(0) == 0 && CpuLimit(1) == 150 &&
        ThreadBudget(16,true) == 1 && ThreadBudget(16,false) == 8 && ThreadBudget(1,false) == 1;
}
"@
if (!$spec::Validar()) { throw 'Límites de referencia incorrectos.' }
foreach ($round in 0..4) {
    $file = Join-Path $Informe "lineas-$round.txt"
    $answer = [IO.File]::ReadAllText($file)
    if ($answer -cne ($after -join '|')) { throw "Respuesta distinta en la ronda $round." }
    $copy = New-Item -ItemType Directory -Path (Join-Path $Informe "copia-$round-$([guid]::NewGuid().ToString('N'))")
    foreach ($i in 0,1) {
        $path = Join-Path $copy.FullName $names[$i]
        [IO.File]::WriteAllText($path, $reference[$i].Replace($before[$i], $answer.Split('|')[$i]))
        if ([IO.File]::ReadAllText($path) -cne $reference[$i].Replace($before[$i], $after[$i])) {
            throw "Archivo incorrecto en la ronda $round."
        }
    }
}
