# Glimmer con cachés en RAM frente a Qwen4

31 de diciembre de 2026 · [Mapa](MAP.md) · RTX 5080 de escritorio, 16 GB de VRAM y 32 GB de RAM.

**Para trabajo autónomo con varias condiciones elegiría Glimmer en alto.** Resolvió al primer intento los cinco pedidos de proyecto en los dos contextos. Para cambios breves supervisados, Qwen4 fue más rápido. Se mantiene el principal actual. La compilación de desarrollo usa el port optimizado con [checkpoints, conversaciones y visión en RAM](GLIMMER-RAM.md) y [regiones compactas del chat](GLIMMER-REUTILIZACION.md).

Solo se ejecutó Glimmer, motor `a636341b`. Las referencias de Qwen4 en Basalt 0.10 proceden de [las pruebas SSD](SSD-5080.md) y [visión adaptativa](VISION-ADAPTATIVA.md). Mismo SSD y GPU, en corridas separadas. Una pasada por configuración. Alto nativo en Glimmer y alto con 4096 tokens de razonamiento en Qwen4. No se alteraron pesos. 96K y 128K indican capacidad. El mismo código de `495f809` ocupa unos 83 800 tokens en Glimmer y 91 600 en Qwen4.

## Tiempo hasta resolver

[Intentos individuales](ram-correcciones-5080.csv). Segundos de motor, herramientas, compilación y pruebas, incluidos los fallos y hasta tres intentos por pedido. Se excluyen arranque y revisión manual. Un asterisco indica tiempo gastado sin resolver todos los requisitos.

| Pedido | Qwen4 96K | Glimmer 96K | Qwen4 128K | Glimmer 128K |
|---|---:|---:|---:|---:|
| Historial | 3,95 | 7,75 | 3,92 | 7,75 |
| Velocidad | 4,12 | 11,62 | 3,77 | 11,60 |
| Formatos | 8,13 | 10,97 | 6,87 | 10,03 |
| Marcador | 15,78 | 46,48 | 17,72* | 46,48 |
| Análisis largo y función | 47,65* | 54,57 | 55,54* | 54,55 |
| Total gastado | 79,64 | 131,39 | 87,82 | 130,41 |
| Al primer intento | 3/5 | 5/5 | 3/5 | 5/5 |
| Al terminar | 4/5 | 5/5 | 3/5 | 5/5 |

En las tres tareas breves resueltas por ambos, Qwen4 necesitó 16,21 y 14,56 s frente a 30,34 y 29,37 s. En el pedido largo Qwen4 pasó las pruebas de la función y falló el análisis. Las tareas provienen de un solo proyecto y dos comparten función. Las capacidades repiten los mismos pedidos.

## Sin reintentos

[Texto](ram-texto-5080.csv) y [herramientas](ram-herramientas-5080.csv). Se validaron las consultas por huella, el formato y las funciones generadas. Se compararon las filas históricas con los CSV originales. La puntuación larga cuenta campos y penaliza respuestas que incumplen el formato.

| Medición | Qwen4 96K | Glimmer 96K | Qwen4 128K | Glimmer 128K |
|---|---:|---:|---:|---:|
| Programación | 4/6 | 5/6 | 4/6 | 5/6 |
| Razonamiento | 7/10 | 10/10 | 5/10 | 10/10 |
| Campos largos | 17/34 | 34/34 | 12/34 | 34/34 |
| Herramientas | 3/4 | 4/4 | 3/4 | 4/4 |
| Mediana tokens/s cortas | 530 | 267 | 521 | 267 |
| 16 cortas (s) | 60,26 | 147,01 | 51,37 | 147,23 |
| 6 largas (s) | 76,92 | 182,39 | 79,70 | 183,31 |
| 4 con herramientas (s) | 8,98 | 34,48 | 10,23 | 34,53 |
| Total 26 (s) | 146,17 | 363,88 | 141,31 | 365,07 |
| Pico RSS del motor (MiB) | 20 092 | 4617 | 19 895 | 4617 |
| VRAM libre mínima en tareas (MiB) | 1142 | 1124 | 1142 | 1029 |

Glimmer agotó los 6144 tokens de salida en bytecode. Qwen4 falló la respuesta final de perfiles. Ambos aprobaron las 25 verificaciones de las ediciones con herramientas. Al repetir la lectura larga, el primer token de Glimmer pasó de unos 33 s a 0,58–0,59 s. El total de 26 bajó desde 370 s aproximadamente en la [versión anterior](SSD-5080.md). La mejora grande de la caché aparece al alternar conversaciones, una serie aparte sin referencia equivalente de Qwen4. El RSS es memoria residente muestreada y no describe toda la memoria comprometida.

## Visión

[Serie común](ram-vision-5080.csv) con las mismas consignas e imágenes. Se mide la respuesta completa tras preparar visión. En 96K y 128K Glimmer leyó RTX 5080 y obtuvo 12/13 respuestas exactas, 91/93 campos, en 46,42 y 46,36 s. Qwen4 logró 13/13 y 12/13, 93/93 y 89/93 campos, en 25,92 y 26,42 s. Su error a 128K fue de tipo JSON. La VRAM libre mínima fue 1139 MiB en Glimmer y 1147 y 1109 MiB en Qwen4.

Glimmer confundió B con 8 y Z con 2 en una imagen 4K completa. Al añadir regiones leyó los cuatro códigos. En la [serie adicional](ram-regiones-5080.csv) completó las tres capturas con regiones compactas en 6,63 s por contexto frente a cero de tres sin regiones. Se alternó el orden de las variantes ampliadas, con la imagen completa ya en caché. La serie reproduce la preparación de recortes y se complementa con pruebas del selector del chat. No corresponde sumar estos aciertos al resultado común.

## Chat y arranque en frío

[Sesiones de la aplicación](ram-frio-5080.csv). Cada sesión usó una copia temporal nueva sin búfer. Se excluye la copia y se incluye la verificación de integridad. Se registraron 17,36–32,27 GB leídos del volumen para Glimmer, con el mismo criterio que en la serie SSD. El contador incluye otras lecturas de Windows. No se reinició la PC.

| Contexto | Qwen4 inicio (s) | Glimmer inicio (s) | Qwen4 campos | Glimmer campos | VRAM mínima Qwen4 / Glimmer (MiB) |
|---|---:|---:|---:|---:|---:|
| 96K | 33,65 / 32,48 | 14,77 / 15,68 | 50/50 | 50/50 | 1094 / 1083 |
| 128K | 32,92 / 34,29 | 15,71 / 15,71 | 50/50 | 50/50 | 1092 / 1097 |

La segunda sesión dejó dos segundos entre adjuntar y enviar. El chat usa otras capturas que el ensayo 4K. Los mínimos observados superaron 1024 MiB en las series con muestreo, con solo 5 MiB adicionales en texto a 128K. El ensayo de correcciones no registra VRAM continua. El margen depende también del escritorio y de otras aplicaciones.

## Reproducción

Seguir las [instrucciones SSD](SSD-5080.md) con el ejecutable optimizado de desarrollo, conservando las referencias de Qwen4 y ejecutando solo Glimmer. En cada contexto, usar `comparar_alto.py glimmer` y `tiempo_correcto.py --model glimmer` con `--optimized`. Revisar el código antes de ejecutar las pruebas de los candidatos. Usar los resúmenes de texto, herramientas y correcciones de la serie SSD. Para frío ejecutar las cuatro combinaciones de Glimmer y aplicar `measure` de [resumir_frio.py](../scripts/resumir_frio.py) antes de retirar las carpetas temporales. Unir las cuatro filas de Basalt de la serie SSD.

Para visión usar [vision_adaptativa.py](../scripts/vision_adaptativa.py) en modo auto con salida `vision-ssd` y [medir_regiones.py](../scripts/medir_regiones.py) con salida `regiones-ssd`. El [resumen pareado](../scripts/resumir_vision_pareada.py) recibe la carpeta de referencia visual, la raíz de las dos salidas y dos rutas CSV nuevas. Se archivaron los resultados locales en `artifacts/comparacion-ram37`, sin pesos. Validación adicional con 170 comprobaciones de la aplicación y cinco del selector de adjuntos.
