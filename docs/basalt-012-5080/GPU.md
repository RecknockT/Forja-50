# Pruebas locales de Forja con Qwen4 y DFlash 2

[Volver al resumen](README.md) · [Datos de la serie](gpu.json)

RTX 5080 de escritorio, 32 GiB de RAM nominales. Forja 0.5.33-dev, OpenCode 2.7.0, Qwen4 original NVFP4, KV int8, visión dinámica, SPEC 8 y presupuesto de razonamiento de 2048 tokens. Se conservaron los títulos automáticos. Cada ejecución abrió una copia de Forja con una carpeta de datos nueva. Primero se preguntó «¿Entendés bien el español?». Después se pidió en un chat nuevo corregir una resta en suma.py mediante lectura y edición sin comandos. Se verificó la estructura de la función resultante con el analizador de Python. Los contextos son capacidades configuradas. El primer pedido de edición ocupó unos 5560 tokens.

| Variante | Inicio hasta lista (s) | Español (s) | Edición (s) | Espera edición (s) | Tokens generados | tok/s motor | Prefijo reutilizado | Lectura inicial de edición (ms) | Edición válida |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| 0.10 oficial 96K | 38.57 | 3.179 | 2.092 | 0,6 | 301 | 300.7 | 5520 | 90 | Sí |
| 0.12 previa 96K | 40.81 | 3.22 | 3.015 | 1,1 | 249 | 177.1 | 5520 | 103 | Sí |
| 0.12 búfer 96K | 35.27 | 4.117 | 2.983 | 1,0 | 345 | 197.6 | 5520 | 85 | Sí |
| Sin prefijo · 0.12 búfer y GPU 96K | 49.43 | 4.161 | 3.899 | 1,6 | 364 | 208.1 | 0 | 677 | Sí |
| 0.12 búfer y GPU 96K | 34.67 | 4.07 | 2.591 | 1,0 | 268 | 200.6 | 5520 | 92 | Sí |
| 0.10 oficial 128K | 38.98 | 2.698 | 2.105 | 0,6 | 331 | 306.5 | 5523 | 90 | Sí |
| 0.12 previa 128K | 39.78 | 3.644 | 3.442 | 1,2 | 349 | 210.4 | 5523 | 88 | Sí |
| 0.12 búfer 128K | 48.27 | 3.198 | 2.531 | 0,9 | 222 | 213.3 | 5523 | 86 | Sí |
| 0.12 búfer y GPU 128K | 39.19 | 5.034 | 3.367 | 1,2 | 351 | 168.4 | 5523 | 87 | Sí |

## Verificación durante la edición

| Variante | Aceptados / ofrecidos | % | Ventanas | Tokens por ventana | ms/ventana | Verificación compartida ms/ventana | MiB intercambiados/ventana |
|---|---:|---:|---:|---:|---:|---:|---:|
| 0.10 oficial 96K | 201/327 | 61.5 | 106 | 2.838 | 9.442 | 7.538 | 62.33 |
| 0.12 previa 96K | 178/291 | 61.2 | 77 | 3.232 | 18.253 | 14.499 | 55.56 |
| 0.12 búfer 96K | 234/423 | 55.3 | 116 | 2.978 | 15.053 | 12.202 | 42.42 |
| Sin prefijo · 0.12 búfer y GPU 96K | 234/415 | 56.4 | 135 | 2.695 | 12.96 | 10.415 | 35.78 |
| 0.12 búfer y GPU 96K | 188/319 | 58.9 | 85 | 3.154 | 15.727 | 12.604 | 43.28 |
| 0.10 oficial 128K | 227/358 | 63.4 | 109 | 3.036 | 9.906 | 8.143 | 70.63 |
| 0.12 previa 128K | 238/402 | 59.2 | 115 | 3.033 | 14.419 | 11.752 | 36.82 |
| 0.12 búfer 128K | 151/263 | 57.4 | 76 | 2.922 | 13.701 | 10.672 | 45.98 |
| 0.12 búfer y GPU 128K | 214/420 | 51.0 | 143 | 2.451 | 14.574 | 11.877 | 39.21 |

## Memoria

| Variante | Pico RAM árbol MiB | VRAM adicional MiB | Mínimo margen de compromiso MiB | Expertos fijados GiB | Total observado en última muestra GiB |
|---|---:|---:|---:|---:|---:|
| 0.10 oficial 96K | 15711 | 13751 | 419 | 8.0 | 8.0 |
| 0.12 previa 96K | 17225 | 13731 | 2210 | 2.91 | 7.9993 |
| 0.12 búfer 96K | 16994 | 14351 | 1966 | 2.95 | 7.9994 |
| Sin prefijo · 0.12 búfer y GPU 96K | 17833 | 13539 | 833 | 3.42 | 7.9955 |
| 0.12 búfer y GPU 96K | 16800 | 13651 | 2009 | 2.07 | 7.999 |
| 0.10 oficial 128K | 15983 | 13494 | 312 | 8.0 | 8.0 |
| 0.12 previa 128K | 17559 | 13699 | 2454 | 2.95 | 7.9994 |
| 0.12 búfer 128K | 17145 | 13843 | 2068 | 2.87 | 7.9992 |
| 0.12 búfer y GPU 128K | 17886 | 13674 | 2100 | 2.98 | 7.9995 |

## Método y variantes

Se hicieron ejecuciones aisladas desde el chat de Forja. Los tiempos pertenecen a la interfaz y los tokens por segundo se calculan sobre la generación de las llamadas largas de edición, sin contar los títulos. La duración incluye herramientas y esperas. La verificación por ventana es el promedio ponderado de los tiempos compartidos que registra el motor. El tráfico por ventana suma ambos sentidos de los intercambios informados. No se midió el tiempo de solapamiento con un perfilador CUDA.

- 18 corresponde a una copia de la 0.10 instalada con diagnóstico de tiempos.
- 19 es la 0.12 con las dos PR, recuperación de prefijos, expertos híbridos y límite de 24 intercambios, sin los recortes de ventana de la prueba anterior.
- 22 agrega un búfer fijado de hasta 32 MiB. Antes de lanzar la verificación prepara los expertos paginables para poder encolar las transferencias después del lanzamiento en otro flujo. Si faltan recursos conserva la posibilidad de copiar antes del lanzamiento. El registro confirmó la ruta fijada. La rama experimental de compuertas paralelas por lotes no se activó con una sola conversación.
- 23 conserva el búfer y modifica el reparto de bloques del flujo de precarga y confirmación paralela de capas. Para ventanas de hasta ocho filas se reduce de la mitad a un tercio de los multiprocesadores como límite de bloques. Se registró la captura de esta ruta. No apareció el marcador de la precarga complementaria de matrices int8. Los parches gpu22.patch y gpu23.patch son alternativos sobre la versión 19.
- La primera ejecución 23 en 96K perdió el prefijo con presión de memoria. Se repitió y se conservaron las dos. Cada fila es una corrida. Las longitudes, el estado de caché y los recursos libres variaron. La muestra es exploratoria.
- La RAM es la suma de conjuntos de trabajo de los procesos y puede contar páginas compartidas varias veces. La VRAM adicional es la caída máxima de memoria libre del equipo, susceptible a otras aplicaciones. Muestreo aproximado cada 400 ms. Las páginas de expertos mapeadas se pueden desalojar. El último sondeo incluye respaldo de expertos también alojados en GPU.
- Se conservaron los criterios de aceptación de Qwen4 y su presupuesto de razonamiento. Esta prueba no certifica equivalencia general de razonamiento ni desempeño con las ventanas llenas. Los datos por ejecución figuran en el archivo adjunto. En `calibrated` los cuatro primeros valores son los marcadores de compuertas de lote, precarga paralela, matrices int8 y búfer. Los dos últimos son contadores de cierre que no se emitieron, por lo que cero no mide el tráfico.

## Conclusión

Mantener la 0.10. Las nueve ediciones fueron correctas. Frente a la 0.12 previa, la variante 22 redujo el tiempo de verificación por ventana un 15,8 % en 96K y un 9,2 % en 128K, con 197,6 y 213,3 tokens/s respectivamente. La 23 alcanzó 200,6 tokens/s en la repetición de 96K con prefijo recuperado y bajó a 168,4 en 128K. No hay evidencia suficiente para adoptar el ajuste de GPU. El ejecutable de la instalación coincide por SHA-256 con la copia de referencia.
