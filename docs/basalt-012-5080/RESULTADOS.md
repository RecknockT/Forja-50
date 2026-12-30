# Basalt y Qwen4 en Forja 0.5.33-dev

[Volver al resumen](README.md) · [Datos de la serie](resultados.json)
29 de diciembre de 2026 · Windows · RTX 5080 de 16 GB · 32 GB de RAM

Se usaron dos motores oficiales y dos variantes de desarrollo. La fila de precarga inicial documenta una iteración anterior de la cuarta variante. No se instalaron los motores de prueba.

## Método

- Copia de Forja del commit 24eba6d con un guion de prueba en la interfaz de chat. Se arrancó cada motor en una carpeta de datos nueva. El nombre de carpeta de ejecución corresponde al perfil de Forja 0.10.0. El ejecutable usado en cada prueba se identificó por su SHA-256.
- OpenCode 2.7.0, Qwen4-35B-A3B NVFP4 original, DFlash 2 con SPEC 8, KV INT8, visión dinámica, presupuesto de razonamiento de 2048 tokens y presupuesto de expertos de 8 GiB. Se mantuvieron los umbrales de inicio de la aplicación.
- Una pasada por combinación. Primero 96K en orden de precarga inicial, dos PR, oficial 0.12 y oficial 0.10. Después 128K en orden inverso. La corrección selectiva se probó al final en 128K y 96K. Puede influir el calentamiento del sistema. Son capacidades de contexto, no entradas de 96K o 128K. La entrada inicial del chat fue de unos 5500 tokens.
- Se preguntó «¿Entendés bien el español?». En otro chat se pidió corregir una función de Python que restaba en lugar de sumar, usando lectura y edición sin comandos. Se comprobó el árbol sintáctico de suma.py tras cada prueba.
- Inicio desde la apertura de la aplicación hasta que el supervisor devolvió una sesión, con verificación inicial. La carga de pesos informada por el motor forma parte de ese tiempo. La duración del turno se midió hasta ver la estadística en el chat. La velocidad nativa divide los tokens de la edición por la suma de los tiempos de generación del motor, excluyendo los títulos. La tasa del chat puede diferir.

## Tiempos y generación

|Contexto|Motor|Inicio s|Pesos s|Pregunta s|Pregunta t/s chat|Edición s|Edición t/s chat|Edición t/s motor|Tokens de edición|Tokens reutilizados al iniciar edición|Archivo correcto|
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|
|96K|0.10.0|44,78|13,6|3,63|254,0|2,499|288,2|280,2|408|5520|Sí|
|96K|0.12.0|40,58|11,6|3,694|199,3|4,733|162,2|169,7|396|0|Sí|
|96K|0.12 + dos PR|43,67|12,1|4,575|185,5|4,344|146,7|172,7|327|0|Sí|
|96K|Precarga selectiva|38,49|14,7|4,536|209,2|4,787|157,7|195,1|474|0|Sí|
|96K|Precarga inicial|64,65|21,1|4,022|227,6|3,856|161,5|156,3|221|0|Sí|
|128K|0.10.0|38,22|12,8|3,178|200,4|2,513|243,4|278,5|383|5523|Sí|
|128K|0.12.0|36,45|12,4|4,127|207,3|4,324|146,6|172,7|348|0|Sí|
|128K|0.12 + dos PR|38,26|11,3|4,097|207,5|3,875|157,9|179,8|305|0|Sí|
|128K|Precarga selectiva|45,17|13,2|3,606|209,3|4,357|137,0|172,9|344|0|Sí|
|128K|Precarga inicial|41,2|14,4|3,577|246,0|3,89|170,0|198,7|345|0|Sí|

## Memoria

Se tomaron muestras aproximadamente cada 0,4 s. La RAM es la suma de conjuntos de trabajo de Forja y sus procesos, que puede contar páginas compartidas varias veces. VRAM es la caída máxima de memoria dedicada libre del equipo e incluye variaciones de otras aplicaciones. El margen de compromiso es independiente de la RAM física libre.

|Contexto|Motor|RAM inicial MiB|Pico RAM total MiB|Pico proceso Basalt MiB|VRAM inicial MiB|VRAM adicional MiB|RAM mínima libre MiB|Margen mínimo de compromiso MiB|Fijado GiB|Archivo inicial GiB|Total experimental al final GiB|
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|96K|0.10.0|20460|16217|15007|14659|13524|4440|347|8,0|0|Sin auditoría|
|96K|0.12.0|20295|15573|14385|14623|13511|4609|2184|1,58|5,9|Sin auditoría|
|96K|0.12 + dos PR|20199|15969|14779|14590|13493|4232|2124|1,59|5,9|Sin auditoría|
|96K|Precarga selectiva|20809|17805|16605|14698|13580|3140|2214|1,9|5,5|7,9987|
|96K|Precarga inicial|19956|17008|15810|14787|13921|3053|1863|1,56|5,8|3,4396|
|128K|0.10.0|20507|15838|14636|14709|13591|4788|307|8,0|0|Sin auditoría|
|128K|0.12.0|20565|16017|14817|14708|13603|4446|2191|1,84|5,5|Sin auditoría|
|128K|0.12 + dos PR|20598|14805|13613|14678|13580|5666|2138|1,81|5,5|Sin auditoría|
|128K|Precarga selectiva|20554|17357|16142|14703|13634|3490|2049|1,75|5,6|7,9999|
|128K|Precarga inicial|20638|17404|16194|14773|13652|3453|2153|1,82|5,5|7,9985|

La columna de archivo corresponde a la asignación nativa antes de precargar. No equivale a lecturas físicas de SSD. Para la caché experimental se sumó el tamaño del área nativa al de los bloques de expertos precargados cuyas páginas estaban todas presentes según QueryWorkingSetEx. Se incluyen algunos respaldos de expertos de GPU que se prestan al procesar entradas. No son 8 GiB de expertos únicos fijados. La auditoría periódica solo cubre este conjunto inicial, no sigue todos los intercambios de la GPU. No se contabilizó como RAM garantizada la caché de archivos de las otras variantes.

## Precarga

El motor usa la vista de solo lectura del modelo para calentar primero los expertos ausentes de la GPU y de la copia nativa y después respaldos de la caché. Hace lecturas anticipadas progresivas y reutiliza las páginas para procesar entradas. Windows conserva la posibilidad de reclamarlas. En la revisión selectiva se intenta liberar primero el resto de la vista de archivo. La liberación completa sigue activa si falta margen.

|Contexto|Variante|Precarga ms|Primera muestra GiB|Mínima GiB|Última GiB|Recortes selectivos registrados|Liberación completa observada|
|---|---|---:|---:|---:|---:|---:|---|
|96K|Precarga selectiva|2997|7,9987|7,9937|7,9987|1|No|
|96K|Precarga inicial|3199|7,9995|3,283|3,4396|0|Sí|
|128K|Precarga selectiva|3062|7,9999|7,9967|7,9999|0|No|
|128K|Precarga inicial|3048|7,9985|7,9968|7,9985|0|No|

## Reproducción

Compilación Release de [Basalt 0.12.0](https://github.com/jesdga95/basalt/commit/09a63c28966a905ba28752d74fd99a7ce970c961) con CUDA 13.0, arquitectura 120, modelo qwen4exp, MSVC y Ninja. Las dos compilaciones locales incluyen [PR 5351](https://github.com/jesdga95/basalt/pull/5351) para atribución de tiempos y [PR 5403](https://github.com/jesdga95/basalt/pull/5403) para el almacenamiento de puntos de control. El paquete oficial puede tener opciones de compilación diferentes. Las pruebas de transferencia de puntos de control pasaron las 55 comprobaciones.

Los parches quedaron en el laboratorio local. Los registros de chat y las muestras de cada ejecución se conservaron en la carpeta del laboratorio. Los códigos 10, 12, 13, 14 y 15 identifican los siguientes binarios.

- 10 · 0.10.0 · SHA-256 `b3b6e948514c869d5a371e83a6c89db24ffaf726bd81bbb004ce72ee990db614`
- 12 · 0.12.0 · SHA-256 `71fd53d5ac831b597d670aa6fe91fd0760f8335c639d7f27a5afc88a16fcd844`
- 13 · 0.12 + dos PR · SHA-256 `0c34525ae0fb7235bdcc40cda9d01128e21f827780fb7c6352870f362ef09cdb`
- 14 · Precarga inicial · SHA-256 `53399c4957fd0d8d700dfbe9d24c5e12ba162a3e8ef07b1d723f69056e896fe1`
- 15 · Precarga selectiva · SHA-256 `85896803ef6cd341994d742ad2b71c7b23a16eecb8d573f01fdc46c92842bb6b`
