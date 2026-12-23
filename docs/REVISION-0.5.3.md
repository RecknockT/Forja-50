# Forja 50 · 0.5.3-dev

## Contexto de Qwen4

Con **Automático**, Forja consulta la memoria mientras la IA está detenida y vuelve a medir antes de iniciar. El selector muestra el contexto elegido. Para conservar la voz, fijá **96K**. La elección manual se guarda. El contexto de una sesión activa permanece fijo.

| Motor principal | RAM libre para iniciar ambos contextos | VRAM libre para 128K | VRAM mínima para 96K |
| --- | ---: | ---: | ---: |
| Basalt en RTX 5080 y 5070 Ti | 19.456 MiB | 13.824 MiB | 13.824 MiB |
| KVMem PolyStrata sm86 en RTX 3090 | 15.000 MiB | 20.000 MiB | 18.500 MiB |

En RTX 50, Automático elige 96K entre 13.824 y 13.999 MiB de VRAM libre y 128K desde 14.000 MiB. Ambos contextos admiten selección manual desde 13.824 MiB. El mínimo de 19.456 MiB de RAM libre se aplica también a la prueba de memoria de Basalt en esos contextos. Los demás motores conservan el mínimo de 15.000 MiB. En 192K y 256K se mantienen los 36 GiB libres. Durante la prueba se mantiene el corte preventivo de 2 GiB. En la 3090 también decide solo la VRAM libre. Desde 20.000 MiB se elige 128K, entre 18.500 y 19.999 MiB se elige 96K y por debajo de 18.500 MiB se bloquea el inicio. Si falta una lectura válida, conserva la selección hasta la siguiente medición. Los umbrales son provisionales. Los [resultados anteriores de la 5080](BASALT.md) corresponden a contextos fijos. Queda pendiente validar el selector automático con carga real en las tres placas.

## Componentes

[OpenCode 2.6.7](https://github.com/anomalyco/opencode/releases/tag/v2.6.7) se prepara en una carpeta versionada para evitar reutilizar un ejecutable anterior. La carpeta del historial se conserva. El tamaño y SHA-256 esperados provienen de los metadatos del ZIP oficial para Windows x64.

[llama.cpp b13638](https://github.com/ggml-org/llama.cpp/releases/tag/b13638) cambia el cálculo de mezcla de capas de Inkling. La [comparación con b13581](https://github.com/ggml-org/llama.cpp/compare/b13581...b13638) incluye más cambios en CUDA. Se verificaron los argumentos de [arranque](https://github.com/ggml-org/llama.cpp/blob/b13638/common/arg.cpp), [DSpark](https://github.com/ggml-org/llama.cpp/blob/b13638/common/speculative.cpp) y los metadatos de los ZIP. Las bibliotecas CUDA 13.5 conservan el mismo SHA-256.

Para evaluar la compilación preliminar, iniciá el proceso de desarrollo con la variable de entorno `FORJA_INKLING_B13638=1` y seleccioná Inkling en RTX 50. La opción solo afecta a Inkling en llama.cpp. El ejecutable queda separado del habitual. Sin la variable se usa b13581. Qwen4 mantiene su motor y su respaldo.

Antes de promover la preliminar, repetir las mismas tareas en b13581 y b13638 con Inkling a 64K, DSpark y caché Q8. Descartar una pasada de calentamiento y registrar cinco pasadas por versión, mediana de tiempo, aciertos, RAM y VRAM mínimas libres. Verificar cancelación y reinicio. Falta medir esos resultados.

## Pruebas de calidad

Con Node 22 o posterior, `node scripts/quality.mjs --selftest` prueba los validadores sin red ni modelos. Para una medición real se necesita un servidor de pruebas compatible con Chat Completions en loopback. Pasá su clave efímera mediante la variable de entorno `FORJA_TEST_KEY`. Usá el puerto y alias de ese servidor.

```powershell
node scripts/quality.mjs --port 8080 --model qwen4-planner --rows 3000
```

La prueba comprueba una corrección de índice, el resultado de un filtro, dos problemas de razonamiento, tres claves repartidas en un registro y una llamada a una herramienta simulada con una segunda respuesta. No ejecuta código generado. Cada línea JSON informa categoría, modelo, acierto, tokens de entrada del primer turno si están disponibles y tiempo total en milisegundos. Un fallo devuelve código de salida 1. Las filas no equivalen a tokens. Para validar el uso del 90 % del contexto con visión usá **Probar memoria** en Basalt.

## Alternativas evaluadas

- [Muse Glimmer 1.5](https://huggingface.co/jesdga/Muse-Glimmer-1.5-Basalt) admite herramientas y visión en [Basalt 0.10.0](https://github.com/jesdga95/basalt/releases/tag/v0.10.0). El paquete denso de 17,98 GiB supera los 16 GiB de las RTX 50. La visión dinámica permite mover parte a RAM, pero falta demostrar que el modelo, el borrador y la caché quepan en una sola placa de 16 GiB. La 3090 usa sm86 y queda fuera de esta variante. Se mantiene fuera del catálogo.
- [Qwen Image 2.1 Turbo](https://huggingface.co/Qwen/Qwen-Image-2.1-Turbo) ofrece generación y edición en ocho pasos con CFG 1 y su propia secuencia de ruido. ComfyUI 0.49.0 incluye [la arquitectura 2.1](https://github.com/Comfy-Org/ComfyUI/tree/v0.49.0/comfy/ldm/qwen_image21). El codificador y el transformador originales suman unos 29,6 GiB en disco. La [licencia](https://huggingface.co/Qwen/Qwen-Image-2.1-Turbo/blob/main/LICENSE) limita el uso a investigación y evaluación no comerciales. Se conserva HiDream como principal y Fibo como alternativa. Una evaluación futura requiere comprobar la carga por etapas, el consumo máximo y la fidelidad del texto y la edición.
