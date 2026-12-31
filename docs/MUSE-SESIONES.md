# Forja 50 · Glimmer 1.5 y Qwen4 con el agente local

El [ensayo posterior con visión CUDA y 91.175 tokens](MUSE-CUDA.md) mide el servidor actualizado que libera la caché KV al terminar cada pedido.

**Mantendría Qwen4 como principal general y ofrecería Glimmer para programación exigente.** En la RTX 5080 Glimmer entregó las cuatro ediciones correctas y completó esos cuatro pedidos en 167,57 s frente a 253,74 s de Qwen4. Es un 34 % menos de tiempo en esta muestra, con una diferencia concentrada en la segunda sesión. Qwen4 conservó la ventaja en el primer análisis de imágenes y dejó más memoria libre. El ensayo es del 30 de diciembre de 2026. La 5070 Ti queda pendiente de prueba física.

[Resultados por tarea en CSV](muse-sesiones-5080.csv)

| Pedido con agente | Qwen4 | Glimmer 1.5 |
|---|---:|---:|
| Normalizar y deduplicar hashes del historial | 10,83 s · 6/6 | 14,77 s · 6/6 |
| Incorporar dos proporciones de video | 26,89 s · 28/28 | 34,83 s · 28/28 |
| Comparaciones inclusivas en el marcador | 134,19 s · error de compilación | 68,59 s · 32/32 |
| Corregir la tasa de generación | 81,83 s · 19/19 | 49,38 s · 19/19 |
| Tres capturas ya procesadas | 4,48 s · 16/16 | 4,50 s · 16/16 |
| Consulta sobre Basalt | 7,12 s · 5/5 | venció a los 240 s · 5/5 en la verificación de 13,08 s |

El CSV conserva la primera sesión de Basalt. En Glimmer, dos búsquedas terminaron y la herramienta `glob` quedó en ejecución con `serve/tests/**/*`. El resultado se reconstruyó a partir del vencimiento y del último estado observado del agente. No hubo respuesta. La primera ejecución de Glimmer se hizo en un entorno de Windows restringido. Qwen4 necesitó permisos adicionales para abrir el registro de Basalt. Esa diferencia impide atribuir el bloqueo al modelo.

Se repitió solo esa consulta de Glimmer con los mismos permisos de Windows de Qwen4 y sin ampliar los permisos internos del agente. En 17,73 s devolvió los cinco datos correctos. El evaluador concatenaba al JSON un aviso de progreso anterior. Se corrigió para leer solo el último mensaje y una sesión independiente de 13,08 s confirmó el JSON exacto. Estos dos reintentos no sustituyen el fallo original. Para reproducirlos se puede agregar `--only-basalt` al comando de Glimmer con una carpeta nueva.

Qwen4 declaró dos veces la variable local `limit` en `Scoreboard.cs`. El compilador devolvió CS0128 y CS0165. Pasaron los 53 controles de las otras tres tareas. Los 32 del marcador quedaron sin ejecutar para Qwen4. Los cuatro cambios de Glimmer pasaron los 85 controles. Ambos agentes informaron que habían terminado las cuatro ediciones. Qwen4 alcanzó el límite de salida en dos llamadas mientras razonaba y el agente continuó automáticamente. Esos tiempos se incluyen en el total.

### Visión directa y memoria

| Medida del ensayo final | Qwen4 | Glimmer 1.5 |
|---|---:|---:|
| Primer lote de tres PNG, respuesta completa | 3,843 s | 33,250 s |
| Dos repeticiones, respuesta completa | 8,125 y 4,063 s | 6,797 y 6,781 s |
| Lotes con los 16 campos exactos | 2/3 | 3/3 |
| Procesamiento de imágenes inicial según el motor | 516 ms | 26.463,8 ms |
| VRAM libre al quedar listo | 1.100 MiB | 776 MiB |
| Mínimo libre observado tras calentar | 947 MiB | 595 MiB |

Las tres rondas repiten las mismas capturas. En una respuesta Qwen4 escribió «5080» en lugar de «RTX 5080». La pregunta pedía la placa sin marca, una formulación ambigua. Los otros 15 campos coincidieron. Al repetir el lote, Muse recuperó las tres proyecciones en 2,2 ms, sin volver a ejecutar el encoder. El resto del tiempo incluye el procesamiento del texto y la generación. Las cifras de los motores no garantizan idénticos límites de instrumentación.

En la primera compilación HTTP del día, con el mismo límite de 384 celdas y sin el nuevo cálculo BF16, el lote tardó 52,83 s y las dos repeticiones unos 10,13 s. En esa compilación Glimmer también omitió «RTX». La salida pasó de 2.193 a 1.651 tokens en la compilación final. La diferencia de tiempo total combina cambios del cálculo visual, la generación y las condiciones de memoria. La prueba antigua de consola procesaba 1.443 celdas y la nueva 935, por lo que tampoco aíslan el rendimiento del cálculo.

El arranque de la última ejecución tardó 19,85 s para Qwen4 y 134,94 s para Muse. Los dos reintentos de Muse con los pesos recién leídos tardaron 2,58 y 2,59 s en arrancar. Los pesos estaban en unidades diferentes y la caché de disco no se controló. Estos tiempos no se incluyen en los pedidos. La medición de memoria libre corresponde a toda la GPU.

## Cómo se probó

Windows nativo en una RTX 5080 de escritorio de 16 GB, Ryzen 7 9700X y 32 GB de RAM. Se emplearon [los perfiles xhigh](MUSE-XHIGH.md) con temperatura 0, 98.304 tokens de contexto configurado y 16.384 de salida por llamada. La prueba usa Qwen4 35B A3B NVFP4 con Basalt 0.10.0 y Glimmer 1.5 30B con el [port nativo de Muse](../build/muse-windows.patch). El tamaño configurado no demuestra que una conversación de 96K funcione completa.

Se inició OpenCode 2.6.7 de la instalación local con el proveedor compatible de Forja, el agente build, instrucciones base de Forja y directorios temporales. Un intermediario local fijó el mismo muestreo en ambos motores. Solo se habilitaron lectura, búsqueda, listado y edición. No se abrió la interfaz de escritorio ni se habilitaron la terminal, servicios externos o subagentes. Cada tarea del agente se ejecutó una vez, con un límite de 240 segundos. El tiempo incluye las herramientas y la espera hasta que la sesión quedó inactiva. Se excluyeron carga del motor, copias del repositorio y verificación externa.

Las dos primeras sesiones parten de copias completas de Forja en la revisión `1cd11c78db27d55083018b6f1cdf6731775d9d0e`. Cada una conserva el historial entre dos pedidos, primero un cambio en JS y otro en C#, luego el marcador de daño en C# y la tasa de generación en JS. Se revisaron las diferencias y se aplicaron [25 controles JS](../tests/muse-chat.cjs) y [60 de C#](../tests/MuseCore.cs) por modelo. Son pruebas focalizadas, sin compilar toda la aplicación. La tercera sesión usó las tres capturas de Forja ya procesadas por HTTP. La cuarta pidió localizar dos archivos e interpretar la validación de sesgos de tokens en Basalt `5da01623425f8a602d93edf73fd7fd3ab6087c99`. El criterio automático exige JSON exacto. Es una consulta sobre un repositorio grande, sin editarlo.

## Cambios del port

- El chat HTTP admite hasta seis imágenes PNG o JPEG en base64 de hasta 12 MiB cada una, sujeto al máximo de 64 MiB del cuerpo completo. Conserva la ubicación de cada imagen dentro del texto, tanto en respuesta normal como en streaming. Rechaza rutas, URL remotas y datos inválidos. Se verificaron capturas PNG. WebP queda fuera del decodificador incluido.
- Se calculan una sola vez por imagen los senos y cosenos que reutilizan las 50 capas. En CPU compatibles se agrupan los pesos BF16 y se calculan bloques de 8 × 32 con AVX-512 BF16. Hay una ruta de referencia seleccionable con `FORJA_MUSE_REFERENCE=1`. La [prueba numérica](../tests/MuseVision.cpp) de siete tamaños de entrada dio un error absoluto máximo de 0,00003815 frente al cálculo original, por debajo de 0,001. El orden de acumulación cambia.
- El servidor usa por defecto hasta 384 celdas por imagen. Se puede aumentar con `--image-max-tokens` hasta 1.536 para conservar detalles finos. La caché de imágenes y proyecciones vive en RAM durante el proceso, con expulsión por uso reciente y un límite de 48 MiB o 12 entradas. No se almacena en disco por el motor. La caché no incluye la memoria de los pesos del encoder.
- Se redujo `--prompt-chunk` de 896 a 256. Con 96K de contexto y 15 borradores, las áreas temporales bajaron de 450,0 a 161,3 MiB y la caché KV de 464,3 a 438,8 MiB. El ahorro de asignaciones es de **314,2 MiB**. La memoria libre de la placa también depende del escritorio y otros procesos. Las muestras de NVIDIA se tomaron aproximadamente cada segundo después del calentamiento y pueden omitir picos breves.

## Reproducción local

Usar la [receta de compilación](MUSE-WINDOWS.md) con el parche actualizado, las tres capturas del [ensayo previo](MUSE-PROYECTOS.md), los pesos ya verificados y el agente instalado. Definir `$datos` con el directorio local de Forja y elegir una carpeta de resultados nueva. Revisar las diferencias de las copias antes de ejecutar los verificadores.

```powershell
$python = Join-Path $datos 'runtime/basalt-0.10.0/basalt-v0.10.0-windows-x64/python.exe'
$destino = 'artifacts/muse-repeticion'
& $python -B scripts/muse_sesiones.py qwen --data $datos --work $destino
& $python -B scripts/muse_sesiones.py glimmer --data $datos --work $destino
Get-Content "$destino/*/*.diff"
```

```powershell
./scripts/Verificar-Muse.ps1 -Model qwen -Sessions $destino
./scripts/Verificar-Muse.ps1 -Model glimmer -Sessions $destino
& $python -B scripts/resumir_muse.py $destino
```
