# Glimmer 1.5 en Windows nativo

Desde 0.5.38-dev el [perfil público](GLIMMER-PUBLICO.md) incluye el motor optimizado. Las referencias al laboratorio y al instalador anterior describen las pruebas históricas.

El port local conserva [varios puntos de recuperación y conversaciones en RAM](GLIMMER-RAM.md). Las cachés de texto e imágenes se vacían al detener el motor.

El [ensayo de reutilización](GLIMMER-REUTILIZACION.md) documenta el guardado adicional en RAM para entradas de texto de 65 536 a 98 304 tokens y la reducción de márgenes uniformes en las ampliaciones 4K. El archivo original se conserva.

## Visión adaptativa

El perfil optimizado de desarrollo elige el detalle por imagen en el servidor. En capturas con fondos uniformes y bordes de texto puede usar hasta 1536 celdas. Para imágenes grandes con pocos bordes definidos o fondos complejos reduce el presupuesto a 384. Es una heurística y puede perder letras sobre fondos fotográficos. El límite explícito `--image-max-tokens 1536` fuerza el presupuesto alto, sin obligar a ampliar imágenes pequeñas.

Para leer una sola captura 4K, pedí «leé por regiones». El chat agrega cuatro recortes PNG con 64 píxeles de solapamiento y conserva la imagen original. También se activa al pedir código, consola, terminal, tablas, documentos, transcripción o texto pequeño. Usá «sin recortes» para conservar solo la original. Se aplica a imágenes de lado mayor de al menos 3840 px, lado menor de al menos 1080 px y hasta 16 megapíxeles binarios. Con varios adjuntos o si se supera el límite de tamaño, se conservan los originales. Los recortes cuentan como adjuntos en el historial.

Consultá [comparación y memoria en 96K y 128K](VISION-ADAPTATIVA.md) y el [diagnóstico inicial](VISION-LECTURA.md).

## Selector de desarrollo

Compilar con `-p:ForjaDevelopment=true`. En Programación, con el entorno de Qwen4 preparado y el perfil estándar recomendado de RTX 50, Forja elige Glimmer en alto al abrir si encuentra el ejecutable y el paquete locales. Se recomiendan 128K y se conserva una elección manual de 96K para ahorrar VRAM. Automático usa 128K cuando hay memoria suficiente para iniciar Glimmer. Se requieren 14 600 MiB de VRAM y 19 456 MiB de RAM libres en ambos contextos. Ver la [comparación](GLIMMER-QWEN-RAM.md).

Con la IA detenida, **Modelo de programación** permite elegir Qwen4 con Basalt 0.10 para respuestas rápidas durante la sesión. **Mostrar modelos avanzados** incluye el candidato 0.12 cuando está disponible, los respaldos y la consola de Glimmer. Al reiniciar se vuelve a la recomendación. Si faltan los archivos de Glimmer se conserva Qwen4. El control de integridad manual comprueba el paquete seleccionado. Al iniciar se reutiliza la comprobación si coincide la huella guardada del archivo. Los perfiles de pruebas explícitos se mantienen independientes. En la 3090 sigue KVMem sm86. Los ensayos físicos corresponden a la 5080.

- Qwen4 con 0.12 usa el motor local de `artifacts/vision12/src`, el intérprete de 0.10 y configuración y caché propias en `artifacts/vision12/forja-run`. Ver [visión bajo demanda](BASALT-VISION.md).
- Glimmer usa `artifacts/muse-optimized/muse.exe` con el paquete local verificado, razonamiento alto y 15 borradores. Admite texto e imágenes. El selector no descarga archivos. El botón de consola abre ese mismo motor por separado.
- La [preparación al adjuntar](GLIMMER-PREPARACION.md) se activa en el chat de escritorio. La receta optimizada incluye los ejemplos directos y la liberación de anillos de borrador.
- [CMake](../build/muse-optimized.cmake) aplica sobre copias los ajustes de KV, procesamiento inicial, prefijos y visión. Las cinco fuentes modificadas se cotejaron con el ensayo de la 5080. El instalador queda fuera de esta integración.
- Validar por separado el ciclo completo de chat con herramientas, imagen, detención y regreso al motor instalado. Los ensayos de interfaz simulan las GPU y no cargan pesos. Quedan pendientes 192K y 256K.

### Prueba del chat con herramientas

**[Lectura y tres capturas en 128K](chat-vision-128.csv).** En las sesiones completas los tres motores leyeron el archivo y acertaron 16/16 campos. Los intentos incompletos se detallan abajo. Se midieron consultas cortas con capacidad de 128K, sin llenar la ventana. Una sesión completa por motor.

| Motor | Lectura | Visión completa | Procesamiento de imágenes incluido | Suma de consultas | VRAM libre mínima |
|---|---:|---:|---:|---:|---:|
| Qwen4 con Basalt 0.10 | 3,383 s | 2,687 s | 312 ms | 6,070 s | 1.076 MiB |
| Qwen4 con Basalt 0.12 | 3,330 s | 5,199 s | 1.594 ms | 8,529 s | 1.107 MiB |
| Glimmer alto | 5,689 s | 16,822 s | 13.062 ms | 22,511 s | 1.000 MiB |

En Glimmer la preparación inicial del codificador visual consumió 12,505 s del total. En 96K había tardado 0,335 s. No atribuir esa variación al tamaño de contexto sin controlar la caché del sistema y la lectura del paquete. En ambos contextos el mínimo de la placa fue inferior a 1 GiB con la interfaz abierta. El servidor descarta la KV elástica al cerrar cada solicitud mediante `RequestKv`. Liberarla otra vez antes de visión no recuperaría memoria adicional. Mantener la 0.10 como principal.

**Hipótesis sobre nombres de herramientas.** La [plantilla del port](https://github.com/stort0/muse/blob/9be3a836d6a3df722c59a47a205c8e7ac4eaba13/src/chat.cpp) indica que las funciones sin espacio de nombres se llaman directamente, pero ambos ejemplos usan nombres compuestos. El servidor emite el nombre en el evento inicial de cada llamada. Investigar ejemplos simples únicamente cuando todas las funciones se ofrecen sin espacio de nombres. Comparar errores, reintentos y tiempo hasta la respuesta correcta. No sustituir automáticamente nombres no declarados ni cambiar permisos. El fallo observado en una sesión no prueba la causa.

**Glimmer en 128K, primer intento.** El agente pidió `read.read`, recibió un error de herramienta inexistente y corrigió el nombre a `read`. Devolvió el contenido exacto en 7,325 s. Se registra como recuperación con un error y no como éxito limpio. La prueba se detuvo antes de adjuntar imágenes. Mantener este intento separado de las series completas. La comprobación de respuestas multilínea ya compiló en desarrollo.

**Corrección del evaluador en 128K.** La primera sesión de Basalt 0.12 entregó los 16 campos correctos en cinco líneas. El evaluador leyó únicamente el primer párrafo, que contenía el corchete de apertura. La comparación independiente con la base de prueba detectó la discrepancia. Ahora se unen todos los párrafos de la respuesta final antes de interpretar el JSON. Se verificó la extracción en Node con las cinco líneas originales. Excluir la sesión discrepante del CSV y repetir con la prueba corregida.

**[Lectura seguida de tres capturas en 96K](chat-vision-96.csv).** Una sesión nueva por motor en la RTX 5080. El archivo se leyó correctamente en los tres casos. Tiempo acumulado desde el envío de cada consulta, sin incluir arranque ni verificación de pesos. Se cuentan 16 campos visuales, con la lista de extensiones como un campo.

| Motor | Lectura + visión | Campos con tipo y valor exactos | VRAM libre mínima observada |
|---|---:|---:|---:|
| Qwen4 con Basalt 0.10 | 5,18 s | 12/16 | 1.098 MiB |
| Qwen4 con Basalt 0.12 | 9,13 s | 16/16 | 1.067 MiB |
| Glimmer alto | 11,22 s | 15/16 | 1.017 MiB |

La 0.10 reconoció todos los valores. Devolvió los cuatro enteros como cadenas JSON, incluidos el porcentaje y el límite en MB que se pidieron como enteros. Realizó una operación de lectura frente a dos de los otros motores. La 0.12 fue la única que cumplió la estructura exacta en esta tanda. El resultado no basta para recomendar el cambio de motor. Reproducir con `Verificar-LecturaChat.ps1 -Imagenes` y ejecutar `scripts/resumir_chat_vision.py <nuevo.csv> <carpetas-de-prueba>`. El resumen abre en modo de lectura la base aislada, coteja la respuesta final con el informe y exporta solo métricas. Los mínimos de VRAM son muestras de la placa y pueden omitir picos.

**Regresión visual con agente en 96K.** Glimmer leyó el archivo en 5,498 s con dos operaciones correctas. La consulta de tres capturas tardó 5,724 s y la respuesta guardada por el agente omitió «RTX» en «RTX 5080». Los otros 15 campos de primer nivel dentro de los tres arrays coincidieron. Se conserva el fallo de igualdad exacta. La codificación CUDA de las tres imágenes tardó 785,2 ms. El mínimo de CUDA registrado entre imágenes fue de 1.032,8 MiB, pero la placa llegó a 1.017 MiB libres en la muestra de 75.562 ms desde el inicio del ensayo. Quedó 7 MiB por debajo de la meta. Repetir antes de atribuir el cambio de respuesta al agente. No promover el perfil por los resultados del servidor aislado.

**[Comparación de lectura en 96K](chat-lectura-96.csv).** En la 5080, una lectura por motor, dos operaciones sin errores y respuesta exacta en los tres casos. Qwen4 tardó 3,335 s con Basalt 0.10 y 3,328 s con 0.12. La diferencia de 7 ms es menor que el intervalo de comprobación de 200 ms. Glimmer en alto tardó 6,318 s. VRAM libre mínima observada de 1.093, 1.109 y 1.112 MiB respectivamente. Los valores RSS cuentan solo los procesos indicados. La primera muestra de navegación incluye verificación y carga y depende del estado de la caché del disco. Esta tarea corta no permite clasificar la capacidad de programación.

Con `-Imagenes`, el script agrega las tres capturas locales de la interfaz después de la lectura. El control compara el JSON de la respuesta final con los datos esperados. La columna `images` en el muestreo comienza al terminar la lectura.

**Glimmer en 96K, RTX 5080.** La ventana de desarrollo abrió la sesión del proyecto temporal y el agente devolvió exactamente el contenido aleatorio en 6,318 s desde el envío. Se registraron dos operaciones y cero errores. El mínimo externo de VRAM libre fue de 1.112 MiB con muestreo aproximadamente cada 0,55 s. La primera apertura hasta el chat tardó unos dos minutos e incluyó la verificación y la carga desde disco. No extrapolar esta lectura corta a una sesión con imágenes. El servidor se cerró y el enlace temporal se retiró.

El [script de lectura](../scripts/Verificar-LecturaChat.ps1) recibe `-Motor glimmer -ContextoK 96 -Datos <datos-locales> -Aplicacion <ejecutable-de-desarrollo>`. Crea un perfil nuevo en `artifacts`, señala el directorio de modelos existente y conecta el runtime con un enlace temporal. Tras cerrar la aplicación retira solo el enlace. El CSV registra la VRAM libre de la placa y los conjuntos residentes de la ventana y del motor. No sumar esos conjuntos para estimar la RAM total del sistema.

En desarrollo, usar `--data-root <perfil-aislado> --smoke-engine glimmer --smoke-read --smoke-chat <informe>` con permisos de solo lectura, sin proyecto previo, motor Basalt estándar y contexto manual de 96K o 128K. También se admiten `basalt10` y `basalt12`. La primera prueba sin proyecto navegó a la portada y no creó una sesión. El ensayo corregido selecciona una carpeta temporal en el perfil aislado antes de abrir el chat.

La [prueba de lectura](../src/MiIALocal.Desktop/MainWindow.PreloadTests.cs) crea un archivo de nombre y contenido aleatorios. El mensaje incluye solo el nombre. Se exige una operación registrada, ninguna operación fallida y el contenido exacto como respuesta final. El tiempo de `lectura.json` comienza al enviar el pedido. La comprobación de integridad, la carga del modelo y el inicio de la interfaz se miden por separado. El archivo de resultados no contiene la clave generada.

### Comprobación del servidor de desarrollo

**Primer recorrido con ejemplos directos.** La variante combina el parche de anillos y los ejemplos sin prefijo. Una ejecución por contexto en RTX 5080. Las dos lecturas fueron exactas sin errores. En ambas se reconocieron 16/16 campos de interfaz y 9/9 constantes de código y se reutilizaron tres imágenes de las seis en el historial.

| Contexto | Operaciones | Hasta chat visible | Carga visual inicial | Tres consultas sin arranque | VRAM libre mínima | RAM residente máxima del motor |
|---|---|---|---|---|---|---|
| [96K](chat-glimmer-directos-96.csv) | 1 | 214,94 s | 14,68 s | 27,19 s | 1.049 MiB | 3.404 MiB |
| [128K](chat-glimmer-directos-128.csv) | 2 | 17,94 s | 0,37 s | 18,26 s | 1.037 MiB | 3.404 MiB |

La primera muestra con el chat visible incluye verificación del paquete en un perfil temporal, carga del motor e inicio de la interfaz. La carga visual está incluida en las tres consultas. Los tiempos varían mucho entre ejecuciones. No atribuir la diferencia al contexto ni al parche sin repetir en orden inverso. El resultado de 96K con anillos sin ejemplos directos figura como dos lecturas fallidas más abajo, fuera del CSV de series completas.

**Prueba de nombres de herramientas.** El [parche de ejemplos](../build/muse-direct-tools.patch) usa nombres directos en los dos ejemplos de llamada cuando el agente solo declara funciones sin espacio de nombres. Conserva los ejemplos originales para grupos y listas mixtas. No cambia los permisos, las herramientas disponibles ni la interpretación de llamadas. Se compara con el ensayo de anillos usando el mismo modelo y razonamiento alto.

Configurar el port en `artifacts/muse-direct-tools` con `-DFORJA_TEST_DRAFT_VISION=ON -DFORJA_TEST_DIRECT_TOOLS=ON`. Compilar `muse` y [muse-tool-test](../tests/muse_tool_examples.cpp). Ejecutar este último antes de agregar `-EjemplosDirectos` a las pruebas con `-AnillosVision -Imagenes -LecturaFija -CapturasCodigo`. La aplicación de desarrollo compiló y las 150 pruebas de .NET pasaron. La prueba nativa pasó para herramientas directas, agrupadas, mixtas y la lista vacía. Repetir las llamadas reales en 96K y 128K para comprobar la estabilidad.

**Dos lotes en 96K.** El control completó el recorrido en 13,407 s con 15/16 campos de interfaz, 9/9 constantes de código y 990 MiB libres de VRAM como mínimo. El segundo intento con parche repitió el error `read.read` del primero y recuperó el dato con `read` en 6,517 s. Ninguno de los dos llegó a visión. No inferir una pérdida de precisión visual del parche a partir de estos fallos previos a su activación. En `src/chat.cpp` del port los dos ejemplos usan nombres con prefijo aunque el agente presente herramientas sin espacio de nombres. Probar ejemplos directos solo en ese caso y conservar la validación de herramientas y permisos.

**[Dos lotes de imágenes en 128K](chat-glimmer-codigo-128.csv).** Misma firma de herramientas, una lectura directa, 16/16 campos de interfaz y 9/9 constantes de código en ambos casos. Los dos motores reutilizaron las tres imágenes previas del historial de seis. La preparación del segundo lote tardó 390 y 389,5 ms. El control dejó como mínimo 1.018 MiB de VRAM y el parche 1.060 MiB. Los picos de RAM residente del motor fueron 3.409 y 3.403 MiB. Los tiempos totales de 25,046 y 12,181 s incluyen 13,127 y 0,416 s de carga inicial del codificador respectivamente. Repetir en orden inverso para separar el efecto del disco.

Para reproducir, agregar `-Imagenes -LecturaFija -CapturasCodigo` a la prueba de Glimmer, y `-AnillosVision` para el parche. Usar `scripts/resumir_chat_vision.py --codigo` con ambos directorios. En 96K la primera ejecución del parche intentó `read.read` y luego se corrigió con `read` en 6,515 s totales. El ensayo se interrumpió por el error de herramienta antes de enviar las imágenes. Registrar esta recuperación por separado.

**[Lectura fija en 96K](chat-anillos-fijo-96.csv).** Ambas variantes acertaron 15/16 campos. El parche tardó 15,315 s y dejó 1.027 MiB libres frente a 10,371 s y 1.051 MiB del control. Al igual que en 128K, la lectura necesitó dos operaciones con parche y una en el control. La preparación de imágenes fue similar (794 y 816 ms). No hay una mejora consistente de tiempo total. Mantener el parche en pruebas.

**[Lectura fija en 128K](chat-anillos-fijo-128.csv).** Con el mismo archivo, el control hizo una operación y omitió «RTX» (15/16). Con el parche hubo dos operaciones y 16/16 aciertos. Los tiempos conjuntos fueron 8,541 y 10,793 s y los mínimos de VRAM libre 997 y 1.038 MiB. El cambio de resultado respecto de las dos tandas aleatorias y las distintas firmas de herramientas impiden atribuir la omisión al parche.

**Control de entrada en desarrollo.** La opción `-LecturaFija` de `Verificar-LecturaChat.ps1` reutiliza el mismo nombre de archivo y contenido en proyectos aislados. Dejarla desactivada para evaluar lecturas aleatorias. No mezclar los dos modos al resumir. El resumen verifica que una llamada a `read` devuelva el valor fijo y que el número de operaciones coincida con el chat. Para cada lectura fija, `herramientas_sha256` resume en orden los nombres, argumentos y resultados de las herramientas tras normalizar la carpeta temporal. Comparar por separado las firmas distintas. La coincidencia solo cubre las herramientas, no el resto del historial ni las rutas que recibió el modelo. Las 41 pruebas Python de Muse pasaron, incluidas las de normalización y rechazo de lecturas incorrectas.

**Repetición de Qwen4 en 96K.** En la primera repetición con Basalt 0.10, una llamada a `glob` recibió una denegación de acceso externo. El agente recuperó el valor exacto del proyecto en 5,069 s tras seis operaciones, una con error. El ensayo terminó antes de visión. Se conserva como fallo de lectura limpia sin ampliar permisos.

**Repetición en orden inverso.** Los dos primeros registros de cada CSV corresponden a la primera comparación. Los siguientes repiten primero el parche y después el control. Para reproducir, pasar las cuatro carpetas de cada contexto en ese orden a `scripts/resumir_chat_vision.py` después del nombre del CSV de salida.

| Contexto y variante | Mínimos de VRAM libre (MiB) | Campos correctos de 16 | Lectura y visión (s) |
|---|---|---|---|
| [96K](chat-anillos-abba-96.csv) control | 1.017 / 984 | 15 / 15 | 11,22 / 10,37 |
| 96K parche | 1.030 / 1.053 | 15 / 16 | 9,57 / 8,72 |
| [128K](chat-anillos-abba-128.csv) control | 1.000 / 1.040 | 16 / 16 | 22,51 / 10,37 |
| 128K parche | 1.040 / 1.039 | 15 / 15 | 10,80 / 11,25 |

El parche superó 1 GiB libre en las cuatro series muestreadas, con un pico de RAM residente del motor de unos 3.356 MiB en ambas variantes. En 128K omitió dos veces `RTX` en la etiqueta de la GPU. El control acertó ambas veces. Mantener el parche experimental. Cambiaron el identificador aleatorio del archivo y la cantidad de operaciones de lectura entre ejecuciones. Para aislar el efecto sobre visión hace falta repetir con el mismo historial y entrada. La primera medición de 128K del control incluye 13,06 s de procesamiento inicial.

Tras habilitar el selector de prueba de anillos, pasaron las 150 pruebas de desarrollo de .NET, la comprobación de sintaxis de `Chat.js` y las 40 pruebas Python de Muse. Las nuevas mediciones de chat incluyen los picos de RAM residente de la ventana y del motor por separado. Son muestras de cada proceso, sin sumar procesos auxiliares, y los picos pueden ocurrir en instantes distintos.

**[Anillos de DFlash en 128K](muse-anillos-128.csv).** Con 114.219 tokens, el control tardó 119,11 s y el parche 119,13 s en cuatro consultas. Las ediciones coincidieron, pasaron 38/38 controles y ambas respuestas visuales fueron correctas. Se reutilizaron 110.848 tokens y tres imágenes. El mínimo interno de CUDA durante visión subió de 1.043,2 a 1.090,9 MiB. El mínimo externo de la serie bajó de 1.131 a 1.052 MiB con 61 MiB menos disponibles al inicio. El pico de RAM residente del motor fue de 4.296 MiB en ambos casos. Una sola serie por variante no permite atribuir una mejora de memoria global al parche.

**[Anillos de DFlash en 96K](muse-anillos-96.csv).** El ensayo liberó 41,2 MiB una vez. El mínimo interno de CUDA durante visión pasó de 1.043 a 1.090,9 MiB. El mínimo externo de la serie fue 1.083 MiB frente a 1.095 MiB, con 76 MiB menos disponibles antes de iniciar. Las cuatro consultas sumaron 100,58 s frente a 101,36 s. Ediciones idénticas, 38/38 controles, dos respuestas visuales correctas y 78.336 tokens recuperados tras las imágenes. Estos datos del servidor no garantizan el margen con la interfaz abierta.

**Ensayo de DFlash durante visión.** El [parche de anillos](../build/muse-draft-vision.patch) se activa únicamente con `-DFORJA_TEST_DRAFT_VISION=ON` al configurar el [proyecto optimizado](../build/muse-optimized.cmake) en `artifacts/muse-verify-opt`. Bajo el bloqueo del motor, sincroniza CUDA y libera los anillos del borrador si debe codificar una imagen nueva. Al generar, los vuelve a reservar e inicializa los límites del borrador antes de procesar la entrada. No altera los pesos ni el prefijo guardado en RAM. El lote de imágenes repetidas debe reutilizar las tres entradas sin liberar otra vez los anillos.

Repetir el ensayo de desarrollo con `--muse-lab artifacts/muse-verify-opt` y carpeta `draft-vision-96` o `draft-vision-128` bajo `artifacts/muse-contextos`. Tras comprobar las funciones, usar `--anillos-vision` en lugar de `--desarrollo` en el resumen. El comparador verifica que solo haya una liberación antes del primer lote y ninguna en el control. Las 39 pruebas de los módulos de Muse pasaron. Para repetir desde el chat de desarrollo, ejecutar `scripts/Verificar-LecturaChat.ps1` con `-Motor glimmer -Imagenes -AnillosVision` y `-ContextoK 96` o `-ContextoK 128`. Omitir `-AnillosVision` para el control.

**Chat con el parche.** En [96K](chat-anillos-96.csv) y [128K](chat-anillos-128.csv) el mínimo externo pasó de 1.017 a 1.030 MiB y de 1.000 a 1.040 MiB respectivamente. Ambas lecturas fueron exactas, con una operación frente a dos del control. Ambas pruebas visuales fallaron por devolver `5080` en lugar de `RTX 5080` (15/16 frente a 15/16 y 16/16). Las consultas tardaron 9,57 y 10,80 s, sin arranque. El control de 128K invirtió 13,06 s solo en procesar imágenes, lo que impide atribuir la diferencia de tiempo al parche. Repetir alternando variantes antes de adoptarlo. La muestra es única y el margen de 6 MiB sobre el objetivo en 96K es escaso.

**[128K en la RTX 5080](muse-desarrollo-128.csv).** Con 114.219 tokens de entrada y razonamiento alto, las ediciones coincidieron con la referencia, acertaron los 10 campos y pasaron 38/38 controles. Los dos lotes visuales fueron correctos. La segunda consulta visual reutilizó las tres imágenes. Tras procesarlas se recuperaron 110.848 tokens del código. El primer token de la edición pasó de 48,33 a 2,07 s y la respuesta completa de 74,46 a 28,23 s. Las cuatro consultas sumaron 119,11 s frente a 119,56 s de laboratorio. La diferencia de 0,38 % en una corrida no acredita una mejora sostenida.

El servidor arrancó en 3,13 s. Mínimo externo de VRAM libre de 1.131 MiB y mínimo interno de CUDA de 1.043,2 MiB durante visión. El muestreo externo puede omitir consumos breves. El proceso alcanzó 4.296 MiB residentes y 18.488 MiB privados. Quedaron al menos 19.835 MiB de RAM disponibles en el sistema. Como en 96K, falta comprobar el margen real con agente e interfaz abiertos.

**Margen durante visión.** Para ampliar el margen de 96K y 128K, investigar si el codificador puede usar una zona temporal de cálculo del texto mientras el servidor mantiene `engine_mu` durante la codificación. El búfer completo `scratch_buf` también contiene índices y límites inicializados al arrancar. No se puede sobrescribir en bloque. Antes de ensayar un préstamo parcial, comprobar la vida útil de los datos, la sincronización de los flujos CUDA y la recuperación tras un error. Verificar texto, imágenes y texto repetido con el mismo prefijo. Esta hipótesis aún no se aplicó al port.

**[96K en la RTX 5080](muse-desarrollo-96.csv).** Con razonamiento alto y 81.510 tokens de entrada, las dos ediciones coincidieron con las de laboratorio, acertaron los 10 campos y pasaron 38/38 controles de JavaScript. Las dos consultas sobre tres capturas fueron correctas. El servidor recuperó 78.336 tokens tras las imágenes. El primer token de la edición pasó de 31,45 a 1,74 s y el tiempo de respuesta de 57,15 a 27,51 s. Las cuatro consultas sumaron 101,36 s frente a 101,23 s de referencia. Una corrida por ejecutable, sin evidencia de aceleración.

El servidor estuvo listo en 4,20 s con 1.441 MiB de VRAM libres. El muestreo externo registró un mínimo de 1.095 MiB y CUDA informó 1.043 MiB al procesar imágenes. Quedaron apenas 19 MiB por encima del objetivo de 1 GiB en esa medición. El máximo residente del proceso fue de 4.063 MiB, el de memoria privada de 18.410 MiB y el mínimo disponible del sistema de 20.082 MiB. Este ensayo directo no incluye el consumo de la interfaz ni del agente.

En el resumen de desarrollo, `cuatro_consultas_s` suma las dos ediciones y las dos respuestas visuales completas. Excluye la carga y las pausas de muestreo. Los tiempos de procesamiento de imágenes ya están incluidos. La primera fila de cada motor también informa el máximo de memoria privada y el mínimo de RAM disponible. El RSS máximo y la VRAM mínima corresponden a toda la serie. La referencia de laboratorio tardó 101,23 s en 96K y 119,56 s en 128K, con entradas de distinta longitud entre contextos.

Para contrastar el binario recompilado con el ensayo de liberación de cuBLAS, ejecutar `scripts/memoria_muse.py glimmer --data <datos> --work artifacts/muse-contextos/dev-optimized-96 --contexto-k 96 --intercalar-vision --alto`. Revisar las funciones y ejecutar `scripts/Verificar-CodigoMuse.ps1 -Model glimmer -Work artifacts/muse-contextos/dev-optimized-96`. Consolidar con `scripts/resumir_kv_diario.py artifacts/muse-contextos <nuevo.csv> --desarrollo --contexto-k 96`. Para 128K cambiar el sufijo y el contexto. El resumen verifica ambos ejecutables, el plan y las pruebas del código, y compara las respuestas con la variante de laboratorio `visualhandle`.

En la RTX 5080, CMake y Ninja compilaron `muse` y `muse-bench` para 120a. SHA-256 del ejecutable probado y seleccionado en desarrollo, `bf38efe338f155f724b52f35c9dc0a253522e45af942ce6c9e471167c54c5c75`. La primera carga en el entorno restringido quedó detenida tras asignar el selector. Se cerró ese proceso y se repitió fuera de ese entorno.

Con `FORJA_MUSE_KEY` temporal, iniciar en loopback con los [argumentos del perfil](../src/MiIALocal.Core/GlimmerProfile.cs), primero con 98.304 y después con 131.072 tokens. Consultar salud y modelos. En ambos contextos el chat rechazó una clave inválida con HTTP 401 y devolvió HTTP 200 y «42» ante «Respondé únicamente 42.» con temperatura cero y límite de 512 tokens. Quedaron 1.466 MiB de VRAM libres justo después de cada respuesta. Es una muestra puntual con una pregunta corta, no el mínimo de una sesión larga.

## Primeras pruebas

La [evaluación posterior con el agente de Forja](MUSE-SESIONES.md) incluye el servidor con visión y el nuevo perfil de memoria. Los resultados de esta página corresponden a la primera versión del port.

Port experimental de [stort0/muse](https://github.com/stort0/muse/tree/9be3a836d6a3df722c59a47a205c8e7ac4eaba13) para Forja 50. Queda fuera del instalador y del catálogo. Qwen4 sigue como principal. Las pruebas usan el servidor local directamente, sin agente ni aplicaciones externas.

## Resultado del 30 de diciembre de 2026

Windows nativo, RTX 5080 de escritorio de 16 GB, controlador 621.47 y 32 GB de RAM. [Las 60 respuestas y sus métricas](muse-qwen4-5080.csv) corresponden a 10 problemas en español repetidos tres veces por modelo. La 5070 Ti queda pendiente de prueba física.

| Métrica | Qwen4 | Glimmer 1.5 |
|---|---:|---:|
| Aciertos estrictos por ronda | 8, 8, 7 | 9, 9, 9 |
| Total | 23/30 | 27/30 |
| Tiempo por solicitud, mediana | 0,941 s | 3,110 s |
| Primer fragmento, incluida deliberación, mediana | 0,153 s | 0,119 s |
| Generación estimada, mediana | 483,04 tokens/s | 298,79 tokens/s |
| Tokens de salida acumulados | 16.369 | 34.224 |
| Tiempo acumulado de solicitudes | 38,37 s | 114,48 s |
| VRAM libre del sistema al quedar listo | 1.128 MiB | 389 MiB |

| Tarea | Qwen4 aciertos | Glimmer aciertos | Qwen4 mediana (s) | Glimmer mediana (s) |
|---|---:|---:|---:|---:|
| Referencias en Python | 2 | 3 | 1,035 | 4,687 |
| Agregaciones SQL | 3 | 3 | 0,859 | 2,440 |
| Inventario y descuentos | 3 | 3 | 0,601 | 1,604 |
| Planificación | 3 | 3 | 1,444 | 3,633 |
| Ruta de costo mínimo | 1 | 3 | 1,237 | 2,883 |
| Fechas y husos horarios | 3 | 3 | 0,803 | 3,302 |
| Extracción de tickets | 3 | 3 | 0,456 | 1,992 |
| Intervalos superpuestos | 2 | 3 | 0,883 | 2,920 |
| Evaluación diferida en C# | 3 | 3 | 0,750 | 3,477 |
| Saldos en 900 movimientos | 0 | 0 | 4,190 | 11,138 |

En la ruta, Qwen4 devolvió una vez el costo correcto dentro de un objeto en lugar del entero pedido. Si se acepta ese formato, sube a 24/30. En los movimientos, la respuesta esperada era `[-6,7,9]`. Qwen devolvió tres resultados incorrectos y Glimmer agotó el límite de salida tres veces sin respuesta final. Los tiempos incluyen esos fallos.

Glimmer usó su nivel predeterminado `xhigh`. La diferencia de presupuesto de razonamiento importa para interpretar los tiempos y los límites. Los 8.570 tokens de entrada máximos de Qwen y los 6.501 de Glimmer representan el mismo registro. Las tareas de código evalúan lectura y trazado, sin cambios en repositorios ni uso de herramientas. Tres repeticiones de diez problemas no permiten inferir una superioridad general. Conviene mantener Qwen4 como principal por latencia y margen de memoria, y probar Glimmer por separado para tareas de precisión.

El arranque hasta disponibilidad tardó 28,57 s para Qwen y 84,45 s para Glimmer. Los pesos estaban en unidades distintas y la caché de disco no se controló. Los tiempos de respuesta excluyen la carga. El servidor de Muse rechazó con HTTP 401 la clave inválida en salud y chat. Se probaron peticiones en flujo de texto, sin validar visión, llamadas a herramientas ni contextos mayores.

## Compilación

Se necesitan Git, PowerShell 7.4 o posterior, Visual Studio Build Tools 2022 con MSVC 14.44 x64, Windows SDK y el componente CMake con Ninja. Se usó CMake 3.31.6. Ejecutar en un proceso de PowerShell separado desde la raíz.

```powershell
pwsh -NoProfile -File scripts/Compilar-Muse.ps1
```

El script obtiene las fuentes fijadas con los submódulos Basalt, Glaze y Asio, aplica [el parche](../build/muse-windows.patch) y prepara el SDK CUDA 13.4.1 portátil bajo `artifacts/muse-tools`. Comprueba los hashes de los archivos de NVIDIA. CMake aplica también los cambios de Basalt incluidos por el autor. Genera `artifacts/muse-optimized/muse.exe` y `muse-bench.exe`. Los pesos se obtienen aparte. Si se prepara una distribución habrá que incluir los avisos de las dependencias y del [motor MIT](https://github.com/stort0/muse/blob/9be3a836d6a3df722c59a47a205c8e7ac4eaba13/LICENSE).

El port iguala el runtime estático de MSVC con el de Basalt, alinea los tipos de CUDA, usa lecturas binarias por posición de 64 bits con Win32 y adapta las funciones de fecha. El servidor exige `127.0.0.1` y una clave efímera en `FORJA_MUSE_KEY`, enviada por el cliente como Bearer. Se deshabilitó CORS abierto. La inicialización de CUDA exige una RTX 5080 o 5070 Ti de escritorio de 16 GB. La RTX 3090 sigue requiriendo KVMem sm86.

## Comparación reproducible

- [Glimmer 1.5 de stort0](https://huggingface.co/stort0/Muse-Glimmer-1.5-30B-Muse/tree/cda40e63b31461b6fa8498c3b227a8fd8bef56d5) en `artifacts/Muse-Glimmer-1.5-30B.muse` (16.738.419.272 bytes). Formato propio, cuantización mixta y DFlash 2 con 15 borradores.
- [Qwen4 principal](../src/MiIALocal.Core/BasaltProfile.cs) en los datos ya preparados de Forja, NVFP4 con Basalt 0.10.0, DFlash 2 con 8 borradores, KV INT8, 8 GiB de presupuesto residente, 1.050 MiB de reserva y presupuesto de razonamiento de 2.048 tokens.
- Se necesita el entorno Python de ese Basalt con psutil y las DLL de cuBLAS del runtime de Forja. El comparador comprueba ambos SHA-256 al iniciar cada motor. No modifica ajustes ni descarga pesos.
- Con una sola placa y Forja detenida, definir `$datos` con la carpeta de datos existente y ejecutar en orden.

```powershell
$python = Join-Path $datos 'runtime/basalt-0.10.0/basalt-v0.10.0-windows-x64/python.exe'
& $python -B tests/test_comparar_muse.py
& $python -B scripts/comparar_muse.py qwen --data $datos --runs 3
& $python -B scripts/comparar_muse.py glimmer --data $datos --runs 3
```

Cada ejecución escribe su log y un JSONL local en `artifacts/muse-comparacion`. Las salidas finales se tratan como datos y se excluye el texto de razonamiento. Cada caso pide JSON estricto, sin Markdown. El orden de las claves y los espacios son indiferentes. Un valor con envoltorio inesperado se registra como fallo. El parámetro `--wait` permite esperar memoria libre en segundos sin cerrar procesos ajenos.

Se fija una ventana de 98.304 tokens y se envía la misma solicitud de usuario con temperatura 0 y tope de 4.096 tokens de salida. Tras un calentamiento excluido se repiten diez tareas tres veces. Se mide con reloj del cliente desde la solicitud hasta el final del flujo. El primer fragmento puede ser de razonamiento. La velocidad estimada usa los tokens de salida menos uno divididos por el intervalo desde el primer fragmento hasta el final. Las plantillas, los tokenizadores, el razonamiento y los motores son distintos. La comparación representa estos perfiles locales y no aísla el efecto de los pesos. La ventana configurada no acredita 96K de entrada efectiva.
