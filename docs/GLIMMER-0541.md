# Glimmer en Forja 50 0.5.41-dev

[Mapa](MAP.md) · [Integración](GLIMMER-PUBLICO.md) · [Detalle por intento y huellas](ediciones-glimmer-0541.csv)

Se adopta glimmer-sm120a-4. En una RTX 5080 de escritorio con Windows, 16 GB de VRAM y 32 GB de RAM, las cuatro ediciones pasaron al primer intento en 96K y 128K. Frente al paquete de 0.5.40-dev el tiempo conjunto de motor bajó un 32 % en esta muestra. La mayor parte de la diferencia proviene de una sola tarea. Los contextos indican capacidad, no longitud efectiva de cada pedido. Se mantuvieron el SSD, los pesos, el razonamiento alto y la ejecución de un motor por vez.

## Ediciones con herramientas

| Motor | Contexto | Historial (s) | Velocidad (s) | Formatos (s) | Marcador (s) | Motor (s) | Pruebas (s) | Hasta aprobar (s) |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| Público 0.5.40 | 96K | 7,42 | 11,71 | 9,87 | 61,85 | 90,86 | 2,14 | 93,00 |
| Control de desarrollo | 96K | 7,18 | 12,86 | 8,42 | 32,81 | 61,28 | 2,01 | 63,29 |
| Paquete 0.5.41 | 96K | 6,99 | 10,78 | 6,14 | 37,50 | 61,42 | 6,21 | 67,63 |
| Público 0.5.40 | 128K | 7,44 | 11,70 | 9,86 | 61,87 | 90,87 | 2,17 | 93,04 |
| Control de desarrollo | 128K | 7,21 | 12,90 | 8,42 | 32,75 | 61,28 | 2,49 | 63,77 |
| Paquete 0.5.41 | 128K | 7,03 | 10,82 | 6,16 | 37,46 | 61,47 | 2,27 | 63,74 |

Cada fila pasó 85/85 comprobaciones. Historial normaliza claves SHA (6), velocidad calcula la tasa de generación (19), formatos limita dimensiones de animación (28) y marcador aplica límites inclusivos (32). Las dos primeras son JavaScript y las demás C#. Se usaron copias de la revisión `495f8090f5c9354f0172da0794ac3a0b8d1fd25d`, hasta tres intentos por tarea y revisión antes de ejecutar código. Se suman turnos de lectura, edición y respuesta, compilación y pruebas. Se excluyen arranque y espera de revisión humana. La primera compilación de formatos del paquete a 96K tardó unos cinco segundos.

El control «actual» del CSV ya tenía los ajustes de caché y bloques, con atención global FP32. Frente a ese control, el paquete empata prácticamente en tiempo de motor y tarda más en marcador (5830 → 6602 tokens de salida en 128K). Una pasada por combinación, en orden paquete, control y público, no permite separar variación de generación y efectos de compilación. No se atribuye el 32 % a la atención mixta por sí sola.

## Código largo y chat

En la [serie de 83 517 tokens](atencion-mixta-5080.csv), el motor mixto de desarrollo frente al control FP32 redujo el tiempo de edición, repetición, consulta y cambio de constante de 123,79 a 114,06 s en 96K y de 123,73 a 114,26 s en 128K. El primer token pasó de 31,52 a 28,71 s y de 31,49 a 28,86 s. Hubo 16/16 respuestas correctas y ocho ediciones con 19/19 pruebas. La reducción de salida también influyó. El RSS máximo del árbol mixto fue 4403 MiB y el mínimo de VRAM libre muestreado fue 1135 MiB. El muestreo cada medio segundo puede omitir picos.

Los [18 controles de texto, herramientas e imágenes](atencion-mixta-controles.csv) pasaron. Se excluyen sus tiempos porque había una compilación concurrente. En el [chat mixto](atencion-mixta-chat.csv) frente a la [sesión anterior](glimmer-auditoria-chat.csv), las seis lecturas y los 60 campos visuales fueron correctos sin reintento ni paso a CPU. El total pasó de 79,26 a 75,93 s y de 79,46 a 75,04 s. Mejoró la lectura. La primera imagen a 96K empeoró de 4,91 a 5,90 s. Queda repetir en orden inverso.

En el chat quedaron 1027 y 1014 MiB libres por muestreo. CUDA registró 949,1 y 950,2 MiB al asignar KV y 1051,5 MiB durante visión. El margen de 1 GiB es orientativo. Estas pruebas no garantizan precisión idéntica fuera de la muestra ni validan físicamente otras placas. Quedan pendientes 192K y 256K.

## Cambios y reproducción

- [Atención mixta](../build/muse-mixed-attn.patch) adaptada de [Basalt 5116](https://github.com/jesdga95/basalt/pull/5116) con [licencia MIT](../licenses/glimmer/Basalt-MIT.txt). Conserva FP32 en ventana y acumula parciales FP16 en FP32 en capas globales. Puede cambiar la salida numérica.
- [Procesamiento inicial y KV](../build/muse-prefill-kv.patch) usa bloques de 512 en HTTP con 96K y 128K manuales sin valor explícito. El tramo de 256 se aplica al restaurar el búfer circular guardado.
- [Memoria visual](../build/muse-vision-scratch.patch) amplía el espacio temporal compartido. Durante la asignación visual, con al menos 128 MiB de espacio temporal, el umbral baja de 1032 a 960 MiB. Se mantienen Basalt 0.10 y los requisitos de arranque.

El ZIP glimmer-sm120a-4 tiene SHA-256 `17cd976545af6b47804fcc9963577e8ab848a9d110964dddd3824a87ff9a9945`. El ejecutable distribuido tras retirar rutas de diagnóstico tiene SHA-256 `8aee9a2f0a4c9a7a2b06aec097673e873cad1347df5419d35b03dd672936998e`. La tabla de ediciones usa ese ejecutable. Para volver al paquete anterior se debe restaurar el conjunto de versión, URL y huellas de 0.5.40-dev.

Usar PowerShell 7, Python con psutil, Node y SDK .NET 10. Definir $datos y $ssd con los datos locales y el directorio del modelo verificado en SSD. Preparar tres directorios con muse.exe según las huellas del CSV. Conservar el control FP32 aparte antes de compilar el nuevo motor predeterminado con scripts/Compilar-Muse.ps1. Usar un directorio nuevo para cada serie.

```powershell
python -B scripts/ediciones_glimmer.py artifacts/nueva --data $datos --ssd $ssd --actual artifacts/muse-control-0541 --paquete artifacts/muse-final-5116 --publico artifacts/release-0540/artifacts/muse-optimized
# En otra terminal, solo tras revisar review.diff y el archivo completo de cada intento
./scripts/Probar-Intento.ps1 -Work $carpetaDelIntento -Sha $huellaRevisada
# Al finalizar las seis sesiones
python -B scripts/ediciones_glimmer.py artifacts/nueva --report artifacts/nueva.csv
```

El informe comprueba perfiles, huellas, pruebas y tiempos acumulados. La validación local de la aplicación dio 153 pruebas aprobadas. La comprobación de integración requiere la publicación autónoma pública. El primer intento con la compilación de desarrollo falló por el selector de perfiles. Con la pública pasaron las simulaciones de 5080, 5070 Ti, 4080 y 3090.
