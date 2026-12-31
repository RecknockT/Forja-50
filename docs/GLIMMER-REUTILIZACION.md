# Glimmer en alto con texto largo e imágenes 4K

31 de diciembre de 2026 · RTX 5080 de 16 GB, 32 GB de RAM · [Mapa](MAP.md) · [Texto](glimmer-reutilizacion.csv) · [Imágenes](glimmer-regiones.csv)

## Ampliaciones 4K

El [chat](../src/MiIALocal.Desktop/Workspace/Chat.js) sigue enviando la imagen original. En cada ampliación calcula el rectángulo que abarca todos los píxeles distintos del color de fondo de la esquina, incluido el canal alfa. Conserva un margen de hasta 64 píxeles por lado y un mínimo de 560 × 280 cuando cabe. Solo recorta si el área baja al menos a la mitad. Si la zona está vacía o el contenido ocupa la superficie, conserva la ampliación anterior. Se mantienen los límites de adjuntos y la opción «sin recortes».

| Contexto | Solo originales | Cuatro regiones anteriores y original | Cuatro regiones compactas y original | Aciertos antes y después con regiones |
|---|---:|---:|---:|---:|
| 96K | 10,63 s | 17,27 s | 6,64 s | 12/12 y 12/12 |
| 128K | 10,66 s | 16,08 s | 7,88 s | 12/12 y 12/12 |

Son sumas de tres consultas sobre etiquetas, terminal y tabla de 3840 × 2160 con texto de 18 px. Sin regiones hubo 5/12 aciertos por contexto. Las ampliaciones pasaron de 7424 celdas por solicitud contando la original a 2308 o 2668. La mediana de mejora no se extrapola a fotos ni capturas densas. El tiempo va desde la llamada a la API hasta el fin de respuesta, sin preparación del lienzo del navegador. El ensayo llama a la misma función JavaScript del chat desde Node. Las imágenes se generan localmente con Pillow.

Primero se envió el original y después cada variante. En 96K la compacta reutilizó la original y en 128K la reutilizó la anterior. Comparando las dos tandas juntas se ahorró el 56,5 % del tiempo con igual exactitud. El mínimo de VRAM libre de ambas sesiones fue de 1046,3 MiB.

### Revisión del fallo de lectura

En las dos capacidades, la imagen de etiquetas de 3840 × 2160 se redujo a 1456 × 812. La fuente de 18 px quedó a una escala equivalente a unos 7 px. Glimmer devolvió QT-838 y CB-042 en lugar de QT-83B y CB-04Z. Con las ampliaciones de 560 × 280 a escala original leyó 4/4. Es consistente con pérdida de detalle al reducir la captura. La causa exacta de cada confusión no se puede deducir de la salida.

Las [pruebas del chat](../tests/glimmer-attach.cjs) comprobaron con lienzo simulado que las tres consignas originales activan cuatro ampliaciones para un único PNG 4K en Glimmer. También se regeneraron las regiones y se verificó la igualdad de píxeles con los archivos de las dos tandas. Las respuestas se revisaron desde los registros, sin repetir la inferencia. La prueba de imagen completa sigue fallando si se omiten las regiones. Para pedirlas explícitamente, usá «por regiones» con una sola captura y dentro de los límites de tamaño.

## Código real

El [parche](../build/muse-ring-snapshot.patch) guarda en RAM el estado del borrador junto a la caché KV del modelo cuando llegan entre 65 536 y 98 304 tokens sin imágenes. El límite de la copia permanece en 512 MiB. El motor verifica los identificadores del prefijo y el tamaño del bloque antes de restaurar. Siempre reprocesa la parte final. Las imágenes y las consultas cortas conservan su tratamiento previo. La variable de proceso `FORJA_MUSE_REPLAY_DRAFT=1` permite recuperar la política anterior para diagnósticos.

En la edición de 83 517 tokens se reutilizaron 82 688 en vez de 80 128. La copia creció de 373,9 a 424,2 MiB. Un cambio dentro del prefijo obliga a recalcular. Esto puede penalizar cambios dentro de las 2560 posiciones adicionales que antes quedaban fuera de la copia. La primera consulta y el cambio de una constante al principio del código siguen requiriendo la lectura completa.

| Caso | 96K anterior | 96K nuevo | 128K anterior | 128K nuevo |
|---|---:|---:|---:|---:|
| Primera edición (s) | 54,43 | 54,44 | 54,42 | 54,41 |
| Primer token al repetir (s) | 1,83 | 0,56 | 1,83 | 0,57 |
| Edición repetida completa (s) | 23,83 | 22,57 | 23,90 | 22,57 |
| Pregunta nueva sobre las fuentes (s) | 4,28 | 3,04 | 4,29 | 3,04 |
| Cambio en la constante (s) | 35,66 | 35,69 | 35,70 | 35,70 |
| VRAM libre mínima (MiB) | 1062,3 | 1030,3 | 1062,3 | 1030,3 |

Las ocho respuestas del candidato coincidieron carácter por carácter con las de referencia. Cada función pasó las 19 comprobaciones y se detectó el cambio de 512 a 617 en ambos contextos. La ganancia se concentra en la reutilización. El mínimo medido deja solo 6,3 MiB sobre el objetivo de 1 GiB. El consumo global puede variar con otras aplicaciones. Se seleccionó el ejecutable comprobado en el perfil local de desarrollo y se guardó la referencia en `artifacts/muse-prepare/control-f8dd.bak`.

## Reproducción

Compilar el port como indica [Glimmer en Windows](MUSE-WINDOWS.md). Se usó como referencia el ejecutable de la [prueba adaptativa](VISION-ADAPTATIVA.md) y como candidato el de SHA-256 `d70ce701a95ed046a29cf29a792d26ef7bfccac9f1dfb35d7b78771b78acb464`. Ambos con el mismo paquete verificado del SSD, razonamiento alto, 15 propuestas y 6144 tokens máximos de respuesta. Usar el Python de Basalt con Pillow, las seis capturas previas, Consolas, Node y el historial de Git. Ejecutar de a una sesión en carpetas nuevas dentro de artifacts.

1. [Medición de código](../scripts/medir_prefijo_alto.py) con `$raiz/prefijo-base37 $k --data $datos --pack $carpeta --binary $anterior` y `$raiz/prefijo-rapido37 $k --data $datos --pack $carpeta --binary $nuevo`. Usar 96 y 128 para `$k`. El control compara la edición inicial, la repetición, una pregunta nueva y el cambio de 512 a 617. Revisar la función del sexto elemento de cada respuesta de edición antes de guardarla como archivo del mismo nombre con extensión JS y verificarla con `node tests/muse-chat.cjs $js velocidad`. Guardar el JSON de pruebas como `$js.test`.
2. [Medición de regiones](../scripts/medir_regiones.py) con `$raiz/regiones37 $k --data $datos --pack $carpeta --binary $nuevo`. Se ejecutaron en orden la referencia 128K, el candidato 128K y 96K, las regiones 128K y 96K y la referencia 96K.
3. [Resumen](../scripts/resumir_prefijo_regiones.py) con `$raiz $csvTexto $csvImagenes`, dos archivos nuevos. Los tiempos excluyen la carga. Los mínimos incluyen las muestras NVML de todo el proceso. Son mediciones puntuales en esta placa.
