# Visión bajo demanda en Basalt 0.12

[Mapa](MAP.md) · [Estado de optimización](OPTIMIZACION.md#carga-de-visión-en-basalt)

Prototipo para Qwen4 en una sola RTX 5080 de escritorio con 16 GiB de VRAM y 32 GiB de RAM. El motor principal y los archivos de pesos permanecen intactos. Falta validación física en 5070 Ti.

El [selector de desarrollo](MUSE-WINDOWS.md#selector-de-desarrollo) permite elegir 0.12 para 96K y 128K. El adaptador con el servidor de 0.12 y `--mock-engine` respondió HTTP 401 con clave inválida y 200 con la correcta. Las [pruebas con pesos reales](basalt-012-5080/SEGUIMIENTO.md#serie-mixta-con-91000-tokens) usan el servidor directamente. También se probó la lectura de archivos y de tres capturas desde la interfaz en [96K](chat-vision-96.csv) y [128K](chat-vision-128.csv).

### Repetición desde el chat de desarrollo

**[Último ensayo de 6,25 GiB en 96K](chat-basalt-625-96.csv).** El selector aislado admite `-Expertos625` en lugar de `-Expertos6`. Las 150 pruebas de .NET pasaron, incluida la comparación de la configuración de 6,25 GiB con la de 7 GiB. El servidor confirmó 6,25 GiB. Completó la lectura y los dos lotes en 12,405 s con 25/25 campos, 1.105 MiB de VRAM libre y 1.873 MiB de margen de compromiso mínimo. Reutilizó 5.562 de 11.881 tokens. Liberó el codificador por presión de memoria después de la segunda tanda. Quedan pendientes la recarga, 128K y el código largo. El trabajo está en pausa.

**[Mediciones completas de 96K](chat-basalt-codigo-96.csv).** La 0.12 con 6 GiB dejó 1.092 MiB de VRAM y 2.243 MiB de compromiso disponibles como mínimo. La 0.10 dejó 1.088 y 347 MiB respectivamente. Las firmas de herramientas coinciden entre ambas. La 0.12 reutilizó 5.503 de 11.822 tokens en la segunda tanda, con 299 expertos en SSD y un 0,2 % de uso de SSD informado para esa generación. La 0.10 reutilizó 5.523 de 11.842. El tiempo total de la 0.12 fue un 29,3 % mayor.

Para medir el impacto del presupuesto en las seis consultas de código real de 91K, usar `scripts/memoria_muse.py qwen --serie-basalt --perfil-6g --basalt-lab artifacts/vision12/src --checkpoint-mib 384 --prefill auto:32768 --basalt-contexto-k 96 --data <datos> --work <carpeta nueva>` y luego 128. Las pruebas verifican que el perfil de 6 GiB mantenga los otros ajustes. Comparar contra la serie de 7 GiB y el control de 0.10.

**Margen para el codificador en 96K.** El registro de 7 GiB muestra 6,51 GiB de expertos fuera de la GPU y espacio adicional para copias de expertos de la región que se presta durante el procesamiento inicial. La primera muestra de la fase visual dejó 10.329 MiB de RAM física y 2.909 MiB de compromiso disponible. Con la reserva de 2.560 MiB solo quedaban 349 MiB por encima del mínimo, menos que los 864 MiB del codificador. La muestra no coincide necesariamente con el instante de admisión.

El esquema de configuración de 0.12 admite números y `src/program/cli/arguments.cpp` interpreta `resident-budget-gib` con decimales. Si la lectura de expertos desde SSD penaliza el perfil de 6 GiB con código largo, probar 6,25 GiB en el entorno aislado. Exigir dos lotes visuales completos antes de evaluar velocidad. Mantener sin cambios la reserva de Windows.

En 96K la 0.12 de 7 GiB rechazó el primer lote antes de cargar el codificador. Se registraron cuatro operaciones de lectura frente a dos en la 0.10 y la 0.12 de 6 GiB. La lectura fue correcta en los tres casos. La 0.10 terminó en 10,469 s y la 0.12 de 6 GiB en 13,533 s, ambas con 25/25 campos correctos. El medidor acepta el rechazo como fallo de servicio solo si lo confirma el registro interno. Deja vacíos los campos de las dos respuestas que faltan. La siguiente compilación de desarrollo detecta el error de memoria del servidor en el ensayo de chat para evitar esperar los 180 s del temporizador. Compilación correcta y 43 pruebas Python de Muse aprobadas. Falta validar en vivo la detección anticipada.

**[Comparación en 128K con dos lotes](chat-basalt-codigo-128.csv).** Con 6 GiB para expertos, la 0.12 completó ambos lotes con una sola carga del codificador y acertó los 25 campos, igual que la 0.10. La firma normalizada de herramientas coincide en los tres ensayos. El segundo pedido reutilizó 5.675 de 11.994 tokens. El motor indicó 307 expertos en SSD (0,5 GiB) y un 0,2 % de uso de SSD en la generación final. No se modificaron archivos de pesos.

| Perfil | Tiempo sin arranque | VRAM libre mínima | Margen de compromiso mínimo | Pico residente del motor |
|---|---|---|---|---|
| 0.10, 8 GiB | 10,433 s | 1.049 MiB | 289 MiB | 13.854 MiB |
| 0.12, 7 GiB | Segundo lote rechazado | 1.108 MiB | Sin muestreo continuo | 14.267 MiB |
| 0.12, 6 GiB | 12,691 s | 1.105 MiB | 2.223 MiB | 14.128 MiB |

El perfil de 6 GiB tardó un 21,6 % más que la 0.10. La preparación del segundo lote en el mismo proceso tardó 2.000 frente a 1.703 ms. Incluye las tres capturas anteriores y las tres nuevas de código, por lo que su costo no es directamente comparable con el del primer lote. Una ejecución por perfil no basta para garantizar que la recarga sea estable. Mantener el perfil de 6 GiB en pruebas y comparar con 96K.

**Control 0.10 con dos lotes en 128K.** Completó la lectura y ambas consultas en 10,433 s sin contar el arranque. Acertó 16/16 campos de interfaz y 9/9 constantes de código. El segundo pedido incluyó las seis imágenes del historial y reutilizó 5.628 de 11.947 tokens. La GPU dejó 1.049 MiB libres como mínimo, pero el margen de compromiso de Windows cayó a 289 MiB con 8.622 MiB de RAM física disponible. La firma normalizada de las dos operaciones de lectura coincide con la de 0.12 a 7 GiB, que acertó 14/16 campos y no pudo procesar la segunda tanda. El resumen de `scripts/resumir_chat_vision.py --codigo` deja vacíos los tiempos de inferencia faltantes ante un rechazo confirmado en el registro del motor. Pasaron las 42 pruebas Python de Muse.

**Presupuesto de expertos de 6 GiB en desarrollo.** Agregar `-Expertos6` a la prueba de 0.12 con `-LecturaFija -Imagenes -CapturasCodigo`. El servidor debe indicar `resident-budget=6GiB`. El selector normal conserva 7 GiB. La prueba aislada compara el JSON de ambos perfiles en 96K y 128K, comprueba que solo varíe el presupuesto y rechaza activar 6 GiB sin perfil temporal. Pasaron las 150 pruebas de .NET y la compilación del cliente de desarrollo. Falta medir cuánto cambia la lectura desde disco, el tiempo y el margen de compromiso con imágenes consecutivas.

**Fallo en el segundo lote de 128K.** En la RTX 5080, con 0.12 y 7 GiB para expertos, la lectura fija pasó en 3,737 s. Las tres capturas de interfaz tardaron 4,942 s y la respuesta falló la comparación exacta. El motor reutilizó 3.360 de 4.644 tokens. La carga del codificador de 864 MiB tardó 876,7 ms de los 1.641 ms de preparación. Windows informó 9.063 MiB de RAM física disponible y solo 2.011 MiB de margen de compromiso. El motor liberó el codificador por presión de memoria a los 3,5 s. Al pedir las tres capturas de código rechazó la recarga por falta de margen. Registrar como fallo de servicio sin asignar tiempo de inferencia al segundo lote. No reducir las reservas de seguridad.

Para reproducir, agregar `-Imagenes -LecturaFija -CapturasCodigo` a `Verificar-LecturaChat.ps1` con `-Motor basalt12 -ContextoK 128`. Los siguientes ensayos registran `ramFreeMiB` y `commitFreeMiB` mediante [PERFORMANCE_INFORMATION de Windows](https://learn.microsoft.com/en-us/windows/win32/api/psapi/ns-psapi-performance_information). Se calculan con las páginas físicas disponibles y la diferencia entre límite y compromiso total, respectivamente. El lector se verificó por separado con el proceso aún activo y el codificador ya liberado. Comparar con 0.10 y evaluar un presupuesto menor de expertos en 0.12 sin cambiar los pesos.

Los cuatro registros internos de 0.12 en `basalt12/.cache/basalt/*/engine.log` confirmaron una sola activación del codificador de 864 MiB por proceso al llegar las imágenes. La carga tardó 910,3 y 899,3 ms en 96K, y 835,5 y 869,5 ms en 128K. Estos tiempos ya están incluidos en la preparación visual. En 128K representan el 52–55 % de los 1.594 ms. Aun descontando esa carga quedan 724,5–758,5 ms frente a los 312–360 ms totales de la 0.10. La resta es una estimación y requiere medir otro lote sin recargar el codificador.

En [128K](chat-basalt-repeticion-128.csv), las cuatro ejecuciones completas acertaron los 16 campos visuales y usaron dos operaciones de lectura. Los tiempos suman lectura y visión, sin arrancar el motor. La segunda tanda invirtió el orden de los perfiles.

| Motor | Consultas, segundos | Preparación visual, ms | VRAM libre mínima, MiB | RAM residente máxima del motor, MiB |
|---|---|---|---|---|
| 0.10 | 6,070 / 6,833 | 312 / 360 | 1.076 / 1.091 | 14.016 / 14.217 |
| 0.12 diferida | 8,529 / 7,685 | 1.594 / 1.594 | 1.107 / 1.108 | 13.772 / 13.731 |

La 0.12 tardó un 25,7 % más en promedio (8,107 frente a 6,452 s). Dejó entre 17 y 31 MiB adicionales de VRAM y redujo el pico de RAM residente entre 244 y 486 MiB. Mantener la 0.10 como principal. Para separar el costo de activar visión del procesamiento repetido, medir un segundo lote de capturas distintas sobre el mismo proceso antes de que venza el plazo de inactividad. Los CSV se generan con `scripts/resumir_chat_vision.py` y las cuatro carpetas de cada contexto en orden cronológico, sin mezclar las lecturas de archivo fijo con las aleatorias.

En [96K](chat-basalt-repeticion-96.csv) se repitió la primera tanda invirtiendo el orden. La 0.10 terminó las dos consultas en 5,18 y 7,64 s, con 12 y 16 campos correctos. La 0.12 tardó 9,13 y 8,26 s, con 16 y 13 campos correctos. En esta última respuesta devolvió dos enteros como cadenas y leyó «Perfil» en vez de «Preferencias del chat». La 0.10 tuvo además una [lectura con error de herramienta](MUSE-WINDOWS.md#comprobación-del-servidor-de-desarrollo) sin fase visual, excluida del CSV de series completas.

Con dos operaciones de lectura por motor en la repetición, preparar las imágenes llevó 360 ms en 0.10 y 1.656 ms en 0.12. La VRAM libre mínima fue 1.090 y 1.107 MiB respectivamente. La RAM residente máxima del motor fue 14.192 y 14.069,7 MiB. Los nombres de archivo y contenidos cambiaron entre las tandas. El [manual del motor](https://github.com/aesoteric-labs/basalt/blob/main/docs/running.md) advierte que variar la caché de expertos puede alterar el texto generado incluso con selección determinista. Estas pruebas de perfiles completos no aíslan la causa de cada diferencia.

## Qué cambia

El [parche](../build/basalt-0.12-vision-diferida.patch) conserva el modo `dynamic` y el acceso al proyector dentro del paquete abierto. En la configuración de una GPU omite al arrancar la carga de pesos visuales y la imagen de calentamiento. Las rutas de varias GPU conservan la inicialización original.

1. La primera petición de imagen que requiere cálculo prepara un codificador temporal y verifica el margen de memoria antes y después de cargarlo. Usa una vista de solo lectura de la sección del proyector para evitar otra copia privada. Si falla, devuelve un error de imagen y descarta el candidato. No reemplaza el servidor ni cambia el contexto de texto.
2. Una vez preparado, el codificador usa los mecanismos originales para tomar y devolver espacio de la caché de expertos. Los pesos visuales permanecen en RAM para las imágenes siguientes.
3. El bucle de comandos comprueba la inactividad sin crear un hilo de descarga. Tras 300 segundos sin usar visión, o antes si falta margen de memoria, destruye el codificador en un punto seguro. Una solicitud activa puede demorar la liberación. La siguiente imagen vuelve a cargarlo.

## Control de texto

Cuatro consultas de herramientas con caché de conversaciones de 512 MiB y mínimo de 1.024 tokens. Las dos alternativas se midieron sin enviar imágenes. Una pasada por variante. El pico de RAM es la suma de memoria residente de los procesos muestreados.

| Capacidad | Motor | RAM dinámica → desactivada, MiB | Tiempo dinámico → desactivado |
|---|---|---:|---:|
| [96K](basalt-sinvision-96.csv) | 0.10 | 14.804,0 → 13.803,4 | 4,750 → 4,906 s |
| 96K | 0.12 | 14.928,2 → 13.304,8 | 4,547 → 4,906 s |
| [128K](basalt-sinvision-128.csv) | 0.10 | 14.819,5 → 13.819,1 | 4,797 → 4,922 s |
| 128K | 0.12 | 14.867,8 → 13.310,9 | 4,453 → 4,219 s |

Cada serie acertó 3/4 y reutilizó 7.193 y 7.196 tokens en los dos últimos episodios. Se omitieron 864 MiB de pesos visuales. También cambió la residencia de expertos. En 128K con 0.12 pasó de 7,18 a 8 GiB. La diferencia de RSS incluye otros efectos del arranque. Desactivar visión impide enviar imágenes al mismo proceso.

## Comprobaciones del ciclo

En 128K la primera compilación diferida tardó 575,4 ms en preparar el codificador. El motor registró una advertencia de compromiso disponible de 1.583 MiB durante la preparación. La lectura directa reservaba temporalmente una segunda copia del proyector. Al usar una vista del archivo en la segunda compilación se midieron 414,3 ms y no se observó ese aviso. Una medición por variante.

El primer ciclo liberó el codificador a los 300,9 s. Al repetir las capturas, Basalt reutilizó sus representaciones y no volvió a cargarlo. Para comprobar la recarga, el protocolo completo ahora reserva una imagen distinta, el icono de la aplicación, hasta después de la liberación. Las consultas de texto antes y después usan herramientas. El evaluador considera incorrecto un JSON mal formado aunque se puedan reconocer datos correctos.

El compilador verifica cuatro casos de la política de liberación con `static_assert`. Una operación de visión activa impide liberar, 299 segundos con memoria disponible conservan el codificador, 300 segundos lo liberan y la presión de memoria anticipa la liberación. No se forzó al equipo a agotar memoria.

### Ciclo completo en 128K

En el [ensayo de 128K](basalt-vision-diferida-128.csv) el control y la segunda compilación usaron la misma versión 0.12, el mismo paquete, lectura `auto:32768`, checkpoints de 384 MiB y razonamiento estándar. Se enviaron dos consultas de código con herramientas separadas por dos preguntas idénticas sobre tres capturas. Solo la variante continuó con cinco minutos de inactividad, un icono nuevo y otra lectura del código. Una ejecución por motor en RTX 5080.

| Medición | Control | Visión diferida |
|---|---:|---:|
| Inicio hasta servidor listo | 32,80 s | 35,71 s |
| RAM residente antes de la primera consulta con herramientas | 13.137,0 MiB | 12.513,3 MiB |
| Primera consulta con herramientas | 1,891 s | 1,735 s |
| Primera respuesta visual | 2,156 s | 2,781 s |
| Segunda respuesta visual | 1,000 s | 0,797 s |
| Vuelta al código | 1,297 s | 1,266 s |
| Mínimo de VRAM libre de toda la sesión | 1.134 MiB | 1.149 MiB |

La variante arrancó sin el codificador. Lo preparó en 414,3 ms, lo conservó para las capturas repetidas y lo liberó a los 300,1 s. En las muestras contiguas a la descarga el RSS bajó de 14.105,2 a 13.239,2 MiB (866 MiB). La siguiente imagen lo volvió a subir en 866,7 MiB. La recarga tardó 357,9 ms. El icono se reconoció en 0,922 s y la lectura posterior tardó 1,172 s. No se registraron avisos de compromiso bajo. El arranque total fue más lento en esta ejecución incluso sin el calentamiento visual.

Las consultas de texto fueron correctas. Hubo un solo arranque y ambas variantes reutilizaron 1.291 de 1.295 tokens de la segunda consulta visual. Al volver al código se reutilizaron 467 de 7.201 tokens en la variante frente a 937 en el control. El proceso continuó, pero no se recuperó el prefijo completo de texto.

**Límite de calidad.** El control acertó cuatro de seis capturas. En ambas respuestas faltó «RTX». La variante acertó dos de seis. En la primera respuesta faltó el corchete inicial del array exterior y en la segunda faltó «RTX». Se mantuvo el criterio de JSON estricto. El icono nuevo sí devolvió exactamente la letra y el signo solicitados. No promover la variante a principal con estos resultados.

### Comparación de representaciones visuales en 96K

En [96K](basalt-vision-diferida-96.csv) el servidor de laboratorio registró una huella SHA-256 de los bytes de cada representación que recibió el modelo. Las tres coincidieron con las del control. La preparación del codificador tardó 398,8 ms. La RAM residente previa a la primera consulta pasó de 13.488,9 a 12.494,0 MiB y la VRAM libre mínima de 1.162 a 1.164 MiB. La primera respuesta visual tardó 2,594 s frente a 2,000 s. Las cuatro consultas sumaron 6,985 frente a 6,219 s.

Ambos motores contestaron correctamente las dos consultas de herramientas y acertaron las tres capturas al primer intento. En la repetición, el control omitió «RTX» y el prototipo devolvió números como cadenas. El resultado estricto fue de 5/6 y 4/6 respectivamente. Coincidir en los vectores no asegura que el modelo redacte la misma respuesta. Al volver al código se reutilizaron 467 tokens en el prototipo frente a 937 en el control.

### Comparación de representaciones visuales en 128K

En la [segunda tanda de 128K](basalt-vision-vectores-128.csv) se ejecutó primero la variante y luego el control. Las tres representaciones también coincidieron byte a byte. El prototipo usó 12.510,2 MiB antes de consultar el código frente a 13.510,4 MiB del control. Las cuatro consultas tardaron 5,921 frente a 6,812 s. La preparación tomó 421,3 ms. El primer lote visual tardó 2,265 frente a 2,141 s. Pasaron 2/6 capturas frente a 5/6. De nuevo faltó el corchete inicial en la primera respuesta de la variante y se reutilizaron menos tokens al volver al código.

**Decisión.** El ciclo de memoria funciona en el laboratorio. Conservar el perfil instalado hasta recuperar el cumplimiento del formato y la reutilización de texto. En las dos tandas de 128K con la versión final acertó 4/12 capturas frente a 9/12 del control. Son seis evaluaciones por tanda de las mismas tres capturas, con entradas de unos 1.295 tokens por lote visual. La capacidad configurada no indica que se haya llenado el contexto. El binario final de laboratorio tiene SHA-256 `acdcd9dba4464da650381d8166b5f5e08bd132141eb92491a1f1c627133f2924`.

## Retomar el código después de las imágenes

**[Caché de conversaciones en 96K](basalt-vision-cache-96.csv).** Con 512 MiB y mínimo de 1.024 tokens, el control recuperó 7.193 de 7.201 tokens y la versión diferida 467. El control destinó 7,04 GiB de RAM a expertos y la variante 7,97 GiB. Al guardar 267 MiB en la variante, Windows tenía 2.200 MiB de compromiso disponible y se requerían 2.827 MiB. Se respetó la reserva de 2.560 MiB. Ambas acertaron 6/6 capturas y 2/2 consultas de código, con los tres vectores iguales. El tiempo conjunto fue de 6,078 frente a 6,546 s. La última consulta pasó de 0,844 a 1,234 s. La VRAM libre mínima fue 1.163 y 1.179 MiB y los picos residentes fueron 14.694 y 14.669,8 MiB. Probar `--expertos-gib 7` con el mismo protocolo y verificar el límite anunciado por el servidor. El [manual de Basalt](https://github.com/jesdga95/basalt/blob/v0.12.0/docs/running.md) indica que el tope automático del 45 % en Windows no se aplica al presupuesto explícito. La RAM disponible por encima de la reserva sigue limitando la asignación. Reducirlo puede aumentar las lecturas de disco.

**[Caché de conversaciones en 128K](basalt-vision-cache-128.csv).** El control recuperó 7.193 de 7.201 tokens y la variante 467. Con 7,04 y 8 GiB de expertos, respectivamente, tardaron 5,750 y 6,188 s. Al volver al código tardaron 0,750 y 1,297 s. El guardado de 267 MiB en la variante requería 2.827 MiB disponibles y Windows informó 2.316 MiB. Los mínimos de VRAM libre fueron 1.152 y 1.163 MiB y los picos residentes 14.436,4 y 14.159 MiB. Ambas acertaron 2/2 consultas de código y 5/6 capturas. Los tres vectores coincidieron. En la primera pasada ambas devolvieron «5080» sin las letras «RTX» y en la repetición devolvieron la etiqueta completa. El esquema garantiza tipos, pero aún hay errores de transcripción.

## Control de formato estructurado

**[96K con formato estructurado](basalt-vision-esquema-96.csv).** Agregar `--esquema-visual` al control y al protocolo breve. Ambos acertaron 6/6 capturas y 2/2 consultas de código. Coincidieron los tres vectores. El control tardó 6,391 s en total y la carga diferida 6,172 s, sin contar el arranque. La primera consulta visual pasó de 2,094 a 2,328 s, con 413,9 ms de carga del codificador. Al retomar el código se reutilizaron 937 y 467 tokens de 7.201, respectivamente. Ambos dejaron al menos 1.164 MiB de VRAM libre en las consultas y no hubo avisos de compromiso. El RSS previo a la primera consulta pasó de 13.804 a 12.465,2 MiB y el máximo de 15.558,2 a 13.955,7 MiB. Una sola pasada con distinto presupuesto efectivo de expertos en RAM (7,08 y 8 GiB) y distintas plazas de GPU (6.251 y 6.268) impide atribuir las diferencias de tiempo o RSS solo al parche.

**[128K con formato estructurado](basalt-vision-esquema-128.csv).** Ambas variantes sumaron 6,078 s sin arranque, 6/6 capturas y 2/2 consultas de código. Coincidieron los tres vectores. La primera consulta visual pasó de 2,000 a 2,390 s (425,8 ms de carga diferida). El mínimo libre de GPU pasó de 1.162 a 1.164 MiB. El RSS previo a las consultas bajó de 13.481,9 a 12.490,9 MiB y el máximo de 15.149,7 a 13.974,3 MiB. Sin avisos de compromiso. Se ejecutó primero la variante diferida. El presupuesto efectivo de expertos fue de 7,18 GiB en el control y 8 GiB en la variante. La reutilización al volver al texto cayó otra vez de 937 a 467 tokens. Probar con `--cache-conversaciones-mib 512 --cache-min-tokens 1024` en ambos protocolos breves. Los aciertos son de tres capturas repetidas, sin evidencia de generalización a imágenes nuevas.

El primer control en 96K recibió HTTP 400 antes de procesar las imágenes. El [validador del servidor](https://github.com/jesdga95/basalt/blob/v0.12.0/serve/api/structured.py) exige un objeto en la raíz. La prueba con `--esquema-visual` pide el array dentro de la única clave `capturas` en ambas variantes. Conserva la respuesta original y verifica su correspondencia con el array evaluado. El intento fallido queda fuera de las mediciones.

La [configuración de Basalt 0.12](https://github.com/jesdga95/basalt/blob/v0.12.0/docs/configuration/index.md) permite restringir la salida con `response_format` y `json_schema` cuando la gramática está habilitada. El compilador de esquemas de esta versión admite tuplas cerradas mediante `prefixItems` e `items: false`. Probar solo los tipos y la estructura que solicita la pregunta visual, sin ejemplos de respuestas, textos esperados ni valores fijos. Mantener el evaluador estricto, las mismas capturas y las herramientas de texto sin cambios. Medir por separado formato válido y aciertos de contenido en los dos motores.

## Cómo reproducir

Usar copias separadas del [código de Basalt 0.12.0](https://github.com/jesdga95/basalt/tree/v0.12.0). El archivo de fuentes usado como referencia tiene SHA-256 `72dddfbc3b72d25d1693a16f4452b5655bba65cb58fabe67c52a0ad350afb6a3`. Se cotejaron los once archivos originales afectados con ese archivo. Aplicar el parche desde la raíz de la copia de ensayo con `git apply --check` y luego `git apply`. Usar MSVC x64, CUDA 13.0, CMake y Ninja con el entorno de compilación del proyecto. Los ejecutables auxiliares corresponden a la misma versión.

```powershell
cmake -S src -B native -G Ninja -DCMAKE_BUILD_TYPE=Release -DBASALT_MODELS=qwen4exp -DCMAKE_CUDA_ARCHITECTURES=120 -DBUILD_TESTING=ON -DBASALT_PYTHON_ENV=OFF
cmake --build native --parallel 6 --target basalt
```

Desde la raíz de Forja, usar el Python local con psutil, la carpeta de datos existente y un directorio de salida nuevo bajo `artifacts`. En `$motor` indicar el árbol de laboratorio con `bin/basalt.exe` y `serve/server.py`. En `$k` usar 96 o 128. El modo `control` usa el árbol original. El modo `breve` usa el prototipo y mide texto, dos lecturas de las mismas tres capturas y otra consulta de texto. El modo `completa` también espera la liberación real y vuelve a consultar imágenes y texto.

```powershell
& $py -B scripts/basalt_herramientas.py --data $datos --work $salida --contexto-k $k --perfil-diario qwen --basalt-lab $motor --con-vision --vision-diferida $modo --respuesta-completa --clase-explicita --spec-explicito --json-estricto --huellas-lectura
& $py -B scripts/resumir_perfil_diario.py $csv $control $ensayo
```

El [medidor](../scripts/basalt_herramientas.py) verifica el registro de un único arranque y separa las cargas de las liberaciones. El [resumen](../scripts/resumir_perfil_diario.py) compara entradas y capturas, comprueba los eventos del ciclo y registra la reutilización real de tokens. Las pruebas de formato y tiempos están en [las pruebas del medidor](../tests/test_basalt_herramientas.py). La columna `codificador_mib` describe el arranque. Las cargas posteriores figuran en `cargas_visuales` y `carga_visual_ms`. Las huellas se midieron a partir de la prueba de 96K. Una celda vacía en `vectores_identicos_al_control` indica que falta una comparación. En la comparación sencilla se indica primero el control. En la repetición con `--inversa` usar el orden cronológico A, B, C, C, B, A. El resumen busca la primera serie de control con huellas para comparar los vectores y rechaza solicitudes visuales distintas cuando se registraron sus huellas.


### Comparación con 7 GiB de expertos

Añadir `--esquema-visual --cache-conversaciones-mib 512 --cache-min-tokens 1024 --expertos-gib 7` a cada ejecución del medidor. Para la 0.10 usar `--vision-diferida control` y omitir `--basalt-lab $motor`. Ese proceso usa el ejecutable instalado con configuración y caché temporales. La 0.12 de control usa el árbol original de laboratorio y el modo `control`. El parche usa `breve`. En 96K ejecutar 0.10, control y parche. En 128K invertir el orden. El presupuesto solicitado y la memoria fijada pueden diferir. En 96K la 0.10 registró un presupuesto de 7,00 GiB y una residencia efectiva de 7,06 GiB. Comparar la asignación registrada en `expertos_ram_gib`. El resumen registra el arranque hasta la comprobación de disponibilidad del motor y la VRAM libre en la primera fila de cada serie. El tiempo de arranque excluye la verificación previa del paquete.

Generar cada resumen con `& $py -B scripts/resumir_perfil_diario.py $csv $ensayo010 $control $ensayo`. El lanzador de 0.10 se conserva sin instrumentación de vectores. La columna de vectores compara únicamente las dos variantes de 0.12. Las tres usan las mismas capturas, preguntas y evaluación estricta. Cada contexto representa la capacidad configurada. La consulta de texto suma 7.201 tokens entre sus dos turnos.

**[Resultado en 96K](basalt-vision-7g-96.csv).** Una tanda por variante. Las tres recuperaron 7.193 de 7.201 tokens y acertaron las dos consultas de código sin rechazos de caché. Ambas 0.12 omitieron «RTX» una vez en pasadas diferentes, con vectores idénticos. La 0.10 también usó el presupuesto experimental y la caché de 512 MiB. Los totales excluyen arranque.

| Variante | Arranque | Cuatro consultas | Capturas | RSS máximo | VRAM libre mínima |
|---|---:|---:|---:|---:|---:|
| 0.10 | 34,271 s | 7,359 s | 6/6 | 15.496,9 MiB | 1.144 MiB |
| 0.12 control | 32,148 s | 5,813 s | 5/6 | 14.546 MiB | 1.162 MiB |
| 0.12 diferida | 30,981 s | 6,140 s | 5/6 | 14.431,9 MiB | 1.151 MiB |

**[Resultado en 128K](basalt-vision-7g-128.csv).** En el orden inverso al de 96K, los tres motores recuperaron 7.193 de 7.201 tokens y acertaron las dos consultas de código sin rechazos. La 0.10 omitió «RTX» en la primera lectura. Ambas 0.12 devolvieron las etiquetas completas y coincidieron los tres vectores. Las huellas de las solicitudes visuales fueron idénticas entre motores. Se configuraron 128K de capacidad, sin llenar el contexto.

| Variante | Arranque | Cuatro consultas | Capturas | RSS máximo | VRAM libre mínima |
|---|---:|---:|---:|---:|---:|
| 0.10 | 34,268 s | 6,657 s | 5/6 | 15.554 MiB | 1.145 MiB |
| 0.12 control | 32,072 s | 5,906 s | 6/6 | 14.491,7 MiB | 1.149 MiB |
| 0.12 diferida | 31,072 s | 6,328 s | 6/6 | 15.006,7 MiB | 1.163 MiB |

En cada capacidad, la carga diferida redujo el arranque frente al control 0.12 y agregó tiempo en la primera imagen. En 128K el pico residente fue 515 MiB mayor que en ese control. La ventaja de arranque y la reducción del pico frente a 0.10 son preliminares. Repetir en el orden contrario dentro de cada capacidad antes de recomendar un cambio.

### Repetición en orden inverso con 7 GiB

**[Dos tandas por motor en 96K](basalt-vision-7g-inversa-96.csv).** Todos acertaron 4/4 consultas de código y recuperaron 7.193 de 7.201 tokens en cada vuelta, sin rechazos. Ambas 0.12 acertaron 11/12 capturas frente a 12/12 de 0.10. Las imágenes son las mismas tres repetidas cuatro veces. La primera omisión de «RTX» no se repitió. Son medias de tiempo y extremos de memoria entre las dos tandas.

| Variante | Arranque medio | Cuatro consultas | DFlash aceptado | Pico RSS | VRAM libre mínima |
|---|---:|---:|---:|---:|---:|
| 0.10 | 34,262 s | 6,946 s | 68,56 % | 15.591,6 MiB | 1.144 MiB |
| 0.12 control | 32,136 s | 5,766 s | 70,99 % | 14.660,3 MiB | 1.161 MiB |
| 0.12 diferida | 30,858 s | 6,172 s | 70,68 % | 14.657,5 MiB | 1.151 MiB |

La 0.12 diferida recortó el tiempo de consultas un 11,1 % frente a 0.10. El control 0.12 resolvió las consultas 0,406 s antes que la diferida, pero tardó 1,278 s más en arrancar. La ventaja depende de la frecuencia de inicio y del uso de imágenes.

**[Dos tandas por motor en 128K](basalt-vision-7g-inversa-128.csv).** Todos acertaron las cuatro consultas de código y recuperaron 7.193 de 7.201 tokens en cada retorno sin rechazos. Las dos variantes de 0.12 acertaron 12/12 capturas. La 0.10 acertó 10/12. Se repitieron las mismas tres imágenes.

| Variante | Arranque medio | Cuatro consultas | DFlash aceptado | Pico RSS | VRAM libre mínima |
|---|---:|---:|---:|---:|---:|
| 0.10 | 34,057 s | 6,672 s | 67,55 % | 15.554,2 MiB | 1.145 MiB |
| 0.12 control | 31,829 s | 5,781 s | 71,78 % | 14.674,3 MiB | 1.149 MiB |
| 0.12 diferida | 30,562 s | 6,219 s | 70,46 % | 15.006,7 MiB | 1.163 MiB |

La 0.12 diferida redujo un 6,8 % el tiempo de las consultas frente a 0.10. Con el modelo cargado, el control 0.12 terminó 0,438 s antes. Al incluir el arranque, la variante diferida tardó 36,781 s y el control 37,610 s. La capacidad configurada fue 128K. Estas consultas breves no demuestran una mejora en ediciones de 91.000 tokens.

### Por qué probar el presupuesto de expertos

En la copia de 0.12, `src/models/qwen4exp/load/resident_load.cpp` calcula el espacio para expertos suponiendo que las reservas posteriores de RAM ya están contabilizadas. La carga diferida posterga 864 MiB que el planificador podría aprovechar para expertos al arrancar. Es una hipótesis para los rechazos observados. `src/core/host_plan.cpp` asigna y escribe la memoria solicitada. Usar esa función para anticipar el codificador consumiría RAM desde el arranque. Si el presupuesto fijo funciona, evaluar contabilizar el coste futuro en el cálculo del margen de `resident_plan.cpp` y `resident_load.cpp`, sin reservar físicamente el búfer ni reducir el mínimo de seguridad de Windows.
