# Ventanas de verificación en las pruebas locales de Forja con Qwen4 y DFlash 2

[Volver al resumen](README.md) · [Datos de la serie](dflash.json)

RTX 5080 de escritorio, 32 GiB de RAM nominales. Forja 0.5.33-dev, OpenCode 2.7.0, Qwen4 original NVFP4, KV int8, visión dinámica, SPEC 8 y presupuesto de razonamiento de 2048 tokens. Se conservaron los títulos automáticos. Cada ejecución abrió una copia de Forja con una carpeta de datos nueva. Primero se preguntó «¿Entendés bien el español?». Después se pidió en un chat nuevo corregir una resta en suma.py mediante lectura y edición sin comandos. Se verificó la estructura de la función resultante con el analizador de Python. Los contextos son capacidades configuradas. El primer pedido de edición ocupó unos 5560 tokens.

| Variante | Inicio hasta lista (s) | Español (s) | Edición (s) | Espera edición (s) | Tokens generados | tok/s motor | Prefijo reutilizado | Lectura inicial de edición (ms) | Edición válida |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---|
| Control con compilación 0.10 oficial 96K | 38.97 | 3.99 | 2.512 | 0,6 | 352 | 278.0 | 5520 | 84 | Sí |
| 0.10 oficial 96K | 38.74 | 3.205 | 2.488 | 0,6 | 493 | 298.4 | 5520 | 86 | Sí |
| 0.12 previa 96K | 37.18 | 3.148 | 2.987 | 1,0 | 341 | 230.1 | 5520 | 85 | Sí |
| 0.12 A 96K | 38.88 | 3.577 | 2.512 | 0,8 | 237 | 199.3 | 5520 | 84 | Sí |
| 0.12 B 96K | 44.5 | 3.597 | 2.968 | 1,0 | 362 | 223.2 | 5520 | 78 | Sí |
| 0.10 oficial 128K | 37.13 | 3.689 | 3.419 | 0,7 | 698 | 306.8 | 5523 | 84 | Sí |
| 0.12 previa 128K | 40.69 | 3.673 | 2.514 | 1,0 | 294 | 248.1 | 5523 | 78 | Sí |
| 0.12 A 128K | 44.46 | 3.639 | 2.494 | 0,8 | 234 | 208.6 | 5523 | 91 | Sí |
| 0.12 B 128K | 39.88 | 3.162 | 2.5 | 0,9 | 275 | 216.4 | 5523 | 92 | Sí |

## Verificación durante la edición

| Variante | Aceptados / ofrecidos | % | Ventanas | Tokens por ventana | ms/ventana | Verificación compartida ms/ventana | MiB intercambiados/ventana |
|---|---:|---:|---:|---:|---:|---:|---:|
| Control con compilación 0.10 oficial 96K | 241/384 | 62.8 | 115 | 3.06 | 11.009 | 9.276 | 63.19 |
| 0.10 oficial 96K | 334/535 | 62.4 | 163 | 3.026 | 10.139 | 8.557 | 53.0 |
| 0.12 previa 96K | 239/395 | 60.5 | 108 | 3.154 | 13.719 | 11.024 | 46.49 |
| 0.12 A 96K | 143/229 | 62.4 | 98 | 2.417 | 12.126 | 9.534 | 40.72 |
| 0.12 B 96K | 237/357 | 66.4 | 130 | 2.785 | 12.479 | 10.17 | 35.52 |
| 0.10 oficial 128K | 467/717 | 65.1 | 235 | 2.972 | 9.68 | 8.176 | 47.19 |
| 0.12 previa 128K | 219/343 | 63.8 | 81 | 3.629 | 14.627 | 11.537 | 55.02 |
| 0.12 A 128K | 145/223 | 65.0 | 94 | 2.49 | 11.936 | 9.215 | 41.38 |
| 0.12 B 128K | 185/280 | 66.1 | 96 | 2.861 | 13.229 | 10.321 | 48.99 |

## Memoria

| Variante | Pico RAM árbol MiB | VRAM adicional MiB | Mínimo margen de compromiso MiB | Expertos fijados GiB | Total observado en última muestra GiB |
|---|---:|---:|---:|---:|---:|
| Control con compilación 0.10 oficial 96K | 15681 | 13855 | 79 | 8.0 | 8.0 |
| 0.10 oficial 96K | 15647 | 13765 | 262 | 8.0 | 8.0 |
| 0.12 previa 96K | 16509 | 13853 | 2043 | 3.45 | 7.9989 |
| 0.12 A 96K | 17088 | 13831 | 1988 | 3.41 | 7.9988 |
| 0.12 B 96K | 16875 | 13807 | 1956 | 3.46 | 7.9989 |
| 0.10 oficial 128K | 15283 | 13847 | 267 | 8.0 | 8.0 |
| 0.12 previa 128K | 17406 | 13768 | 1992 | 3.37 | 7.9987 |
| 0.12 A 128K | 16489 | 13921 | 2023 | 3.38 | 7.9988 |
| 0.12 B 128K | 17267 | 13788 | 1985 | 3.49 | 7.9974 |

## Diseño

Se usó una copia aislada por ejecución y se conservó la misma configuración de muestreo. La referencia 18 es una copia del binario instalado con diagnóstico de tiempos. La 19 es la 0.12 anterior con caché híbrida, recuperación de prefijo y límite de 24 intercambios. Las dos variantes siguientes parten de esa misma base y mantienen el límite. Los dos parches son alternativos.

- A (20) calibra la probabilidad de acierto acumulada con el historial reciente y aumenta el costo de las filas más alejadas. Acorta ventanas cuando cae la confianza.
- B (21) busca la mejor relación entre tokens esperados y costo estimado. Incluye un costo fijo y un costo incremental inicial de 0,14 por fila que se ajusta con la calibración. Es una heurística experimental.
- Ambas conservan el verificador del modelo objetivo y solo eligen el número de candidatos. No se alteró el presupuesto de razonamiento. Una sola tarea de edición no valida capacidades generales.
- La lectura se refiere a la primera llamada larga de edición. La velocidad del motor agrega las llamadas de edición sin títulos. El chat también mide esperas y herramientas. El porcentaje se calcula sobre los borradores ofrecidos. Las ventanas son promedios ponderados por cantidad de rondas. El tráfico informado es la suma de ambos sentidos.
- RAM suma los conjuntos de trabajo del árbol de procesos y puede contar páginas compartidas varias veces. VRAM mide la caída máxima de memoria libre de todo el equipo respecto al inicio. Muestreo aproximado cada 400 ms. Los expertos mapeados están sujetos a desalojo y el último sondeo no asegura residencia futura.
- El primer control 96K de la 0.10 coincidió con compilación y se excluye de la comparación principal. La segunda compilación terminó durante el arranque del control 96K de la 0.12 previa, antes de iniciar el motor. Las duraciones de carga dependen también de la caché del sistema. Las salidas variaron en longitud y contenido. Se conservan todos los datos en `dflash.json`.

## Resultado

Mantener la 0.10 instalada. En una ejecución principal por combinación, B aceptó 5,9 y 2,3 puntos porcentuales más que la 0.12 previa en 96K y 128K. El costo de verificación por ventana bajó un 7,7 % y un 10,5 %, pero los tokens por ventana bajaron de 3,154 a 2,785 y de 3,629 a 2,861. A tuvo ventanas aún más cortas. Ninguna variante superó la velocidad de generación anterior. La 0.10 generó 698 tokens en la edición de 128K frente a 275 de B. El tiempo total por sí solo no permite atribuir la diferencia al motor. Los nueve archivos editados pasaron la comprobación. Los parches alternativos son draft20.patch y draft21.patch.
