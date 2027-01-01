# Optimización de Forja 50

[Glimmer 0.5.41-dev](GLIMMER-0541.md) incorpora atención mixta, bloques de 512 en 96K y 128K manuales y ajustes de caché y memoria visual. Se mantienen los pesos y Basalt 0.10.

Para comparar tiempos usá la [serie con los dos modelos en el mismo SSD](SSD-5080.md). Las series anteriores se conservan como historial.

[Mapa del repositorio](MAP.md) · Actualizado el 31 de diciembre de 2026

**Glimmer 0.5.40-dev** · [Comparación contra Muse base y diagnóstico de los seis reintentos](GLIMMER-BASE.md). Se conserva la reutilización de memoria temporal con la dirección de las activaciones del generador especulativo corregida. La publicación 0.5.39-dev sigue usando el motor anterior.

El selector de Glimmer en desarrollo incorpora [preparación visual al adjuntar](GLIMMER-PREPARACION.md). La comparación se hizo con la automatización detenida.

Después de la pausa se realizó una [comparación puntual en alto a 96K y 128K](ALTO-5080.md). La tarea continua sigue detenida.

## Estado al 31 de diciembre

**Trabajo en pausa.** Se eliminó la automatización y terminó el último ensayo. Ver la [revisión consolidada y los límites de las comparaciones](REVISION-2026-12-31.md).

**Se mantiene Qwen4 con Basalt 0.10 como principal.** Las mediciones físicas corresponden a una RTX 5080. Los ensayos de desarrollo conservan los pesos y usan perfiles temporales.

| Área | Resultado | Evidencia y próximo paso |
|---|---|---|
| Qwen4 con 91.000 tokens | La 0.12 de 6 GiB fue más rápida que la 0.10 en una tanda por contexto, pero incumplió el formato de las cuatro ediciones. | [96K](basalt-012-5080/serie-6g-96.csv) · [128K](basalt-012-5080/serie-6g-128.csv) · [Análisis de código y caché](basalt-012-5080/SEGUIMIENTO.md) |
| Dos lotes de imágenes | La 0.12 con 7 GiB rechazó un lote en cada contexto. Con 6 GiB acertó 25/25 campos en ambos y tardó más que la 0.10. | [96K](chat-basalt-codigo-96.csv) · [128K](chat-basalt-codigo-128.csv) · [Presión de memoria y ensayo de 6,25 GiB en 96K](BASALT-VISION.md) |
| Glimmer alto | Con los ejemplos directos completó las lecturas sin errores, acertó 25/25 campos en cada contexto y dejó 1.049 y 1.037 MiB de VRAM libres. Falta repetir y evaluar la variación al arrancar. | [96K](chat-glimmer-directos-96.csv) · [128K](chat-glimmer-directos-128.csv) · [Herramientas y memoria](MUSE-WINDOWS.md#comprobación-del-servidor-de-desarrollo) |

El [mapa](MAP.md#resultados) reúne los CSV, informes y scripts. Los registros de sesión, las respuestas completas y los ejecutables experimentales permanecen en `artifacts` local. Los tiempos de consulta excluyen el arranque salvo indicación expresa.

## Orden de trabajo

1. **96K y 128K primero.** Optimizar el tiempo hasta una respuesta correcta y mantener al menos 1.024 MiB libres en la GPU durante la carga, la lectura y la generación. Comprobar la edición con código real, la repetición con caché y los cambios de prefijo. Validar también herramientas, imágenes y sesiones con varias llamadas.
2. Alternar Glimmer en alto con Qwen4 estándar. En Qwen4 comparar Basalt 0.10 actual con 0.12 ajustada. Repetir las mediciones en orden inverso antes de recomendar un cambio. Conservar los pesos, el perfil instalado y el motor principal.
3. **192K y 256K quedan pendientes para el final.** No iniciar nuevas pruebas ni optimizaciones de estos tamaños hasta completar y validar ambos contextos prioritarios. Esta decisión conserva las opciones del selector y los resultados históricos.

## Decisiones vigentes

| Área | Evidencia | Qué falta |
|---|---|---|
| Qwen4 sigue como principal con Basalt 0.10 | En 128K con 91.000 tokens, seis consultas tardaron en promedio 57,52 s por tanda con 0.10 y 57,73 s con 0.12. Ambas pasaron 76/76 pruebas de código. La 0.12 usó más RAM. | Resolver los rechazos al guardar conversaciones y verificar el formato de las respuestas antes de cambiar de motor. |
| Glimmer en alto, caché de código | En la [sesión intercalada](muse-intercalada.csv) conservó el prefijo largo tras otra consulta y pasó 76/76 pruebas entre 96K y 128K. | Confirmar el rendimiento con otras ediciones y documentos. |
| Glimmer en alto, ubicación de la pregunta | En la [extracción de tres valores](muse-orden-lectura.csv), preguntar primero redujo la media de 31,82 a 2,41 s con ocho respuestas exactas en total. En [edición extensa](muse-orden-edicion.csv) aumentó el tiempo conjunto un 14,7 % en 96K y un 8,1 % en 128K. | Conservar la consigna al final en edición. Probar otras tareas antes de automatizar el orden. |
| Margen de GPU de Glimmer en alto | Tras liberar cuBLAS entre lotes de imágenes, las sesiones de código largo de [96K](muse-vision-handle-96.csv) y [128K](muse-vision-handle-128.csv) dejaron al menos 1.045,4 MiB libres entre las muestras de CUDA y las externas. La caída en reposo después de imágenes pasó de 66 a 2 MiB en ambas. | La reapertura con el icono funcionó en ambos contextos. En esa prueba quedaron 1.037 MiB libres como mínimo. Las entradas de 1080p y 4K pasaron con 364 celdas por imagen. Probar texto más denso y comprobar la variación del margen de 13 MiB con la carga del escritorio. |
| Basalt con 7 GiB para expertos | En dos tandas de [96K](basalt-vision-7g-inversa-96.csv) y [128K](basalt-vision-7g-inversa-128.csv), los tres perfiles recuperaron 7.193 de 7.201 tokens sin rechazos. La 0.12 diferida recortó el tiempo de las cuatro consultas frente a 0.10 un 11,1 % y un 6,8 % respectivamente. El control 0.12 resolvió las consultas más rápido con el motor cargado. | Contrastar el perfil de 7 GiB y 512 MiB de caché con el instalado en 91.000 tokens. Validar más imágenes. La variante diferida acertó 11/12 y 12/12 capturas respectivamente frente a 12/12 y 10/12 de 0.10. |

Los tiempos de las filas corresponden a tareas distintas. Para comparar modelos usar el mismo conjunto de entradas y contar también los fallos de formato. Las propuestas de los apartados históricos quedan sujetas a estas decisiones.

En las nuevas comparaciones de Basalt, `descartados_por_presion_mib` suma las conversaciones que el registro indica que se descartaron por falta de RAM. Excluye los reemplazos normales por capacidad y no mide memoria devuelta a Windows. En los controles de 768 MiB con mínimo de 1.024 tokens, la 0.12 descartó 267 MiB en cada contexto antes de rechazar el guardado de 331 MiB. La 0.10 no registró descartes por presión. El [resumen por episodio](../scripts/resumir_perfil_diario.py) y sus [pruebas](../tests/test_basalt_herramientas.py) distinguen el descarte del reintento y del rechazo.

**Caché de conversaciones de 512 MiB en Qwen4.** En [128K](basalt-ram512-128.csv), la 0.12 completó las cuatro consultas con herramientas en 4,469 s frente a 4,797 s de 0.10. Ambas reutilizaron 7.193 y 7.196 tokens y acertaron 3/4. Frente a 768 MiB, la 0.12 ahorró 205,1 MiB de RAM residente y pudo guardar la conversación de 343 MiB. La 0.10 ahorró 225 MiB con el mismo tiempo total. Con 512 MiB quedaron libres 1.164 y 1.146 MiB de GPU respectivamente. En [96K](basalt-ram512-96.csv), la 0.12 rechazó ese guardado y quedó detrás de 0.10 por 0,234 s. Las consultas usaron hasta unos 7.200 tokens por turno. El contexto configurado indica capacidad. Repetir 512 MiB en orden inverso antes de cambiar parámetros. Mantener el margen de compromiso de 2.560 MiB.

**Repetición en orden inverso.** Para consolidar dos tandas usar `python scripts/resumir_perfil_diario.py --inversa SALIDA.csv A1 B1 B2 A2` con cuatro directorios distintos de la misma capacidad. El verificador compara los archivos de configuración completos entre tandas, además de las huellas del proyecto y las capturas. El orden declarado debe seguir la cronología de ejecución. Para imágenes, A usa bloques de 512 filas y 8 MiB de trabajo, B añade reutilización de memoria temporal. Para las conversaciones de 512 MiB, en 96K comienza la 0.12 y en 128K la 0.10.

**[Basalt en orden inverso, 128K](basalt-inversa-128.csv).** La 0.12 ajustada completó las cuatro consultas en 4,469 y 4,453 s frente a 4,797 s en ambas tandas de 0.10. La mejora media fue del 7,0 %. En conjunto DFlash aceptó 1.579/2.216 propuestas en 0.12 y 1.550/2.328 en 0.10. La generación promedió 2.150 frente a 2.466 ms. También varió la salida (2.050 frente a 2.064 tokens entre las dos tandas). La prueba compara perfiles completos y no aísla el efecto de DFlash. Cada motor acertó 6/8 y conservó ambas reutilizaciones en cada tanda. La 0.12 alcanzó 14.881,7 MiB residentes frente a 14.821,1 en 0.10. No extrapolar a entradas de 91.000 tokens.

**[Basalt en orden inverso, 96K](basalt-inversa-96.csv).** La 0.12 ajustada tardó 5,000 y 4,547 s frente a 4,766 y 4,750 s en 0.10. El promedio de 4,774 frente a 4,758 s es prácticamente igual. Solo la primera tanda de 0.12 rechazó el guardado. En la segunda recuperó 7.196 tokens en la última consulta y la lectura acumulada bajó de 2.555 a 2.065 ms. DFlash aceptó 1.697/2.309 propuestas en 0.12 y 1.550/2.328 en 0.10, con 2.183 y 2.064 tokens de salida respectivamente. Ambas acertaron 6/8. El pico residente de 0.12 fue 162,3 MiB mayor que en 0.10 y quedaron 18 MiB más libres de GPU. Conservar 0.10. Probar el límite combinado de 512 MiB para conversaciones y 256 MiB para checkpoints sin reducir el margen de seguridad.

**[Combinación en 96K](basalt-combo512-96.csv).** Con 512 MiB de conversaciones y 256 MiB para checkpoints, 0.10 tardó 4,640 s y 0.12 tardó 4,906 s. Ambas conservaron los dos aciertos de caché y acertaron 3/4 consultas. El pico de RSS subió 342,6 y 367 MiB respectivamente frente a la primera tanda de 512 MiB. Con la misma reserva efectiva de 253 MiB de checkpoints, las plazas de expertos en GPU bajaron de 6.174 a 6.146 en 0.10 y de 6.282 a 6.225 en 0.12. En 0.12 también cambió la reserva de expertos en RAM de 7,15 a 6,66 GiB. La primera carga coincidió con una búsqueda local de archivos. Tratar la tanda como exploratoria y repetir en condiciones estables.

## Glimmer 1.5 en alto

Resultados de referencia de una RTX 5080 de escritorio con 32 GiB de RAM. Los tiempos son de edición de código, sin incluir el arranque. Cada contexto usa una entrada distinta cercana a su límite. Comparar cada variante con su propia referencia.

| Contexto | Entrada | Edición | Repetición | Prefijo reutilizado | Pico RAM residente | VRAM libre mínima | Estado |
|---|---:|---:|---:|---:|---:|---:|---|
| 96K | 81.510 | 56,70 s | 27,14 s | 78.336 | 1.969 MiB | 1.127 MiB | Prioritario, margen de 103 MiB |
| 128K | 114.219 | 74,86 s | 28,23 s | 110.848 | 2.203 MiB | 1.048 MiB | Prioritario, margen de 24 MiB |
| 192K | 179.781 | 121,48 s | Sin medir | Sin medir | 1.953 MiB | 884 MiB | Pendiente, faltan 140 MiB |
| 256K | 245.355 | 179,25 s | Sin medir | Sin medir | 2.186 MiB | 926 MiB | Pendiente, faltan 98 MiB |

Las seis respuestas de referencia acertaron 5/5 campos y superaron 19/19 comprobaciones de JavaScript cada una. Otras aplicaciones pueden consumir el margen disponible. Los mínimos son muestras de toda la placa. No se ha validado físicamente este resultado en la 5070 Ti ni en la 3090.

**[Imágenes entre ediciones](MUSE-MEMORIA.md#imágenes-entre-dos-ediciones-largas).** Con Glimmer en alto y el binario de `stage96/prefixpair`, usar `--intercalar-vision` para analizar las tres capturas dos veces entre una edición larga y su repetición. En 96K, las dos ediciones tardaron 57,066 y 27,451 s. Coincidieron con el control, acertaron los 10 campos y pasaron 38/38 pruebas de código. Se recuperaron 78.336 tokens. Ambos lotes visuales fueron correctos. Procesar las imágenes tardó 985,5 y 2,2 ms respectivamente, con 8,844 y 7,859 s hasta completar las respuestas. El mínimo externo de la serie fue de 1.046 MiB libres en GPU y el mínimo interno de visión fue de 1.045,4 MiB.

**[Resultado combinado en 128K](muse-vision-larga.csv).** Las dos ediciones tardaron 74,458 y 28,264 s y conservaron 110.848 tokens. Pasaron 38/38 comprobaciones JS y 10/10 campos. Los dos lotes de imágenes dieron respuestas correctas. CUDA indicó 1.045,4 MiB libres al codificar. Durante la generación de la segunda edición quedaron solo 996 MiB, 28 MiB por debajo del objetivo. El control sin imágenes dejó 1.110 MiB en esa fase. El pico de RSS alcanzó 4.296,6 MiB. Localizar las reservas que persisten tras procesar imágenes antes de aprobar esta combinación.

**Cuándo se activa la visión.** El servidor de Glimmer entra en el bloque visual si la solicitud contiene imágenes, incluidas las que vuelvan en el historial. Busca coincidencias por contenido y carga el codificador en el primer fallo de caché. Libera la región temporal tras el lote y conserva el codificador y hasta 12 entradas de caché con un límite de 48 MiB. En la sesión de 96K el registro indicó 1.659,2 MiB (1,62 GiB) de pesos visuales en RAM. Al comparar la última muestra de reposo antes y después de las imágenes, el RSS pasó de 1.615,1 a 3.710,5 MiB y la VRAM libre de 1.414 a 1.348 MiB. El aumento observado abarca todo el proceso. El pico de RSS al retomar el código fue de 4.063,1 MiB.

**Variación de VRAM global en la sesión mixta.** En ambas capacidades la mediana libre en reposo pasó de 1.414 a 1.348 MiB tras las imágenes. En 128K, la segunda generación comenzó con 1.044 MiB libres y bajó a 996 MiB. Al terminar el proceso seguían faltando 48 MiB respecto al inicio (15.151 frente a 15.199 MiB). La sesión de 96K volvió a 15.199 MiB. Con una sola muestra tras el cierre no se puede atribuir esa caída al motor. Se conserva el mínimo de 996 MiB para la primera corrida. El medidor toma ahora tres muestras posteriores en sesiones mixtas y el resumen registra la mediana de cada reposo, sin ajustar los mínimos.

**[Repetición mixta en 128K](muse-vision-larga-128-r2.csv).** Con 15.151 MiB libres antes y después del proceso, el reposo volvió a perder 66 MiB tras las imágenes (1.366 a 1.300). La generación pasó de 1.062 a 981 MiB libres entre ediciones. Faltaron 43 MiB para el objetivo. Las respuestas fueron idénticas al control de texto, con 38/38 pruebas JS, 10/10 campos y 110.848 tokens reutilizados. Las ediciones tardaron 74,480 y 28,292 s. Los dos lotes visuales pasaron en 8,765 y 7,829 s. Próximo ensayo en laboratorio, liberar recursos visuales tras codificar y comprobar el coste de una segunda imagen distinta. Reproducir con `scripts/resumir_kv_diario.py artifacts/muse-contextos docs/muse-vision-larga-128-r2.csv --repetir-vision --contexto-k 128`.

### Reproducir las optimizaciones de Glimmer en laboratorio

Usar una copia independiente de Muse `9be3a836d6a3df722c59a47a205c8e7ac4eaba13` con [el port para Windows](../build/muse-windows.patch) y el submódulo Basalt `5da01623425f8a602d93edf73fd7fd3ab6087c99`. Con ambos árboles disponibles, aplicar los archivos en este orden con `git apply` en la carpeta indicada. Los cambios de memoria no modifican los pesos.

1. En la raíz de Muse aplicar [los límites de KV y atención](../build/muse-kv144-stage96.patch). Incluye un archivo dentro del submódulo. Usar una copia de trabajo aislada con ambos árboles de fuentes y sin índices Git anidados.
2. En la misma raíz aplicar [los dos prefijos cortos](../build/muse-prefixpair.patch).
3. En `third_party/basalt` aplicar [la reutilización de memoria visual](../build/muse-vision-reuse.patch). Esta combinación corresponde al control `prefixpair`.
4. En esa dependencia aplicar [la liberación de cuBLAS](../build/muse-vision-handle.patch). Esta combinación corresponde a `visualhandle`.

Se aplicaron los cuatro parches a copias temporales de los cinco archivos afectados. Se verificó que el contenido de los cinco coincidiera con las fuentes de la compilación medida, normalizando los saltos de línea. La comprobación no reemplaza la compilación ni garantiza ejecutables idénticos. Usar un directorio de compilación nuevo con CUDA sm120a y recompilar todos los consumidores de `session.hpp`. Estos ensayos corresponden a la RTX 5080. El ejecutable distribuido se conserva intacto.

**Ensayo de liberación de cuBLAS.** Aplicar [el parche experimental](../build/muse-vision-handle.patch) sobre [la reutilización de buffers](../build/muse-vision-reuse.patch) en una copia de laboratorio. Crear el identificador de cuBLAS al procesar la primera imagen sin caché y destruirlo al liberar la región al final del lote. Conservar los pesos y los vectores visuales. [NVIDIA](https://docs.nvidia.com/cuda/cublas/index.html#cublasdestroy) advierte que destruirlo sincroniza el dispositivo. Comparar el reposo tras imágenes, el mínimo de generación y la latencia del primer lote con `--intercalar-vision` y el resumen `--liberar-cublas`. Una repetición que reutiliza los tres vectores no mide el coste de recrear el identificador.

**[Primer resultado en 128K](muse-vision-handle-128.csv).** En la RTX 5080, la caída de VRAM libre en reposo tras imágenes pasó de 66 a 2 MiB (1.395 a 1.393). El mínimo externo fue 1.049 MiB y CUDA registró 1.045,4 MiB durante la codificación. La segunda generación dejó 1.089 MiB frente a 996 y 981 MiB en las dos sesiones anteriores. La VRAM libre al iniciar cada sesión fue distinta. No atribuir toda la diferencia al cambio. Ambas ediciones de 114.219 tokens de entrada coincidieron con el control, pasaron 38/38 pruebas y 10/10 campos, y la segunda reutilizó 110.848 tokens. Pico residente de 4.297 MiB. Los dos lotes visuales fueron correctos. Las cuatro consultas sumaron 119,564 s frente a 119,366 s en la repetición anterior, sin contar el arranque. El primer lote tardó 955,3 ms en procesar imágenes y el segundo 2,7 ms con tres aciertos de caché. Falta medir la reapertura con imágenes diferentes. Reproducir con `scripts/resumir_kv_diario.py artifacts/muse-contextos docs/muse-vision-handle-128.csv --liberar-cublas --contexto-k 128`.

**[Confirmación en 96K](muse-vision-handle-96.csv).** La caída en reposo tras las imágenes volvió a reducirse de 66 a 2 MiB. El mínimo externo fue 1.135 MiB y CUDA midió 1.045,4 MiB libres durante la codificación. Las sesiones empezaron con distinta VRAM global. El pico residente fue 4.063 MiB. Ambas ediciones de 81.510 tokens coincidieron con el control y pasaron 38/38 comprobaciones JS y 10/10 campos. La segunda reutilizó 78.336 tokens. Los lotes visuales fueron correctos. Las cuatro consultas sumaron 101,233 s frente a 101,220 s con la versión anterior. Una sola tanda por variante. Reproducir con `scripts/resumir_kv_diario.py artifacts/muse-contextos docs/muse-vision-handle-96.csv --liberar-cublas --contexto-k 96`.

**Protocolo de reapertura.** En `scripts/basalt_herramientas.py`, usar `--perfil-diario glimmer --muse-lab $motor --contexto-k $k --con-vision --imagen-nueva --respuesta-completa --clase-explicita --spec-explicito --json-estricto --huellas-lectura` junto con `--data $datos --work $salida`. Tras tres consultas de código y dos lotes de las mismas capturas, se envía el icono de Forja. El resumen de perfil diario verifica la huella del icono y los aciertos de caché de cada lote (0, 3, 0). El último lote debe registrar su propia medición CUDA. Comparar ese procesamiento con la versión que conserva el identificador cuBLAS.

**[Reapertura en 96K](muse-reapertura-96.csv).** Tanto el control que conserva cuBLAS como la variante que lo libera acertaron las tres consultas de código, las seis capturas y el icono, con seis llamadas a herramientas sin errores por motor. El icono nuevo tardó 1,625 s en ambos y su procesamiento visual pasó de 67,4 a 67,6 ms. En la consulta con tres imágenes reutilizadas quedaron 1.161 y 1.225 MiB libres, respectivamente. El mínimo de la serie fue 1.037 MiB en ambos y el pico residente fue de unos 3.560 MiB. Las seis consultas sumaron 29,890 y 29,906 s. Es una tanda por variante y solo una imagen nueva tras la reutilización.

**[Reapertura en 128K](muse-reapertura-128.csv).** Se ejecutó primero la variante que libera cuBLAS. Ambas acertaron las tres consultas de código, las seis capturas y el icono, con seis llamadas sin errores por motor. El control tardó 30,016 s en total y la variante 29,984 s. El icono nuevo tardó 1,625 s en ambos, con 67,7 y 67,5 ms de procesamiento visual. El mínimo de la serie fue 1.037 MiB libres en ambos, con 64 MiB más disponibles en la variante al reutilizar imágenes. El pico residente fue de 3.559,2 y 3.560,2 MiB. Las diferencias de dos décimas de milisegundo en el icono cambiaron de signo entre capacidades. No se observó una penalización sostenida. Falta probar imágenes de otras dimensiones.

**Prueba de resoluciones.** [Preparar las entradas](../scripts/Preparar-CapturasCodigo.ps1) una vez y añadir `--capturas-codigo` al protocolo de reapertura. Se renderizan tres fragmentos de constantes públicas de Forja a 1.920 × 1.080, 1.080 × 1.920 y 3.840 × 2.160 píxeles. La prueba exige leer en orden los tres enteros de cada imagen y repetir el lote antes de consultar un icono nuevo. Se mantienen los límites de tokens visuales del servidor. La resolución de entrada no equivale a la resolución procesada por el codificador.

**[Resoluciones en 96K](muse-resoluciones-96.csv).** Ambas variantes acertaron las tres consultas de código, las seis lecturas de capturas y el icono, con seis llamadas a herramientas sin errores. Se calcularon 364 celdas por captura, incluso para la entrada 4K. El control tardó 18,468 s y la variante que libera cuBLAS 18,782 s. La primera codificación pasó de 976,4 a 1.174,2 ms, incluidos 377,7 y 550,9 ms de preparación. La variante se ejecutó primero. Ambas dejaron al menos 1.045,4 MiB libres según CUDA y 1.049 MiB según el muestreo externo. Los picos residentes fueron 3.566,2 y 3.578,9 MiB. El ensayo mide tres líneas con caracteres grandes por imagen y no permite inferir legibilidad de un editor denso a 4K.

**[Resoluciones en 128K](muse-resoluciones-128.csv).** Con el control primero, ambas variantes acertaron las tres consultas de código, las seis lecturas visuales y el icono. Las seis llamadas a herramientas por variante se completaron sin errores. Los tiempos totales fueron 18,516 y 18,547 s. La primera codificación de 1.092 celdas tardó 943,9 y 943,1 ms, incluidos 387,3 y 372,4 ms de preparación. El icono tardó 67,2 y 68,1 ms en procesarse. En ambos casos se midieron 3.566 MiB residentes de pico y 1.045,4 MiB libres de mínimo en CUDA. La variante conservó 64 MiB más de VRAM libre al reutilizar las capturas. La demora inicial observada en 96K no se reprodujo en 128K. Las dos capacidades tuvieron la misma cantidad de celdas por imagen, así que esta prueba no evalúa una ampliación del límite visual.

### Carga de visión en Basalt

El [prototipo de carga bajo demanda](BASALT-VISION.md) se compiló en una copia aislada de 0.12. En 128K se liberaron 866 MiB de RAM residente a los 300,1 s y una imagen nueva reactivó el codificador en 357,9 ms. Las tres representaciones visuales coincidieron con el control en 96K y 128K. La variante falló más respuestas de formato y reutilizó menos texto al retomar el código. Mantener el perfil instalado.

Con [salida estructurada en 96K](basalt-vision-esquema-96.csv) y [128K](basalt-vision-esquema-128.csv) ambos motores 0.12 acertaron las seis capturas y las dos consultas de código. Persistió la menor reutilización de texto tras las imágenes (467 frente a 937 tokens). Falta repetir con recursos comparables.

Con 512 MiB de caché de conversaciones, la 0.12 de control recuperó 7.193 de 7.201 tokens en [96K](basalt-vision-cache-96.csv) y [128K](basalt-vision-cache-128.csv). La carga diferida recuperó 467 en ambas. Faltaron 627 y 511 MiB de compromiso disponible para guardar la conversación. El [control de 7 GiB](BASALT-VISION.md#comparación-con-7-gib-de-expertos) incluye la 0.10. En 128K ambos motores 0.12 omitieron las letras de la placa en la primera lectura, con 5/6 capturas correctas.

En la [combinación de 512 MiB de conversaciones y 256 MiB de checkpoints en 128K](basalt-combo512-128.csv), 0.10 tardó 4,844 s y 0.12 tardó 4,891 s. La 0.12 rechazó un guardado por un déficit de 27 MiB y la última consulta reutilizó 937 tokens. Mantener la reserva anterior de 384 MiB en el laboratorio de 0.12.

En Qwen4 el [medidor](../scripts/comparar_muse.py) usa `vision=dynamic`. Los registros de 0.10 y 0.12 muestran 864 MiB fijados en RAM al arrancar incluso con consultas solo de texto. El código de 0.12 en `src/models/qwen4exp/load/vision.cpp` también ejecuta un calentamiento con una imagen gris sintética de 2.048 × 2.048 antes de liberar el área temporal de GPU. Desactivar la visión al arrancar impide aceptar imágenes en esa sesión según `serve/vision.cpp`. El ahorro neto depende también de la asignación de expertos. Mantener los pesos y el perfil sin cambios.

El [perfil de Forja](../src/MiIALocal.Core/BasaltProfile.cs) ya solicita el modo dinámico. Los manuales de [0.10](https://github.com/jesdga95/basalt/blob/v0.10.0/docs/running.md#vision---vision) y [0.12](https://github.com/jesdga95/basalt/blob/v0.12.0/docs/running.md#vision---vision) describen el préstamo temporal de la caché de expertos. Ninguno ofrece diferir la preparación del codificador en RAM hasta la primera imagen.

**Viabilidad.** En 0.10 también se verificaron la preparación del codificador y el calentamiento con la imagen gris en `src/models/qwen4exp/load/vision.cpp`. En 0.12 el cálculo de capacidad de imágenes en `Engine::size_vision` consulta `arena_bytes` al arrancar. Para diferir la carga manteniendo la sesión habría que separar el cálculo de tamaños de la reserva de RAM, conservar el acceso al proyector y preparar el codificador antes del primer uso. El calentamiento actual reserva memoria temporal antes de llenar la caché de expertos. Al diferirlo habría que usar el préstamo de `vis_attach` y restaurarlo incluso si falla. Comprobar el margen de compromiso al llegar la imagen, sin bajar la reserva de seguridad. Reiniciar el modelo al recibir imágenes invalidaría la caché en memoria.

**Control de texto.** El [medidor de laboratorio](../scripts/basalt_herramientas.py) admite `--sin-codificador` únicamente para las cuatro lecturas de Qwen4. Usar el mismo protocolo de 512 MiB con mínimo de 1.024 tokens, en 96K y 128K. Comparar `vision_basalt=off` frente a `dynamic`, verificar en el registro si se preparó el codificador y cuánto creció la caché de expertos. Esta medición estima el efecto de desactivarlo en texto. El tiempo de la primera imagen y la continuidad de la caché requieren un prototipo con carga diferida.

### Ensayo de atención temporal

El port de referencia conserva la KV de hasta 13 capas globales en RAM fijada y mantiene en GPU los bloques activos. La variante aislada limita el búfer temporal de atención FP16 de 512 a **96 MiB**. Este límite se expresa en memoria y es independiente del contexto de 96K tokens. Al superar el límite, el núcleo convierte los datos durante el cálculo. Puede reducir el pico de memoria y aumentar el tiempo de lectura.

Se compiló una copia de `attn_prompt.cu` de Muse Glimmer con `kMaxStageBytes = 96ull << 20`. El cambio se aplica al objetivo `museglimmer_kernels` en una compilación Release para SM 120a, separada del motor normal. No se modificaron los pesos. El ejecutable experimental tiene SHA-256 `efb52a4d98c823b771800a4fa013449df96a1c6dec5562a52f8c577d66b0fa70`. El de referencia es `0ec892de040b26363a51846a73c48e4f7512a2e72b09d351ea058bcd0ceef9ba`.

La corrida de 192K ya estaba iniciada al cambiar la prioridad. Con la misma entrada de 179.781 tokens, terminó en 118,28 s frente a 121,48 s de referencia. Dio el primer token en 88,92 s, generó 4.539 tokens y obtuvo 5/5 campos y 19/19 pruebas. El pico de RAM residente fue 1.953,1 MiB. El mínimo de VRAM libre fue 1.040 MiB en lectura y 1.038 MiB en generación. Había 15.181 MiB libres antes de cargar frente a 15.153 MiB en la referencia. Es una única observación con solo 14 MiB de margen sobre la meta. Queda pendiente su validación para la última etapa junto con 256K.

**Decisión provisional.** Mantener el motor de referencia. El [ensayo de 96 MiB](muse-atencion-5080.csv) conservó las cuatro respuestas exactas, con 20/20 campos y 76/76 pruebas de código, pero la diferencia de tiempo total fue inferior al 1 % en cada tamaño. En el CSV, `lectura_mib` y `generacion_mib` indican los mínimos de VRAM libre de cada fase. La validación se limita a una edición y su repetición por capacidad.

**128K.** La primera edición tardó 74,39 s y la repetición 27,97 s con 110.848 tokens reutilizados. El primer token llegó en 48,40 y 2,03 s. La RAM residente alcanzó 2.202,6 MiB. La VRAM libre bajó de 15.181 a 1.041 MiB frente a 15.217 y 1.048 MiB de referencia. La caída fue 29 MiB menor, pero quedaron solo 17 MiB por encima del objetivo. El mínimo se produjo durante la generación. La siguiente prueba debería ajustar la reserva de KV en esa fase y verificar tanto el tiempo de respuesta como el margen de memoria.

**96K.** El plan y las dos respuestas fueron idénticos a los de referencia. Se acertaron 10/10 campos y 38/38 comprobaciones de código. La edición tardó 56,80 s y la repetición 27,15 s con 78.336 tokens reutilizados. El primer token llegó en 31,35 y 1,70 s. El pico residente fue de 1.968,9 MiB. La VRAM libre bajó de 15.181 a 1.092 MiB, frente a 15.231 y 1.127 MiB en la referencia. La diferencia en caída de memoria fue de solo 15 MiB a favor del ensayo. Ambas variantes conservaron más de 1 GiB libre. Con una pasada no se aprecia una mejora concluyente de tiempo o memoria.

Para reproducir, usar el [protocolo de memoria](MUSE-MEMORIA.md#edición-cerca-del-límite-de-contexto) con `foreach ($k in 96,128)` y carpetas nuevas. Añadir `--muse-lab artifacts/muse-contextos/stage96/build` únicamente para el ensayo. Los resultados locales de referencia están en `artifacts/muse-contextos/96k` y `128k`. Los del ensayo se guardan en `artifacts/muse-contextos/stage96/96` y `128`. Comprobar revisión, hash del texto y número de tokens del plan antes de comparar. Revisar las funciones devueltas antes de ejecutar el [verificador](../scripts/Verificar-CodigoMuse.ps1).

**Ensayo de KV en generación.** Con 128K el registro confirmó 144 MiB adicionales en lugar de 180 MiB. La edición tardó 74,67 s y la repetición 28,29 s, frente a 74,39 y 27,97 s con el límite de atención solo. Se mantuvieron las respuestas exactas, 10/10 campos, 38/38 pruebas, 110.848 tokens reutilizados y 2.202,8 MiB de RAM residente máxima.

La VRAM libre mínima fue de 1.134 MiB en lectura y 1.150 MiB en generación. Durante el arranque se liberó memoria ajena al proceso. Tras el calentamiento quedaron 1.453 MiB libres, frente a 1.396 MiB en el ensayo anterior. Desde ese punto hasta el mínimo global, la caída pasó de 355 a 319 MiB. La diferencia de 36 MiB coincide con la reducción de KV. Verificar en otra tanda antes de aplicar el cambio. En 96K se confirmó el paso de 162 a 135 MiB adicionales.

**Resultado de 96K.** La edición y su repetición tardaron 57,01 y 27,28 s. Los dos textos fueron idénticos a la referencia y pasaron 38/38 comprobaciones. Se reutilizaron 78.336 tokens y la RAM residente alcanzó 1.969,2 MiB. Quedaron 1.152 MiB libres en lectura y 1.176 MiB en generación. Desde el calentamiento la caída máxima fue 302 MiB frente a 304 MiB. El ahorro de KV apenas afecta el pico porque ahora domina la lectura. En el [CSV comparativo](muse-kv-diario-5080.csv) el tiempo conjunto de ambas consultas aumentó un 0,4 % en 96K y un 0,6 % en 128K frente a la atención limitada sola. En la segunda tanda de 128K se invirtió el orden para verificar la diferencia antes de adoptar la variante.

La segunda medición con KV limitada en 128K volvió a dejar 1.134 MiB libres durante la lectura y 1.150 MiB durante la generación. La edición tardó 74,73 s, la repetición 28,33 s y el pico residente fue 2.202,2 MiB. Se verificó el mismo plan y las respuestas coincidieron exactamente con las de referencia, con 10/10 campos y 38/38 pruebas de código. El [control en orden inverso](muse-kv-diario-128-r2.csv) tardó 74,39 y 28,11 s. Ambas variantes empezaron con 1.454 MiB libres tras calentar. El mínimo del control fue de 1.114 MiB. La variante de 144 MiB ganó 36 MiB durante generación y 20 MiB en el mínimo global.

En las dos tandas de 128K, el tiempo medio de edición más repetición fue de 102,43 s con atención limitada sola y 103,01 s con la KV reducida. La variante reducida tardó más en ambas tandas, un 0,56 % en promedio. Cada variante pasó 76/76 pruebas de código y recuperó 110.848 tokens por repetición. Mantener el motor de referencia mientras se comprueba el margen en herramientas y visión. Para reproducir el segundo CSV usar `scripts/resumir_kv_diario.py artifacts/muse-contextos <csv-nuevo> --contexto-k 128 --repeticion`.

En la copia de laboratorio se mantiene el búfer de atención de 96 MiB y se reemplaza únicamente `(190ull << 20)` por `(144ull << 20)` en la copia de `model.cpp` del objetivo `muse_core`. El binario se enlaza en `artifacts/muse-contextos/stage96/kv144`. Usar esa carpeta con `--muse-lab` y contrastar con la fila `stage96` de la misma capacidad. La [guía de NVIDIA sobre transferencias entre CPU y GPU](https://docs.nvidia.com/cuda/cuda-c-best-practices-guide/index.html#data-transfer-between-host-and-device) explica por qué conviene medir el coste de transferir otra capa en cada paso de generación.

<details>
<summary>Reproducir la compilación aislada del ensayo de 96 MiB</summary>

Desde la raíz, con el árbol ya preparado por [Compilar-Muse.ps1](../scripts/Compilar-Muse.ps1) y el mismo entorno de MSVC 14.44, Ninja, CMake y CUDA. Usar una carpeta nueva y sustituir la ruta de laboratorio en el medidor. El bloque no descarga archivos ni reemplaza el motor de referencia.

```powershell
$lab = 'artifacts/muse-contextos/stage96-replica'
if (Test-Path $lab) { throw 'Elegir una carpeta nueva' }
New-Item -ItemType Directory -Path $lab | Out-Null
$source = Get-Content -Raw artifacts/muse-src/third_party/basalt/src/models/museglimmer/kernels/attn_prompt.cu
$needle = 'kMaxStageBytes = 512ull'
if ([regex]::Matches($source, $needle).Count -ne 1) { throw 'Revisar el código fuente' }
Set-Content "$lab/attn_prompt.cu" $source.Replace($needle, 'kMaxStageBytes = 96ull') -Encoding utf8NoBOM -NoNewline
@'
function(stage_experiment)
  get_target_property(sources museglimmer_kernels SOURCES)
  list(FILTER sources EXCLUDE REGEX "attn_prompt[.]cu$")
  list(APPEND sources "${CMAKE_CURRENT_FUNCTION_LIST_DIR}/attn_prompt.cu")
  set_property(TARGET museglimmer_kernels PROPERTY SOURCES "${sources}")
  target_include_directories(museglimmer_kernels PRIVATE "${CMAKE_SOURCE_DIR}/third_party/basalt/src/models/museglimmer/kernels")
endfunction()
cmake_language(DEFER CALL stage_experiment)
'@ | Set-Content "$lab/select.cmake" -Encoding utf8NoBOM
$inc = (Resolve-Path "$lab/select.cmake").Path.Replace('\','/')
cmake -S artifacts/muse-src -B "$lab/build" -G Ninja -DCMAKE_BUILD_TYPE=Release -DCMAKE_CUDA_ARCHITECTURES=120a -DBASALT_NVTX=OFF "-DCMAKE_PROJECT_muse_INCLUDE=$inc"
if ($LASTEXITCODE) { throw 'Error de configuración' }
cmake --build "$lab/build" --target muse --parallel 4
if ($LASTEXITCODE) { throw 'Error de compilación' }
```

</details>

## Qwen4 y Basalt

**Mantener Basalt 0.10 actual.** En 128K con 91.000 tokens de código, las dos tandas en orden inverso dieron los siguientes resultados. Cada tanda comprende seis consultas y excluye el arranque.

| Motor | Tiempo medio | Campos | Pruebas de código | RAM residente máxima por tanda | VRAM libre mínima por tanda |
|---|---:|---:|---:|---:|---:|
| 0.10 actual | 57,52 s | 40/60 | 76/76 | 19,81 y 20,31 GiB | 1.151 y 1.146 MiB |
| 0.12 ajustada | 57,73 s | 41/60 | 76/76 | 20,45 y 20,61 GiB | 1.161 y 1.161 MiB |

La 0.12 usa DFlash con búfer en RAM, límite de checkpoints de 384 MiB y lectura `auto:32768`. El orden de velocidad se invirtió entre tandas. El parche de DFlash en 0.10 con ambos límites logró 53,25 s, pero las dos ediciones incumplieron el formato solicitado. La caché automática de expertos absorbió gran parte de la VRAM liberada. Falta validar las sesiones con herramientas antes de decidir una actualización.

### Qwen4 en 96K con dos tandas

En la [primera tanda de 96K](basalt-012-5080/serie-96k.csv) con las mismas seis entradas y 6.144 tokens de salida permitidos, 0.10 tardó 58,55 s, acertó 10/30 campos y dejó 1.164 MiB libres. Las dos ediciones incumplieron el formato. La 0.12 ajustada tardó 57,44 s, acertó 20/30 campos y dejó 1.158 MiB libres. La primera edición pasó 19/19 pruebas y la repetición incumplió el formato. Los picos de RAM residente fueron 20.405 y 20.888 MiB respectivamente. Ambas recuperaron correctamente los valores de control. En la [segunda tanda](basalt-012-5080/serie-96k-r2.csv), 0.12 terminó en 56,46 s y 0.10 en 56,84 s. La 0.12 ajustada ganó ambas por poco, con medias de 56,95 frente a 57,69 s. Acertó 38/60 campos frente a 29/60. Entregó dos de cuatro ediciones en el formato pedido y la 0.10 entregó una. Todas las funciones extraíbles pasaron 19/19 pruebas. La 0.12 consumió entre 297 y 483 MiB más de RAM residente y dejó como mínimo 1.158 MiB de VRAM frente a 1.164 MiB en 0.10. Estos resultados no justifican cambiar el motor general. En 128K ambos motores entregaron las cuatro ediciones válidas. El límite de salida también cambia entre capacidades.

## Evidencia y pruebas

### Lectura y visión con la clase de memoria explícita

[Veinte episodios en 128K](perfil-clase-128.csv) con `--clase-explicita --respuesta-completa --con-vision`. La columna de respuestas exactas exige formato y contenido correctos en las tres consultas de lectura y las dos de visión. Se acreditan por separado las capturas individualmente correctas. Los tiempos suman los cinco episodios y excluyen el arranque.

| Variante | Total | Respuestas exactas | Capturas | Pico residente en episodios | VRAM libre mínima externa |
|---|---:|---:|---:|---:|---:|
| Basalt 0.12 ajustada | 8,38 s | 0/5 | 4/6 | 15.399 MiB | 1.164 MiB |
| Basalt 0.10 actual | 9,02 s | 2/5 | 6/6 | 15.097 MiB | 1.154 MiB |
| Glimmer con KV limitada | 28,50 s | 5/5 | 6/6 | 3.364 MiB | 1.206 MiB |
| Glimmer de referencia | 28,56 s | 5/5 | 6/6 | 3.364 MiB | 1.206 MiB |

Las 24 llamadas de lectura se completaron. Ambas variantes de Glimmer registraron 907,4 MiB libres según CUDA durante el procesamiento de imágenes. El muestreo externo no captó esa caída. Una respuesta con los valores correctos rodeados de explicaciones incumple el formato estricto. La diferencia en consultas cortas no establece cuál termina antes un proyecto completo.

**Visión en 128K.** En la [serie de cinco episodios](perfil-diario-128.csv), las tres lecturas y los dos análisis de imágenes sumaron 8,36 s en 0.10, 8,00 s en 0.12 ajustada, 48,64 s en Glimmer de referencia y 48,42 s en Glimmer con KV reducida. Los cuatro motores realizaron seis llamadas de lectura sin errores. Ambos Glimmer acertaron 6/6 capturas, los datos de perfiles y devolvieron 13.312 en ambas consultas de memoria. Se programó una serie aparte con `--clase-explicita` para resolver la ambigüedad.

**Memoria visual antes de ajustar el codificador.** El registro de CUDA de ambos Glimmer indicó 909,4, 909,4 y 907,4 MiB libres justo después de procesar cada imagen en la primera consulta. El muestreo externo de los episodios registró mínimos de 1.206 y 946 MiB respectivamente. La medición puntual interna y la muestra periódica global no son equivalentes. Estas dos configuraciones iniciales quedaron por debajo de 1 GiB durante la visión. El procesamiento de las imágenes sin incluir la respuesta pasó de 1.007,6 a 4,2 ms al repetirlas en la referencia y de 806,2 a 2,3 ms en la variante. Se reutilizaron las tres capturas. El CSV deja la lectura de CUDA vacía al reutilizar imágenes porque no se volvió a ejecutar el codificador. Los [ensayos posteriores del codificador](#bloques-visuales-en-128k) superaron 1 GiB en las tres capturas. Las consultas cortas usaron hasta 22.528 filas de KV, por debajo del umbral de 65.536 que activa la política de KV en RAM.

Para las próximas pruebas de herramientas, usar [el medidor de episodios](../scripts/basalt_herramientas.py) con `--perfil-diario glimmer` para alto o `--perfil-diario qwen` para el presupuesto estándar de 2.048 tokens. Añadir `--contexto-k 96` o `--contexto-k 128`, `--data` y un directorio nuevo bajo `artifacts` con `--work`. Con Qwen4 estándar y `--basalt-lab` se aplican los límites de checkpoints y lectura de la 0.12 ajustada. Sin perfil explícito se conserva el control histórico de Qwen4 en xhigh. La primera serie diaria de 128K comenzó tras la repetición de la prueba de KV. Con `--con-vision` se ejecutan tres consultas con herramientas (memoria, perfiles, memoria) y dos análisis de las mismas tres capturas. El orden previsto es Basalt 0.10, Basalt 0.12 ajustada, Glimmer de referencia y Glimmer con atención de 96 MiB y KV limitada a 144 MiB. Comparar las huellas del proyecto y de las capturas. Separar la exactitud de los datos del formato JSON exigido y registrar las llamadas fallidas.

**Ensayos de memoria visual.** Los 420 MiB indican el tamaño máximo de la región para imágenes, no la asignación efectiva de cada captura. El codificador la dimensiona según la imagen. Sobre el laboratorio con atención de 96 MiB y KV de 144 MiB se preparó una copia de `src/models/museglimmer/vision/encoder.cpp` del objetivo `museglimmer_vision`. El único cambio del codificador es pasar `kChunk` de 2.048 a 512 filas para reducir los temporales de activaciones y productos. Se conservan la resolución, los pesos y los 32 MiB de espacio de trabajo [recomendados por NVIDIA para cuBLAS en SM90 y posteriores](https://docs.nvidia.com/cuda/cublas/index.html#cublassetworkspace). Medir el margen interno y externo, el tiempo con y sin caché visual y las respuestas antes de decidir.

### Reutilización en consultas cortas

En las cuatro entradas del control de invalidación, MuseCount contó 5.269 tokens sin plantilla. Los textos anteriores a los valores de Context y spec tienen 82 y 4.990 tokens respectivamente. Así se comprueba un cambio a cada lado del corte de 2.048. El resumen coteja los eventos de guardado y recuperación de cada consulta con el registro del motor. La columna `prefijo_esperado` compara la operación observada con la prevista sin alterar la calificación de la respuesta.

**[Checkpoints en 128K](basalt-ck256-128.csv).** Con el límite de 256 MiB, la 0.10 redujo el pico residente en 147,6 MiB frente al mismo ensayo con la reserva original. El tiempo pasó de 4,797 a 4,828 s. En 0.12 bajó de 5,187 a 4,969 s y el pico residente se redujo 122 MiB, pero se rechazó un guardado de 331 MiB. Las dos versiones acertaron 3/4. Mantener los parámetros instalados. El próximo control reduce solo el presupuesto de conversaciones de 768 a 512 MiB, con el filtro de 1.024 tokens y los checkpoints previos de cada motor. Comprobar si descartar antes una conversación evita el rechazo y si se pierde reutilización al alternar.

**[Checkpoints en 96K](basalt-ck256-96.csv).** En 0.10 la reserva efectiva pasó de 632 a 253 MiB al añadir `--checkpoint-mib 256` al control de 768 MiB con mínimo de 1.024 tokens. El pico residente bajó 135 MiB y ambas repeticiones conservaron los aciertos de caché. Las cuatro consultas tardaron 4,860 s frente a 4,750 s en el control. En 0.12 con el mismo límite tardaron 4,875 s y el último guardado fue rechazado. Las cuatro configuraciones acertaron 3/4. El registro indica tres plazas y un bloque adicional de guardado en las dos variantes de 256 MiB. No se adopta el límite por ahora.

**Primera medición de checkpoints con límite de 256 MiB en 0.12 a 96K.** La reserva bajó de 379 a 253 MiB, pero el límite del área fijada en RAM subió de 7,05 a 7,21 GiB y el pico residente apenas cambió (15.068,6 a 15.066,7 MiB). El motor rechazó guardar una conversación de 343 MiB por falta de compromiso disponible. El total bajó de 5,078 a 4,875 s con 3/4 exactas, pero la última consulta solo reutilizó 937 de 7.201 tokens. La reducción de la reserva no resolvió el problema.

**[Orden de la pregunta en 96K y 128K](muse-orden-lectura.csv).** En 128K, al invertir la ejecución, la lectura sin caché pasó de 31,846 a 2,690 s con la pregunta al inicio. Con 2.048 tokens reutilizados pasó de 31,828 a 2,141 s. En ambas capacidades se obtuvieron las ocho respuestas exactas. La media de cuatro consultas con la pregunta al inicio fue de 2,41 s y al final de 31,82 s. El primer token interno tardó entre 1,60 y 1,62 s sin caché y entre 1,04 y 1,06 s con ella. La mayor diferencia estuvo en la cantidad de tokens generados. Las muestras registraron al menos 1.242 MiB de VRAM libre y hasta 1.416,1 MiB de RSS.

Para comprobar si el resultado se extiende a una edición larga, el medidor admite `--consigna-inicial` con el `plan.json` de referencia de KV de 144 MiB. Conserva la advertencia sobre tratar el código como datos al principio. Verifica la huella original antes de mover la tarea. El recuento previo sin plantilla se mantuvo en 81.344 tokens en 96K y 114.053 en 128K.

**Edición de 96K con 81.510 tokens de entrada.** Con la consigna al final, la primera edición y la repetición tardaron 56,98 y 27,26 s. Al moverla al inicio tardaron 63,20 y 33,46 s. La salida pasó de 5.027 a 5.508 tokens por turno. Los tiempos al primer token variaron menos de 0,03 s. Ambas variantes reutilizaron 78.336 tokens, dejaron al menos 1.112 MiB de VRAM libres y usaron hasta 1.969,1 MiB de RAM residente.

**Edición de 128K con 114.219 tokens de entrada.** Se ejecutó primero la consigna al inicio. Tardó 78,70 y 32,27 s frente a 74,51 y 28,12 s con la consigna al final. La salida fue de 5.136 frente a 4.764 tokens por turno. Ambas variantes reutilizaron 110.848 tokens, dejaron al menos 1.094 MiB de VRAM libres y alcanzaron 2.202,5 MiB de RAM residente. La diferencia al primer token fue inferior a 0,04 s.

En los [ocho turnos](muse-orden-edicion.csv) el código cambió entre variantes y se mantuvo idéntico al repetir cada una. Hubo 152/152 comprobaciones JS y 40/40 campos correctos. Es una tarea repetida en dos contextos. Para regenerar la tabla tras revisar las funciones y ejecutar el verificador, usar `python scripts/resumir_kv_diario.py artifacts/muse-contextos artifacts/orden-edicion.csv --orden-edicion` con destino nuevo. El resumen verifica que las cuatro series usaron el mismo binario.

**Orden de la pregunta en 96K.** Con Glimmer en alto, poner la misma pregunta antes de los dos archivos redujo la primera consulta de 32,322 a 2,697 s y la generación de 5.457 a 301 tokens. Ninguna de las dos reutilizó KV. Al cambiar spec de 8 a 6, las dos reutilizaron 2.048 tokens y devolvieron el valor nuevo. Con la pregunta al final tardó 31,296 s y al inicio 2,116 s. Las cuatro respuestas fueron exactas. Esta diferencia corresponde a una extracción de tres enteros con dos versiones del mismo código. Verificar el orden inverso en 128K antes de generalizar. La [consola de Glimmer](../src/MiIALocal.Desktop/MainWindow.Glimmer.cs) recibe el texto del usuario directamente. El ensayo no modifica su orden en la aplicación.

**[Control de invalidación en 96K y 128K](muse-cambio-prefijo.csv).** Las ocho consultas devolvieron los valores actualizados y las ocho operaciones de caché coincidieron con lo previsto. En cada capacidad, las primeras dos entradas guardaron prefijos distintos y las siguientes dos recuperaron 2.048 tokens cada una. La espera media hasta el primer token interno bajó de 1,603 a 1,044 s. La GPU mantuvo al menos 1.242 MiB libres en las muestras y el pico residente fue de 1.416,1 MiB. Esta prueba cubre dos versiones de dos archivos con cambios puntuales.

En el ensayo de orden, la asignación de spec aparece tras 3.393 o 3.439 tokens sin plantilla. Queda después del punto de guardado de 2.048. Para comprobar cambios anteriores, añadir `--invalidar-prefijo` a las lecturas cortas. La pregunta se mantiene al inicio y se envía primero QwenPlannerProfile.cs. Se alterna Context entre 98.304 y 97.304 y luego se cambia spec de 8 a 6, solo en los textos de prueba. El control inverso recorre los cuatro textos en sentido contrario.

**Filtro en [128K](basalt-rammin-128.csv).** En 0.10, excluir conversaciones de menos de 1.024 tokens redujo el pico residente de 15.097,2 a 15.046,1 MiB y el total de 4,844 a 4,797 s frente al mismo presupuesto sin filtro. En 0.12 bajó de 15.158,7 a 15.086,8 MiB, pero tardó 5,187 s frente a 4,735 s y perdió la recuperación de la lectura inmediata. Las dos versiones acertaron 3/4. En 96K y 128K la 0.10 conservó los dos aciertos de caché con el filtro y sin él. La 0.12 con filtro rechazó un guardado en ambas capacidades. Mantener el ajuste en laboratorio.

**Motivo del control de checkpoints.** Basalt 0.12 con el filtro de 1.024 tokens también rechazó guardar 331 MiB en 128K. Disponía de 2.794 MiB de compromiso frente a los 2.891 requeridos. Los déficits observados fueron de 110 MiB en 96K y de 97 MiB en 128K. El ensayo con `--checkpoint-mib 256` buscaba liberar dos bloques de 63,2 MiB conservando el margen de 2.560 MiB. Los resultados de cada contexto figuran arriba.

**Cómo interpretar el rechazo en Windows.** En Basalt 0.12, `src/platform/memory.cpp` consulta `ullAvailPageFile`. Según [Microsoft, MEMORYSTATUSEX](https://learn.microsoft.com/en-us/windows/win32/api/sysinfoapi/ns-sysinfoapi-memorystatusex), ese campo mide cuánto puede comprometer todavía el proceso. Puede ser inferior al margen de todo el sistema. El RSS mide memoria residente. El resumen calcula `deficit_compromiso_max_mib` por episodio a partir de la mayor diferencia entre lo requerido y lo disponible en los rechazos por compromiso. Queda vacío si falta ese evento.

**[Conversaciones de 512 frente a 768 MiB en 96K](basalt-ram512-96.csv).** Con el filtro de 1.024 tokens, la 0.10 redujo el pico residente de 15.015,9 a 14.803,5 MiB. Las cuatro lecturas pasaron de 4,750 a 4,766 s y mantuvieron ambas reutilizaciones de 7.193 y 7.196 tokens. La 0.12 pasó de 5,078 a 5,000 s y ahorró 102,3 MiB de RSS. El déficit bajó de 110 a 3 MiB, pero el guardado de 343 MiB volvió a fallar. Se reutilizaron 937 tokens en la última consulta. Con 512 MiB quedaron libres como mínimo 1.146 MiB de GPU en 0.10 y 1.164 en 0.12. Todas las variantes acertaron 3/4. Una serie por variante, sin cambiar el perfil instalado.

**Filtro de conversaciones en 96K.** Al añadir `--cache-min-tokens 1024` al [ensayo con 768 MiB](basalt-rammin-96.csv), la 0.10 redujo el pico residente de 15.086,4 a 15.015,9 MiB y tardó 4,750 s frente a 4,734 s. En 0.12 hubo de nuevo un reintento y un rechazo al guardar 331 MiB. Windows disponía de 2.781 MiB de compromiso y el motor requería 2.891 MiB. La repetición inmediata reutilizó 937 de 7.201 tokens. Las cuatro consultas sumaron 5,078 s. Ambas versiones mantuvieron 3/4 respuestas exactas. Excluir sesiones breves no resolvió el rechazo.

**Resultado de la sesión extensa.** En [96K y 128K](muse-intercalada.csv) la consulta corta no desplazó la copia larga. Las cuatro respuestas de edición del candidato coincidieron literalmente con las de referencia y pasaron 76/76 pruebas JS y 20/20 predicciones. En 128K se recuperaron 110.848 de 114.219 tokens. La primera edición tardó 74,556 s y la repetición 28,173 s, frente a 74,671 y 28,287 s en la referencia sin consulta intermedia. El pico residente fue de 2.203 MiB y el mínimo libre de GPU de 1.124 MiB. Las diferencias de tiempo entre motores son pequeñas y solo se midió una serie completa por capacidad.

La consulta intermedia correcta tardó 32,36 s en ambas capacidades y generó 5.457 tokens para devolver tres números. Se suman por separado. Con la consulta incluida, las tres tareas tardaron 116,63 s en 96K y 135,09 s en 128K, sin arranque ni pausas del medidor.

**Control del orden de la consulta.** Para investigar los 32 s de la lectura intercalada, el medidor admite `--lecturas-cortas directo` en 96K e `inverso` en 128K. Pone la misma pregunta antes o después de los dos archivos. En una segunda entrada cambia la asignación de spec de 8 a 6 solo en el texto enviado, para detectar respuestas desactualizadas. Conserva el razonamiento alto y el límite de 8.192 tokens de salida. La primera entrada directa tiene la misma huella que la consulta intercalada. El calentamiento de las nuevas series en alto usa el nivel predeterminado alto del motor. En las anteriores se enviaba xhigh únicamente al calentamiento de ese protocolo, excluido de los tiempos de las ediciones.

**Primer ensayo intercalado de 96K.** En `intercalada-96`, las ediciones tardaron 57,018 y 27,409 s, ambas con 5/5 predicciones. Coincidieron con las respuestas de referencia y pasaron 38/38 comprobaciones JS en total. Se recuperaron 78.336 tokens de la sesión extensa. El mínimo muestreado fue de 1.142 MiB libres en GPU. La consulta intermedia de 5.437 tokens agotó el límite de salida de 2.048 en 14,212 s sin respuesta final. Se conserva como fallo de calidad y queda fuera de la comparación con el límite ampliado a 8.192 en `intercalada-96-r2` e `intercalada-128`. El texto de la consulta y el razonamiento alto se mantienen.

**Caché de conversaciones de Basalt.** En [96K](basalt-ram768-96.csv) y [128K](basalt-ram768-128.csv) se comparó cada motor con su propio control. Añadir `--cache-conversaciones-mib 768` a las cuatro lecturas con repetición inmediata. El consolidador verifica el presupuesto que anunció el servidor. Las ocho series tuvieron 3/4 respuestas exactas. Las columnas de tiempo suman las cuatro consultas sin arranque. RAM es el cambio en el pico residente y VRAM el mínimo libre muestreado con la caché activada.

| Contexto | Basalt | Control | Con 768 MiB | Cambio RAM | VRAM libre | Guardados rechazados |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 96K | 0.10 | 4,921 s | 4,734 s | +260,8 MiB | 1.146 MiB | 0 |
| 96K | 0.12 ajustada | 5,172 s | 5,110 s | +9,7 MiB | 1.164 MiB | 1 |
| 128K | 0.10 | 5,109 s | 4,844 s | +193,1 MiB | 1.148 MiB | 0 |
| 128K | 0.12 ajustada | 5,110 s | 4,735 s | +172,2 MiB | 1.164 MiB | 0 |

En los cuatro casos se reutilizaron 7.193 de 7.201 tokens al alternar consultas frente a 937 en el control. En 128K la 0.12 superó a 0.10 con la misma caché por 109 ms, pero en 96K tardó 376 ms más. Una tanda con un rechazo de memoria no justifica actualizar el motor.

Tras inspeccionar las funciones devueltas y ejecutar el verificador JS, usar `resumir_kv_diario.py artifacts/muse-contextos <csv-nuevo> --intercalada`. El informe compara la referencia de KV de 144 MiB con el motor de dos prefijos. Ambas ediciones largas deben usar el mismo plan. Las columnas `sonda_*` describen una sola lectura entre las dos ediciones. Se repiten en las dos filas del motor para facilitar la consulta y su tiempo debe contarse una sola vez.

**Advertencia en la primera prueba de 768 MiB.** En 96K con Basalt 0.12, la repetición intercalada pasó de 937 a 7.193 tokens reutilizados y de 1,250 a 0,781 s. La inmediata cayó de 7.196 a 940 tokens y tardó 1,094 s frente a 0,719 s. El motor registró un reintento y rechazó guardar una conversación de 331 MiB. Quedaban 2.694 MiB de capacidad de compromiso de Windows frente a los 2.701 MiB requeridos con el margen de seguridad. Conservar ese margen. El siguiente control añade `--cache-min-tokens 1024` al ensayo de 768 MiB para omitir el calentamiento y las conversaciones breves. Registrar rechazos y reintentos por episodio.

En las nuevas exportaciones de cuatro consultas, `basalt_guardado_mib` y `basalt_guardado_ms` suman los guardados en RAM que el motor registró durante cada episodio. Pueden corresponder a la conversación anterior. `basalt_restaurado_tokens` y `basalt_restauracion_ms` miden las restauraciones explícitas. No sumar estos tokens a `basalt_cache`, que cuenta el total reutilizado en todas las solicitudes del episodio. En los controles de ambas versiones en 96K y 128K, volver a memoria tras perfiles restauró 467 tokens. La repetición inmediata restauró 6.726.

Para que la lectura intercalada ponga a prueba la política de reemplazo, su punto de guardado debe quedar entre 2.048 y 8.191 tokens. El medidor descuenta 2.112 posiciones del borrador y 1.024 de margen, redondea hacia abajo al bloque de lectura y registra el resultado en `checkpoint`. Con bloques de 256, la entrada mínima es 5.184 tokens. Se verificaron los límites y el cambio de tamaño de bloque en las [pruebas del medidor](../tests/test_memoria_muse.py).

**Repetición de 96K con límite de salida de 8.192.** La consulta intercalada devolvió los tres valores correctos. Generó 5.457 tokens en 32,361 s y la respuesta visible comenzó a los 32,335 s. El primer token interno llegó a los 1,598 s. En este caso la mayor parte de la espera corresponde a la generación previa a la respuesta visible. Las ediciones de 81.510 tokens tardaron 56,975 y 27,298 s, frente a 57,011 y 27,282 s sin la intercalación en la referencia KV de 144 MiB. Las dos respuestas fueron idénticas a la referencia, con 10/10 predicciones y 38/38 pruebas JS. La recuperación de 78.336 tokens se mantuvo. El pico residente fue de 1.968,9 MiB y el mínimo medido en GPU fue de 1.142 MiB libres.

**Protocolo de una sesión extensa.** En el [medidor](../scripts/memoria_muse.py) usar `glimmer --contexto-k 96 --intercalar-lectura` y después 128K con los argumentos habituales de datos, carpeta nueva y motor de laboratorio. Entre las dos ediciones se consultan BasaltProfile.cs y QwenPlannerProfile.cs de la revisión de prueba (5.271 tokens sin plantilla según MuseCount). El medidor comprueba los tres enteros, un único guardado largo y una única recuperación del mismo tamaño en tokens y bytes. Comparar también las respuestas de edición y sus pruebas JS, ya que los tamaños por sí solos no validan el contenido. El tiempo de la consulta intercalada se registra por separado.

[Cuatro lecturas por variante en 96K](prefijos-96.csv). La repetición intercalada vuelve a memoria tras consultar perfiles. La inmediata repite memoria sin otra tarea en el medio. Las tres configuraciones de Glimmer produjeron respuestas idénticas. El pico de RAM es el RSS de los procesos. La VRAM libre es el mínimo muestreado externamente.

| Motor | Intercalada | Inmediata | Total sin arranque | Exactas | RAM MiB | VRAM libre MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Glimmer sin prefijos cortos | 4,203 s | 4,172 s | 16,891 s | 4/4 | 1.244,4 | 1.255 |
| Glimmer con un prefijo corto | 4,156 s | 3,407 s | 16,094 s | 4/4 | 1.342,7 | 1.255 |
| Glimmer con dos prefijos cortos | 3,406 s | 3,422 s | 15,359 s | 4/4 | 1.440,5 | 1.255 |
| Basalt 0.10 | 1,062 s | 0,609 s | 4,921 s | 3/4 | 14.825,6 | 1.147 |
| Basalt 0.12 ajustada | 1,250 s | 0,719 s | 5,172 s | 3/4 | 15.016,7 | 1.163 |

Con dos copias, Glimmer recuperó 2.816 tokens en cada repetición. Frente al control, el tiempo de las cuatro consultas bajó un 9,1 % con 196,1 MiB adicionales de RAM.

[Validación en 128K](prefijos-128.csv) con las mismas consultas. Las tres variantes de Glimmer dieron las mismas respuestas y la de dos copias recuperó 2.816 tokens en ambas repeticiones. Ahorró 1,515 s en total (9,0 %) y usó 195,9 MiB más de RAM residente que el control. La capacidad de 128K es el límite configurado. Las consultas de este ensayo son cortas y dos de las cuatro repiten la primera.

| Motor | Intercalada | Inmediata | Total sin arranque | Exactas | RAM MiB | VRAM libre MiB |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Glimmer sin prefijos cortos | 4,188 s | 4,203 s | 16,875 s | 4/4 | 1.244,3 | 1.240 |
| Glimmer con un prefijo corto | 4,172 s | 3,437 s | 16,109 s | 4/4 | 1.342,1 | 1.240 |
| Glimmer con dos prefijos cortos | 3,406 s | 3,422 s | 15,360 s | 4/4 | 1.440,2 | 1.240 |
| Basalt 0.10 | 1,172 s | 0,703 s | 5,109 s | 3/4 | 14.904,1 | 1.148 |
| Basalt 0.12 ajustada | 1,266 s | 0,703 s | 5,110 s | 3/4 | 14.986,5 | 1.163 |

La [documentación de Basalt sobre la caché de conversaciones](https://github.com/jesdga95/basalt/blob/main/docs/changelog/0.7.3.md) advierte que fijar páginas de RAM puede afectar la lectura inicial. Medir tanto las consultas nuevas como las repetidas.

### Formato y reutilización en 128K

**Punto de partida de Basalt.** El control de cuatro lecturas de 96K reutilizó 937 de 7.201 tokens al volver de perfiles y 7.196 de 7.201 en la repetición inmediata en ambas versiones. Las solicitudes de memoria coinciden al normalizar los identificadores en ambos casos. La [comparación con 768 MiB de RAM](#reutilización-en-consultas-cortas) conserva los checkpoints y el procesamiento inicial de cada versión.

**Ensayo complementario en 96K.** En `prefijos-prefix2k-96` se redujo únicamente para lecturas cortas el umbral de guardado a 2.048 tokens, conservando la prioridad de una copia larga existente. El registro muestra tres guardados de 2.816 tokens (97,8 MiB por copia, una a la vez) y una recuperación en la cuarta consulta. Frente a `prefijos-vreuse-96`, la repetición inmediata bajó de 4,172 a 3,407 s (18,3 %) y el total de 16,891 a 16,094 s (4,7 %). Ambas variantes acertaron 4/4 y el muestreo registró 1.255 MiB libres en GPU. El pico residente pasó de 1.244,4 a 1.342,7 MiB. La consulta intercalada no recuperó el prefijo.

En una copia del port con reutilización visual, aplicar desde la raíz de Muse solo uno de los parches experimentales de [un prefijo corto](../build/muse-prefix2k.patch) o [dos prefijos cortos](../build/muse-prefixpair.patch). Recompilar todos los archivos que incluyen `session.hpp` para el segundo. El límite conjunto de datos KV guardados en RAM es de 512 MiB. El consolidador registra tokens guardados y restaurados por episodio y bytes copiados en ambas direcciones. Estos bytes miden tráfico acumulado, no memoria residente. Solo se admiten registros de este ensayo que permiten alinear un cambio de capacidad KV por turno después del calentamiento.

[Resultados de 128K](perfil-estricto-128.csv) con los mismos parámetros de lectura reforzada de 96K, más `--huellas-lectura`. Orden inverso de ejecución. La columna de VRAM corresponde al muestreo externo. Glimmer registró 1.048,9 MiB libres internamente al procesar las imágenes.

| Motor | Tiempo sin arranque | Respuestas exactas | Capturas | RSS máximo en MiB | VRAM libre mínima en MiB |
| --- | ---: | ---: | ---: | ---: | ---: |
| Glimmer alto con reutilización visual | 29,125 s | 5/5 | 6/6 | 3.363,6 | 1.135 |
| Basalt 0.12 ajustada | 7,250 s | 3/5 | 5/6 | 15.007,8 | 1.163 |
| Basalt 0.10 | 6,938 s | 4/5 | 6/6 | 14.866,6 | 1.149 |

Los tres motores enviaron cuerpos distintos al repetir la consulta de memoria y coincidieron al normalizar los identificadores. Ambas versiones de Basalt reutilizaron 937 de 7.201 tokens sumando los dos turnos de la repetición. Este control no determina si los identificadores se incluyen en el texto tokenizado. Se conserva 0.10.

Para separar la repetición inmediata de la intercalada, reemplazar `--con-vision` por `--repeticion-inmediata` en el control reforzado. Se ejecutan memoria, perfiles, memoria y memoria. La tercera fila compara las huellas con la primera y la cuarta con la tercera. El consolidador exige las huellas y rechaza mezclar esta serie con la de cinco episodios.

### Control visual en 96K

**Umbral original de prefijos.** En el port de referencia, `Engine::prefill` reserva la cola necesaria para reconstruir el borrador y redondea el punto de guardado a bloques completos. Exige un punto de al menos 8.192 tokens y conserva una sola copia en RAM. En la serie de herramientas de 128K con formato reforzado no hubo registros de guardado ni de recuperación de prefijos de texto. Los [controles de prefijos cortos](#reutilización-en-consultas-cortas) redujeron el umbral a 2.048 y midieron por separado la repetición inmediata y la alternancia entre consultas. Las imágenes siguen excluidas de la caché de texto.

[Control con refuerzo de formato en 96K](perfil-estricto-96.csv). Cinco episodios por motor sin incluir el arranque. Los tres acertaron las seis capturas. Las dos versiones de Basalt devolvieron los datos correctos en la consulta de perfiles pero fallaron en la estructura. Glimmer conservó 5/5 y tardó 0,938 s más que sin el refuerzo. La cifra de CUDA tras procesar imágenes fue 1.045,4 MiB en Glimmer. La columna de VRAM corresponde al muestreo externo.

| Motor | Tiempo | Respuestas exactas | RSS máximo en MiB | VRAM libre mínima en MiB |
| --- | ---: | ---: | ---: | ---: |
| Basalt 0.10 | 7,516 s | 4/5 | 14.855,6 | 1.149 |
| Basalt 0.12 ajustada | 7,844 s | 4/5 | 14.976,0 | 1.163 |
| Glimmer alto con reutilización visual | 29,328 s | 5/5 | 3.363,6 | 1.261 |

**Retorno a una conversación en 0.12.** En `estricto-b12-96` el registro interno muestra que se guardaron en RAM 6.889 tokens de la primera conversación (267 MiB en 17 ms). Al volver de la consulta de perfiles se restauró un checkpoint de 467 tokens en 27,8 ms. La primera solicitud reutilizó 467 de 471 tokens, pero la que incorporaba las lecturas reutilizó 470 de 6.730. Guardar la conversación completa no garantizó recuperar los archivos. Antes de ampliar el presupuesto de RAM, verificar las huellas de ambas solicitudes y la selección del checkpoint tras volver a un turno anterior. El porcentaje `hit` de la consola mide la caché de expertos y no la de prefijos.

**Refuerzo de formato en lecturas.** Con los mismos argumentos del control de spec más `--json-estricto`, las tres consultas con herramientas bajaron de 5,219 a 4,344 s en 0.10 y de 5,031 a 4,219 s en 0.12. La generación en esas consultas bajó de 1.259 a 732 tokens y de 1.162 a 716, respectivamente. Ambas acertaron las dos consultas de memoria. En perfiles entregaron los cuatro valores en un objeto dentro de un array. El evaluador pedía cuatro elementos directamente en el array. El refuerzo solo se aplica a lecturas, por lo que no se le atribuyen diferencias en las capturas. Una pasada por configuración.

En las exportaciones con huellas, la fila de la segunda consulta de memoria indica si coinciden todos los cuerpos por turno en `solicitudes_identicas` y si coinciden tras normalizar identificadores en `iguales_sin_ids`. El valor 1 indica coincidencia y 0 diferencia. Los campos vacíos indican que no se hizo la comparación.

**Diagnóstico de reutilización.** En nuevas pruebas de lectura, `--huellas-lectura` guarda en el registro local dos huellas SHA-256 por turno. Comparar `request_hashes` de la primera y tercera consulta en la misma serie. La huella `body` incluye el cuerpo JSON completo. La huella `normalized` reemplaza solo los identificadores de llamadas y sus referencias por números de orden. Si cambia únicamente la primera, los identificadores explican la diferencia entre cuerpos. Esto no demuestra que el motor los incluya al tokenizar. Contrastar con los tokens reutilizados antes de modificar la caché. No se guardan las cabeceras de la solicitud.

[Quince episodios con la clave spec explícita](perfil-spec-96.csv). Orden de ejecución de arriba abajo. No se reforzó la consigna de formato. La primera columna de memoria mide el proceso y la segunda la GPU completa mediante muestreo externo. El registro interno de Glimmer indicó 1.045,4 MiB libres al procesar las imágenes, por debajo del mínimo observado por el muestreo externo.

| Motor | Tiempo sin arranque | Respuestas exactas | Capturas | RSS máximo en MiB | VRAM libre mínima en MiB |
| --- | ---: | ---: | ---: | ---: | ---: |
| Basalt 0.12 ajustada | 8,156 s | 0/5 | 3/6 | 15.284,1 | 1.161 |
| Basalt 0.10 | 8,828 s | 2/5 | 6/6 | 14.919,2 | 1.155 |
| Glimmer alto con reutilización visual | 28,390 s | 5/5 | 6/6 | 3.364,2 | 1.137 |

Glimmer procesó las tres imágenes en 726,8 ms y reutilizó las tres en 2,2 ms. La cifra corresponde solo al procesamiento visual. La segunda respuesta completa tardó 7,828 s.

**Control del valor de spec.** En 96K, con `--clase-explicita --spec-explicito --respuesta-completa --con-vision`, ambas versiones de Basalt dieron los cuatro datos correctos de perfiles, incluido 8. Las dos respondieron con un objeto dentro de un bloque de código. El criterio histórico exige un array y se mantuvo sin cambios. La 0.12 ajustada completó los cinco episodios en 8,156 s frente a 8,828 s de 0.10. Generó 2.260 tokens frente a 2.583 y acertó 3/6 capturas frente a 6/6. DFlash aceptó 1.758 de 2.469 borradores en 0.12 y 1.994 de 2.784 en 0.10. No atribuir la diferencia de tiempo a una mejora de DFlash. El siguiente control de formato añade `--json-estricto` solo a las lecturas.

**Fases internas de Basalt.** El consolidador contrasta el registro del servidor con el del motor para cada episodio. Suma tiempos de lectura y generación y borradores aceptados y propuestos. Conserva el número de checkpoints al terminar el último turno. En el control de clase explícita, la lectura de los cinco episodios sumó 2.980 ms en 0.10 y 3.134 ms en 0.12 ajustada a 96K. A 128K fueron 2.940 y 3.245 ms respectivamente. Las cuatro series terminaron con cuatro checkpoints. Son tiempos internos de lectura que ya forman parte del total. La primera lectura fue más rápida en 0.12 en ambas capacidades, pero las siguientes consumieron más tiempo en conjunto.

**Caché de Basalt.** En los cuatro registros de clase explícita de 96K y 128K, las versiones 0.10 y 0.12 registraron los mismos recuentos en `pp`. Al repetir la consulta de memoria tras la de perfiles se reutilizaron 849 de 7.113 tokens de entrada sumando ambos turnos, frente a 423 en la primera consulta. La repetición inmediata de imágenes reutilizó 1.291 de 1.295. Conviene probar si mantener el prefijo de los archivos leídos al alternar herramientas reduce el tiempo. El consolidador añade `basalt_entrada` y `basalt_cache` a las exportaciones nuevas cuando hay registro. Descarta un turno de calentamiento y verifica el total generado por episodio antes de asociar los datos.

[Resultados por episodio](perfil-clase-96.csv) con `--contexto-k 96 --clase-explicita --respuesta-completa --con-vision`. Orden de ejecución de arriba abajo. Tiempo total de tres lecturas y dos consultas sobre las mismas tres imágenes, sin arranque. RSS del proceso y VRAM libre muestreados en MiB. La última columna corresponde a la lectura interna durante la codificación visual.

| Perfil | Segundos | Lecturas con valores correctos | Capturas | Respuestas exactas | RSS máximo | VRAM libre mínima | CUDA libre |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Qwen4 0.10 | 8,656 | 2/3 | 5/6 | 1/5 | 15.070,4 | 1.154 | s/d |
| Qwen4 0.12 | 8,828 | 1/3 | 3/6 | 1/5 | 15.309,5 | 1.162 | s/d |
| Glimmer alto 512 filas y 8 MiB | 28,953 | 3/3 | 6/6 | 5/5 | 3.363,3 | 1.045 | 1.026,9 |
| Glimmer alto de referencia | 28,813 | 3/3 | 6/6 | 5/5 | 3.364,1 | 979 | 907,4 |

El candidato recuperó 119,5 MiB internos igual que en 128K. Apenas superó el objetivo por 2,9 MiB. El procesamiento visual inicial pasó de 765,9 a 1.009,8 ms y la reutilización de 3,8 a 3,7 ms. Repetir en orden inverso antes de atribuir el cambio al motor. En la segunda respuesta visual de 0.12 faltó el array exterior y el evaluador descartó las tres capturas por formato. Para aislar la ambigüedad de perfiles se añadió `--spec-explicito`, que pide el valor entero de la clave. El consolidador rechaza mezclar consignas. Esta serie conserva la original.

### Bloques visuales en 128K

**Validación cruzada en 96K.** En la [primera tanda](muse-vision-reuso-96.csv), el mínimo interno subió de 1.026,9 a 1.045,4 MiB. En la [repetición inversa](muse-vision-inversa-96.csv) subió de 1.026,9 a 1.048,9 MiB. En ambas tandas el primer motor tardó más en procesar las tres capturas por primera vez. Con memoria compartida esa fase pasó de 731,2 a 998,8 ms al invertir el orden. En el control pasó de 1.009,8 a 785,0 ms. El promedio de los cinco episodios fue de 28,711 s con reutilización frente a 28,789 s sin ella. La diferencia de tiempo cambió de signo entre tandas. El beneficio reproducible fue el margen de VRAM. El máximo residente fue de 3.363,5 frente a 3.364,2 MiB. Las respuestas coincidieron por tarea, con 20/20 episodios correctos, incluidas las 24 evaluaciones de capturas y los 12 aciertos de caché visual.

La [guía de ejecución asíncrona de NVIDIA](https://docs.nvidia.com/cuda/cuda-programming-guide/02-basics/asynchronous-execution.html) describe la ejecución secuencial dentro de un flujo. En el ensayo, las transferencias del flujo auxiliar escriben en los dos búferes de capas, separados de las zonas reutilizadas.

**Reutilización de memoria temporal.** En el [primer control de 128K](muse-vision-reuso-128.csv) con 512 filas y 8 MiB, compartir tres zonas redujo la región máxima de 303,7 a 279,8 MiB. El mínimo de CUDA subió de 1.026,9 a 1.045,4 MiB. En la [repetición inversa](muse-vision-inversa-128.csv) el control bajó a 1.023,4 MiB y la variante mantuvo 1.045,4 MiB. Las respuestas coincidieron en los cuatro ensayos. Pasaron 20/20 episodios y las 24 evaluaciones de capturas. Las cuatro repeticiones visuales recuperaron las tres imágenes.

En 128K la primera lectura de imágenes tardó más con reutilización en las dos tandas (879,2 frente a 724,8 ms y 812,0 frente a 775,4 ms). El promedio de los cinco episodios pasó de 28,641 a 28,727 s (+0,3 %). La RAM residente máxima pasó de 3.363,6 a 3.364,7 MiB. La mejora de memoria en GPU se reprodujo, pero aún falta descartar una penalización de latencia en la primera lectura. Estos resultados corresponden a las mismas tres capturas con contexto corto.

Para reproducir en una copia aislada de la dependencia Basalt del port con KV de 144 MiB, aplicar el [parche experimental](../build/muse-vision-reuse.patch) desde la raíz de esa dependencia sobre el codificador original. Incluye los ajustes de 512 filas y 8 MiB. Compilar el objetivo `muse` y usar la carpeta del ejecutable en `--muse-lab` con el control de clase explícita. QKV comparte espacio con la expansión de la primera matriz del MLP, RGB con la salida de productos y la entrada BF16 con las activaciones MXFP8. La reutilización depende de que el mismo flujo CUDA complete cada lectura antes de la siguiente escritura. Revisar esa condición si se paraleliza el codificador. El motor distribuido queda intacto.

[Comparación de cuatro configuraciones](muse-vision-bloques-128.csv) sobre Glimmer con KV limitada a 144 MiB. Un arranque por variante, mismas preguntas y tres imágenes analizadas dos veces. La primera consulta procesa las imágenes. La segunda reutiliza las tres. El mínimo interno es el menor valor de CUDA registrado después de codificar cada captura. No garantiza el margen durante cada operación.

| Filas | cuBLAS | Región máxima | CUDA libre mín. | Preparación inicial | Dos consultas visuales | Capturas |
|---:|---:|---:|---:|---:|---:|---:|
| 2.048 | 32 MiB | 420,0 MiB | 907,4 MiB | 690,5 ms | 16,33 s | 6/6 |
| 512 | 32 MiB | 327,7 MiB | 1.002,9 MiB | 727,7 ms | 16,39 s | 6/6 |
| 128 | 32 MiB | 304,7 MiB | 1.024,9 MiB | 945,2 ms | 13,95 s | 4/6 |
| 512 | 8 MiB | 303,7 MiB | 1.026,9 MiB | 724,8 ms | 16,36 s | 6/6 |

La variante de 128 filas omitió «RTX» en ambas respuestas y queda descartada. La de 512 filas con 8 MiB de espacio de trabajo reprodujo exactamente las cinco respuestas del control y dejó 119,5 MiB adicionales según CUDA. La preparación inicial tardó 34,3 ms más y el total de cinco episodios pasó de 28,50 a 28,59 s. El margen observado sobre 1 GiB fue de solo 2,9 MiB. El [control en 96K](#control-visual-en-96k) reprodujo el margen. Falta repetir en orden inverso antes de considerar su adopción. Para reproducir, cambiar solo `kChunk` y `kCublasWorkspace` en la copia de laboratorio de `encoder.cpp` y usar `--muse-lab artifacts/muse-contextos/stage96/vision512ws8` con el protocolo de clase explícita.

**Control 0.10 en 128K.** Se completaron seis llamadas de lectura sin errores en tres consultas de 5,42 s en conjunto. Ninguna devolvió la lista JSON sin texto adicional. Dos incluyeron la lista correcta en Markdown y la tercera entregó los cuatro valores correctos en un objeto con claves, verificados manualmente. La evaluación automática de listas acredita 2/3. Las tres capturas fueron correctas en ambos intentos (2,14 y 0,80 s). El mínimo observado durante los episodios fue de 1.153 MiB libres.

**0.12 ajustada en 128K.** Las seis llamadas de lectura también finalizaron sin errores. Los tres episodios tardaron 4,89 s. Una respuesta cumplió el formato estricto. En perfiles indicó 1 en vez de 8 para `spec`. El texto guardado de la última consulta quedó cortado a 600 caracteres. El CSV deja vacío el acierto de contenido en ese caso. El indicador de formato estricto sí se calculó sobre el mensaje completo. En las próximas tandas usar `--respuesta-completa` para conservar la respuesta final en los resultados locales. El CSV no incluye su texto. En visión acreditó 5/6 capturas en 3,11 s frente a 6/6 en 2,94 s del control. En la repetición omitió «RTX» en «RTX 5080». El tiempo conjunto fue de 8,00 s frente a 8,36 s. El mínimo de VRAM libre durante los episodios fue de 1.164 MiB. Una sola serie por motor.

**Ambigüedad de la pregunta de memoria.** La consigna original pide `ReserveFor` de Basalt pero luego dice «Para su contexto extendido calculá MinimumFreeFor». En el proyecto de prueba existen dos métodos homónimos. Para 131.072 tokens, `BasaltProfile.MinimumFreeFor` devuelve 13.600 y `QwenPlannerProfile.MinimumFreeFor` devuelve 12.250 + 512 + 550 = 13.312. Glimmer de referencia dio 13.312 en las dos consultas. Conservar el criterio original de 13.600 en la serie histórica y separar otro control que especifique la clase. No atribuir la diferencia a un fallo de cálculo ni cambiar la puntuación a posteriori.

**Control con clase explícita, Glimmer con KV limitada.** Con el mismo ejecutable, proyecto y capturas, se reemplazó «calculá MinimumFreeFor» por «calculá BasaltProfile.MinimumFreeFor». En ambas consultas de memoria devolvió 13.600 en el array exacto. La primera pasó de 13,77 a 3,91 s y la segunda de 13,74 a 3,86 s. Cada respuesta bajó de 2.395 a 608 tokens generados. Las tres consultas de lectura sumaron 12,17 s frente a 31,97 s. Los cinco episodios sumaron 28,50 s frente a 48,42 s y los cinco cumplieron el formato y contenido. La memoria libre interna al codificar las imágenes siguió en 907,4 MiB. El cambio de consigna afecta dos consultas casi idénticas de esta prueba y no permite estimar una aceleración general del motor.

**Interpretación del perfil.** En el control que aclara la clase de memoria, ambas versiones de Basalt contestaron 1 en la pregunta de perfiles. El archivo contiene una sola entrada `["spec"] = 8`. La explicación de la 0.10 indica que contó entradas en vez de informar su valor. En una prueba posterior conviene pedir el valor entero asignado a la clave `spec`, manteniendo separadas las mediciones originales.

- [Consolidador de herramientas y visión](../scripts/resumir_perfil_diario.py) · [pruebas de comparación](../tests/test_basalt_herramientas.py). Pasar el nombre del CSV nuevo y las carpetas de cada variante en orden. Se rechazan series incompletas, capturas reordenadas y cambios de contexto o proyecto. Cada episodio de lectura puntúa un conjunto de valores y cada episodio de visión puntúa tres capturas por posición.
- [Glimmer, memoria por fase y regresiones](MUSE-MEMORIA.md) · [caché KV](MUSE-KV.md) · [código largo](MUSE-CODIGO.md).
- [Sesiones de agente](MUSE-SESIONES.md) · [ediciones, herramientas e imágenes](MUSE-PROYECTOS.md).
- [Basalt, parámetros y reproducción](basalt-012-5080/SEGUIMIENTO.md) · [ocho configuraciones](basalt-012-5080/serie-basalt.csv) · [repetición](basalt-012-5080/serie-basalt-r2.csv) · [herramientas](basalt-012-5080/herramientas.csv).
- [Medidor](../scripts/memoria_muse.py) · [resumen por fase](../scripts/resumir_memoria_muse.py) · [pruebas del medidor](../tests/test_memoria_muse.py). Registrar cambios y resultados en el informe específico y actualizar aquí las decisiones y los pendientes.
