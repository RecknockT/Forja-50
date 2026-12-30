# Forja 50 · Actualizaciones y comparación de Basalt del 30 de diciembre de 2026

**Decisión.** Conservar Qwen4 original y Basalt 0.10.0 como perfil principal. Fue el más rápido en la mediana de edición desde el chat en ambos contextos. La versión de desarrollo alcanzó la mayor velocidad de generación en 128K, pero tardó más en completar la tarea. Las 18 ediciones fueron correctas.

La revisión partió de `c457d72` con cambios locales. No se publicó una versión, no se reemplazó el motor instalado ni se modificó Windows. Los [datos de las seis ejecuciones](ACTUALIZACIONES-2026-12-30.csv) incluyen los SHA-256 de los ejecutables de Basalt y los valores usados para calcular las tasas.

## Componentes modificados

| Componente | Anterior | Probado | Alcance |
|---|---|---|---|
| [llama.cpp](https://github.com/ggml-org/llama.cpp/releases/tag/b13815) | b13753 | b13815 | Motor CPU de Gromi y paquetes CUDA 13.5 para Inkling y Qwen4. Se conservaron b13638 en el perfil de vista previa y Basalt en el principal. |
| NumPy | 2.5.5 | 2.6.0 | Operaciones numéricas en los entornos de Basalt y voz. |
| regex | 2026.12.31 | 2026.12.32 | Procesamiento de texto en el entorno Python de Basalt. |
| Tokio | 1.54.1 | 1.55.1 | Ejecución asíncrona de Forjita. |
| Serde | 1.0.228 | 1.0.230 | Serialización de mensajes de Forjita, incluidos serde_core y serde_derive. |

Se actualizaron versiones, tamaños y sumas de integridad de las descargas correspondientes. El archivo de dependencias de Rust también cambió para libc, mio y windows-link. En voz, la marca de preparación ahora incorpora la huella del conjunto de paquetes. Antes podía darse por válido un entorno con bibliotecas antiguas si el tokenizador seguía igual. La preparación puede renovar las dependencias sin volver a bajar los pesos.

## Comprobaciones de compatibilidad

- Pasaron 149 pruebas de la aplicación y las 3 de Forjita con `LIVEKIT_BUNDLE_SKIP=1 cargo test --locked`. Estas últimas cubrieron entradas estrictas, comandos incompatibles y la conexión local. No se modificó el ranking de la comunidad.
- Se verificaron los archivos descargados de CPU, CUDA, bibliotecas CUDA, NumPy y regex. Las tres copias de Basalt importaron las mismas versiones de NumPy y regex.
- En voz se comprobó el intercambio de datos entre NumPy y ONNX Runtime 1.32.0 y la importación de tokenizers 1.0.1. No se descargaron pesos ni se sintetizó audio.
- En un servidor local de llama.cpp, Qwen3-4B-Instruct-2507 Q4_K_M en CPU respondió 26 a 11 + 15. Qwen3-VL-2B-Instruct Q4_K_M en GPU con proyector F16 leyó 20 en la columna KILLS de SQUAD TOTALS de una captura de Warzone. Se usaron 8192 tokens de contexto, dos hilos y un máximo de 1344 tokens visuales.
- La prueba visual cubrió una celda de una imagen. Quedaron fuera la identificación de todos los jugadores, los canales y privados reales de Gromi, los FPS durante una partida y el rendimiento antes y después de actualizar llama.cpp.

## Internet en el chat de Gromi

El [puente local](../src/MiIALocal.Core/GromiBridge.cs) admite mensajes con texto y, en el modo compatible, una imagen en el último turno del usuario. El modelo recibe lo que le entrega el puente. No dispone de búsqueda web, navegación de enlaces ni herramientas de proyecto de OpenCode. Una URL escrita en un mensaje se trata como texto. La conexión de la aplicación a Gromi y las descargas de componentes son funciones independientes. La búsqueda opcional quedó como propuesta.

## Basalt en el chat de Forja

Se compararon [0.10.0](https://github.com/jesdga95/basalt/releases/tag/v0.10.0), [0.12.0](https://github.com/jesdga95/basalt/releases/tag/v0.12.0) y el [corte de desarrollo](https://github.com/jesdga95/basalt/commit/0ef033aee23e0db36a6c0f85b23f7b13fe97d952). La copia de 0.10.0 coincidió por SHA-256 con el ejecutable instalado. Desarrollo se compiló sin parches con MSVC, CUDA 13.0, CMake y Ninja en Release, modelo `qwen4exp`, arquitectura 120 y objetivos `basalt`, `basalt-device` y `basalt-vision`.

### Tiempos y generación

| Motor | Contexto | Chat listo (s) | Pesos (s) | Saludo (s) | Tres ediciones (ms) | Mediana (ms) | Tokens/s |
|---|---:|---:|---:|---:|---|---:|---:|
| 0.10.0 | 96K | 54,25 | 13,6 | 4,5 | 1641 / 1618 / 4239 | 1641 | 291,5 |
| 0.12.0 | 96K | 50,4 | 14,7 | 3,568 | 2959 / 2324 / 2237 | 2324 | 325,6 |
| Desarrollo | 96K | 70,74 | 19,7 | 7,592 | 2755 / 2072 / 2480 | 2480 | 319,8 |
| 0.10.0 | 128K | 38,67 | 13,0 | 3,065 | 1620 / 1630 / 1619 | 1620 | 290,7 |
| 0.12.0 | 128K | 39,72 | 14,7 | 3,296 | 2069 / 2051 / 2061 | 2061 | 323,8 |
| Desarrollo | 128K | 42,25 | 16,9 | 2,771 | 2540 / 2049 / 2108 | 2108 | 370,1 |

El arranque abarca desde abrir la aplicación hasta que el chat de prueba estuvo listo. La carga de pesos, informada por el servidor, está incluida en ese intervalo. Las ediciones se midieron desde el envío hasta ver el tiempo de respuesta en pantalla. Los tokens/s se calcularon dividiendo el total de tokens generados durante las ediciones por sus segundos de generación, excluyendo el saludo y las solicitudes breves de títulos. La tasa no incluye lectura del contexto ni esperas de herramientas.

### Memoria y espera inicial

| Motor | Contexto | RAM total de procesos (MiB) | RAM de Basalt (MiB) | VRAM adicional (MiB) | Expertos fijados (GiB) | Expertos fuera de GPU (GiB) | Esperas iniciales (s) |
|---|---:|---:|---:|---:|---:|---:|---|
| 0.10.0 | 96K | 16074 | 14976 | 13842 | 8,0 | 7,01 | 0,6 / 0,5 / 0,5 |
| 0.12.0 | 96K | 16412 | 15269 | 13802 | 7,24 | 6,83 | 1,2 / 1,2 / 1,2 |
| Desarrollo | 96K | 15338 | 14229 | 13852 | 7,79 | 6,84 | 1,2 / 1,0 / 1,1 |
| 0.10.0 | 128K | 15974 | 14754 | 13814 | 8,0 | 7,04 | 0,6 / 0,4 / 0,3 |
| 0.12.0 | 128K | 16005 | 14880 | 13813 | 7,81 | 6,84 | 1,0 / 1,0 / 0,9 |
| Desarrollo | 128K | 16188 | 15067 | 13773 | 7,85 | 6,84 | 1,0 / 0,9 / 1,0 |

El servidor informó que la reserva alcanzó para los expertos fuera de la GPU en las seis ejecuciones. Los 8 GiB son un límite. Una reserva menor puede cubrir todos los expertos restantes. El margen de memoria comprometida varió entre pruebas. En desarrollo con 96K se registró un aviso de margen bajo que impedía conservar conversaciones inactivas en RAM. Esto es independiente de la residencia de expertos.

Se tomaron muestras cada 0,4 s aproximadamente. La RAM total suma los conjuntos de trabajo de Forja y sus procesos hijos, con posible doble conteo de páginas compartidas. El pico de Basalt ya está incluido. La VRAM adicional mide la mayor caída de memoria libre de toda la placa respecto del inicio y puede incluir otras aplicaciones. Estos picos no establecen requisitos mínimos.

### Cómo repetir la comparación

1. Usar una RTX 5080 de escritorio de 16 GB y 32 GB de RAM. Preparar copias aisladas en SSD con OpenCode 2.7.0, Qwen4 original NVFP4, DFlash 2, SPEC 8, KV INT8, límite de expertos de 8 GiB y razonamiento habilitado con presupuesto de 2048 tokens. Mantener los títulos automáticos. Desactivar la selección automática de contexto para cada prueba.
2. Hacer un arranque por combinación. Seleccionar 98 304 tokens en orden 0.10.0, 0.12.0 y desarrollo. Repetir con 131 072 en orden inverso. No vaciar la caché de Windows. Registrar memoria libre inicial, mínimos y picos.
3. Enviar «¿Entendés bien el español?». Abrir tres chats nuevos por arranque. Antes de cada intento, restaurar `def suma(a, b): return a - b` en `suma.py`. Permitir solo lectura y edición de ese archivo. Enviar «Corregí la función suma en suma.py para sumar a y b. Usá lectura y edición, sin comandos. Respondé brevemente.»
4. Guardar cada archivo resultante y comparar su árbol sintáctico con `def suma(a, b): return a + b`. La comprobación fue externa a la aplicación. Se usó una copia ampliada de la prueba de chat para las tres repeticiones. La prueba ordinaria del proyecto no ejecuta por sí sola toda esta serie.

### Límites y próxima decisión

Se excluyeron un inicio bloqueado antes de llegar al chat y otro que no superó el control de RAM mientras la GPU estaba ocupada. La serie válida se ejecutó en SSD. No se aisló la causa exacta del bloqueo inicial.

Los contextos indican capacidad configurada. Las solicitudes principales ocuparon aproximadamente 5500 a 6000 tokens. Un arranque y tres ediciones de una misma función por combinación no prueban estabilidad con contexto lleno ni equivalencia de razonamiento. Antes de cambiar el motor conviene repetir los arranques alternando el orden y probar tareas largas con varios archivos, herramientas y pruebas automatizadas. El criterio principal para esta decisión fue el tiempo hasta obtener una edición correcta.
