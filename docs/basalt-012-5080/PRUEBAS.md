# Pruebas locales de Forja con Qwen4 y DFlash 2

[Volver al resumen](README.md) · [Datos de la serie](pruebas.json)

RTX 5080 de escritorio, 32 GiB de RAM nominales. Forja 0.5.33-dev, OpenCode 2.7.0, Qwen4 original NVFP4, KV int8, visión dinámica, SPEC 8 y presupuesto de razonamiento de 2048 tokens. Se conservaron los títulos automáticos. Cada ejecución abrió una copia de Forja con una carpeta de datos nueva. Primero se preguntó «¿Entendés bien el español?». Después se pidió en un chat nuevo corregir una resta en suma.py mediante lectura y edición sin comandos. Se verificó la estructura de la función resultante con el analizador de Python. Los contextos son capacidades configuradas. El primer pedido de edición ocupó unos 5560 tokens.

| Variante | Inicio hasta lista (s) | Español (s) | Edición (s) | Espera edición (s) | Tokens generados | tok/s motor | Prefijo reutilizado | Lectura inicial de edición (ms) | Edición válida |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 0.10 oficial 96K | 43.59 | 3.142 | 1.631 | 0,7 | 251 | 313.4 | 5520 | 85 | Sí |
| 0.12 previa 96K | 40.51 | 3.634 | 2.994 | 1,4 | 327 | 233.9 | 0 | 588 | Sí |
| 0.12 nueva 96K | 44.36 | 3.645 | 2.519 | 1,0 | 227 | 166.8 | 5520 | 94 | Sí |
| 0.12 nueva con 24 intercambios 96K | 44.37 | 3.605 | 2.114 | 0,9 | 204 | 191.5 | 5520 | 95 | Sí |
| 0.10 oficial 128K | 38.04 | 3.64 | 2.084 | 0,6 | 375 | 295.3 | 5523 | 94 | Sí |
| 0.12 previa 128K | 43.55 | 3.674 | 3.847 | 1,5 | 420 | 214.3 | 0 | 617 | Sí |
| 0.12 nueva 128K | 38.63 | 3.621 | 2.995 | 1,0 | 283 | 174.9 | 5523 | 84 | Sí |
| 0.12 nueva con 24 intercambios 128K | 39.57 | 3.638 | 2.973 | 1,0 | 362 | 227.8 | 5523 | 83 | Sí |

## Verificación durante la edición

| Variante | Aceptados / ofrecidos | % | Ventanas | Tokens por ventana | ms/ventana | Verificación compartida ms/ventana | MiB intercambiados/ventana |
|---|---:|---:|---:|---:|---:|---:|---:|
| 0.10 oficial 96K | 190/283 | 67.1 | 67 | 3.747 | 11.949 | 9.909 | 99.54 |
| 0.12 previa 96K | 227/378 | 60.1 | 105 | 3.116 | 13.312 | 10.53 | 44.25 |
| 0.12 nueva 96K | 142/269 | 52.8 | 91 | 2.495 | 14.955 | 11.672 | 52.91 |
| 0.12 nueva con 24 intercambios 96K | 134/245 | 54.7 | 76 | 2.685 | 14.015 | 10.797 | 52.25 |
| 0.10 oficial 128K | 260/385 | 67.5 | 120 | 3.126 | 10.578 | 8.851 | 60.81 |
| 0.12 previa 128K | 298/455 | 65.5 | 128 | 3.279 | 15.317 | 12.264 | 49.43 |
| 0.12 nueva 128K | 178/321 | 55.5 | 111 | 2.55 | 14.579 | 11.565 | 50.35 |
| 0.12 nueva con 24 intercambios 128K | 248/401 | 61.8 | 119 | 3.039 | 13.358 | 10.779 | 40.44 |

## Memoria

| Variante | Pico RAM árbol MiB | VRAM adicional MiB | Mínimo margen de compromiso MiB | Expertos fijados GiB | Total observado en última muestra GiB |
|---|---:|---:|---:|---:|---:|
| 0.10 oficial 96K | 15666 | 13669 | 288 | 8.0 | 8.0 |
| 0.12 previa 96K | 17836 | 13760 | 2249 | 3.46 | 7.9957 |
| 0.12 nueva 96K | 16754 | 13707 | 1992 | 3.34 | 7.9987 |
| 0.12 nueva con 24 intercambios 96K | 16638 | 13847 | 1973 | 3.38 | 7.9988 |
| 0.10 oficial 128K | 15686 | 13674 | 308 | 8.0 | 8.0 |
| 0.12 previa 128K | 17575 | 13872 | 2050 | 3.42 | 7.9988 |
| 0.12 nueva 128K | 17336 | 13533 | 1977 | 3.44 | 7.9989 |
| 0.12 nueva con 24 intercambios 128K | 17693 | 13724 | 1977 | 3.38 | 7.9988 |

## Método y límites

- La 0.10 usa el ejecutable oficial copiado. La 0.12 previa incluye las PR 5351 y 5403 junto con la caché híbrida de la prueba anterior. La nueva añade una conversación en RAM con un límite de 384 MiB, mínimo de 1024 tokens y margen configurado de 1536 MiB, sin persistencia de conversaciones en disco por parte del motor. El control de memoria del motor puede impedir el guardado. La 0.12 nueva en 128K con ambos límites avisó de esa posibilidad tras restaurar el prefijo.
- La nueva omite avisos de lectura redundantes en la preparación de expertos ya precargados y permite al predictor del verificador anticipar lecturas en CPU desde las páginas mapeadas. No usa esas páginas como memoria fijada para transferencias asíncronas. La última variante limita a 24 los intercambios adaptativos por ronda frente al valor de fábrica de 96. El límite no indica cuántos intercambios se efectuaron.
- Se activó el diagnóstico de tiempos del motor en todas las copias. Cada número de generación agrega las llamadas largas de la edición, excluyendo los títulos. Los tiempos del chat sí incluyen las esperas y herramientas. La lectura inicial corresponde a la primera llamada larga de edición. La verificación compartida es el promedio ponderado por ventanas informado por Basalt. Los cambios de longitud y aceptación de borradores influyen en el costo por ventana.
- La RAM es la suma de conjuntos de trabajo del árbol de procesos, que puede contar páginas compartidas más de una vez. VRAM es la caída máxima de memoria libre del equipo respecto al inicio. Muestreo aproximado cada 400 ms. En la caché híbrida se suman la memoria fijada declarada y los bloques completos mapeados presentes según el sondeo de páginas cada dos segundos. Incluye respaldo de algunos expertos de GPU y puede disminuir bajo presión.
- Una ejecución por combinación, con longitud variable y sin fijar una semilla. Estas pruebas no certifican calidad general del razonamiento ni rendimiento con la ventana llena. Se conservaron el modelo, la política de aceptación y el presupuesto de razonamiento. Las siete suites locales pasaron, incluidas las pruebas de política especulativa, restauración, instantáneas y transferencia.
- En `pruebas.json` los identificadores 18, 17, 16 y 19 corresponden a la 0.10 oficial, la 0.12 previa, la nueva y la nueva limitada respectivamente. El parche reuse.patch se aplica sobre la variante previa en el laboratorio. Para la última variante se agregó --adapt-swaps 24 al lanzador aislado. Ningún cambio se instaló.

## Conclusión

Mantener la 0.10 instalada. En esta muestra la 0.12 con 24 intercambios recuperó la reutilización del prefijo en ambos contextos y mejoró el tiempo de edición respecto a la previa en un 29 % y un 23 %. La velocidad de generación cayó en 96K respecto a la previa y mejoró en 128K. La 0.10 fue más rápida en las dos ediciones y dejó menos margen de compromiso. El límite de 24 redujo los milisegundos por ventana frente al de 96 en la nueva variante, aunque el tráfico por ventana apenas cambió en 96K. No se puede aislar el efecto de la anticipación de lecturas de CPU con esta comparación.
