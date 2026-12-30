# Basalt 0.10.0 y 0.12.0 en la RTX 5080

**Decisión del 29 de diciembre de 2026.** Forja mantiene Basalt 0.10.0 y Qwen4 original. En la última serie, la 0.10 generó 301 y 307 tokens/s en 96K y 128K. La 0.12 con búfer alcanzó 198 y 213 tokens/s. El cambio de precarga en GPU tuvo resultados dispares. Los parches siguen en el laboratorio local y quedan fuera de la distribución.

La ventaja de la 0.12 fue el margen de memoria comprometida. Con el búfer dejó unos 2 GiB frente a 312–419 MiB de la 0.10. Las dos versiones mantuvieron cerca de 8 GiB de expertos en las muestras finales de esa comparación. En la 0.12 solo se fijaron unos 2,9 GiB. Windows puede recuperar las páginas restantes bajo presión.

## Evidencia por serie

| Pruebas | Corridas | Hallazgo |
|---|---:|---|
| [Motores oficiales, dos PR y memoria híbrida](RESULTADOS.md) | 10 | La precarga selectiva recuperó la presencia de los expertos en RAM. |
| [Reutilización de prefijos y transferencias](PRUEBAS.md) | 8 | Conservar la conversación durante la generación del título permitió reutilizar 5520 y 5523 tokens. |
| [Ventanas de DFlash 2](DFLASH.md) | 9 | Acortar ventanas aumentó la proporción de aciertos, pero redujo los tokens por ronda. |
| [Verificación paralela y transferencias RAM–VRAM](GPU.md) | 9 | El búfer de 32 MiB redujo el tiempo de verificación por ventana un 15,8 % y un 9,2 % frente a la 0.12 previa. |

## Alcance

Las 36 corridas corrigieron la función de Python. Incluyen un control con compilación concurrente y una repetición por pérdida del prefijo. Se probaron capacidades de 96K y 128K con entradas cercanas a 5500 tokens. Las salidas tuvieron distinta longitud. Comparar dentro de cada serie y considerar por separado duración, velocidad de generación y consumo. Se conservó el presupuesto de razonamiento, pero una única tarea corta no valida la calidad general. Estas mediciones corresponden solo a una RTX 5080 de escritorio con 32 GB de RAM.

Para reconsiderar la migración, repetir con carga estable, conversaciones largas y varias tareas de edición. Verificar la reutilización después del título, la residencia bajo presión y el rendimiento por token manteniendo el mismo muestreo y razonamiento.

## Lectura de los datos

Cada informe enlaza sus mediciones en JSON. El campo `case` combina variante, contexto en K e identificador temporal. `sha` identifica el ejecutable. Varias configuraciones pueden compartir binario.

- `ready` y `load` son segundos hasta la sesión y de carga de pesos. `ms`, `chat` y `wait` siguen el orden de pregunta y edición.
- `native` mide tokens/s del motor en la edición. `tokens` cuenta los generados y `cache` el prefijo recuperado. `prefill` indica milisegundos de lectura por llamada.
- `cost` resume filas, tokens emitidos, duración en ms y verificación en ms por ventana. `accepted` y `offered` cuentan borradores.
- `ram`, `engine` y `vram` son picos en MiB del árbol de procesos, del motor y del uso adicional de GPU. `start` y `free` indican valores iniciales y mínimos de RAM libre, margen de compromiso y VRAM libre, en ese orden.
- `fixed` y `audit` expresan GiB fijados y muestras del total de expertos presentes. Una auditoría vacía indica que no hubo sondeo de páginas.

[Perfil de Forja](../BASALT.md) · [Prueba de integración anterior](../BASALT-2026-12-29.md)
