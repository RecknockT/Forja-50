# Razonamiento de Qwen4 en Forja

Con Qwen4 original o sin censura sobre Basalt, elegí el nivel junto al modelo en el chat integrado o en **Configuración → Modelo y contexto → Razonamiento de Qwen4**. La preferencia es global y se guarda al cambiarla. El motor la lee al comenzar la siguiente consulta, sin recargar pesos. Una generación en curso conserva su nivel, incluidas las continuaciones de herramientas de la misma sesión. Cambiar de contexto sigue requiriendo reiniciar el motor.

| Opción | Señal de la plantilla | Presupuesto de razonamiento |
|---|---|---|
| Bajo | low | 1.024 tokens |
| Estándar | Predeterminada de Qwen4, high | 2.048 tokens |
| Alto | high | 4.096 tokens |
| Máximo | xhigh | Sin límite independiente |

Estándar conserva la configuración anterior. Alto amplía el presupuesto con la misma intensidad nativa. En Máximo, Basalt recibe `reasoning_effort=xhigh` y `reasoning_budget_tokens=0`. El cero retira el límite separado y la reserva para la respuesta. En la prueba, razonamiento y respuesta compartían 8.192 tokens de salida. Un problema largo puede agotar ese espacio. La capacidad de contexto es independiente.

No se modificaron Gromi, llama.cpp de respaldo ni KVMem en RTX 3090. La elección en el chat requiere la interfaz integrada de Forja.

## Comparación del 30 de diciembre de 2026

RTX 5080 de escritorio de 16 GB, 32 GB de RAM, Qwen4 original, Basalt 0.10.0, DFlash 2 con SPEC 8, KV INT8 y OpenCode 2.7.0. Se usaron copias aisladas de Forja. Hubo un arranque por contexto y un saludo de calentamiento excluido. Cada nivel se eligió en el chat. Se comprobó la persistencia y sincronización con Configuración, el cambio inverso desde Configuración y la continuidad del mismo proceso de Basalt dentro de cada contexto. En 96K el orden fue Estándar, Máximo, Alto y Bajo. En 128K se invirtió.

| Contexto | Nivel | Media por tarea | Aciertos | RAM pico (MiB) | VRAM adicional (MiB) | CPU media | GPU media |
|---|---|---:|---:|---:|---:|---:|---:|
| 96K | Bajo | 1,77 s | 6/6 | 16.719 | 13.979 | 42,6 % | 66,6 % |
| 96K | Estándar | 1,85 s | 5/6 | 15.406 | 14.019 | 39,8 % | 59,8 % |
| 96K | Alto | 2,07 s | 6/6 | 16.433 | 13.983 | 45,1 % | 68,7 % |
| 96K | Máximo | 1,92 s | 6/6 | 15.975 | 13.970 | 48,4 % | 72,0 % |
| 128K | Bajo | 1,77 s | 6/6 | 15.384 | 13.991 | 42,2 % | 61,0 % |
| 128K | Estándar | 2,23 s | 6/6 | 16.685 | 14.006 | 43,6 % | 71,4 % |
| 128K | Alto | 1,71 s | 6/6 | 15.978 | 13.979 | 42,7 % | 66,4 % |
| 128K | Máximo | 2,08 s | 6/6 | 16.386 | 13.992 | 46,0 % | 77,7 % |

Los [datos por tarea](QWEN4-RAZONAMIENTO.csv) miden desde el envío hasta la aparición del tiempo de respuesta en el chat. El muestreo de recursos se hizo aproximadamente cada 200 ms durante ese intervalo. CPU y GPU corresponden al equipo completo. La RAM suma los conjuntos de trabajo de Forja y sus procesos, con posible doble conteo de páginas compartidas. La VRAM adicional es la caída máxima de memoria libre en la placa respecto al inicio del proceso. El orden y la caché acumulada influyen en la RAM. Los picos no son requisitos mínimos.

Cada consulta usó un chat nuevo. Se comprobó el resultado ignorando espacios y diferencias menores de formato.

1. Confirmar en español que entiende el idioma con «SÍ».
2. Calcular la hora final desde las 23:18 tras 17 minutos, dos tareas paralelas de 23 y 38 minutos y 9 minutos de revisión. Se esperaba 00:22.
3. Contar los enteros de 1 a 1.000 divisibles por 6 o por 10, pero no por ambos, excluyendo múltiplos de 7. Se esperaban 171. El único error fue 205 con Estándar en 96K.
4. Simular una caché LRU vacía de tres posiciones con accesos A B C A D B E B A C. Se esperaban 8 fallos y orden final B A C de menos a más reciente.
5. Predecir la salida de `print([f() for f in [lambda: i for i in range(4)]])`. Se esperaban cuatro valores iguales a 3.
6. Corregir una resta en la función Python `suma(a, b)` mediante lectura y edición sin comandos. Se verificó el árbol sintáctico del archivo resultante frente a `return a + b`.

Hubo una sola repetición de cada tarea por combinación. Las ventanas se configuraron en 96K y 128K sin llenarlas. Esta muestra permite comprobar el selector y comparar estas consultas cortas. No permite clasificar los niveles de forma general ni medir consumo eléctrico. Se excluyeron los arranques interrumpidos por otra carga en GPU o por un fallo del registro de métricas. No hubo validación física de otros modelos de GPU ni del modelo sin censura.
