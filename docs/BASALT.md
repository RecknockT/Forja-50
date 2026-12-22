# Qwen4 en RTX 50

El perfil automático usa [Basalt 0.10.0](https://github.com/jesdga95/basalt/releases/tag/v0.10.0) y un [archivo NVFP4 de 34,4 GB](https://huggingface.co/jesdga/Qwen4-35B-A3B-Basalt/tree/e986e975935d96b01f491dd9f9bf4ca9dce112d5). El motor lee la tabla de embeddings directamente del SSD, usa KV INT8 y DFlash 2 con hasta ocho borradores. El límite de 8 GiB se aplica a la memoria residente de expertos. El proceso también necesita memoria para trabajar.

## Modelos de programación en RTX 50

Qwen4 original sigue como predeterminado. Con la IA detenida, en **Modo del motor** podés elegir [Qwen4 Uncensored](https://huggingface.co/hoidhxd/Qwen4-35B-A3B-Uncensored-Basalt), una variante comunitaria. Revisá las condiciones del modelo antes de prepararlo. La descarga es independiente (34,4 GB). También podés seleccionar el archivo local con **Usar modelo ya descargado**. Cada variante conserva su propia ruta y se comprueba con SHA-256. Cambiar de variante conserva el contexto y los permisos de herramientas.

## Prueba de contexto y memoria en 0.4.66-dev

Con la IA preparada y detenida, elegí un contexto y pulsá **Probar memoria**. El motor procesa una imagen con un número aleatorio y un registro sintético con tres claves. La prueba usa Basalt directamente, sin abrir OpenCode ni leer archivos del proyecto. Al finalizar se detiene el proceso de prueba. Podés cancelarla en cualquier momento.

El informe local de **Diagnóstico y registros** muestra los tokens reales, el tiempo de consulta, los picos de uso de todo el equipo y los mínimos libres. Para aprobar se exige al menos el 90 % del contexto, las claves en orden y el número correcto. Se solicitan muestras cada 100 ms y se interrumpe la prueba por debajo de 768 MiB de VRAM o de 2 GiB de RAM libres. Puede haber picos entre muestras. El objetivo de 500 MiB libres no está garantizado en otros trabajos.

En RTX 50 con 64 GB o más, probá primero 192K y después 256K. Son experimentales y están pendientes de validación física. Si Windows no informa la capacidad instalada, se admiten desde 62 GiB utilizables para contemplar la memoria reservada por hardware. Ambos perfiles piden 36 GiB libres de RAM como umbral preventivo y mantienen el mínimo de 14.000 MiB libres de VRAM. Basalt reserva 1.536 MiB, conserva 131.072 posiciones KV en GPU y usa RAM para el resto, con PLE en RAM y hasta 16 GiB de expertos en RAM. La visión es dinámica y la voz se deshabilita desde 128K.

## Visión dinámica en 0.4.65-dev

Forja activa la visión dinámica en Basalt a 96K y 128K. En una RTX 5080 con 32 GB de RAM y contexto de 131.072 tokens, se probaron adjuntos sintéticos mediante la API local de OpenCode 2.6.6. Con un historial de 8.800 eventos repartido entre mensajes, ambas consultas superaron los 120.000 tokens y recuperaron las tres claves de control.

| Adjunto | Resultado | Tiempo |
| --- | --- | ---: |
| Captura de Python | Identificó la división por cero en la línea 3 y propuso controlar la lista vacía | 17,03 s |
| PDF escaneado | Leyó el lote, detectó la fila que requería inspección y calculó 392 unidades | 18,52 s |

En el conjunto de pruebas, incluidas consultas directas a Basalt, se registraron hasta 15.367 MiB de VRAM y 29.078 MiB de RAM en uso en todo el equipo. El mínimo observado fue de 936 MiB de VRAM libre. El margen depende de las demás aplicaciones.

Conviene dividir registros extensos y verificar las cuentas. OpenCode recortó un mensaje de más de 200.000 caracteres. En otra prueba con 129.233 tokens de entrada, al combinar la captura y el PDF en una consulta directa, Qwen omitió una resta y respondió 420 en lugar de 392.

## Comparativa del 21 de diciembre de 2026

RTX 5080 de escritorio, 32 GB de RAM, SSD y Basalt 0.10.0 con 131.072 tokens de capacidad. Se usaron 8 GiB para expertos, reserva de 1.050 MiB de VRAM, ocho borradores, lectura directa y 2.048 tokens de razonamiento. Cada perfil consultó una herramienta de prueba y generó una solución por tarea. Se ejecutaron 100 casos por solución. Los tiempos de código excluyen el arranque y la consulta de la herramienta.

| Pesos | Borrador | KV | Cola /100 | Vuelos /100 | Código, cola + vuelos (s) | Contexto (s) | VRAM libre mínima (MiB) |
| --- | --- | --- | ---: | ---: | ---: | ---: | ---: |
| NVFP4 | DFlash 2 | INT8 | 100 | 100 | 12,25 | 9,61 | 1.143 |
| NVFP4 | MTP | INT8 | 100 | 100 | 16,11 | 10,41 | 1.011 |
| NVFP4 | DFlash 2 | K8V5 | 14 | 100 | 14,42 | 12,22 | 1.121 |
| NVFP4 | MTP | K8V5 | 100 | 100 | 13,05 | 12,47 | 1.126 |
| STQ 4.0 | DFlash 2 | INT8 | 8 | 100 | 12,88 | 13,95 | 1.144 |
| STQ 4.0 | MTP | INT8 | 23 | 100 | 18,49 | 14,19 | 1.151 |
| STQ 4.0 | DFlash 2 | K8V5 | 100 | 100 | 11,95 | 17,14 | 971 |
| STQ 4.0 | MTP | K8V5 | 17 | 100 | 21,08 | 18,64 | 1.140 |

Todos recuperaron tres claves con 125.674 tokens de entrada. NVFP4 con DFlash 2 e INT8 fue el más rápido en esa prueba. Sus picos de equipo completo fueron 15.160 MiB de VRAM y 28.969 MiB de RAM, muestreados cada 50 ms. El margen depende de las demás aplicaciones. En otra tanda con 5 GiB para expertos todas las soluciones de cola pasaron los 100 casos. Las muestras no permiten generalizar la calidad de cada cuantización.

### Voz y OpenCode 2.6.6 a 96K

Con NVFP4, DFlash 2 e INT8 se probaron dos turnos en el mismo chat con el visor WebView2 y los componentes de Forja en una ventana de prueba aislada. Whisper transcribió dos muestras generadas localmente sin abrir el micrófono. Qwen recordó el color de la primera respuesta en la segunda. Estilo JARVIS reprodujo ambas respuestas y el controlador volvió a habilitar el siguiente turno. El equipo alcanzó 15.140 MiB de VRAM y 27.531 MiB de RAM en uso. Quedaron al menos 1.163 MiB de VRAM y 4.378 MiB de RAM disponibles. Esta prueba corta no mide el consumo con el contexto lleno.

## Prueba local del 17 de diciembre de 2026

Basalt 0.8.0 en RTX 5080 de escritorio con monitor conectado, 32 GB de RAM y OpenCode 1.19.6. Dos turnos por sesión. El primero asignó una clave y el segundo pidió recuperarla después de añadir registros sintéticos. Se midió la memoria del equipo completo cada 100 ms desde el inicio de la prueba hasta el cierre del motor. Los valores son máximos observados y pueden variar con otros procesos.

| Perfil | Tokens totales del segundo turno según OpenCode | RAM máxima | VRAM máxima | RAM libre mínima | VRAM libre mínima |
| --- | ---: | ---: | ---: | ---: | ---: |
| Basalt 96K con voz | 89.125 | 28.839 MiB | 15.214 MiB | 3.069 MiB | 1.088 MiB |
| Basalt 128K con texto | 120.502 | 28.997 MiB | 15.189 MiB | 2.911 MiB | 1.113 MiB |

Ambas sesiones recuperaron la clave. En 96K, Whisper transcribió dos grabaciones y Qwen3-TTS generó audio PCM de ambas respuestas en CPU, manteniendo el sintetizador cargado entre turnos. La prueba usó la API local de OpenCode y los componentes de Forja sin activar el micrófono ni reproducir audio en los parlantes. Los recuentos incluyen caché, razonamiento y salida.

En una prueba previa con asignación automática y voz a 128K, la protección de RAM de Basalt interrumpió el segundo turno. Forja desactiva la voz a 128K y permite volver a usarla al seleccionar un contexto menor. Se cambiaron tanto el presupuesto de memoria como la carga de voz, por lo que estos resultados no permiten atribuir la diferencia solo al contexto.

El respaldo llama.cpp b13435 con MTP completó una prueba corta a 96K con dos turnos de voz. Recuperó la clave con 8.176 tokens totales y dejó al menos 954 MiB de VRAM y 2.765 MiB de RAM libres. La carga fue menor que en las pruebas largas de Basalt.

La RTX 5070 Ti sigue pendiente de prueba física. La RTX 3090 conserva KVMem sm86.
