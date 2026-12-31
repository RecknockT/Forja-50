# Glimmer 1.5 en la RTX 5080 con visión CUDA y contexto largo

Este ensayo corresponde a la versión que releía el historial completo. La [revisión posterior de la caché KV](MUSE-KV.md) conserva un prefijo de texto en RAM entre solicitudes.

**El servidor procesó 91.175 tokens de entrada y devolvió el identificador correcto en 42,125 s.** El pedido corto inmediatamente posterior tardó 0,203 s, igual que el primero. Prueba local del 30 de diciembre de 2026 en Windows con RTX 5080 de escritorio, 16 GB de VRAM y 32 GB de RAM. La RTX 5070 Ti queda pendiente.

## Memoria durante la conversación

En esta prueba histórica el servidor reservaba la caché KV de atención en bloques de 8.192 filas según el total de entrada, salida permitida y margen de verificación especulativa. El límite es 98.304. Cada pedido vuelve a procesar su historial completo y libera la caché al salir. Los pesos siguen cargados. El [parche de Windows](../build/muse-windows.patch) actual usa la [gestión dinámica de caché](MUSE-MEMORIA.md#caché-kv-en-ram-con-razonamiento-alto).

| Pedido | Entrada real | Tope de salida | KV asignada | VRAM libre antes | Libre al asignar KV | Libre después | Tiempo |
|---|---:|---:|---:|---:|---:|---:|---:|
| Corto inicial | 161 | 64 | 117,0 | 929 | 663,3 | 929 | 0,203 s |
| Reserva grande | 161 | 90.000 | 438,8 | 929 | 336,2 | 1.057 | 0,219 s |
| Entrada larga | 91.175 | 256 | 438,8 | 1.057 | 403,0 | 1.112 | 42,125 s |
| Corto final | 161 | 64 | 117,0 | 1.112 | 700,3 | 1.112 | 0,203 s |

Toda la memoria está expresada en MiB. El motor registró la memoria libre con CUDA al asignar la KV. El cliente usó NVIDIA SMI antes, después y aproximadamente cada segundo. Su mínimo en el pedido largo fue 428 MiB. Son instantes y fuentes diferentes. Los mínimos son observados, pueden omitir picos y corresponden a la placa completa. La diferencia entre dos lecturas de memoria libre no mide el tamaño exacto de la caché.

El pedido corto ahorró **321,8 MiB de KV** durante la generación frente a reservar siempre 96K. En el largo se usó la reserva completa. Al finalizar, el servidor libera los 438,8 MiB de esa asignación. Con el modelo descargado de la GPU se observaron 15.048 MiB libres.

Las cuatro respuestas fueron correctas. La prueba larga pidió recuperar 735291 del comienzo tras 91.000 repeticiones de un elemento de relleno. Los tres controles cortos debían devolver 42. Se usaron temperatura cero y razonamiento desactivado para aislar la recuperación y la memoria. Este resultado valida el tamaño de entrada y una recuperación sencilla. La comprensión de un repositorio de esa longitud y la generación de 90.000 tokens siguen sin evaluarse.

## Imágenes y agente

El servidor procesa las imágenes nuevas con CUDA y cuBLAS, mantiene los pesos visuales comprimidos en RAM y libera la zona de trabajo de GPU antes de generar texto. El perfil probado usa 384 celdas como máximo por imagen. La reserva visual máxima informada fue 420 MiB y los pesos visuales ocuparon 1.659,2 MiB de RAM fijada. Se puede forzar la ruta CPU con `FORJA_MUSE_CPU_VISION=1`.

En la compilación final, las tres capturas sumaron 935 celdas. El procesamiento inicial tardó 1,496 s incluyendo 0,552 s de preparación de pesos, frente a 26,464 s en la [prueba anterior con CPU](MUSE-SESIONES.md). Las dos repeticiones tardaron 2,4 ms de procesamiento visual cada una. Las respuestas completas en xhigh tardaron 8,844, 7,219 y 7,250 s. Las tres incluyeron los 16 campos correctos. El tiempo de procesamiento varía con la caché del disco y el estado del equipo.

En la primera compilación CUDA, antes de liberar la KV al terminar cada pedido, se verificaron además las cuatro ediciones con el agente en copias de Forja. Pasaron 85 controles. El agente acertó las tres capturas y la consulta de Basalt. Esta ronda final se concentró en memoria y visión. No se cambió el modelo principal.

## Reproducción

Usar los [prerrequisitos del ensayo del agente](MUSE-SESIONES.md), los pesos locales verificados y la compilación actualizada. Definir `$datos` con la carpeta local de Forja y elegir una carpeta de resultados nueva. El comparador espera al menos 14.600 MiB de VRAM libres antes de cargar Glimmer y cancela si quedan menos de 512 MiB al arrancar. Son controles del ensayo. Otras aplicaciones pueden ocupar memoria durante la ejecución.

```powershell
$python = Join-Path $datos 'runtime/basalt-0.10.0/basalt-v0.10.0-windows-x64/python.exe'
& $python -B scripts/muse_sesiones.py glimmer --data $datos --work artifacts/muse-otra-ronda --long-context --vision-only
```

La opción `--vision-only` omite el agente y conserva las pruebas de contexto solicitadas explícitamente. Para repetir también las ediciones, quitar esa opción y seguir el procedimiento de revisión y verificación de las copias. Se excluyó un intento anterior interrumpido por uso concurrente de la placa.

SHA-256 del ejecutable medido `57921D63F63B2128CBCFD930BE3FEAE7944DFD4F0ECD67ADAAFB008094051D6A`.
