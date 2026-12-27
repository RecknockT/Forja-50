# Basalt 0.10.0 y 0.11.0 en el chat de Forja

**Decisión de desarrollo.** Mantener 0.10.0 en Forja por ahora. En las tres comparaciones terminó antes las tareas de programación. La variante experimental de 0.11.0 redujo el pico de RAM y procesó antes los tres historiales largos. La VRAM fue parecida. Queda pendiente comprobar si se puede acortar la espera entre llamadas a herramientas y controlar la variación entre respuestas.

## Alcance y configuración

Prueba de diciembre de 2026 en Windows, una RTX 5080 de escritorio de 16 GB y 32 GB de RAM. Se usó una compilación de desarrollo aislada de Forja, WebView2, OpenCode 2.6.7 y Qwen4-35B-A3B NVFP4 con razonamiento, visión dinámica, KV INT8, DFlash 2 y lectura directa de embeddings. Se compararon configuraciones completas. La variante experimental incluye cambios locales que impiden atribuir la diferencia solo a la versión del motor.

| Parámetro | 0.10.0 de referencia | 0.11.0 experimental |
|---|---|---|
| Expertos fuera de la GPU | Presupuesto residente de 8 GiB | Páginas de archivo recuperables con lectura anticipada |
| SPEC solicitado | 8 | 16 |
| Intercambios de expertos | Automáticos | `adapt-swaps=1`, `adapt-decay=0.97` |
| Perfil | Predeterminado de Forja | Orden de expertos obtenido con ocho ejercicios independientes en cuatro lenguajes |
| Procesamiento inicial | Predeterminado | `prefill=auto:16384`, `conversation-cache-page-lock=off` |

La tabla permite interpretar el ensayo. Para reproducirlo exactamente hacen falta la compilación experimental y su perfil local. No se distribuyen modelos, archivos de usuario ni historiales con este informe.

## Programación y herramientas

Se automatizó el envío desde el editor del chat con el motor iniciado y una carpeta de datos nueva por arranque. Se midió hasta que apareció el tiempo de respuesta del turno. Se sumaron tres pedidos consecutivos, sin las pausas del ensayo.

1. Buscar y leer la conversión de casillas del motor de ajedrez e identificar los índices de a8 y h1.
2. Editar JavaScript para rechazar entradas inválidas sin cambiar la fórmula de las válidas.
3. Editar la clase de voz de Forja para indicar si admite un envío según el estado de la conversación.

Se usaron copias de los componentes relevantes, con permisos de lectura, búsqueda y edición local. El agente no ejecutó comandos. El evaluador comprobó los cambios exactos y ejecutó por separado las 18 pruebas de ajedrez, las 64 casillas, 10 entradas inválidas y cinco estados de la clase de voz. Las seis corridas de la tabla pasaron esas comprobaciones. La prueba no cubrió la compilación integral de los dos proyectos.

| Contexto y corrida | Motor | Lectura | Edición JS | Edición C# | Total | Llamadas | Tokens generados | Tokens/s |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 96K | 0.10.0 | 5,15 s | 2,16 s | 2,13 s | 9,44 s | 5 | 1.113 | 309,1 |
| 96K | 0.11.0 | 5,48 s | 2,55 s | 2,51 s | 10,54 s | 6 | 1.423 | 292,6 |
| 128K A | 0.10.0 | 4,56 s | 1,24 s | 1,70 s | 7,50 s | 5 | 726 | 302,7 |
| 128K A | 0.11.0 | 5,01 s | 2,10 s | 2,55 s | 9,65 s | 5 | 1.309 | 303,2 |
| 128K B | 0.10.0 | 4,59 s | 1,63 s | 2,09 s | 8,30 s | 5 | 867 | 291,5 |
| 128K B | 0.11.0 | 5,85 s | 4,43 s | 3,87 s | 14,14 s | 7 | 2.257 | 304,0 |

La tasa divide los tokens generados, incluido el razonamiento, por el tiempo de generación acumulado del motor durante los tres pedidos. Se excluyeron las solicitudes auxiliares breves de título. Los tiempos del chat incluyen también preparación, herramientas y coordinación. Por ejemplo, en 128K B la variante experimental generó 2,6 veces más tokens y realizó dos llamadas adicionales. La muestra es pequeña y las respuestas variaron.

En la prueba previa por API directa, dos pasadas con Python, JavaScript, SQLite y C# dieron 415,5 tokens/s en 96K y 401,1 en 128K. Eran ejercicios independientes sin herramientas. Esas tasas no predicen el tiempo de edición en el chat.

## Historial y precarga

En otro chat se envió un lote sintético de registros con una clave. Después se abrió una conversación corta y se regresó a la larga. La última columna mide la respuesta a la repregunta una vez terminada u omitida la precarga. Quien pregunte apenas abra el chat puede experimentar también la espera de preparación.

| Contexto | Entrada | Motor | Primer pedido largo | Preparación al volver | Repregunta |
|---|---:|---|---:|---:|---:|
| 96K | 77.273 | 0.10.0 | 13,06 s | 5,51 s | 1,47 s |
| 96K | 77.273 | 0.11.0 | 10,59 s | 4,79 s | 0,48 s |
| 128K A | 103.276 | 0.10.0 | 21,87 s | 7,50 s | 1,16 s |
| 128K A | 103.276 | 0.11.0 | 20,69 s | Omitida | 7,04 s |
| 128K B | 95.476 | 0.10.0 | 16,62 s | 6,87 s | 0,94 s |
| 128K B | 95.476 | 0.11.0 | 14,25 s | 6,07 s | 1,35 s |

Las seis corridas recuperaron la clave. En 128K A la prueba de 0.11.0 marcó un fallo de precarga. La versión probada de Forja omite la precarga desde el 80 % del contexto por el riesgo de que el agente resuma el historial. La entrada y la salida con razonamiento sumaron 105.159 tokens, por encima del umbral de 104.857,6. Al repetir con 95.476 tokens de entrada, ambas versiones precargaron. Conviene distinguir una omisión prevista de un fallo al recuperar contenido.

## Memoria

Picos muestreados del motor en MiB durante cada corrida completa. La última columna es el mínimo margen de memoria comprometida de todo Windows, distinto de la RAM física libre.

| Contexto | Motor | RAM residente | VRAM dedicada | Margen de compromiso |
|---|---|---:|---:|---:|
| 96K | 0.10.0 | 18.433 | 13.372 | 301 |
| 96K | 0.11.0 | 16.592 | 13.379 | 5.442 |
| 128K A | 0.10.0 | 18.054 | 13.388 | 321 |
| 128K A | 0.11.0 | 17.295 | 13.369 | 4.932 |
| 128K B | 0.10.0 | 18.140 | 13.240 | 346 |
| 128K B | 0.11.0 | 17.319 | 13.181 | 5.132 |

En un intento adicional de 128K B con 0.10.0, el monitor del laboratorio detuvo la corrida antes de la primera respuesta. Quedaban 234 MiB de compromiso y 6.379 MiB de RAM física libre. El límite preventivo del ensayo era 280 MiB. La tabla incluye la repetición completa. El corte fue una acción del monitor.

## Experiencias externas y siguientes pruebas

- [RTX 5080 con Qwen4 y OpenCode, prueba comunitaria](https://www.reddit.com/r/Qwen_AI/comments/1yhamb4/guide_qwen435ba3b_on_a_single_rtx_5080_16gb_32gb/). El autor reporta unos 450 tokens/s al reproducir 108 solicitudes en Fedora con 64 GB y la rama principal de Basalt. MTP fue un 2,5 % más rápido por token que DFlash 2 en esa sesión. Es una hipótesis para probar en Forja. El hardware anfitrión, la versión y la reproducción de tráfico difieren del chat en vivo. La reducción de reserva de VRAM se ensayó con la GPU sin pantalla.
- [Intercambios de expertos en una tarjeta de 16 GB](https://github.com/jesdga95/basalt/issues/278). En otra compilación y con una 5070 Ti, bajar de 96 a 12 intercambios mejoró la generación de 62,8 a 72 tokens/s. El resultado apoya medir la transferencia de expertos sin establecer un valor óptimo universal.
- [Ajustes en Windows con 0.11.0](https://github.com/jesdga95/basalt/issues/4720). En una 5060 Ti con CPU AVX2, reducir la participación de CPU en el procesamiento inicial produjo una mejora pequeña. El autor corrigió su referencia porque el servidor ya escalaba los intercambios según PCIe. Comparar siempre contra el valor automático observado.
- [Diagnóstico de uso de VRAM en una 5080 con Windows](https://github.com/jesdga95/basalt/issues/4175). El informe describe VRAM desaprovechada con 64 GB de RAM. El autor amplió el archivo de paginación sin recuperar rendimiento. Ese síntoma difiere del uso de unos 13.300 MiB del motor observado en Forja.
- [Cambios oficiales de 0.11.0](https://github.com/jesdga95/basalt/blob/main/docs/changelog/0.11.0.md). Las ganancias con SPEC 32 se midieron en generación estructurada predecible. Para decidir una migración interesa medir tareas completas con herramientas.

La [comparación posterior de MTP y DFlash 2](BASALT-MTP-5080.md) registra ocho corridas de la 0.11.0 en el chat de Forja. Incluye los cambios experimentales de precarga, herramientas y participación de CPU.
