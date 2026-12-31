# Qwen4 frente a Glimmer 1.5 con razonamiento máximo

Prueba local del 30 de diciembre de 2026 en Windows nativo, RTX 5080 de escritorio de 16 GB y 32 GB de RAM. Se comparan Qwen4-35B-A3B NVFP4 sobre Basalt 0.10.0 y Muse Glimmer 1.5 30B en el [port de Muse](MUSE-WINDOWS.md). Se mantuvieron los pesos, las cuantizaciones y las aceleraciones de cada perfil. La prueba mide el comportamiento de estos dos sistemas locales. Cada familia interpreta el nivel máximo a su manera.

## Resultados

Glimmer obtuvo diez aciertos más. Qwen4 terminó el conjunto en casi la mitad del tiempo. Se conservaron [las 96 respuestas finales y sus métricas](muse-qwen4-xhigh-5080.csv).

| Medida | Qwen4 | Glimmer 1.5 |
|---|---:|---:|
| Aciertos | 32/48 (66,7 %) | 42/48 (87,5 %) |
| Aciertos por ronda | 13, 11, 8 | 14, 14, 14 |
| Problemas resueltos en los tres intentos | 5/16 | 14/16 |
| Problemas resueltos al menos una vez | 15/16 | 14/16 |
| Diez casos originales | 25/30 | 30/30 |
| Programación avanzada | 3/9 | 6/9 |
| Razonamiento avanzado | 4/9 | 6/9 |
| Intentos agotados sin respuesta final | 6 | 6 |
| Tiempo mediano por solicitud | 1,51 s | 4,13 s |
| Tiempo mediano en los seis problemas nuevos | 12,54 s | 28,12 s |
| Tiempo acumulado sin arranque | 355,25 s | 684,23 s |
| Velocidad mediana estimada | 502,74 tokens/s | 289,10 tokens/s |
| Tokens de salida totales | 185.417 | 197.592 |
| VRAM libre del sistema al quedar listo | 1.170 MiB | 428 MiB |

### Problemas nuevos

| Caso | Aciertos Qwen4 | Aciertos Glimmer | Mediana Qwen4 | Mediana Glimmer |
|---|---:|---:|---:|---:|
| Microtareas de JavaScript | 1/3 | 3/3 | 4,58 s | 12,90 s |
| Ventanas SQL | 1/3 | 3/3 | 1,37 s | 4,64 s |
| Programa mínimo | 1/3 | 0/3 | 29,48 s | 61,03 s |
| Selección de proyectos | 2/3 | 3/3 | 28,46 s | 21,95 s |
| Ordenación de turnos | 2/3 | 3/3 | 5,71 s | 34,57 s |
| Conteo binario | 0/3 | 0/3 | 29,04 s | 49,54 s |

Glimmer acertó todas las respuestas que llegó a terminar. Agotó los tres intentos del programa mínimo y los tres del conteo. Qwen4 encontró una vez el programa óptimo `AAABDBA`. En los otros dos intentos agotó la salida, al igual que en un intento de selección y los tres del conteo. La respuesta del conteo es 42. Qwen4 dio dos valores correctos con formato incorrecto en agenda y ruta. Aceptarlos elevaría su resultado a 34/48.

### Qué implica para Forja

En los casos originales, Qwen4 pasó de 23 a 25 aciertos y de 38,37 a 62,90 segundos acumulados. Glimmer, que ya usaba el esfuerzo máximo, pasó de 27 a 30 y de 114,48 a 128,53 segundos. El registro de 900 movimientos explica las tres mejoras de Glimmer. Qwen4 pasó de cero a dos aciertos en ese mismo problema.

Para respuestas rápidas mantendría el perfil habitual de Qwen4. Ofrecería el esfuerzo máximo con salida ampliada como opción para tareas difíciles. En los casos probados, Glimmer fue más consistente, con menos margen de VRAM y mayor tiempo de respuesta. Los ajustes de Forja permanecen sin cambios.

## Método

- 16 problemas en español, en orden fijo, tres rondas por modelo y una solicitud de calentamiento excluida. Las tres evaluaciones de cada problema miden repetibilidad. Son 16 problemas distintos, no 48 independientes.
- Ventana de 98.304 tokens, temperatura 0 y `reasoning_effort=xhigh`. En Basalt, `reasoning_budget_tokens=0` elimina el límite independiente. Muse usa la intensidad 512 para `xhigh`. El tope conjunto de 16.384 tokens incluye el razonamiento y la respuesta final. No se reservó una cuota para la respuesta.
- Los diez problemas originales conservan sus consignas. Los nuevos piden simular la cola de microtareas de JavaScript, evaluar una consulta SQL con ventanas, generar el programa mínimo de una máquina de registros, elegir todas las carteras óptimas con restricciones, enumerar los órdenes de siete turnos y contar cadenas binarias con condiciones simultáneas.
- Se verificó el orden de las microtareas con JavaScript, la consulta con SQLite y las cuatro soluciones restantes por enumeración o búsqueda en anchura. Se compara el JSON final con el esperado, sin importar espacios ni orden de claves. Se exige el tipo pedido y una respuesta terminada. No se ejecutan las salidas de los modelos.
- El cronómetro cubre cada solicitud en flujo hasta el final, sin el arranque. La velocidad estimada divide los tokens de salida menos uno por los segundos desde el primer fragmento generado, que puede ser de razonamiento. Se incluyen los fallos. Los tokenizadores difieren, por lo que el tiempo total y los aciertos resultan más útiles para elegir un perfil.
- Frente a la [medición inicial](MUSE-WINDOWS.md) cambiaron tanto el esfuerzo de Qwen4 como el presupuesto de tokens. No se puede atribuir una diferencia exclusivamente a uno de los ajustes. Esta prueba no cubre edición de repositorios, herramientas, imágenes ni ejecución en una RTX 5070 Ti.

## Reproducción

Con los mismos modelos y el entorno del [port nativo](MUSE-WINDOWS.md), definir `$datos` con el directorio existente de Forja. El comparador guarda cada ejecución en `artifacts/muse-xhigh` y conserva la primera comparación en otra carpeta.

```powershell
$python = Join-Path $datos 'runtime/basalt-0.10.0/basalt-v0.10.0-windows-x64/python.exe'
& $python -B tests/test_comparar_muse.py
& $python -B scripts/comparar_muse.py qwen --data $datos --runs 3 --xhigh
& $python -B scripts/comparar_muse.py glimmer --data $datos --runs 3 --xhigh
```
