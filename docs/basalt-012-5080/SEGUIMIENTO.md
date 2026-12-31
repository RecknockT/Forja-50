# Basalt 0.12 · Seguimiento de la optimización de Qwen4

[Mapa](../MAP.md) · [Resumen de las 36 corridas](README.md) · [Datos de GPU](gpu.json) · [Ensayo largo de referencia con 0.10.0](../MUSE-KV.md)

## Punto de partida del 30 de diciembre de 2026

El SHA-256 del ejecutable local de desarrollo de la 0.12 termina en `54ae1b30`. Coincide con la variante 23 de [la serie de GPU](GPU.md). Para reconstruir la variante 22 hay que usar su parche sobre la 19. Aplicar ambos parches seguidos mezclaría dos experimentos. La 0.10.0 oficial sigue siendo el control. La 22 es la referencia experimental por su rendimiento en 128K.

| Serie en 128K | Generación | Verificación compartida por ventana | Intercambio por ventana | Tokens por ventana |
|---|---:|---:|---:|---:|
| 0.10.0 | 306,5 tok/s | 8,143 ms | 70,63 MiB | 3,036 |
| 0.12 con búfer, variante 22 | 213,3 tok/s | 10,672 ms | 45,98 MiB | 2,922 |
| 0.12 con búfer y reparto de GPU modificado, variante 23 | 168,4 tok/s | 11,877 ms | 39,21 MiB | 2,451 |

Son mediciones anteriores con una única edición corta por fila. La 22 intercambió un 35 % menos de datos por ventana que el control y aun así consumió un 31 % más de tiempo en la verificación compartida. Los MiB totales intercambiados no indican cuántos bytes pasaron por el búfer fijado. Los contadores de cierre ausentes tampoco permiten calcularlo.

## Capacidad real del búfer

La sección `experts.layout` del paquete Qwen4 NVFP4 de referencia contiene 40 capas con 256 expertos por capa. Las 40 declaran 1.769.488 bytes por experto. Con 32 MiB caben 18 expertos paginables completos. El decimonoveno excede el espacio disponible por 65.840 bytes. Una ronda de 24 expertos exclusivamente paginables necesitaría unos 40,5 MiB. En `Engine::xq_round`, una ronda saturada permite multiplicar el límite base por cuatro. La ruta de copia omite los expertos ya fijados y los de otra placa, por lo que la cantidad total de intercambios no demuestra desbordamiento.

Para comprobarlo sin cargar la GPU, leer con `ModelFile.read("experts.layout")` la última columna de las filas de datos y dividir 33.554.432 por el máximo, redondeando hacia abajo. La copia de laboratorio se reconstruyó revirtiendo el parche 23 y aplicando el 22 al árbol independiente. Se verificó la aplicación inversa del 22 y el SHA-256 de `tiers.cpp` resultó `dfb2dce770142f20fa9d8e0a0fe466088acb83af8544943933fa18e1fabb6b4c`.

## Primera medición con 91.000 tokens de código

La reconstrucción de la variante 22 pasó los 55 controles de `checkpoint_transfer_test`. Su ejecutable tiene un SHA-256 distinto del histórico, registrado en el [CSV por solicitud](codigo91.csv). Se comparó con la [serie previa de 0.10.0](../MUSE-KV.md) usando el mismo paquete NVFP4 y verificando los hashes de los seis textos. Ventana de 128K, DFlash 2 con ocho borradores y presupuesto de razonamiento de 2.048. Se usó el servidor de cada versión y la 0.12 se lanzó con `--adapt-swaps 24`. Ambas series excluyen carga de pesos y calentamiento.

| Medida | 0.10.0 | 0.12 variante 22 |
|---|---:|---:|
| Auditoría inicial | 15,63 s | 18,78 s |
| Edición inicial | 13,93 s | 14,29 s |
| Suma inicial | 29,56 s | 33,07 s |
| Suma de repeticiones | 13,74 s | 13,48 s |
| Apartados correctos iniciales | 7/15 | 10/15 |
| Controles JS iniciales | 17/19 | 17/19 |
| Mínimo de VRAM libre muestreado | 1.164 MiB | 1.163 MiB |

La 0.12 tardó un 11,9 % más en los dos pedidos iniciales. En la auditoría, el primer token pasó de 10,47 a 13,17 s. Las repeticiones reutilizaron 91.638 y 91.567 tokens en ambas versiones. La diferencia de 0,26 s al repetir es pequeña para una sola serie. La 0.12 dejó un mínimo de 3.163 MiB libres de RAM entre los seis pedidos. El control anterior carece de esa medición.

Las dos funciones iniciales fallaron al validar enteros fuera del rango seguro. En la repetición, la 0.12 alteró la estructura del array de edición y la 0.10 entregó JSON inválido en la auditoría. Ambos motores recuperaron los datos de los dos controles adicionales y usaron objetos en vez de los arrays pedidos. Falta alternar el orden de ejecución y repetir con el agente antes de decidir una migración.

## Diagnóstico de transferencias con código largo

El [registro por intervalos](transferencias91.json) incluye el calentamiento y los drenajes hasta una consulta breve final. El binario instrumentado emitió las mismas seis respuestas que la variante 22 sin instrumentación. De las 920 rondas registradas, 35 emplearon memoria ya fijada, 866 completaron la preparación y 19 superaron los 32 MiB disponibles (2,07 %). No hubo fallos de asignación ni fuentes ausentes.

En esas 19 rondas se habían preparado 605.164.896 bytes antes de agotar el espacio. El código todavía usa esas copias para las primeras transferencias. El efecto del exceso consiste en adelantar el envío de la ronda en vez de solaparlo con el trabajo en GPU. Esta frecuencia por sí sola no explica la latencia inicial. Conviene medir antes la lectura por bloques y los cambios de residencia durante la preparación del contexto.

## Límite de lectura de 32.768 tokens por bloque

En el [CSV](codigo91.csv), las series `probe22`, `prefill32` y `prefill32b` usan el mismo ejecutable instrumentado. Las dos últimas agregan `--prefill auto:32768` al [comparador](../../scripts/muse_kv.py) con `--basalt-lab`. La ventana del modelo continúa en 131.072 tokens. La lectura de la auditoría pasó de bloques de 37.632 a 30.720 tokens y el motor informó que necesitaba 4,37 GiB en vez de 5,17 GiB para sus búferes. Es una reserva temporal que comparte recursos con la caché de expertos.

| Serie | Iniciales, suma | Repeticiones, suma | Primer token de auditoría | Primer token de edición |
|---|---:|---:|---:|---:|
| 0.10.0 previa | 29,56 s | 13,74 s | 10,47 s | 7,94 s |
| 0.12 instrumentada | 33,18 s | 13,56 s | 13,11 s | 8,83 s |
| 0.12 con tope, primera | 28,99 s | 13,11 s | 11,18 s | 7,06 s |
| 0.12 con tope, segunda | 29,78 s | 13,06 s | 11,37 s | 7,68 s |

El promedio de las dos sumas iniciales con tope es 29,39 s, un 11,4 % menos que la medición instrumentada sin tope. Las seis respuestas coincidieron exactamente en las tres series de la 0.12, con los mismos fallos de formato y validación. Una ejecución quedó por delante de la 0.10.0 y la otra por detrás. Falta alternar motores y comprobar los resultados con herramientas para evaluar el cambio de versión.

## Control con herramientas

El [control de lectura](../../scripts/basalt_herramientas.py) compara las versiones con el mismo archivo de proyecto, contexto de 131.072, temperatura cero y razonamiento xhigh. Consulta memoria, perfiles y otra vez memoria. Exige leer ambos archivos y acertar el JSON. Registra tiempos completos, llamadas, RAM residente del árbol de procesos y VRAM libre por episodio. El tiempo de la tercera consulta por sí solo no demuestra reutilización de KV. Este control corto detecta regresiones de herramientas y se evalúa por separado de la lectura de 91.000 tokens.

Primera pareja en serie con el Python local y la carpeta de datos. Usar carpetas nuevas para invertir el orden en la segunda pareja. Revisar `tools.jsonl`, `samples.json`, `base.sha256` y `engine.json` antes de consolidar.

```powershell
& $py -B scripts/basalt_herramientas.py --data $datos --work artifacts/b12diag/tools10b
& $py -B scripts/basalt_herramientas.py --data $datos --work artifacts/b12diag/tools12a --basalt-lab artifacts/b12diag/src
```

La carpeta `tools10a` se excluye porque el servidor intentó escribir su registro fuera del ensayo y falló antes de cargar. Desde `tools10b` el perfil del proceso apunta a la carpeta temporal de cada prueba en ambas versiones. La pareja `tools10b` y `tools12a` se lanzó en serie. Esperar el cierre de ambos servidores y comprobar los tres episodios por versión antes de invertir el orden.

### Primera pareja con herramientas

| Motor | Memoria | Perfiles | Memoria repetida | Suma | VRAM libre mínima | RAM residente máxima |
|---|---:|---:|---:|---:|---:|---:|
| 0.10.0 | 2,782 s | 2,078 s | 1,593 s | 6,453 s | 1.152 MiB | 15.204,6 MiB |
| 0.12 instrumentada con tope | 2,485 s | 1,906 s | 0,937 s | 5,328 s | 1.164 MiB | 15.329,1 MiB |

Las seis consultas leyeron ambos archivos y devolvieron valores correctos al admitir un único bloque JSON final con explicación. Solo la última de 0.12 cumplió el formato estricto. La 0.12 tardó un 17,4 % menos en la serie, sin incluir la carga. Generó 1.444 tokens frente a 1.738. Tras recibir los archivos en la consulta repetida, los registros muestran 6.680 de 6.684 tokens reutilizados en 0.12 frente a 424 en 0.10.0. El historial de llamadas puede variar, así que la diferencia de tiempo no se atribuye exclusivamente al motor. Ambas versiones usaron el mismo paquete y ZIP.

Para la segunda pareja se inició primero `tools12b` y luego se programó `tools10c` en serie. El control ahora registra `values_ok` por separado de `ok` y extrae también los otros tres archivos ofrecidos a la herramienta de búsqueda. En la primera pareja solo se invocó la lectura directa de los dos perfiles. Revisar registros y comparar la coincidencia del historial antes de interpretar la reutilización.

### Orden inverso y balance

| Motor | Memoria | Perfiles | Memoria repetida | Suma | VRAM libre mínima | RAM residente máxima |
|---|---:|---:|---:|---:|---:|---:|
| 0.12 instrumentada con tope | 2,500 s | 1,687 s | 1,469 s | 5,656 s | 1.164 MiB | 15.425,6 MiB |
| 0.10.0 | 2,766 s | 2,109 s | 1,563 s | 6,438 s | 1.152 MiB | 15.203,5 MiB |

En ambas parejas la 0.12 tardó menos. La suma media pasó de 6,446 a 5,492 s, un 14,8 % menos. En las repeticiones se mantuvo la diferencia de reutilización de 6.680 frente a 424 tokens tras la lectura de archivos. Las dos versiones acertaron los valores en 6 de 6 consultas. El JSON estricto se cumplió en 2 de 6 con 0.12 y en 0 de 6 con 0.10.0. No se guardaron los mensajes completos enviados al motor para cotejarlos byte a byte. Hubo variación de longitud y formato en la 0.12. La mejora en estas dos consultas de lectura aún no justifica actualizar.

La siguiente pareja se lanzó en `json10a` y `json12a` con `--json-estricto`. Solo cambia la instrucción de formato. El evaluador sigue exigiendo dos lecturas correctas y la respuesta JSON exacta. Los [controles del evaluador](../../tests/test_basalt_herramientas.py) distinguen el contenido del formato y rechazan respuestas duplicadas o lecturas incompletas.

### Refuerzo de formato

El [CSV por episodio](herramientas.csv) distingue el JSON directamente utilizable de una respuesta correcta dentro de un bloque de texto. El [consolidador](../../scripts/resumir_basalt_herramientas.py) recibe las carpetas de cada serie en orden. Verifica que el paquete, el contexto y el ZIP coincidan, y coteja los turnos y tokens generados con el registro del servidor. Las columnas de caché se refieren al último turno de cada consulta.

| Serie | JSON correcto | Tiempo total | Tokens generados | KV en la repetición | VRAM libre mínima | RAM residente máxima |
|---|---:|---:|---:|---:|---:|---:|
| json10a | 3/3 | 5,078 s | 1.078 | 468/6.728 | 1.140 MiB | 15.139,0 MiB |
| json12a | 3/3 | 4,719 s | 1.184 | 6.724/6.728 | 1.162 MiB | 15.262,1 MiB |
| json12b | 3/3 | 4,969 s | 1.256 | 6.724/6.728 | 1.164 MiB | 15.350,3 MiB |
| json10b | 3/3 | 5,015 s | 1.078 | 468/6.728 | 1.140 MiB | 15.139,1 MiB |

Con el refuerzo, ambas versiones acertaron 6/6 con JSON estricto. La 0.12 tardó un 7,1 % menos en la primera pareja y un 0,9 % menos al invertir el orden. La media bajó de 5,047 a 4,844 s por serie (4,0 %). Al excluir la repetición, las dos consultas distintas sumaron 3,822 s en 0.10.0 y 3,899 s en 0.12 (2,0 % más). La repetición bajó de 1,219 a 0,946 s, con más tokens aprovechados en caché en las dos corridas de 0.12. El refuerzo sigue limitado al ensayo. Conservar 0.10.0 hasta comparar ediciones verificadas en proyectos mayores.

### Edición de código con herramientas

La pareja `edits10a` y `edits12a` se lanzó en serie con `--ediciones` en lugar de `--json-estricto`. Cada motor trabaja con dos copias separadas de los cinco archivos ofrecidos. En la primera edita el historial y las dimensiones de imagen, en la segunda la tasa de generación y la clasificación de daño. Se alternan los proyectos en ese orden por tarea, primero las dos ediciones JS y luego las dos de C#. Cada episodio empieza con mensajes nuevos. Se conservan el proceso y las cachés del motor.

El campo `changed` solo indica que el archivo cambió. Revisar los cuatro archivos de diferencias de cada carpeta antes de ejecutar `./scripts/Verificar-Muse.ps1 -Model qwen -Sessions artifacts/b12diag/edits10a` y su equivalente de 0.12. Comprobar que los cambios estén limitados a las funciones solicitadas. Calificar con las pruebas funcionales y los tiempos de `tools.jsonl`. Para consolidar los resultados de las copias revisadas, usar `scripts/resumir_basalt_herramientas.py --ediciones artifacts/b12diag/edits10a artifacts/b12diag/edits12a`. Se exige un cambio efectivo y al menos un control ejecutado sin fallos para aprobar la tarea.

En la primera pareja ambas versiones pasaron las tres primeras ediciones con 53/53 controles. La suma de esas tareas fue de 33,249 s en 0.10.0 y 23,969 s en 0.12. En el marcador ambas alteraron el valor de un modo existente. La 0.12 además exigió una preposición extra. Resultado global de 84/85 controles frente a 68/85, con tres tareas correctas de cuatro en ambos casos. No se recomienda cambiar el principal. Falta invertir el orden y contrastar la estabilidad de la cuarta edición.

## Plan de comparación

1. Separar la lectura inicial de la generación. Medir la memoria cedida por la caché de expertos y el tiempo de recuperación al final del prompt.
2. Contrastar un cambio de tamaño de bloque con la variante 22 manteniendo el mismo conjunto de archivos, la reserva de memoria y el orden de las capas.
3. Comparar con el mismo paquete, orden alternado, temperatura, presupuesto, DFlash y capacidad. Separar primera lectura, reutilización y verificación. Probar en 96K y 128K con el chat corto y luego en 128K con las dos tareas largas. Comprobar apertura, cierre y recarga de modelo en Windows.
4. Conservar tiempos, margen de memoria comprometida, VRAM, estabilidad del prefijo, formato de salida y pruebas del código generado. Evaluar la actualización según el tiempo hasta una respuesta correcta y el margen de recursos.

Las [notas de Basalt 0.12](https://github.com/jesdga95/basalt/releases/tag/v0.12.0) detallan cambios de lectura de prompts, caché y gestión de expertos en Windows. La [guía de CUDA sobre memoria fijada](https://docs.nvidia.com/cuda/cuda-c-best-practices-guide/index.html#pinned-memory) explica el coste de fijar páginas y la necesidad de medir su efecto en el sistema. Estos antecedentes orientan el ensayo. El rendimiento de Forja se decide con mediciones locales.

## Ensayo de DFlash y memoria del 30 de diciembre de 2026

[Resultados de las ocho configuraciones](serie-basalt.csv). RTX 5080 de escritorio, 32 GiB de RAM, Qwen4 estándar con presupuesto de 2.048 tokens, ventana de 131.072, KV int8, DFlash 2 con ocho propuestas y reserva de 1.050 MiB. Cada proceso verificó el SHA-256 del mismo paquete. Cada corrida tuvo su propia caché y configuración temporal. Se dejó la adaptación automática de expertos, sin forzar los 24 intercambios del diagnóstico anterior.

- `b10` usa el motor instalado, `b12` el paquete de [0.12.0](https://github.com/jesdga95/basalt/releases/tag/v0.12.0) y `d10` una compilación local de [0.10.0](https://github.com/jesdga95/basalt/releases/tag/v0.10.0) con los dos cambios de [DFlash #3125](https://github.com/jesdga95/basalt/pull/3125). Para reproducir la compilación, aplicar el parche a la etiqueta limpia y compilar en Release con MSVC 14.44, CUDA 13, arquitectura 120, modelo qwen4exp y los objetivos `basalt` y `qwen4exp_dflash2_proposal_test`. La prueba de propuestas pasó. La comparación de binarios oficiales con la compilación propia incluye posibles diferencias de compilador.
- `base` conserva los parámetros predeterminados. `c` agrega `--checkpoint-mib 384`. `cp` agrega además `--prefill auto:32768`. La 0.12 ya trae el manejo de DFlash en RAM. El ensayo no desactiva el borrador.
- Ejecutar [memoria_muse.py](../../scripts/memoria_muse.py) con `qwen --serie-basalt --data <datos> --work artifacts/q4-opt/<serie>` y las opciones correspondientes. Para b12 y d10 agregar `--basalt-lab <árbol en artifacts>` con serve y bin. Cada carpeta de salida debe ser nueva. Se usa el plan de [código de Forja](../../scripts/muse_codigo.py) de la revisión 495f8090, con cortes de 113028 y 72285 caracteres. Revisar el JavaScript antes de ejecutar [Verificar-CodigoMuse.ps1](../../scripts/Verificar-CodigoMuse.ps1) con `-Model qwen -Work <carpeta>`. Consolidar con [resumir_serie_basalt.py](../../scripts/resumir_serie_basalt.py) pasando primero el CSV nuevo y después las carpetas en orden de ejecución.
- El arranque va del lanzamiento a la disponibilidad del servidor. El total suma seis consultas tras el calentamiento, sin pausas ni arranque. Se midieron perfil y edición de código, su repetición inmediata y dos controles con una constante modificada. Los campos posicionales valen 10 y 5 puntos por par de tareas. La forma de la respuesta y las 19 pruebas de cada función se registran aparte. Cero pruebas acreditadas con forma inválida significa que no se ejecutó esa respuesta. El control de contenido verifica los dos valores incluso dentro de un objeto.
- RSS es la suma de memoria residente del árbol de procesos y puede contar páginas compartidas más de una vez. La memoria privada comprometida se informa aparte. El incremento de VRAM se calcula respecto a la mediana global antes del lanzamiento. El muestreo cada 0,35 s más la consulta al controlador puede omitir picos breves. Una corrida por configuración en el orden del CSV, sin limpiar la caché de archivos de Windows. Las repeticiones con caché son parte del trabajo, no réplicas independientes.

| Serie | Arranque s | Seis consultas s | Campos /30 | JS acreditado /38 | RSS GiB | VRAM libre mín. MiB |
|---|---:|---:|---:|---:|---:|---:|
| b10-base | 34,17 | 57,74 | 21 | 38 | 19,81 | 1151 |
| b10-c | 33,80 | 56,62 | 20 | 19 | 19,84 | 1163 |
| b10-cp | 33,82 | 54,42 | 20 | 19 | 19,99 | 1163 |
| b12-cp | 38,26 | 58,56 | 19 | 38 | 20,45 | 1161 |
| b12-c | 32,08 | 62,85 | 13 | 19 | 20,42 | 1149 |
| b12-base | 32,12 | 63,43 | 13 | 19 | 20,49 | 1162 |
| d10-cp | 39,83 | 53,25 | 13 | 0 | 20,04 | 1152 |
| d10-base | 33,80 | 55,23 | 18 | 12 | 20,34 | 1164 |

Se recomienda conservar la 0.10 instalada. Se suman los campos correctos por posición incluso en listas de longitud incorrecta. Las dos ediciones de d10-cp carecían del formato requerido. En d10-base la primera función falló siete comprobaciones y la repetición no se pudo ejecutar. Las 16 respuestas de control devolvieron los valores correctos en objetos en lugar de listas. Todas las series reutilizaron 91.638 y 91.567 tokens en las repeticiones y releyeron la entrada al cambiar la constante.

DFlash redujo su segundo búfer de 220 a 19,5 MiB en GPU. La caché automática pasó de 6.176 a 6.319 posiciones al comparar b10-base y d10-base. El límite de checkpoints redujo la reserva de 632 a 379 MiB sin una reducción consistente del pico residente. La lectura inicial de perfil pasó de bloques de 37.632 a 30.720 tokens y de 5,17 a 4,37 GiB temporales. Estas diferencias internas no se pueden sumar como memoria libre. Una sola tanda no establece causalidad sobre los aciertos.

### Repetición de los dos perfiles con las dos funciones correctas

En la [segunda tanda](serie-basalt-r2.csv) se invirtió el orden con los mismos motores, pesos y seis entradas. La 0.12 ajustada terminó en 56,91 s con 22/30 campos y 1.161 MiB libres como mínimo. La 0.10 instalada terminó en 57,29 s con 19/30 y 1.146 MiB libres. Ambas pasaron 38/38 pruebas de código. Los dos controles acertaron el contenido en ambas versiones. Solo el cambio de constante de 0.10 cumplió el formato.

La media de dos tandas fue de 57,52 s para 0.10 y 57,73 s para 0.12 ajustada. El orden de velocidad se invirtió. Los aciertos acumulados fueron 40/60 y 41/60 campos y 76/76 pruebas por motor. No hay ventaja clara para actualizar. La RAM residente máxima de 0.12 fue mayor en ambas tandas. Los campos excluyen los dos controles y las repeticiones de la tarea no son muestras independientes.

### Protocolo de 96K para la siguiente comparación

Usar la misma serie de seis consultas con `--serie-basalt --basalt-contexto-k 96`, razonamiento estándar y un máximo de 6.144 tokens de salida por consulta. La entrada más larga registrada ocupa 91.642 tokens y deja 518 de margen adicional dentro de los 98.304. Los límites del ensayo de 128K se conservan por separado. Comparar b10-base con b12-cp dentro de la misma capacidad y guardar un CSV independiente. El consolidador rechaza mezclar capacidades. Una respuesta truncada no acredita la tarea.

Primera tanda de 96K, control b10-base-96. Las seis consultas tardaron 58,55 s en total y el arranque 34,21 s. Mínimo de VRAM libre de 1.164 MiB, pico residente de 20.405 MiB y 10/30 campos correctos por posición. Las dos ediciones devolvieron listas de longitud incorrecta, por lo que no se ejecutó el código. Los controles acertaron los valores y fallaron el formato. La caché reutilizó 91.638 y 91.567 tokens y releyó el texto tras cambiar la constante. Esperar la comparación y una repetición antes de atribuir diferencias al tamaño del contexto.

La 0.12 ajustada tardó 57,44 y 56,46 s en las dos tandas de 96K. Ambas ediciones iniciales devolvieron los seis elementos requeridos y pasaron 19/19 pruebas cada una. Las repeticiones devolvieron listas de 11 y 10 elementos al separar campos anidados. Terminaron con `stop` y 2.337 tokens, lejos del límite de 6.144. No corresponde atribuirlo a una salida truncada ni hay evidencia suficiente para culpar a la caché. Los controles de prefijo recuperaron los valores correctos en ambas tandas.

En la [segunda tanda de 96K](serie-96k-r2.csv), 0.10 tardó 56,84 s, acertó 19/30 campos y entregó una edición válida de dos. La 0.12 logró 18/30 y una edición válida. Ver las [dos tandas y la decisión](../OPTIMIZACION.md#qwen4-en-96k-con-dos-tandas). La diferencia media fue de 0,74 s a favor de 0.12, con más RAM residente en ambas tandas.

### Serie de 91K con visión diferida y 7 GiB de expertos

**[Ensayo de 6 GiB en 128K](serie-6g-128.csv).** Las seis consultas tardaron 55,765 s en la 0.12 de 6 GiB, 56,810 s en la 0.12 de 7 GiB y 56,381 s en la 0.10. En 6 GiB quedaron 1.162 MiB de VRAM libre y el pico residente fue de 20.845 MiB. El máximo de búsquedas de expertos desde archivo fue 0,9 %. Las dos respuestas de edición fueron idénticas a las de 96K y volvieron a incumplir el formato exigido. En conjunto, ninguna de las cuatro ediciones con 6 GiB permitió ejecutar directamente el verificador. Conservar la 0.10. La pequeña ventaja de tiempo de la 0.12 con 6 GiB no compensa esta regresión.

**[Ensayo de 6 GiB en 96K](serie-6g-96.csv).** Las seis consultas sumaron 55,680 s frente a 58,666 s en la 0.10 y 53,832 s en la 0.12 de 7 GiB. La 0.12 de 6 GiB dejó 1.162 MiB de VRAM libre como mínimo y alcanzó 20.617 MiB de RAM residente en el árbol de procesos. El máximo de búsquedas de expertos desde archivo fue 0,9 %. Las dos ediciones incluyeron una función en una posición incorrecta del array. El verificador las rechazó antes de ejecutar JavaScript. Ambas referencias entregaron las dos funciones en la posición solicitada. Una tanda no permite atribuir esta regresión al presupuesto. Mantener 0.10 como principal.

El resumen registra cuántas consultas de 91K informan el porcentaje de búsquedas de expertos atendidas desde archivo y el máximo de esos porcentajes. El prefijo de calentamiento queda fuera. En las cuatro series originales `b10-mixta` y `b12-mixta` de 96K y 128K, hubo seis lecturas con datos por serie. Los máximos fueron 0,2 % en 0.10 y 0,6 % en 0.12 en ambos contextos. Es una proporción de búsquedas durante generación. La caché de archivos de Windows puede atenderlas sin una lectura física del SSD. Comparar con `--perfil-6g` antes de atribuirle una penalización de tiempo al presupuesto reducido.

El ensayo contrasta el perfil de referencia 0.10 con el ejecutable de [visión diferida](../BASALT-VISION.md) en 0.12. Usar los seis mensajes de texto originales, sin imágenes, para medir cuánto queda libre cuando el codificador nunca se activa. En 96K ejecutar primero 0.10 y en 128K primero 0.12. Mantener los pesos y las entradas idénticos. Usar una carpeta nueva por serie. El ensayo compara perfiles completos. Una variación no se puede atribuir solo a DFlash, la visión o el límite de RAM.

```powershell
& $py -B scripts/memoria_muse.py qwen --serie-basalt --data $datos --work $control --basalt-contexto-k $k
& $py -B scripts/memoria_muse.py qwen --serie-basalt --data $datos --work $ensayo --basalt-contexto-k $k --perfil-7g --basalt-lab $motor --checkpoint-mib 384 --prefill auto:32768
```

En el ensayo, `--perfil-7g` limita a 7 GiB el presupuesto de expertos y configura 512 MiB para conversaciones de al menos 1.024 tokens. Los registros del control anterior de 0.10 muestran guardados de hasta 1.285 MiB en 96K y 1.251 MiB en 128K. La caché de 512 MiB que funcionó con herramientas y consultas cortas podría resultar insuficiente para conservar una conversación completa de 91K. Distinguir el retorno a una conversación de la reutilización inmediata del prefijo y del control tras modificar una constante.

El [resumen](../../scripts/resumir_serie_basalt.py) suma las fases de lectura y generación del motor y las propuestas aceptadas de DFlash. Incluye las continuaciones al terminar el presupuesto de razonamiento y omite el calentamiento. Los tokens internos pueden diferir de los informados por la API. El tiempo de las seis consultas sigue siendo la medida principal. La comprobación del analizador sobre 14 registros anteriores encontró cuatro continuaciones por serie. Revisar las respuestas de edición antes de ejecutar el verificador de JavaScript y separar la falta de formato de los fallos de la función.

## Bloques de lectura de 16K

[96K en RTX 5080](lectura-16k-96.csv). Las seis consultas tardaron 51,94 s frente a 53,83 s con bloques de 32K en la misma 0.12. La lectura inicial acumulada bajó de 17,56 a 13,07 s. El proceso alcanzó 20.544 MiB residentes y 17.430 MiB privados, con al menos 1.163 MiB libres de VRAM. Las seis respuestas coincidieron carácter por carácter con las de 16K en 128K, incluidos los fallos de formato de ambas ediciones. Se mantiene `auto:32768` en el perfil de desarrollo. El ahorro de 1,89 s no compensa perder la entrega automática de las funciones.

[128K en RTX 5080](lectura-16k-128.csv). Repetir la serie mixta de 0.12 con `--prefill auto:16384` en lugar de `auto:32768` y carpeta nueva `b12-mixta-128-p16`. El bloque máximo observado pasó de 30.720 a 15.360 tokens. Las dos lecturas iniciales sumaron 13,16 s frente a 20,37 y 16,61 s de las dos tandas de 32K. Las seis consultas tardaron 52,28 s frente a 56,81 y 55,76 s. Se reutilizaron 91.567 tokens en la edición y quedaron al menos 1.163 MiB de VRAM libres.

No promover este cambio. Ninguna edición respetó la estructura solicitada. La primera incluyó texto adicional y la segunda devolvió nueve campos. Como diagnóstico se revisó cada respuesta y se extrajo la última cadena JSON que comienza con `function generationRate(` mediante `JSONDecoder.raw_decode`. Ambas funciones aisladas pasaron 19/19 con `node tests/muse-chat.cjs <archivo> velocidad`. Los ceros del CSV reflejan el fallo de entrega automática. Los aciertos de las dos consultas de perfil sumaron 6 frente a 14 y 13 en las tandas de 32K. Una corrida no permite atribuir esos fallos únicamente al bloque de lectura.

## Serie mixta con 91.000 tokens

**Resultado con orden invertido.** [Dos tandas válidas en 128K](serie-7g-128-repeticion.csv), con los mismos pesos y longitudes. Las seis consultas promediaron 55,89 s en 0.10 y 56,29 s en 0.12. La primera lectura de perfil y edición sumó 17,67 y 17,98 s en 0.10 frente a 20,37 y 16,61 s en 0.12. La demora inicial de 0.12 no se repitió. El arranque varió mucho entre tandas y se contabiliza aparte.

En 0.12 las cuatro respuestas de edición entregaron la función en la posición solicitada y pasaron 76/76 controles de JavaScript. En 0.10 lo hicieron dos de cuatro. Una tercera función pasó por separado al extraerla manualmente. Esto mide el contrato de entrega y el comportamiento de la función. Los demás campos tuvieron errores en ambas versiones. Mínimos de VRAM libre de 1.161 MiB en 0.10 y 1.163 MiB en 0.12. La memoria privada de 0.12 bajó alrededor de 2,65 GiB, pero el pico residente fue 181,5 MiB mayor en la repetición. Mantener el motor predeterminado hasta validar la integración con herramientas. Para reproducir el CSV, pasar al resumen los directorios de 0.12 y 0.10 originales y luego 0.10 y 0.12 con sufijo `-r3`.

**Capacidad elástica en 128K.** En la primera tanda y en `-r3`, 0.10 inició con 6.162 y 6.168 plazas para expertos. Al crecer la KV a 95.844 celdas quedaron 5.538 y 5.544. En 0.12 se observaron 6.269 y 6.297 al inicio y 5.654 y 5.682 al llegar a 96.048 celdas. El resumen obtiene `kv_celdas_max` y `slots_kv_min` de los eventos de KV elástica sin contar préstamos temporales de lectura. Son capacidades, no aciertos de caché. Las 21 pruebas de `test_memoria_muse.py` pasaron.

La [guía de Basalt 0.12 sobre reproducibilidad](https://github.com/jesdga95/basalt/blob/v0.12.0/docs/configuration/placement.md) explica que la memoria libre y el historial afectan la ubicación de expertos. La variación de plazas observada no demuestra por sí sola la causa de las diferencias de respuesta. Si se ensaya una cantidad fija, separar ese diagnóstico de las mediciones del perfil automático.

**Control 0.10 en 128K con UTF-8 restaurado.** En `b10-mixta-128-r3` coincidieron los hashes del motor, pesos y plan, las longitudes de entrada y los 91.567 tokens reutilizados en la edición. Las seis consultas tardaron 55,40 s frente a 56,38 s, pero el motor generó 9.523 tokens en lugar de 10.011. En la primera edición devolvió siete campos en vez de seis. El índice 6 revisado y extraído por separado pasó 19/19 en `tests/muse-chat.cjs`. La repetición omitió la función. Las dos respuestas fallaron la estructura solicitada. El tiempo menor con una tarea incompleta no cuenta como mejora. Verificar varias corridas antes de atribuir diferencias a DFlash o a la versión.

La prueba `test_consigna_json_enviada_con_acentos` intercepta la solicitud de ambos motores antes de abrir la conexión y compara el mensaje completo, incluida la consigna agregada por el cliente. Así detecta cambios de caracteres incluso si no varía el número de tokens. Pasaron las 35 pruebas de `python -B -m unittest discover -s tests -p "test_*muse*.py"`.

**Corrección de la segunda tanda.** Excluir las dos corridas `-r2` del balance. Al cambiar la ruta del ejecutable de Glimmer, una conversión de caracteres en el comparador alteró los acentos de la instrucción JSON agregada al código. Los hashes del plan seguían iguales, pero el servidor recibió 91.646, 91.575 y 91.189 tokens en vez de 91.642, 91.571 y 91.185. Se restauró UTF-8 en el comparador. El resumen ahora registra la longitud de cada consulta y rechaza combinaciones con longitudes diferentes. Repetir en `-r3` con el orden inverso. Los diagnósticos de formato de `-r2` solo describen la entrada alterada.

**Formato en la segunda tanda de 128K.** La 0.10 tardó 60,52 s en las seis consultas con cinco continuaciones. En la edición inicial devolvió nueve elementos y ubicó la función en el noveno en vez del sexto. La evaluación estricta conserva el fallo de formato y cero controles acreditados. Como diagnóstico separado, tras revisar el código, se extrajo el índice 8 del array de `b10-mixta-128-r2/qwen/edicion-estandar-inicial.json` y se ejecutó `node tests/muse-chat.cjs <función.js> velocidad`. Pasó 19/19 al extraerlo manualmente. La repetición también pasó 19/19 en la posición solicitada. No interpretar un cero por estructura inválida como 19 errores de programación.

El comparador admite `--prefill auto:16384` para aislar el efecto del bloque de lectura en una futura tanda. El resumen distingue `prefill_configurado` de `bloque_max`. Verificado sobre los registros originales de 128K, que dieron 37.632 tokens con `auto` y 30.720 con `auto:32768`. Pasaron las 19 pruebas de `test_memoria_muse.py`. El ajuste de 16.384 aún no se midió ni se aplicó al chat.

**Control de orden en 128K.** La segunda tanda invierte el orden de la primera, con 0.10 seguida de 0.12 en directorios nuevos `b10-mixta-128-r2` y `b12-mixta-128-r2`. Comparar lectura inicial, primer token, seis consultas y edición por separado antes de modificar parámetros. La [configuración oficial de 0.12](https://github.com/jesdga95/basalt/blob/v0.12.0/docs/configuration/index.md) admite `auto:16384` como siguiente escalón inferior a `auto:32768`. Este límite corresponde al bloque de lectura. La ventana se mantiene en 131.072 tokens.

RTX 5080, Qwen4 estándar y mismos pesos. Una corrida por combinación. Se invirtió el orden en 128K. Seis consultas con el motor listo, sin sumar el arranque. Datos de [96K](serie-7g-96.csv) y [128K](serie-7g-128.csv).

| Contexto | Basalt | Arranque s | Seis consultas s | RSS MiB | Memoria privada MiB | VRAM libre mínima MiB |
|---|---|---:|---:|---:|---:|---:|
|96K|0.10|34,33|58,67|20.757|20.565|1.161|
|96K|0.12|30,47|53,83|20.845|17.856|1.148|
|128K|0.10|34,24|56,38|21.106|20.616|1.161|
|128K|0.12|30,17|56,81|20.438|17.829|1.163|

La 0.12 redujo el tiempo un 8,2 % en 96K. En 128K tardó 0,43 s más, con 13,14 s hasta el primer token de la primera consulta frente a 10,33 s. Ambas superaron 1 GiB libre durante el muestreo. La menor memoria privada de 0.12 no implica la misma reducción de RAM residente.

Las ocho funciones pasaron 19/19 controles cada una. En la edición repetida, los campos esperados pasaron de 2/4 a 4/4. En el control con cambio de constante ambas recuperaron el contenido pero incumplieron el formato. Ambas reutilizaron 91.638 y 91.567 tokens en las repeticiones inmediatas. La 0.12 no registró tamaño de guardado de conversación larga. Falta probar retorno tras expulsar el prefijo. DFlash aceptó 7.375 de 10.942 propuestas en 0.12 y 7.171 de 11.308 en 0.10. No se puede atribuir la diferencia a un ajuste individual.

Para repetir, ejecutar `scripts/memoria_muse.py qwen --serie-basalt --data <datos> --work <nuevo> --basalt-contexto-k 96` y repetir con 128. Para 0.12 agregar `--perfil-7g --basalt-lab artifacts/vision12/src --checkpoint-mib 384 --prefill auto:32768`. Usar un directorio distinto por corrida. Revisar cada función, ejecutar `scripts/Verificar-CodigoMuse.ps1 -Model qwen -Work <directorio>` y resumir con `scripts/resumir_serie_basalt.py <nuevo.csv> <control> <candidato>`. Conservar 0.10 como predeterminada hasta repetir 128K y probar el ciclo completo desde el chat. 192K y 256K quedan pendientes.
