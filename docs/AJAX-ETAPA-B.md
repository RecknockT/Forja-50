# Ajax · Etapa B para 0.5.53-dev

Comparación con la 0.5.52-dev en RTX 5080 y 32 GB de RAM, sin juego. Una pasada de referencia y una pasada final con Ajax 9B en una copia aislada. Se midió el tiempo hasta terminar la respuesta desde el núcleo de Forja. La red y el estado de las cachés pueden cambiar entre pasadas. No se midieron FPS ni picos de memoria en esta serie.

| Pregunta | 0.5.52-dev | Etapa B | Resultado observado |
|---|---:|---:|---|
| RAM consumida | 369 ms | 9 ms | De 42 líneas a una |
| VRAM libre y usada | 363 ms | 71 ms | De 42 líneas a una |
| Procesos que usan VRAM | 368 ms | 735 ms | Se añade la medición por aplicación |
| Procesos que usan CPU | 357 ms | 379 ms | De 42 líneas a 12 |
| Primera consulta de River | 5749 ms | 2033 ms | Cuatro fuentes en ambas |
| Selección argentina | 4621 ms | 3242 ms | Cuatro fuentes en ambas |
| Repetición de River | 2509 ms | 569 ms | Reutilizó fuentes |
| Repregunta por la hora | 534 ms | 389 ms | De cero a cuatro fuentes |
| Rolling Slam en PoE 2 | 1792 ms | 3048 ms | De cero a cuatro fuentes |
| Imagen con número de pedido | 540 ms | 1022 ms | Dos lecturas en B, respondió 7824 y rojo |
| PDF escaneado | 4185 ms | 3739 ms | Conservó el número y el color |

## Alcance y límites

- Con la web deshabilitada, una consulta ambigua sobre el poder de piedra pasó de una explicación inventada a pedir el nombre. Las comprobaciones de cifras en imágenes pueden rechazar respuestas válidas si cambia el orden. Dos lecturas coincidentes aún pueden equivocarse.
- La caché temporal reutiliza fuentes para consultas compatibles. Se limpia al iniciar un chat. Hay filtros de instrucciones sospechosas y preferencia por dominios oficiales. El recuento de fuentes mide recuperación. La exactitud de cada fecha o descripción necesita verificación independiente.
- La comparación de memoria usa muestras del chat. El desglose de memoria dedicada de Windows abarca todos los adaptadores y puede contar asignaciones compartidas varias veces. Los sensores de NVIDIA dependen del controlador. No se midieron temperatura ni potencia de CPU. La red indica tráfico local de interfaces. Una muestra breve sirve para detectar indicios de saturación.
- Pasaron 175 pruebas automatizadas y la compilación de escritorio. La prueba real utilizó preguntas sintéticas y públicas.
