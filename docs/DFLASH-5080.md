# DFlash 2 en Forja con RTX 5080 y Basalt 0.11.0 r1

**Resultado.** No se recuperaron 400 tokens/s sostenidos en programación. La mayor velocidad en un ejercicio completo fue 378,65 tokens/s al unir intervalos en 96K. La escala 0,8 con SPEC 8 es candidata para seguir probando en 96K. Se mantiene la configuración actual en Forja. En 128K se desaconseja subir la escala con esta evidencia.

## Comparación principal

Dos sesiones por configuración y contexto, seis ejercicios en cada fila. Se suman los contadores antes de calcular las tasas. Los picos son el máximo de ambas sesiones.

| Contexto | Escala | Aceptados / propuestos | Aceptación | Tokens/s | Respuesta media | Tokens totales | RAM pico MiB | VRAM pico MiB |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 96K | 0,4 actual | 7402 / 10324 | 71,70 % | 349,7 | 5,37 s | 10243 | 15096 | 13419 |
| 96K | 0,8 | 6482 / 8878 | 73,01 % | 360,6 | 4,49 s | 8771 | 15120 | 13235 |
| 128K | 0,4 actual | 6155 / 9105 | 67,60 % | 327,0 | 5,00 s | 8808 | 15722 | 13409 |
| 128K | 0,8 | 7723 / 11628 | 66,42 % | 320,3 | 7,90 s | 11091 | 16463 | 13055 |

- En 96K la aceptación ganó 1,31 puntos y la generación un 3,1 %. La menor duración también refleja que Qwen4 generó 1.472 tokens menos. Las velocidades de las dos sesiones se solapan con las de la referencia.
- En 128K la aceptación cayó 1,18 puntos y la generación un 2,0 %. La segunda sesión a escala 0,8 usó herramientas durante 8,4 s en el ejercicio de fusión. Se contaron las siete llamadas de ese turno, incluidos sus 30.732 tokens de caché acumulados. El tiempo de herramientas se incluye en la respuesta y se excluye de la velocidad de generación. Los contadores de entrada y caché suman lecturas repetidas. Esta corrida duró 24,44 s para ese ejercicio. Las dos primeras sesiones de 128K de referencia y variante dieron 369,6 y 352,4 tokens/s respectivamente. Comparar solo una pasada cambia la magnitud de la diferencia.
- Se hicieron 14 sesiones completas, incluidos los registros recuperados. Se probaron las 42 funciones extraídas con 100 casos adicionales por función. Las 4.200 comprobaciones pasaron. Se aislaron las funciones de los textos explicativos y de las pruebas escritas por el modelo. Esto comprueba la lógica de los ejercicios. No acredita la sintaxis de cada respuesta completa ni equivalencia general de razonamiento.
- Las escalas 0 y 0,6 tienen una sesión por contexto y ajuste. La evidencia es exploratoria. El rendimiento varió incluso con la misma configuración. No corresponde reemplazar el perfil de uso diario a partir de estas diferencias.

## Sesiones completas

| Corrida | K | Escala | SPEC | Aceptación % | Tokens/s | Tokens | Respuesta s | Inicio s | RAM MiB | VRAM MiB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| memActual96 | 96 | base | 8 | 70,43 | 356,4 | 4575 | 4,78 | 19,81 | 14416 | 13419 |
| memControl96 | 96 | base | 8 | 72,74 | 344,6 | 5668 | 5,96 | 18,53 | 15096 | 13041 |
| memT0A96 | 96 | 0,0 | 8 | 70,32 | 339,2 | 2539 | 3,03 | 18,81 | 14461 | 13045 |
| memT6A96 | 96 | 0,6 | 8 | 68,90 | 328,7 | 4252 | 4,80 | 18,67 | 14693 | 13041 |
| memT6S6A96 | 96 | 0,6 | 6 | 69,43 | 331,7 | 3387 | 3,91 | 19,19 | 15048 | 13046 |
| memT8A96 | 96 | 0,8 | 8 | 73,20 | 371,9 | 3854 | 3,91 | 18,69 | 14800 | 13235 |
| memT8C96 | 96 | 0,8 | 8 | 72,86 | 352,2 | 4917 | 5,06 | 18,94 | 15120 | 13041 |
| memActual128 | 128 | base | 8 | 70,45 | 369,6 | 1549 | 1,80 | 18,14 | 13177 | 13409 |
| memControl128 | 128 | base | 8 | 66,95 | 319,2 | 7259 | 8,21 | 18,72 | 15722 | 13047 |
| memT0A128 | 128 | 0,0 | 8 | 72,87 | 353,0 | 987 | 1,51 | 19,38 | 14162 | 13025 |
| memT6A128 | 128 | 0,6 | 8 | 69,77 | 333,6 | 2560 | 3,14 | 19,31 | 14713 | 13041 |
| memT6S6A128 | 128 | 0,6 | 6 | 68,55 | 317,5 | 1072 | 1,79 | 19,12 | 14034 | 13041 |
| memT8B128 | 128 | 0,8 | 8 | 73,25 | 352,4 | 2217 | 2,55 | 29,34 | 14348 | 13055 |
| memT8C128 | 128 | 0,8 | 8 | 64,75 | 313,2 | 8874 | 13,25 | 19,25 | 16463 | 13045 |

## Qué cambió

En una copia de desarrollo de Forja probé el parámetro experimental `--exp df2_draw_temp=V` del ejecutable de Basalt 0.11.0 r1. La escala multiplica la temperatura que recibe el borrador. El valor interno habitual es 0,4. El valor 0 desactiva el muestreo de propuestas y deja que el borrador elija el token más probable. El modelo principal sigue verificando la salida. No se cambiaron la temperatura de Qwen4, el muestreo del modelo principal, la cuantización ni el límite de razonamiento. La modificación se hizo antes de iniciar el proceso nativo, dentro de la copia de laboratorio. El ejecutable instalado quedó intacto.

El punto de entrada del motor es `Engine::solo_draft_block` en `src/models/qwen4exp/serve/solo.cpp`. El parámetro interviene en solicitudes sin semilla fija que permiten muestrear propuestas. La política de `src/spec/draft_policy.cpp` valora el número de tokens que espera conservar y el costo de verificar cada ventana. Por eso una aceptación mayor puede coincidir con menos tokens por segundo.

## Método

- RTX 5080 de escritorio de 16 GB, 32 GB de RAM, Windows, Qwen4-35B-A3B NVFP4, KV int8, visión dinámica y 2.048 tokens de razonamiento. DFlash 2, perfil de expertos de Forja, reserva de 1.050 MiB y lectura automática hasta 16.384 con fracción CPU 0,15.
- Chat real de escritorio en WebView2, proyecto vacío, permisos de lectura y conversación nueva por corrida. Se habilitaron 98.304 y 131.072 tokens. Se midieron turnos cortos de programación, sin llenar la capacidad de contexto. No se evaluó edición de archivos ni uso prolongado de herramientas.
- Mismo saludo y tres ejercicios en el mismo orden que en [la comparación de motores](BASALT-BASE-5080.md). Fusión de listas en Python, agrupación de ventas en JavaScript y unión de intervalos en Python. El saludo y el título automático se excluyen de la velocidad. Se conservaron las respuestas naturales sin fijar una semilla, porque fijarla cambia el comportamiento de DFlash.
- En las filas con SPEC 6 el servidor anunció `requested-spec=6` y `verify-window=8`. La columna SPEC recoge lo pedido. La ventana efectiva anunciada fue de 8. Una ventana máxima de 8 tampoco implica verificar ocho tokens en cada paso.
- `memActual` identifica la referencia anterior y `memControl` la repetición de la configuración habitual. `memT8A96` se recuperó de la tanda previa. Se excluyó el intento de 128K interrumpido al pausar, sin respuesta completa. Se usaron carpetas aisladas por corrida y un solo motor a la vez. El estado de la caché de Windows y los recursos de fondo pueden variar entre arranques.
- Aceptación = suma de borradores aceptados dividida por la suma de propuestos. Velocidad = suma de tokens generados dividida por los segundos de generación nativa. Se sumaron los tramos de razonamiento y respuesta final incluso si el servidor separó el cierre del razonamiento en otra llamada. No se cuentan como generación los tokens de control inyectados entre tramos. Se usaron milisegundos del registro del motor, por lo que puede haber diferencias con el contador del chat.
- Respuesta es el promedio desde cada envío hasta que el chat informa la respuesta completa. Inicio va del lanzamiento del motor hasta que el agente queda disponible. Los picos de RAM física residente y VRAM dedicada son del proceso de Basalt. El margen de compromiso del CSV pertenece a todo Windows. Los picos son observaciones por sesión, no requisitos de inicio.


## Cómo reproducir la comparación

En una copia de desarrollo aislada se añadió al comando del motor, después de los argumentos de servicio, el par de argumentos `["--exp", "df2_draw_temp=0.8"]`. Para las otras variantes se sustituyó el número por `0.6` o `0.0`. La referencia omitió el par. En el perfil de prueba se solicitó `spec` 8 salvo en las dos filas S6. No se usó el parche experimental de carga. Las pruebas de la aplicación se lanzaron con directorios de datos separados y una copia instrumentada de la prueba de chat de escritorio.

El [CSV por ejercicio](DFLASH-5080.csv) conserva los contadores, los tiempos, la memoria y el ajuste de cada sesión. Para obtener la velocidad conjunta, dividir la suma de tokens generados por la suma de los tiempos de generación en segundos.
