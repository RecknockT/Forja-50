# Forja 50 · Etapas H a K sobre 0.5.61-dev

Se usaron copias temporales y pesos locales en una RTX 5080 de escritorio de 16 GiB y 32 GiB de RAM. La etapa G queda pendiente hasta disponer de una escena repetible en Warzone. Ningún resultado de escritorio permite afirmar una pérdida de FPS inferior al 5 %.

## H · Ajax como asistente personal

Con Ajax suspendido, las consultas directas de reloj y métricas locales sin adjuntos se resuelven con las funciones de Windows usadas por el chat. Las recomendaciones, el análisis y los documentos siguen la ruta habitual. Esta distinción también evita que la carga del modelo altere la propia medición de memoria. Un asistente detenido manualmente queda apagado.

En el primer ensayo del mini chat con la suspensión disparada desde su manejador, la hora tardó 4 ms, la RAM 28 ms, la VRAM 80 ms y los procesos 383 ms. El servidor siguió cerrado en las cuatro consultas. Se observaron 15.155 MiB de VRAM libre al terminar. Luego Ajax ordenó dos actividades proporcionadas por el usuario en 4,84 s y, en otra reactivación, extrajo correctamente las 16:35 de un PDF generado para la prueba. La organización de actividades usa texto de la conversación, sin acceso a un calendario externo.

| Pregunta con el asistente suspendido | 0.5.61-dev | Candidata |
|---|---:|---:|
| ¿Qué hora es? | 2.571 ms | 4 ms |
| ¿Cuánta RAM libre tengo? | 2.581 ms | 28 ms |
| VRAM | 2.644 ms | 80 ms |
| ¿Qué procesos tengo abiertos? | 2.942 ms | 383 ms |

Una medición por pregunta y variante desde el envío hasta la respuesta completa. Para la versión anterior se volvió a suspender el motor entre preguntas. En las cuatro consultas había vuelto a cargar 5.469 MiB de RAM residente y la VRAM libre había bajado a 9.332 MiB. La candidata mantuvo el proceso cerrado durante la serie. Se excluyeron los datos privados del informe.

### Ciclo real de suspensión

Se dejó el mini chat sin actividad durante 30 minutos completos. El temporizador cerró el proceso, cuya RAM residente era de 5.951 MiB. Entre la última respuesta y la suspensión la VRAM libre pasó de 9.218 a 15.155 MiB, una diferencia de 5.937 MiB en el equipo. La RAM libre pasó de 18.674 a 24.835 MiB. Otros procesos pueden influir en esas diferencias.

Sin reiniciar el servidor, las mismas cuatro consultas tardaron respectivamente 4, 27, 78 y 383 ms. La solicitud de ordenar las actividades reactivó Ajax, con primer texto a los 2,861 s y respuesta correcta completa a los 3,068 s. Tras una segunda suspensión provocada por la prueba, volvió a leer las 16:35 del documento. La copia temporal se cerró al terminar.

### Experimento descartado

Diez rondas por variante con GPU y RAM, alternando el orden. Se hicieron dos consultas, se comprobó el cierre tras suspender y se volvió a preguntar por el color del cielo. La caché del sistema pudo conservar los pesos, por lo que los resultados miden reactivación con uso reciente. No se vació la caché de Windows.

| Medición en segundos | 0.5.61-dev | Sin precalentamiento |
|---|---:|---:|
| Primer texto, mediana | 2,889 | 2,934 |
| Primer texto, peor | 3,058 | 2,970 |
| Respuesta completa, mediana | 3,179 | 3,196 |
| Respuesta completa, peor | 3,316 | 3,307 |

Se conserva el precalentamiento. El menor máximo observado no se tradujo en una mejora de la mediana.

## I · Qwen4 y Glimmer en programación

Se usaron cinco chats independientes por combinación, con el motor ya cargado y el mismo par de archivos en cada uno. Se alternó el orden de los motores entre contextos. El agente leyó copias de GromiGame.cs y VoiceTurn.cs y propuso dos líneas con límites distintos para el juego. El verificador exigió coincidencia exacta y herramientas sin errores. Escribió las propuestas aceptadas en copias descartables, comprobó los archivos y probó la lógica de las dos líneas contra una referencia fija. Ninguna salida libre del modelo se ejecutó. Los valores propuestos no se aplicaron al producto.

| Perfil | Aciertos | Mediana, s | Peor, s | Caída de RAM libre, MiB | Caída de VRAM libre, MiB |
|---|---:|---:|---:|---:|---:|
| Qwen4 estándar 96K | 5/5 | 3,842 | 4,708 | 15.216 | 14.066 |
| Glimmer alto 96K | 5/5 | 6,153 | 6,906 | 2.380 | 14.142 |
| Glimmer alto 128K | 5/5 | 6,152 | 6,809 | 2.489 | 14.130 |
| Qwen4 estándar 128K | 5/5 | 4,954 | 5,819 | 15.534 | 14.064 |

Los tiempos excluyen el arranque y la comprobación posterior. Las caídas máximas de memoria se calculan desde la primera muestra del sistema y pueden incluir actividad de otros procesos. La primera carga coincidió con la verificación de una copia en disco. Los contextos indican capacidad configurada. El resultado compara una tarea acotada repetida, sin medir proyectos extensos ni escritura autónoma. Se mantienen los perfiles predeterminados.

Para repetir el ensayo con una compilación de desarrollo, usar [Verificar-LecturaChat.ps1](../scripts/Verificar-LecturaChat.ps1) con `-LecturaFija -CambioDoble`, `-Motor basalt10` o `-Motor glimmer -Alto` y `-ContextoK 96` o `128`. Indicar datos, aplicación y copia en SSD con los parámetros del script. El [verificador de dos archivos](../scripts/Verificar-CambioDoble.ps1) admite también la carpeta de informes de cada ejecución.

## J · Multimedia

ComfyUI comprueba el identificador de la petición antes de presentar progreso o adelantar una consulta al historial. Las señales ajenas, sin identificador o anteriores a la aceptación se ignoran. El historial del trabajo sigue confirmando el resultado. El sondeo sigue disponible si faltan señales. Falta medir dictado con voz real y generación con los modelos de imagen y video, ausentes de la instalación revisada.

En una sesión conjunta, Ajax respondió una lista para un picnic en 213 ms mientras Gromi procesaba una captura de Warzone. Se comprobaron 26 bajas y 16.179 de daño en unos 4,1 s mediante un canal de prueba privado, sin enviar mensajes a la comunidad. Se midieron los recursos libres del equipo en dos instantes, sin inferir los picos entre muestras.

| Estado | RAM libre, MiB | VRAM libre, MiB | Compromiso disponible, MiB |
|---|---:|---:|---:|
| Ajax y Gromi 4B cargados | 15.781 | 5.413 | 19.023 |
| Tras la consulta simultánea con visión | 13.958 | 1.980 | 14.204 |

Antes de cargar un tercer motor conviene medir cuánto tarda en liberarse la memoria visual. Este ensayo de escritorio no mide el impacto en una partida.

## K · Radeon experimental

Se rechazan contadores negativos o no finitos. Un valor superior a la capacidad se limita al total de la tarjeta antes de convertirlo a entero. Una consulta Vulkan cancelada de antemano no inicia el proceso de enumeración. El binario Vulkan detectó una RTX 5080 y una gráfica integrada AMD. Ninguna de ellas sirve para validar físicamente las RX 5700 XT, 9060 o 9060 XT.

Se probó la ruta interna de recuperación de la edición AMD con un perfil de tarjeta simulado y sin Radeon compatible disponible. El motor detectó la falta de Vulkan compatible, cargó Ajax real en CPU y respondió 08:45 al sumar 45 minutos a las 08:00. El ensayo aisló la recuperación del motor y no pasó por el filtro de hardware del instalador.

Ambas ediciones compilaron sin errores ni advertencias en una copia aislada de la versión publicada con los cambios del motor. Pasaron los controles de edición y 184 pruebas automáticas. La etapa G, las pruebas con hardware AMD compatible y los ensayos multimedia con pesos siguen pendientes.
