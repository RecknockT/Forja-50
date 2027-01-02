# Forja 50 · Etapas A a F

Comparación local con 0.5.60-dev en una RTX 5080 de escritorio de 16 GiB y 32 GiB de RAM. Perfiles temporales con pesos ya existentes. Sin publicación, instalación ni cambios en Windows. Las mediciones de memoria libre incluyen el resto del sistema.

## A · Ajax

Se acortó la espera entre consultas de disponibilidad durante los primeros cuatro segundos del servidor local. En juego el proceso tiene prioridad inferior a la normal y conserva el límite de CPU y dos hilos. Sigue suspendiéndose después de 30 minutos. En cada ronda se comprobó el intervalo configurado y se invocó el mismo manejador de suspensión, se confirmó el cierre del proceso y se envió un mensaje desde el mini chat. La [prueba anterior de 30 minutos](AUDITORIA-060.md) cubre el intervalo completo.

Cinco rondas alternadas por versión con GPU y RAM, objetivo de 8 GiB, sin juego. Se preguntó en español por el color del cielo. Todas las respuestas al despertar explicaron la dispersión de la luz. Son tiempos con pesos recientemente utilizados. El ensayo compara el conjunto de cambios, incluido llama.cpp.

| Medición en segundos | Anterior, mediana | Candidata, mediana | Peor anterior | Peor candidata |
|---|---:|---:|---:|---:|
| Servidor listo al reactivar | 2,720 | 2,592 | 2,734 | 2,952 |
| Primer texto al reactivar | 2,973 | 2,859 | 2,982 | 3,204 |
| Respuesta al reactivar | 3,324 | 3,132 | 3,351 | 3,505 |
| Primer texto con motor activo | 0,094 | 0,095 | 0,096 | 0,096 |

La mediana del primer texto mejoró un 3,8 %. El peor caso empeoró. Tras reactivar, la mediana de RAM residente del motor fue 5.960 frente a 5.962 MiB y la de VRAM libre fue 9.199 frente a 9.199 MiB. Al suspender la candidata quedaron 15.137 MiB de VRAM libre de mediana. No se midieron FPS ni percentiles bajos en Warzone.

Como referencia, en CPU sin juego se hicieron dos rondas por versión. El primer texto al reactivar llegó en 6,26 y 6,18 s antes, frente a 6,05 y 6,21 s después. Las respuestas completas tardaron 9,82 y 9,38 s antes, frente a 9,48 y 10,08 s después. La diferencia es pequeña y variable. No corresponde atribuir al perfil de juego los resultados de CPU sin juego.

## B · Preparación y almacenamiento

Se comprueban los hashes de la instalación antes de buscar el ZIP. Si falta un archivo o no coincide se vuelve a la ruta de reparación. El marcador solo permite estimar la descarga en Ajax. Las pruebas cubren ZIP ausente, cancelación y reparación. La DLL mayor de CUDA tiene dos identificadores de archivo distintos en el mismo volumen. Se mantienen las copias independientes para evitar que una reparación afecte a los dos perfiles. No se borraron cachés del usuario.

La última repetición de Gromi con el directorio de descargas vacío y la red de descarga bloqueada inició 4B con visión en 16,67 s. Conservó el resultado de ambos marcadores en 4,74 y 1,80 s. La caché estaba caliente y el tiempo de inicio no es comparable con el de una instalación inicial.

## C · Componentes

Se fijaron llama.cpp b13895 para CPU, CUDA 13.5 y Vulkan, SharpCompress 0.51.0 y regex 2027.1.1. Se conservaron las variantes históricas explícitas. Se verificaron los archivos descargados y la importación de regex en el Python de prueba. La comparación de programación conserva Basalt 0.10.0 y el razonamiento de cada perfil.

## D · Programación desde el chat de Forja

Cada fila es una ejecución en SSD por perfil con una copia de GromiGame.cs y dos lotes de imágenes. El chat tuvo que usar herramientas, identificar el proceso y el límite de CPU y leer las capturas con coincidencia exacta. Los tiempos de consulta excluyen el arranque. El tiempo hasta el chat es la primera muestra con el indicador de chat visible. Las caídas máximas de memoria libre se calculan desde la primera muestra, por separado. El contexto es la capacidad configurada.

| Perfil | Chat visible, s | Lectura, s | Imágenes, s | Código en imágenes, s | RAM, MiB | VRAM, MiB | Compromiso libre mínimo, MiB |
|---|---:|---:|---:|---:|---:|---:|---:|
| Qwen4 estándar 96K | 45,47 | 3,32 | 3,12 | 4,02 | 16.148 | 14.049 | 2.391 |
| Qwen4 estándar 128K | 45,35 | 3,74 | 3,02 | 4,63 | 15.991 | 14.038 | 2.275 |
| Glimmer alto 96K | 25,32 | 5,92 | 5,32 | 6,04 | 4.141 | 14.166 | 12.058 |
| Glimmer alto 128K | 20,98 | 5,90 | 4,40 | 5,89 | 3.813 | 14.165 | 12.224 |

Los cuatro perfiles pasaron las tres consultas. Un intento adicional de Qwen4 96K en disco mecánico agotó el tiempo y quedó fuera de la comparación en SSD. La caché de archivos y otros procesos pueden alterar la memoria disponible. No se modificaron los mínimos ni la selección predeterminada.

En otra sesión se pidió cambiar el límite durante el juego de 180 a 150. El agente tuvo permisos de lectura. El ensayo verificó la línea propuesta carácter por carácter y solo entonces escribió y comprobó una copia temporal. Qwen4 tardó 7,50 s y 4,02 s en 96K y 128K respectivamente. Glimmer tardó 5,99 s y 5,91 s. Las cuatro respuestas fueron exactas y no hubo errores de herramientas. Es una propuesta de una línea, sin prueba de edición autónoma de varios archivos.

Para repetirlo, usar [Verificar-LecturaChat.ps1](../scripts/Verificar-LecturaChat.ps1) con la compilación de desarrollo y perfiles temporales. Seleccionar cada motor y contexto, con `-Alto` solo para Glimmer. En una sesión usar `-LecturaFija -LecturaProyecto -Imagenes -CapturasCodigo` y en otra `-LecturaFija -CambioLinea`. Usar `-CopiaFria` para apuntar a los pesos en SSD.

## E · Gromi

La validación JPEG usa un búfer reutilizable, acota la lectura a los bytes escritos y lo limpia al devolverlo. En 100 validaciones consecutivas con el búfer preparado, las asignaciones del hilo bajaron de 116.391.200 a 0 bytes y el tiempo de 77,05 a 14,70 ms. Esto mide exclusivamente la validación.

En un canal local de prueba con Qwen3 4B y visión, los ejemplos de canal y privado dieron los mismos cuatro jugadores, 22.895 puntos, 26 bajas y 16.179 de daño. La primera imagen pasó de 5,68 a 4,07 s y la segunda de 1,61 a 1,30 s. El cálculo de control dio 17 antes y después de la visión. Una pasada por versión, sin envío a la comunidad ni acceso al ranking. El orden y la caché impiden atribuir la diferencia a un único cambio.

En CPU, 4B devolvió exactamente los tres datos de control de memoria y cálculo. Sin instrucciones de sistema, 1,7B añadió explicaciones tanto con b13880 como con b13895. Con la instrucción anterior de Gromi añadió un punto final en ambos motores. Se precisó el formato cuando el usuario pide solo un dato. Con esa instrucción y b13895 devolvió exactamente las tres respuestas esperadas en orden, «Bruma», «17» y «Bruma». Este ensayo usó temperatura cero.

## F · Multimedia y segundo plano

ComfyUI libera antes el esquema de nodos y puede consultar el historial al recibir el aviso de finalización. Conserva la comprobación del trabajo solicitado y el sondeo de respaldo cada segundo. El dictado limita los hilos durante el juego y comprueba la cancelación antes del trabajo. En bandeja, con los motores inactivos o Ajax suspendido, la consulta de memoria pasa de cada 4 a cada 20 segundos. Al restaurar se solicita una lectura inmediata.

La compilación completa de NVIDIA pasó 182 pruebas, entre ellas las de señales de finalización, hilos de dictado, archivos y cancelación. La compilación y los controles de edición AMD cubren perfiles, motor, memoria y actualizador. Falta medir la generación real de imagen y video, la precisión del dictado, el uso simultáneo durante una partida y el rendimiento físico en AMD.

## Plan después de 0.5.61-dev

1. **Warzone y Ajax.** En la galería de tiro con cámara fija, alternar tres rondas por estado con Ajax apagado, en reposo, generando texto y leyendo una captura. Registrar FPS medios, 1 % bajo, RAM, VRAM y latencia. Exigir una pérdida media inferior al 5 % frente al juego solo. Si se supera, revisar competencia por CPU y GPU antes de aumentar el presupuesto.
2. **Reactivación.** Comparar diez ciclos por perfil con caché fría y caliente por separado. Incluir el paso de escritorio a juego y la vuelta. Registrar mediana, peor caso y tiempo hasta el primer texto. Comprobar los 30 minutos completos, cancelación, adjuntos y ausencia de mensajes duplicados. Revisar el peor caso de GPU antes de cambiar los valores predeterminados.
3. **Programación.** Repetir cinco veces por modelo y contexto una edición de varios archivos en un proyecto descartable con pruebas. Alternar el orden, medir hasta la primera edición correcta y contar errores y reintentos. Mantener los perfiles actuales hasta comparar aciertos, latencia y memoria en igualdad de condiciones.
4. **Multimedia y convivencia.** Medir dictado en español con el mismo audio, imagen y video con semilla fija, cancelación y recuperación. Repetir con Ajax y Gromi activos. Verificar archivos completos, devolución de memoria y que cada señal de finalización corresponda al trabajo correcto.
5. **AMD experimental.** Al disponer de cada Radeon compatible, probar instalación, actualización, selección Vulkan, visión y recuperación por CPU. Registrar resultados por tarjeta y memoria. Conservar el estado experimental hasta validar hardware real.
