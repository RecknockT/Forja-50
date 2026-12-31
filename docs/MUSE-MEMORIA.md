# Memoria y rendimiento al editar Forja 50

[Mapa](MAP.md) · [Medición por fase](muse-memoria-5080.csv) · [Caché de prefijos](MUSE-KV.md) · [Sesiones con agente](MUSE-SESIONES.md)

## Contexto de Glimmer

La [prioridad vigente](OPTIMIZACION.md) es optimizar 96K y 128K. Las mediciones de 192K y 256K se conservan como referencia para la última etapa.

En la compilación de desarrollo de Forja 50, ir a **Modelo y contexto → Glimmer 1.5 → Abrir Glimmer**. El panel requiere una RTX 5080 o 5070 Ti de escritorio con el motor y el paquete locales en el checkout. La IA principal debe estar detenida. Abre un chat independiente en consola con razonamiento alto. Usar `/exit` para cerrarlo. La elección de Glimmer no modifica el perfil de Qwen4. El instalador y el catálogo de descargas quedan sin cambios.

También se puede abrir el [selector local](../scripts/Iniciar-Glimmer.ps1) con PowerShell 7.4 o superior. El parámetro `-Comprobar` informa la selección y la memoria libre sin iniciar el modelo.

| Opción | Tokens | Uso |
|---|---:|---|
| 96K | 98.304 | Priorizar memoria libre |
| 128K | 131.072 | Predeterminado |
| 192K | 196.608 | Contexto ampliado |
| 256K | 262.144 | Experimental |
| Automático | 98.304 o 131.072 | Elección única tras cargar el modelo |

El port acepta `--ctx 96K`, `128K`, `192K`, `256K`, `auto` o un número de tokens entre 1.024 y 262.144. La API indica el límite efectivo en `/v1/models`. Los tokens de entrada, las imágenes, el historial, las herramientas, el razonamiento y la salida comparten el límite. El tamaño elegido es un techo. El motor asigna la caché según el presupuesto de cada petición.

Automático usa una regla conservadora de laboratorio. Después del calentamiento y de liberar la caché inicial, elige 128K con al menos 1.440 MiB de VRAM libre según CUDA, 6.144 MiB de RAM física disponible y 2.048 MiB de capacidad de compromiso disponible en Windows. En los demás casos elige 96K. Los 1.440 MiB presupuestan 1.024 MiB de margen, unos 160 MiB de KV y hasta 256 MiB para atención temporal. Son estimaciones. Otros procesos y las imágenes pueden reducir el margen. La prueba automática en la RTX 5080 midió 1.391 MiB, 22.436 MiB y 14.108 MiB, respectivamente, y eligió 96K.

En Glimmer, la copia de KV de las capas globales crece en RAM fijada. Los bloques activos, los anillos locales y la expansión temporal de la atención ocupan VRAM. El port no usa el SSD para la KV. El archivo de paginación de Windows puede respaldar otras asignaciones de memoria. Los pesos del modelo conservan su ubicación.

### Edición cerca del límite de contexto

Medición en RTX 5080 de escritorio con 32 GB de RAM, razonamiento alto y 16.384 tokens de salida permitidos. Las consultas tienen distintas cantidades de código. Cada respuesta acertó 5/5 predicciones y pasó 19/19 pruebas de JavaScript. Solo 96K y 128K conservaron 1 GiB libre. En esas dos series el mínimo incluye la repetición.

| Contexto | Entrada real | Salida | Primer token | Total | KV en RAM | KV inicial en GPU | RAM residente máxima | VRAM libre mínima |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 96K | 81.510 | 5.027 | 31,27 s | 56,70 s | 351 MiB | 141,8 MiB | 1.969,2 MiB | 1.127 MiB |
| 128K | 114.219 | 4.764 | 48,91 s | 74,86 s | 468 MiB | 159,8 MiB | 2.202,5 MiB | 1.048 MiB |
| 192K | 179.781 | 4.539 | 92,16 s | 121,48 s | 702 MiB | 195,8 MiB | 1.952,6 MiB | 884 MiB |
| 256K | 245.355 | 4.701 | 146,51 s | 179,25 s | 936 MiB | 231,8 MiB | 2.185,5 MiB | 926 MiB |

En 96K, la repetición reutilizó 78.336 tokens, dio el primer token en 1,69 s y terminó en 27,14 s. En 128K reutilizó 110.848 tokens, dio el primero en 2,14 s y terminó en 28,23 s. El ahorro de tiempo total fue del 52 % y 62 % respectivamente. El margen sobre 1 GiB fue de 103 y 24 MiB. La carga de otras aplicaciones podría consumirlo. Se mantiene la selección automática conservadora.

En los ensayos de 192K y 256K había 15.153 MiB libres antes de iniciar. Al cerrar el de 256K había 15.246 MiB libres. El consumo ajeno al motor varió durante el ensayo, por lo que el mínimo más favorable de 256K no implica que consuma menos. Al retomar estos tamaños al final, comparar el coste de limitar la expansión temporal de la atención durante la lectura.

Al separar la primera consulta por el tiempo al primer token, los mínimos de VRAM libre durante lectura y generación fueron 1.142/1.142 MiB en 96K, 1.048/1.092 en 128K, 884/1.010 en 192K y 926/1.085 en 256K. Se tomó como origen la primera muestra de `edicion-high-inicial` en cada CSV de memoria, de modo que el corte tiene la incertidumbre del intervalo de muestreo. Reducir solo la reserva de KV de generación dejaría sin resolver el mínimo de lectura en ambos contextos ampliados.

Para reproducir con código de la revisión fijada en `muse_codigo.py`, ejecutar en serie con carpetas nuevas. Por encima de 128K se mide la primera consulta. El límite de 512 MiB para guardar un prefijo completo impide reutilizarlo a estas longitudes.

```powershell
foreach ($k in 96,128) {
    $work = "artifacts/contexto-nuevo-$k"
    & $py -B scripts/memoria_muse.py glimmer --data $datos --work $work --contexto-k $k
    if ($LASTEXITCODE) { throw "Falló la prueba de $k K" }
    & $py -B scripts/resumir_memoria_muse.py $work glimmer
    & $py -B scripts/resumir_memoria_muse.py $work --fases-contexto
}
```

### Imágenes entre dos ediciones largas

Para comparar el mismo ejecutable de laboratorio y el mismo código con y sin una consulta visual intermedia, usar `--muse-lab artifacts/muse-contextos/stage96/prefixpair` en ambos casos. Conservar la consigna al final. En cada capacidad prioritaria usar como control la carpeta `edicion-final-$k` y añadir `--intercalar-vision` solo en `vision-larga-$k` bajo el mismo directorio. Usar carpetas nuevas y conservar la evidencia anterior. Revisar las funciones generadas y ejecutar [el verificador de código](../scripts/Verificar-CodigoMuse.ps1) con `-Work $work -Model glimmer` en cada serie.

Consolidar con `python scripts/resumir_kv_diario.py artifacts/muse-contextos artifacts/vision-larga.csv --vision-intercalada`. El programa comprueba los planes, el binario, las huellas de las tres capturas, el orden de los lotes y la recuperación del prefijo. Las columnas visuales aparecen solo en la fila de la primera edición. Los lotes 0 y 1 corresponden a la primera lectura y a la repetición. Los segundos incluyen la respuesta y los milisegundos miden el procesamiento de imágenes. La lectura interna de CUDA solo está disponible al codificar las capturas. Compararla con el mínimo externo de cada fase y con el de toda la sesión.

## Caché KV en RAM con razonamiento alto

**El port de Glimmer usa una única política de caché en el servidor y en las consultas por consola.** La reserva incluye la entrada, el máximo de salida y el margen especulativo. Se redondea a bloques de 1.024 filas. Desde 65.536 filas se transfieren a RAM las claves y valores de hasta 13 capas globales. Para reservas menores se mantienen en GPU. El razonamiento predeterminado sigue en alto.

Ensayo del 30 de diciembre de 2026 en RTX 5080. El [CSV por fase](muse-kv-ram-5080.csv) registra cada ejecutable, la memoria de la placa y del proceso, el tiempo hasta el primer token y el tiempo total. Una edición con 91.639 tokens de entrada y su repetición por variante. Se mantuvieron los pesos de texto en 13.380 MiB de GPU, las tablas existentes en 919 MiB de RAM, el contexto de 131.072, el bloque de 256 y el máximo de 16.384 tokens de salida.

| Variante | Primera edición | Repetición | VRAM libre antes | Mínimo observado |
|---|---:|---:|---:|---:|
| Base en alto | 60,82 s | 26,39 s | 15.201 MiB | 716 MiB |
| Fija con 12 capas | 62,77 s | 28,28 s | 15.201 MiB | 1.030 MiB |
| Dinámica con 12 capas | 61,98 s | 27,39 s | 15.166 MiB | 995 MiB |
| Dinámica con 13 capas | 62,12 s | 27,54 s | 15.166 MiB | 1.031 MiB |
| Escritura directa de KV descartada | 61,93 s | 27,52 s | 15.153 MiB | 1.018 MiB |
| **Port único con caché automática** | **62,07 s** | **27,54 s** | **15.153 MiB** | **1.028 MiB** |

El port único comparte el espacio de entrada entre las activaciones BF16, NVFP4 y Q8 que se consumen en secuencia. La memoria temporal bajó de 120,2 a 111,0 MiB. La escritura directa de filas cortas apenas cambió los tiempos y se retiró. La compilación con caché automática mantuvo 5/5 predicciones, 19/19 pruebas de edición y la respuesta exacta en ambas consultas. El mínimo observado superó 1 GiB por 4 MiB. Otras cargas de escritorio pueden reducirlo. El CSV identifica la compilación medida. Después se corrigió únicamente un carácter del aviso de consola y se verificó el chat interactivo con una consulta corta y salida normal.

En la prueba de 13 capas, el motor usó 387,6 MiB en RAM para la KV y redondea la reserva a bloques de 1.024 filas. Al generar, devolvió 178,9 MiB a la GPU. Acertó 5 de 5 controles y pasó las 19 pruebas de edición en ambas consultas, con respuestas idénticas a la base. Reutilizó 88.320 tokens. La RAM residente máxima subió de 1.653,2 a 2.041,1 MiB. Los tiempos aumentaron 2,1 % y 4,4 %. El margen observado fue de solo 7 MiB sobre el objetivo de 1 GiB. El muestreo de toda la placa cada 0,4 s puede omitir picos. Falta repetir con otras tareas y cargas de escritorio.

Las capas de atención global guardan las claves y valores en RAM fijada con el formato N4 original. Dos espacios de GPU se alternan para anticipar la lectura de la siguiente capa mientras la actual calcula. Al terminar la lectura del código se liberan las matrices temporales de atención. La versión dinámica usa parte de ese espacio para mantener más capas de caché en GPU durante la generación. Las dos variantes de 12 capas corresponden a compilaciones intermedias.

Para verificar el port recompilado, usar una carpeta nueva y el mismo plan de código. La gestión de memoria se activa automáticamente.

```powershell
$work = 'artifacts/memoria-kv-nueva'
& $py -B scripts/muse_codigo.py plan --data $datos --work $work
& $py -B scripts/memoria_muse.py glimmer --data $datos --work $work --alto
& $py -B scripts/resumir_memoria_muse.py $work glimmer
```

## Resultados del 30 de diciembre de 2026

| Fase o recurso | Glimmer 1.5 bajo | Qwen4 estándar con Basalt 0.10.0 |
|---|---:|---:|
| RAM residente al quedar listo | 0,99 GiB | 13,64 GiB |
| RAM residente máxima en la primera edición | 1,42 GiB | 19,46 GiB |
| RAM privada comprometida máxima en la primera edición | 15,87 GiB | 19,54 GiB |
| RAM disponible mínima en la primera edición | 21,50 GiB | 3,37 GiB |
| VRAM adicional en la primera edición | 14,34 GiB | 13,75 GiB |
| VRAM libre mínima en la primera edición | 563 MiB | 1.163 MiB |
| Potencia media de la GPU durante la primera edición | 323 W | 184 W |
| Primera edición, con lectura inicial | 41,66 s | 16,93 s |
| Repetición con prefijo reutilizado | 7,20 s | 7,18 s |
| VRAM libre entre consultas de texto, tras los controles | 1.253 MiB | 1.211 MiB |
| RAM residente al procesar tres imágenes en xhigh | 3,49 GiB | 15,16 GiB |
| Tiempo de la primera respuesta con imágenes | 7,74 s | 3,78 s |

En la primera edición ambos acertaron 4/5 predicciones y entregaron funciones que pasaron los 19 controles JS. Glimmer xhigh obtuvo 5/5 y 19/19 en 77,66 s con una potencia media de 318 W. En la repetición tardó 43,13 s. Las seis respuestas de código y controles de Glimmer coincidieron con las series anteriores. Los dos lotes de visión fueron exactos en Glimmer y el primero en Qwen4. Las dos ejecuciones de cada modelo reutilizaron las mismas capturas.

La RAM disponible inicial era de aproximadamente 23 GiB en ambas pruebas. Usar solo la memoria residente para decidir si el modelo cabe en el sistema ocultaría la memoria comprometida, especialmente en Glimmer. En visión, la memoria residente de Glimmer quedó en 3,46 GiB después de responder. Los dos motores devolvieron la VRAM libre a 15.244 MiB al cerrarse.

## Tablas del borrador trasladadas a RAM

El [segundo ensayo](muse-ram-5080.csv) repite las tareas de Glimmer con las tablas `dflash.selector.pred` y `dflash.selector.succ` en memoria de sistema fijada y accesible por CUDA. El motor consulta solo las filas correspondientes a los candidatos. La tabla de entrada ya estaba en RAM. La reserva conjunta subió de 721,7 a 919,0 MiB y los pesos residentes en GPU bajaron de 13.577,4 a 13.380,0 MiB. Las proyecciones densas siguen en GPU.

| Medida con código largo | Antes | Tablas en RAM |
|---|---:|---:|
| VRAM libre al asignar KV según CUDA | 687,4 MiB | 883,4 MiB |
| VRAM libre mínima de placa según NVIDIA SMI | 563 MiB | 716 MiB |
| RAM residente máxima en la edición inicial en bajo | 1.452,6 MiB | 1.650,8 MiB |
| Edición inicial en bajo | 41,66 s | 41,77 s |
| Edición repetida en bajo | 7,20 s | 7,29 s |
| Edición inicial en xhigh | 77,66 s | 78,64 s |
| Edición repetida en xhigh | 43,13 s | 43,98 s |

Las seis respuestas de código y las dos de visión fueron idénticas a las anteriores. Las cuatro funciones pasaron los 19 controles JS. El cambio de memoria total de la placa depende también de las otras aplicaciones. Cada condición se midió una vez. Los tiempos muestran una pequeña diferencia en esta muestra.

Para reproducir la ubicación anterior de las tablas, definir `FORJA_MUSE_GPU_SELECTOR=1` antes de iniciar el servidor. Para volver al comportamiento actual, quitar la variable. Si falla la asignación de las tres tablas en RAM, el port reintenta con la tabla de entrada sola.

## Qué se midió

RTX 5080 de escritorio de 16 GB, 32 GB de RAM y Windows. Se carga un motor a la vez. El ensayo usa el mismo plan de fuentes de [la comparación de código real](MUSE-CODIGO.md), 131.072 tokens de contexto, temperatura cero y un máximo de 16.384 tokens para la edición. Las preguntas de control permiten hasta 6.144 tokens. Se usa el servidor local directamente. La interfaz, OpenCode y un proyecto abierto en un editor consumirían recursos adicionales.

El [programa de medición](../scripts/memoria_muse.py) registra la memoria de los procesos del servidor y sus hijos con psutil. En cada fase se resumen los siguientes valores.

- **RAM residente** es la suma de los conjuntos de trabajo de esos procesos. Incluye páginas compartidas que podrían contarse más de una vez. La memoria privada comprometida se presenta aparte y no se suma a la residente.
- **RAM disponible** es el margen de toda la PC. Puede incluir páginas de caché recuperables.
- **VRAM adicional** es la caída máxima de VRAM libre de la placa respecto de la mediana previa al arranque. Incluye cualquier cambio de uso de otros programas. La VRAM usada total y la libre se registran por separado porque el controlador reserva parte del total.
- **Potencia y temperatura** corresponden a la placa completa. El muestreo espera 350 ms entre lecturas de NVIDIA SMI. Los máximos observados pueden omitir picos. La potencia media es una media de muestras y no representa el consumo eléctrico del equipo completo.

## Cambio en el port

Las proyecciones de atención, las capas intermedias y la proyección al vocabulario usan la misma región de memoria temporal en fases sucesivas. La [documentación de CUDA](https://docs.nvidia.com/cuda/cuda-programming-guide/02-basics/asynchronous-execution.html) describe el orden de ejecución dentro de un mismo flujo. Los residuales, el estado del borrador y el espacio interno de las multiplicaciones permanecen separados. Si estas operaciones se reparten entre flujos en el futuro, hay que revisar la sincronización antes de compartir la región.

La memoria temporal registrada por el motor pasó de 161,3 a 120,2 MiB con bloques de 256 tokens. La reserva de pesos de texto fue de 13.577,4 MiB y la de los anillos del borrador, de 41,2 MiB. Durante la edición larga, el motor reservó 497,2 MiB adicionales para la KV de GPU.

## Reproducción

Usar el Python local de Basalt y la carpeta de datos como en [el ensayo previo](MUSE-CODIGO.md#reproducción-local). Conservar el plan verificado o generarlo en una carpeta nueva. La lectura del paquete para comprobar su SHA-256 se hace antes de lanzar el servidor y queda fuera de los tiempos de respuesta.

```powershell
$work = 'artifacts/memoria-nueva'
& $py -B scripts/muse_codigo.py plan --data $datos --work $work
foreach ($model in 'glimmer','qwen') {
    & $py -B scripts/memoria_muse.py $model --data $datos --work $work
}
& $py -B scripts/resumir_memoria_muse.py $work
```

Revisar las funciones de edición antes de usar [el verificador de JavaScript](../scripts/Verificar-CodigoMuse.ps1). Para cada modelo se prueba la edición y su repetición y luego se cambia la pregunta y la constante del control. Las dos consultas de visión usan las mismas tres capturas en xhigh. Los tiempos de las demás tareas conservan el nivel indicado en el CSV.
