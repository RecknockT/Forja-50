# Cachés en RAM de Glimmer

31 de diciembre de 2026 · [Mapa](MAP.md) · [Mediciones por turno](glimmer-ram.csv) · [Referencia anterior](GLIMMER-REUTILIZACION.md)

## Resultados

| Medición | 96K anterior | 96K RAM | 128K anterior | 128K RAM |
|---|---:|---:|---:|---:|
| Respuestas exactas | 12/12 | 12/12 | 12/12 | 12/12 |
| Tiempo total (s) | 143,30 | 86,42 | 143,19 | 86,48 |
| Primera lectura A (s) | 32,94 | 33,21 | 33,09 | 33,18 |
| Continuar A (s) | 1,20 | 1,17 | 1,19 | 1,17 |
| Primera lectura B (s) | 7,49 | 7,52 | 7,49 | 7,51 |
| Volver a A (s) | 32,84 | 1,18 | 32,83 | 1,17 |
| Modificar A (s) | 33,57 | 16,77 | 33,52 | 16,79 |
| Volver a B (s) | 7,24 | 1,99 | 7,22 | 1,99 |
| Imágenes repetidas recuperadas | 0/11 | 11/11 | 0/11 | 11/11 |
| Procesamiento visual repetido (ms) | 3331,3 | 29,6 | 3318,9 | 32,1 |
| Mayor RSS tras un turno (MiB) | 3675 | 6130 | 3678 | 6130 |
| VRAM libre mínima (MiB) | 1030,26 | 1030,26 | 1030,26 | 1030,26 |

Las 24 salidas del candidato coincidieron carácter por carácter con la referencia. El ahorro total fue de 39,7 % y 39,6 %. La carga inicial de A requirió de 0,09 a 0,27 s adicionales. Es una única pasada por combinación con reutilización deliberada. No permite prometer el mismo ahorro en otros proyectos ni igualdad de tiempo en cada turno. El tiempo visual de la tabla excluye generación. Las tres respuestas repetidas con imágenes en 96K pasaron de 13,96 a 10,60 s contando la generación.

Al volver a A se recuperaron 82 176 tokens. Tras la edición, el punto válido más largo fue 49 152 y se leyó correctamente el nuevo 8462. La prueba acumuló ocho entradas de texto (2,24 GiB) y once visuales (340,4 MiB). El RSS corresponde a memoria residente muestreada al terminar cada consulta. La memoria privada comprometida observada llegó a 19,72 GiB con el candidato y a 17,32 GiB antes. No deben sumarse ambas métricas. La VRAM global se muestreó con NVML y dejó apenas 6,26 MiB extra sobre 1 GiB. El margen puede cambiar con otras aplicaciones.

El motor de desarrollo local pasó de la referencia `d70ce701` al candidato `a636341b`. El CSV registra ambas huellas completas. Los registros locales quedaron en `artifacts/ram-base37` y `artifacts/ram-lru37`. El binario de referencia se guardó fuera del selector como `artifacts/muse-prepare/control-d70c.bak`.

## Funcionamiento

El [parche nativo](../build/muse-ram.patch) usa una [política de memoria](../build/muse-ram.hpp) compartida por el texto y las imágenes. Los límites son máximos y la memoria se asigna a demanda. Se conservan los pesos, la precisión de la caché KV, el nivel alto de razonamiento y las 15 propuestas. La sesión se vacía al cerrar el motor.

- **Texto y conversaciones.** Hasta 3 GiB y 32 entradas compartidas. Para volver a una conversación se toma el prefijo válido más largo, comparando todos sus tokens. Las solicitudes con imágenes quedan fuera de esta caché. El cliente debe volver a enviar el historial. Nunca se sirven respuestas guardadas.
- **Puntos intermedios.** En bloques de entrada de 256 tokens, se guarda cada 16 384 si quedan al menos 8192 hasta el punto final. Los puntos intermedios guardan solo KV y requieren que quede suficiente entrada para reconstruir el borrador. En consultas de al menos 8192 tokens se intenta guardar también el estado del borrador en el último punto. Se exige que haya al menos un token pendiente para poder restaurarlo.
- **Imágenes.** Hasta 512 MiB y 64 entradas frente a 48 MiB y 12. Se cotejan los bytes íntegros antes de reutilizar los vectores. El texto de la pregunta se vuelve a procesar. Una captura reexportada con distinto contenido binario se codifica de nuevo.
- **Presión de memoria.** Al consultar o ampliar cada caché se considera la memoria física disponible y el margen de compromiso de Windows. Se intenta reservar 6 GiB físicos y 3 GiB de compromiso. Si faltan recursos se descartan primero las entradas menos recientes. No se impone un límite global al proceso ni se reserva esa capacidad de Windows por adelantado.

## Prueba reproducible

RTX 5080 de escritorio con 16 GB de VRAM y 32 GB de RAM, paquetes verificados en el mismo SSD, una sesión por combinación. Se ensaya la API del port en alto, temperatura cero y máximo de 6144 tokens de salida. 96K y 128K indican capacidad. La conversación A tiene 83 153 tokens y B tiene 18 230. Se usaron fuentes de la revisión 495f809 con un comentario de control incorporado a tres cuartos del texto y una segunda revisión abreviada. Los historiales de seguimiento están fijados para enviar mensajes idénticos.

El [ensayo](../scripts/medir_ram_glimmer.py) abre A, añade un turno, abre B, vuelve a A, cambia 7319 por 8462 en el comentario y vuelve a B. B también cambia la constante 512 por 617. Luego alterna tres lotes visuales, dos veces cada uno. Se usa la misma serie de [visión adaptativa](VISION-ADAPTATIVA.md) con cuatro regiones sin compactar para aislar la caché del navegador. El tiempo incluye la llamada completa a la API. Se excluyen el arranque y la espera previa al primer envío visual.

Usar los dos binarios en carpetas distintas dentro de artifacts y una carpeta nueva de salida para cada variante. Compilar con la [receta del port](MUSE-WINDOWS.md). Para verificar la selección y expulsión en memoria, compilar [muse_ram.cpp](../tests/muse_ram.cpp) en la consola de desarrollo MSVC y ejecutar sin definir NDEBUG. El [resumen](../scripts/resumir_ram_glimmer.py) compara los mensajes, los tipos de las respuestas JSON, las salidas completas, los registros y las muestras NVML.

```powershell
foreach ($k in 96,128) {
    & $python -B scripts/medir_ram_glimmer.py $base $k --binary $anterior --pack $carpeta --data $datos
    if ($LASTEXITCODE) { throw $k }
}
foreach ($k in 128,96) {
    & $python -B scripts/medir_ram_glimmer.py $nuevo $k --binary $candidato --pack $carpeta --data $datos
    if ($LASTEXITCODE) { throw $k }
}
& $python -B scripts/resumir_ram_glimmer.py $base $nuevo $csvNuevo
```
