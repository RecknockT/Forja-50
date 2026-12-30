# Chat adaptativo de Gromi

El chat puede analizar imágenes adjuntas con el modelo visual. No puede buscar en Internet ni abrir enlaces. Podés consultar las [pruebas de texto y visión y el alcance de la conexión local](ACTUALIZACIONES-2026-12-30.md#internet-en-el-chat-de-gromi).

En la barra superior, abrí **Gromi ▾** junto a **Ayuda** y elegí **Iniciar chat adaptativo**. En Gromi seleccioná **Forja 50**. Dejá la IA principal apagada al jugar. El menú muestra el estado y permite cancelar el inicio o detener el chat. Se inicia a pedido en cada sesión y se detiene al cerrar Forja.

- **Permitir GPU fuera del juego** está activado de forma predeterminada para texto y visión.
- **Leer imágenes con Qwen3-VL** está desactivado al principio. Detené el chat adaptativo antes de cambiar estas preferencias.
- **Permitir GPU para imágenes al jugar** se activa por separado. El texto sigue en CPU. Si notás tirones, desmarcá esta opción.
- **Compartir IA principal** requiere que el modelo principal esté activo. Para volver al modo adaptativo, elegí **Dejar de compartir**.

Forja descarga los componentes según los necesita, hasta unos 4,31 GB en total. Los archivos verificados se reutilizan. Si hay componentes pendientes, al iniciar se pide autorización para las descargas, incluidas las del próximo cambio automático.

## Visión bajo demanda

Con ambas aplicaciones actualizadas, abrí **Gromi ▾**, activá **Leer imágenes con Qwen3-VL** y elegí **Iniciar chat adaptativo**. La primera preparación agrega 1,93 GB de descarga de [Qwen3-VL 2B y su proyector](https://huggingface.co/unsloth/Qwen3-VL-2B-Instruct-GGUF/tree/8dcb98e52a1d1d02dce9249e5ab15bae8121c666). Los archivos quedan en disco. El modelo de texto permanece cargado.

| Dónde | Cómo se usa |
|---|---|
| Canal | Adjuntá la imagen al mensaje que menciona al agente o responde a uno de sus mensajes. Incluí la pregunta en el mismo mensaje. |
| Mensaje privado | Un remitente permitido puede enviar una imagen cifrada al agente. Se solicita una descripción. Se excluyen archivos e imágenes de una sola vista. |

El cliente de Gromi envía al canal local una copia JPEG de hasta 2560 píxeles por lado, 1.350.000 píxeles en total y 800.000 caracteres incluida la codificación. En una animación se toma una imagen estática. Para conservar el detalle en canales también hay que actualizar el servidor de Gromi. Una vista previa antigua de 640 píxeles puede perder texto pequeño. Actualizá Forja antes que el cliente de Gromi, ya que las versiones anteriores de Forja rechazan imágenes de más de 640 píxeles por lado.

Para consultas de marcador, puntaje, bajas o daño, Forja permite hasta 1344 tokens visuales y pide una tabla por jugador. Si hay columnas KILLS y ELIMINATIONS, interpreta «bajas» como KILLS. El análisis detallado puede tardar más y aun así confundir nombres y números. Para otras consultas se mantienen los 384 tokens visuales.

Forja exige nombres distintos y contrasta la suma de bajas y daño con la fila de totales. También comprueba el puntaje si está presente. Cuando aparecen asistencias y eliminaciones, comprueba que las bajas más las asistencias coincidan con las eliminaciones. Si falla, reintenta una vez con la misma imagen. Si sigue sin cerrar, informa que no pudo verificar el marcador. Estos controles no detectan todos los errores, por ejemplo dos jugadores con los valores intercambiados o un nombre mal escrito.

No se revisan imágenes de mensajes anteriores, direcciones externas escritas en el chat ni la pantalla del juego. Los mensajes siguientes solo conservan el contexto textual. La opción de compartir el modelo principal es independiente.

Para iniciar la visión se requieren 6.144 MiB de RAM libre y 3.072 MiB de margen de compromiso. Fuera del juego se intenta usar CUDA desde 4.608 MiB de VRAM libre y 5.120 MiB de margen de compromiso. Al jugar, con permiso y 4.608 MiB de margen de compromiso, se usan ocho capas en GPU desde 3.328 MiB de VRAM libre y el modelo completo desde 5.120 MiB. Si falta margen para CUDA o falla el motor acelerado se intenta usar CPU. Se mantiene la cuota de CPU durante el juego y se admiten hasta 512 tokens de salida para marcadores y 160 para otras imágenes.

El motor visual en GPU se reutiliza hasta 120 segundos sin uso fuera del juego y 30 segundos al jugar. Se descarga al cambiar de perfil o nivel de detalle, cancelar, detener el chat o detectar poca memoria entre solicitudes. En CPU se descarga al responder.

### Prueba de lectura de marcador en RTX 5080 con 32 GB

Se usó una captura de 2362 × 560 con cuatro jugadores, con las conversiones de canal y privado en un entorno local. Todas las lecturas completas coincidieron con la imagen, incluidas las 26 bajas y los 16.179 puntos de daño. El ensayo mide desde la solicitud local hasta la respuesta, sin transporte de red. La RAM es el pico residente combinado de ambos motores. La VRAM es la variación observada del adaptador y puede incluir cambios de otras aplicaciones.

| Perfil | Primera lectura | Reutilización | RAM MiB | VRAM adicional MiB |
|---|---:|---:|---:|---:|
| Sin juego, texto GPU y visión CPU | 42,59 s | — | 5.986 | 4.088 |
| Sin juego, ambos en GPU | 4,98 s | 0,85–0,86 s | 4.624 | 7.210 |
| Warzone, ocho capas en GPU | 84,76 s | — | 4.415 | 1.777 |
| Warzone, visión completa en GPU | 19,59–27,86 s | 7,73 s | 3.770 | 3.445 |

En la galería de tiro se mantuvo el texto de Forja abierto y se aisló la visión para evitar cargar dos veces el chat. PresentMon midió el proceso del juego durante la prueba. Los tres intervalos en reposo sumaron 94 s. Se combinaron los intervalos completos por perfil, incluyendo carga y generación. El 1 % bajo se calcula a partir de la media del 1 % de intervalos más largos.

| Perfil | FPS medios | 1 % bajo |
|---|---:|---:|
| Texto en reposo | 120,81 | 87,74 |
| Ocho capas | 116,52 | 67,38 |
| Visión completa en GPU | 119,41 | 81,79 |

La pérdida media fue del 3,6 % y 1,2 % respectivamente. El 1 % bajo cayó un 23,2 % y un 6,8 %. Son muestras de una sola escena con memoria disponible variable. El límite del 5 % no está garantizado en otras partidas ni en los cuadros más lentos. La prueba anterior de CPU con cuota de juego simulada agotó el plazo de 184 s. No se obtuvo una lectura completa de referencia con CPU en la galería.

## Alcance

- **1,7B · Juego** usa Qwen3 1,7B Q4_K_M con un hilo. Al detectar el juego, Windows limita cada motor local de Gromi (texto o visión) al 1,8 % de la CPU total. Es un máximo por proceso, sin reserva de CPU ni garantía de FPS. Forja ya no descarga ni ejecuta PresentMon. Se detecta Call of Duty por su proceso y otros juegos cuando Windows indica pantalla completa exclusiva Direct3D. Algunos juegos en ventana o sin bordes pueden pasar inadvertidos.
- **4B · GPU** usa Qwen3 4B Instruct 2507 Q4_K_M fuera del juego si la placa seleccionada es la primera y hay al menos 7.168 MiB libres de VRAM y 6.144 MiB de margen de compromiso. **4B · CPU** usa dos hilos si falta ese margen o falla la preparación de GPU. El cambio espera a que termine la respuesta en curso y, para volver a 4B, requiere 15 comprobaciones consecutivas sin juego. La primera descarga puede demorar el cambio.
- El chat admite una solicitud a la vez y no accede a herramientas ni al juego. Durante el juego limita cada respuesta a 256 tokens y fuera del juego a 512. El motor usa un contexto de 8.192 tokens. El puente limita la entrada a 7.200 bytes UTF-8, con margen por turno y hasta 2.048 bytes de instrucciones de Gromi. Prioriza los mensajes recientes. Un mensaje muy largo puede perder su inicio.
- Usa el mismo canal local de Windows que la opción de compartir el modelo. Otras aplicaciones del mismo usuario pueden consultar ese canal mientras está habilitado.
- Para iniciar se requieren 6.144 MiB de RAM física libre y 3.072 MiB de margen de compromiso. Son márgenes preventivos. El juego puede aumentar su consumo después del inicio.

Las mediciones anteriores son históricas. Consultá la [comparación del perfil adaptativo](GROMI-ADAPTATIVO.md) y las [pruebas de cuotas fijas](GROMI-RENDIMIENTO.md).

## Prueba histórica con 4B fijo y el juego abierto

Equipo con RTX 5080 y 32 GB. Se usó el puente de Forja con un nombre de canal aislado y un cliente de prueba que envía el formato de Gromi. Tres turnos en español cubrieron un saludo, recuerdo del nombre del equipo y consejos tras perder partidas. La prueba confirmó el cierre del servidor. Quedan pendientes una sesión desde la interfaz de Gromi y la comparación de FPS y tiempos de cuadro en una partida repetible.

| Medición | Resultado |
|---|---:|
| Muestras con el motor activo | 21 |
| Pico de memoria residente del servidor | 3.633 MiB |
| Máximo de memoria privada del servidor | 1.325 MiB |
| Mínimo de RAM libre en Windows | 7.073 MiB |
| Mínimo de margen de compromiso | 2.870 MiB |
| VRAM libre del equipo | 3.771–3.942 MiB |
| CPU media del proceso durante los turnos | 1,87 núcleos lógicos |
| Tiempo por turno, 126, 5 y 38 tokens generados | 11,11 s · 0,79 s · 3,86 s |

La memoria privada y la residente se superponen. El motor no apareció en el listado de cómputo de NVIDIA. El tiempo de cada turno incluye lectura y generación, con el modelo cargado. Son resultados de una sesión, sensibles a la carga del juego y la longitud de la salida.

En un ensayo previo, Qwen3 1.7B con el ajuste de memoria alcanzó 2.046 MiB residentes, pero repitió frases y añadió texto al pedirle solo el nombre del equipo. Se eligió 4B por la calidad del diálogo observada en estas pruebas breves.

## FPS en Call of Duty con el cliente de Gromi

Una segunda prueba usó el módulo original `client/src/agents/provider.rs` de Gromi, con `Chat::new` y `Preset::Forja`, las bibliotecas del agente y el canal local normal de Forja. Un ejecutable de prueba invocó ese código en segundo plano. La interfaz de Gromi instalada queda pendiente de validación. No hubo envío a contactos. El chat solicitó tres veces un relato de 300 palabras para sostener la generación durante toda la captura.

PresentMon 2.6.1 registró el proceso del juego en nueve intervalos de 12 s. El juego mantuvo el foco en todos los muestreos. El orden fue apagada, reposo y respuesta en las rondas 1 y 3, e inverso en la segunda. Se excluyó la carga del modelo. La escena de la partida varió entre intervalos.

| Estado | FPS 1 | FPS 2 | FPS 3 | FPS conjuntos | 1 % bajo | P99 por cuadro | Cuadros |
|---|---:|---:|---:|---:|---:|---:|---:|
| Motor apagado | 135,6 | 121,9 | 128,6 | 128,7 | 77,3 | 10,68 ms | 4.627 |
| Cargado en reposo | 133,7 | 130,9 | 128,4 | 131,0 | 83,7 | 10,32 ms | 4.709 |
| Generando en CPU | 99,1 | 98,7 | 102,4 | 100,1 | 55,8 | 15,35 ms | 3.598 |

Se usó la cadena de presentación principal. FPS conjuntos = 1.000 dividido por la media de `MsBetweenPresents` de los tres intervalos. El 1 % bajo usa la media del 1 % de intervalos más largos en esa misma fórmula. Se miden presentaciones del juego. El muestreo de foco y memoria se hizo cada 250 ms aproximadamente.

La diferencia en reposo entra en la variación observada entre escenas. Durante las respuestas se registró una caída del 22,2 % en FPS y del 27,8 % en el 1 % bajo frente al motor apagado. En los tres intervalos de generación quedaron al menos 8.275 MiB de RAM física disponibles. El tiempo ocupado de CPU por cuadro subió en las tres rondas y la GPU no mostró un aumento consistente de trabajo por cuadro. Estos datos son compatibles con competencia por CPU o ancho de banda de memoria, sin aislar la causa. Las respuestas cortas pueden acortar la duración del impacto.

## Repetición

Con el SDK de desarrollo del proyecto y los archivos ya descargados en una carpeta de datos aislada, ejecutar `dotnet run --project tests/MiIALocal.Tests -c Release -- --gromi-light RUTA_DE_PRUEBA`. La prueba puede descargar componentes faltantes. Usar una carpeta exclusiva, con el ZIP del motor en `downloads` y el GGUF en `models`. Medir por separado recursos globales y del proceso. La opción `--gromi` ejecuta las pruebas del protocolo y de límites sin descargar modelos.
