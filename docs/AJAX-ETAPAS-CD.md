# Ajax · Etapas C y D · Prueba local sin Warzone

[Datos de las 48 respuestas](ajax-etapas-cd.csv) · [Primera evaluación del historial](AJAX-ETAPA-C.md)

## Cambios

El contexto temporal acompaña al chat al cambiar de motor. Si la última respuesta excede el presupuesto y queda espacio, se incluye el principio y el final con una marca de omisión. La parte intermedia puede perderse. El presupuesto se mantiene en 8K de contexto del motor y 5.200 bytes de selección antes de descontar la consulta y adjuntos.

Las instrucciones fijas preceden al reloj. En conversación ordinaria se usa precisión de minutos para ayudar a reutilizar el prefijo. Las preguntas directas al reloj de Windows, las referencias explícitas a horas o segundos y la web conservan la precisión de segundos. Se solicita reutilizar el prefijo en el motor local. La caché puede invalidarse al cambiar el minuto o el historial. El perfil de juego conserva dos hilos, el límite de CPU del 6 % y cero capas en GPU. Una referencia genérica a «mi equipo» ya no basta para leer los procesos. Se puede pedir un diagnóstico explícito con /pc.

## Medición

RTX 5080 de 16 GB con 32 GB de RAM. Comparación de 9900c5b (0.5.53-dev) con el candidato local. Motor y pesos locales de Ajax 9B en copia aislada, sin búsquedas. Se llamó al núcleo real de Forja con salida progresiva. En el perfil de juego se forzó la selección al cargar el motor. Warzone estaba cerrado. No se midieron FPS ni se verificó la detección de una partida.

Tres rondas por variante y perfil, con historial nuevo por ronda y motor compartido entre rondas. Se preguntó por 19 peras menos 4, se descontaron otras 3, se pidió el nombre del equipo Zafiro y se volvió a preguntar por la cantidad final. Trabajo breve con resultados conocidos. Las medianas de 12 turnos por perfil incluyen la primera respuesta. Repetir preguntas favorece el uso de caché. El tiempo hasta el primer fragmento y el total excluyen arranque y repintado de la interfaz.

| Perfil | Primer texto antes / después | Respuesta antes / después | RAM en reposo antes / después | RAM pico antes / después | VRAM en reposo antes / después | VRAM pico antes / después |
|---|---:|---:|---:|---:|---:|---:|
| Automático GPU | 96 / 66,5 ms | 120,5 / 90,5 ms | 5465 / 5464 | 6110 / 6287 | 5823 / 5823 | 5975 / 5969 |
| Juego CPU | 10.133 / 2252 ms | 10.684,5 / 2856 ms | 5591 / 5590 | 5936 / 6141 | 0 / 0 | 0 / 0 |

Memoria en MiB. RAM del conjunto de trabajo del proceso del motor. VRAM global de la placa menos 839 MiB previos al inicio. Se muestreó al comenzar la respuesta y con intervalos de unos 300 ms más el costo de consultar la GPU. Pueden faltar picos breves. No es una medición exclusiva de pesos. El aumento de RAM pico fue de 177 MiB en automático y 205 MiB en juego.

En la primera ronda de juego los turnos tardaron 8043, 9944, 23.835 y 11.442 ms en la referencia y 8013, 2480, 2992 y 2897 ms después. El arranque se midió aparte. La primera apertura de GPU tras copiar archivos tardó 34,98 s. En una segunda prueba con archivos en caché el motor tardó 2,75 s antes y 2,77 s después. No se atribuye una mejora de arranque. La primera serie automática terminó sus 12 consultas y el control de exclusividad impidió abrir el segundo perfil mientras se cerraba el primero. Se ejecutó el perfil de juego por separado.

## Calidad y límites

Cada versión acertó 24 de 24 turnos de la serie y cuatro pruebas adicionales en GPU de cálculo de horario, orden numérico, filtrado estricto de daño y resumen de una reunión. En una prueba adicional de historial largo, la referencia pidió el texto anterior y el candidato recuperó Rosario y 7824 de los dos extremos. El candidato retuvo el nombre y la muestra de RAM al pasar de GPU a CPU y volver a GPU. El chat nuevo inició su medición independiente. Pasaron 177 pruebas automatizadas en copia aislada. Estos casos no garantizan precisión para todas las consultas.

## Pendiente con el juego

Medir en la galería de tiro con cámara, gráficos, resolución y límite de cuadros idénticos. Alternar controles sin Ajax, en reposo y respondiendo con ambas versiones. Separar la carga del juego de la medición estable y repetir cada condición. Comparar FPS y percentiles de tiempos de cuadro. El objetivo de pérdida máxima del 5 % frente a Ajax apagado permanece sin verificar.
