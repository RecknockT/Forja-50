# Tiempo hasta resolver una tarea de programación

Serie histórica con discos distintos. Consultá la [repetición en el mismo SSD](SSD-5080.md).

31 de diciembre de 2026 · Windows · RTX 5080 de 16 GB · 32 GB de RAM · [Mapa](MAP.md) · [Intentos](tiempo-correcto-5080.csv)

## Resultados

Glimmer en alto completó las cinco tareas al primer intento en ambos contextos. Qwen4 fue más rápido en las tres que ambos completaron. Para encargos autónomos con estos criterios elegiría Glimmer en 128K. Para cambios acotados con supervisión elegiría Qwen4. Son cinco pedidos de un mismo repositorio y esto limita la generalización.

| Tarea | Qwen4 96K | Glimmer 96K | Qwen4 128K | Glimmer 128K |
|---|---:|---:|---:|---:|
| Historial | 4,16 | 8,46 | 4,14 | 8,42 |
| Velocidad | 3,93 | 12,38 | 3,99 | 12,32 |
| Formatos | 10,08 | 13,38 | 9,34 | 10,56 |
| Marcador | 29,86 pendiente | 47,85 | 45,85 pendiente | 46,72 |
| Largo | 53,96 pendiente | 54,79 | 55,85 pendiente | 54,51 |
| Tiempo de las tres resueltas por ambos | 18,17 | 34,22 | 17,48 | 31,31 |
| Total motor y herramientas | 94,77 | 129,99 | 112,13 | 129,50 |
| Total compilación y pruebas | 7,22 | 6,88 | 7,04 | 3,04 |
| Total invertido (s) | 101,98 | 136,87 | 119,17 | 132,55 |
| Incluido en el total por reintentos (s) | 53,56 | 0 | 61,85 | 0 |
| Tareas resueltas | 3/5 | 5/5 | 3/5 | 5/5 |

Las dos pendientes por perfil de Qwen4 agotaron los tres intentos. El resto se resolvió en uno. Sin completar las cinco con Qwen4 no se puede calcular cuánto tardaría en igualar el resultado de Glimmer. Las diferencias entre contextos de Glimmer se explican principalmente por el tiempo de verificación. Las cinco fuentes candidatas de Glimmer tienen las mismas huellas en ambos contextos.

* En el marcador Qwen4 pasó de 17 fallos a uno en ambos contextos. El último diagnóstico fue únicamente `enum`. No recuperó el valor numérico original de Lechear. Una explicación más detallada podría cambiar ese resultado.
* En el caso largo Qwen4 a 96K superó las 19 pruebas JS en los tres intentos. Falló las dimensiones en los tres y otro campo en el segundo. A 128K devolvió estructuras incorrectas en los tres intentos. Como diagnóstico adicional fuera del tiempo medido, se extrajeron sin cambios las funciones del último elemento de cada array, usando la propiedad valor en el tercero. Pasaron 19, 19 y 17 de las 19 pruebas. La tercera aceptaba dos contadores fuera del rango seguro.
* En velocidad Qwen4 a 128K asignó cero a output cuando falta. El banco cubre valores inválidos pero no esa ausencia. El éxito se refiere a las pruebas existentes.

## Qué se midió

Ensayo puntual con las configuraciones de la [comparación en alto](ALTO-5080.md). Qwen4 con Basalt 0.10 y presupuesto de razonamiento de 4096, Glimmer con el port optimizado de ejemplos directos en alto nativo. Temperatura cero y hasta 6144 tokens de salida por llamada. Se alternó el orden por tamaño de contexto. Primero Qwen4 y Glimmer en 96K, después Glimmer y Qwen4 en 128K. Cada perfil arrancó en un proceso nuevo con una consulta breve de calentamiento. La caché del motor permaneció disponible dentro de cada sesión.

Los tiempos suman llamadas al motor, uso de herramientas, compilación y pruebas de todos los intentos hasta el primero correcto. Se excluyeron el arranque, la preparación de copias, las pausas para revisar cambios antes de ejecutarlos y el registro de resultados. La columna `motor_s` incluye las herramientas. La columna `test_s` incluye la compilación de C# cuando corresponde. El estado de la caché del compilador puede afectar esta última. Al tercer intento fallido se registra el gasto acumulado y la tarea queda pendiente. El resultado mide el cumplimiento de pruebas concretas en una pasada por perfil.

## Tareas y correcciones

Las cuatro primeras tareas se ejecutaron en copias independientes de archivos reales de Forja de la revisión `495f8090f5c9354f0172da0794ac3a0b8d1fd25d`. El modelo pudo buscar y leer cinco archivos, y editar únicamente el solicitado tras leerlo. Cada intento permitió hasta nueve turnos. En los reintentos se abrió un diálogo nuevo con el pedido original, la versión ya modificada en disco y los fallos de las pruebas anteriores.

| Caso | Cambio solicitado | Criterio |
|---|---|---|
| historial | Validar, normalizar y deduplicar claves en Chat.js | 6 pruebas |
| velocidad | Corregir el cálculo de tokens por segundo en Chat.js | 19 pruebas |
| formatos | Agregar formatos 4:3 y 3:4 a VisualAnimation.cs | 28 pruebas |
| marcador | Incorporar límites inclusivos en Scoreboard.cs sin cambiar los modos existentes | 32 pruebas |
| largo | Analizar las fuentes y entregar una función de reemplazo en JSON | 5 campos correctos, estructura válida y 19 pruebas |

La quinta tarea combina análisis y programación. Reutiliza el pedido de edición larga anterior, con las mismas fuentes para ambos motores. Los reintentos vuelven a pedir la respuesta completa e indican los campos o pruebas fallidos, sin adjuntar la respuesta previa. El primer pedido ocupó 91 571 tokens para Qwen4 y 83 517 para Glimmer. Se probó la misma carga bajo dos límites de contexto. El ejercicio de velocidad y el largo comparten función, por lo que sus resultados están relacionados.

## Reproducción

* Usar el [comparador](../scripts/tiempo_correcto.py) con el Python de Basalt 0.10, los pesos locales verificados, el SDK .NET 10 local y Node. Ejecutar por separado `& $python -B scripts/tiempo_correcto.py $root --data $data --model $modelo --k $k`. Elegir una carpeta nueva en artifacts, los modelos qwen y glimmer y capacidades 96 y 128.
* Al aparecer `pending.json`, revisar `review.diff` y la fuente candidata. Ejecutar [Probar-Intento](../scripts/Probar-Intento.ps1) con `-Work $carpetaDelIntento -Sha $huellaRevisada`. Usa las pruebas de [JavaScript](../tests/muse-chat.cjs) y [C#](../tests/MuseCore.cs). La verificación escribe el resultado que permite continuar. Se admiten hasta 15 minutos para la revisión por intento.
* Consolidar con `& $python -B scripts/tiempo_correcto.py $root --report $csvNuevo`. La serie válida está en `artifacts/correcto-02`. Se descartó íntegramente la serie preliminar `correcto-01` porque faltaban archivos que la herramienta de búsqueda anunciaba. Para la serie válida se incluyeron los cinco archivos y se amplió la longitud del diagnóstico de herramientas para incluir todos los fallos del marcador.
