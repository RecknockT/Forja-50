# Ajax 9B · Inicio, Visión y texto progresivo

[Mapa](MAP.md) · [Mediciones por ronda](ajax-etapa-a.csv)

## Qué cambió

- El modelo, el adaptador y el proyector usan la verificación inteligente de Forja. Tras una lectura SHA-256 correcta se compara la identidad del archivo, sus marcas de modificación y muestras del contenido. Si falta evidencia se repite el cálculo completo. La comprobación rápida no equivale a recalcular el SHA-256. En Asistente → Ajustes avanzados → Verificar archivos de Ajax se puede forzar la lectura con el motor detenido, sin descargar Visión. El arranque solapa la revisión de pesos con la preparación de componentes cuando ya están presentes.
- El motor visual permite consultas de texto y se conserva durante 45 segundos desde la última respuesta visual si hay margen. El control periódico del escritorio lo retira entre turnos ante juego, vencimiento o presión de memoria (menos de 2.048 MiB de VRAM o 3.072 MiB de RAM física o de margen de compromiso). El cambio puede demorarse hasta el siguiente muestreo o hasta terminar la respuesta. Se conserva la comprobación de recursos del motor al cambiar de perfil.
- El PDF adjunto reutiliza los bloques preparados en memoria. Se puede pedir «Página 2: ¿cuál es el destino?» para procesar solo esa hoja. Sin indicación explícita se mantiene la cobertura del documento. La imagen se puede volver a analizar para responder otra pregunta. No se almacena una respuesta fija ni se persiste el PDF.
- El mini chat muestra texto progresivo mediante SSE. Se actualiza al primer fragmento y luego a intervalos de unos 50 ms. Solo la respuesta completa queda en el historial. El contenido web y los PDF esperan las comprobaciones finales. Se conservan el modelo, adaptador, contexto de 8K y límites de generación.

## Comparación en RTX 5080 de 16 GB y 32 GB de RAM

Referencia 0.5.51-dev (e8eb495) y candidato local. Tres rondas consecutivas por variante en orden, primero referencia y luego candidato, con el núcleo real de Forja, perfil automático, sin juego y sin red para las consultas. Mismos archivos y equipo. Cada ronda abre el motor, usa historial vacío en cada pregunta y lo detiene al final. Los tiempos parten de la llamada a Ajax, con el adjunto ya leído. No incluyen abrir el selector de archivos ni el repintado de la ventana.

| Caso | Referencia | Etapa A |
|---|---:|---:|
| Reinicio, media de rondas 2 y 3 | 18,560 s | 8,744 s |
| Primer texto, mediana | 1,534 s | 0,193 s |
| Texto completo, mediana | 1,534 s | 1,548 s |
| Primera imagen, mediana | 8,477 s | 3,685 s |
| Segunda imagen, mediana | 8,407 s | 0,446 s |
| Escaneo con Visión activa en el candidato | 8,458 s | 0,497 s |
| Repregunta sobre el escaneo | 8,437 s | 0,477 s |
| PDF mixto | 8,500 s | 0,563 s |
| Tabla de texto | 0,369 s | 0,283 s |
| Clave en la página 9 | 0,900 s | 0,877 s |

El primer inicio de referencia (168,914 s) incluyó extracción de componentes y lecturas iniciales de disco. El primer inicio candidato (6,067 s) encontró los motores preparados y verificó los pesos. Se excluyen ambos del cálculo de reinicio. La caché del sistema y el orden de ejecución pueden influir. Las tres rondas no predicen todas las condiciones de uso.

Muestreo cada 200 ms aproximadamente. Se sumó el conjunto de trabajo del proceso de prueba y llama-server, que puede incluir páginas compartidas. La VRAM corresponde a la placa completa según nvidia-smi, con 839 MiB al inicio. Los máximos observados en la serie fueron 6.087 frente a 6.198 MiB de RAM y 7.982 frente a 8.008 MiB de VRAM global. En el CSV se incluye un margen de 350 ms al terminar cada operación para capturar la muestra de salida. El último valor de VRAM se tomó dentro de ese margen.

Tras la segunda imagen la VRAM quedó en 6.662 frente a 7.960 MiB. En una prueba de vencimiento, al consultar el presupuesto cada segundo, el cambio se inició 45,98 s después de la última respuesta visual. Volver al modo de texto llevó 2,79 s y dejó 6.662 MiB. El escritorio consulta periódicamente y puede iniciar el cambio algo después. La espera para recargar texto es el costo de liberar Visión.

## Controles de calidad

Usar los documentos de [AjaxPdfSamples](../tests/MiIALocal.Tests/AjaxPdfSamples.cs). En orden, generar números 1–40, leer pedido 7824 y Rosario en el JPEG de la página escaneada, identificar el círculo rojo, leer el mismo pedido en PDF, preguntar por color y ciudad sobre ese adjunto, cruzar precio de peras 410 con Rosario, obtener 37 manzanas y precio 850, buscar 9187 al final de ocho páginas de relleno y una de cierre, y responder «listo». Ambas variantes cumplieron los 27 controles por turno (9 por ronda). Esto comprueba exactitud en la muestra, no equivalencia general.

En una sesión separada con el mini chat WPF, la comprobación manual tardó 3,32 s. El primer fragmento se vio a 239 ms, el texto terminó a 1,586 s y se verificaron cancelación, recuperación y dos consultas sobre la tabla. No se midieron FPS ni se reprodujo presión real de memoria durante una partida.

## Otros perfiles

Control funcional adicional con el candidato, una pasada por perfil. En un PDF mixto se pidió la cantidad de manzanas de la página 1, se canceló una carga de Visión y se preguntó por el destino y el número de pedido de la página 2. Ambos perfiles conservaron el motor y contestaron 37, Rosario y 7824. El primer escaneo tras cancelar tardó 22,97 s en mixto y 26,81 s en CPU. La repregunta tardó 12,71 y 23,66 s respectivamente. Son datos del candidato sin comparación base para estos dos perfiles. El proyector en CPU todavía puede tener que interpretar los píxeles en cada consulta.

Pasaron 171 pruebas automatizadas, incluidas la verificación manual e invalidación de archivos, la interrupción de SSE, la selección de páginas, los umbrales de memoria y el bloqueo de respuestas parciales sin validar. La transición por escasez de VRAM se comprobó con una lectura simulada de 100 MiB. La cancelación y el retorno a texto también se probaron con Ajax real.
