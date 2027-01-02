# Auditoría de Forja 50 · 0.5.60-dev

2 de enero de 2027 · [Versión revisada](https://github.com/RecknockT/Forja-50/tree/60723f545dce9107f368eba7b9024edff5301328) · [Mapa](MAP.md)

**Primera prioridad propuesta.** Medir y reducir el tiempo de reactivación de Ajax. Mantener la suspensión a los 30 minutos y la calidad del modelo. Después, mejorar la reutilización de los componentes instalados y comparar motores en proyectos reales. La revisión no cambia la configuración ni los motores.

## Ajax 9B en una RTX 5080 de 16 GB con 32 GB de RAM

[Muestras de memoria](ajax-suspension-060.csv). Se utilizó una compilación aislada del código publicado, el modelo y adaptador locales reales, un historial temporal y el envío del mini chat de Windows. La ventana principal no se mostró. Se inició el motor preparado directamente porque la preparación completa intentó recuperar un paquete ausente en la copia sin red. Se conservaron el temporizador y el código de reactivación originales. La ventana oculta no ejecutó el sondeo habitual de la ventana principal para cambiar de perfil en segundo plano.

Consulta repetida en el mismo chat «Respondé en español, en una sola oración breve: ¿por qué el cielo se ve azul?». El primer texto se midió al aparecer contenido en el control del borrador, con sondeo cada 12 ms. El final corresponde a la finalización del envío. Las respuestas fueron breves y mencionaron la dispersión de la luz. Una pregunta no acredita precisión general.

| Serie y estado | Primer texto | Respuesta completa |
|---|---:|---:|
| Juego con CPU, segunda consulta | 3,421 s | 13,442 s |
| Tras 30 minutos, CPU a GPU | 17,419 s | 17,710 s |
| GPU ya cargada, consulta siguiente | 0,093 s | 0,328 s |
| Escritorio con GPU, antes de suspender | 0,106 s | 0,386 s |
| Escritorio, suspensión solicitada y vuelta a GPU | 3,040 s | 3,348 s |
| Escritorio con GPU, siguiente consulta | 0,094 s | 0,356 s |

En la serie `run`, el motor de juego usó dos hilos y Windows no registró VRAM dedicada para el proceso. Warzone se cerró durante la espera. A los 1.800,037 s desde la última respuesta, Forja suspendió Ajax y se comprobó la salida del proceso. Para aislar la liberación se comparó la última lectura previa con la primera posterior, ambas sin juego. La RAM libre pasó de 17.436 a 23.339 MiB (+5.903 MiB). El proceso ocupaba 5.914 MiB residentes. La VRAM libre se mantuvo en 14.482 MiB. Tras cinco muestras de reposo se envió el mensaje que reactivó Ajax en GPU. De los 17,419 s hasta el primer texto, 17,152 s transcurrieron hasta salir del estado suspendido.

En la serie `desktop`, se invocó el mismo controlador de suspensión sin esperar otros 30 minutos. Las medianas de cinco muestras por lado dieron 18.459 → 24.429 MiB de RAM libre (+5.970) y 8.700 → 14.641 MiB de VRAM libre (+5.941). El proceso ocupaba 5.948 MiB residentes. La reactivación tardó 2,743 s antes de empezar a responder. La VRAM es una diferencia del sistema, incluye variaciones de otras aplicaciones y no equivale al tamaño de los pesos. La memoria privada comprometida no se suma al conjunto residente.

El caso largo y el corto difieren en perfil, caché y duración. No se puede atribuir toda la diferencia a una sola causa. Faltan ciclos de 30 minutos con juego continuo y con escritorio continuo. No se midieron FPS en estas dos series. Ambos motores de prueba quedaron cerrados.

## Inventario y decisiones

Se cotejaron las versiones fijadas en el código con los catálogos públicos durante la revisión. Los enlaces de catálogo pueden cambiar. La validación física nueva se limita a Ajax NVIDIA. Los resultados de los demás modelos son antecedentes del proyecto o revisión de código y metadatos.

| Área | Evidencia y recomendación |
|---|---|
| Qwen4 35B A3B, original y variante opcional | Mantener [Basalt 0.10.0](https://github.com/jesdga95/basalt/releases/tag/v0.10.0), NVFP4 y DFlash 2. [0.12.0](https://github.com/jesdga95/basalt/releases/tag/v0.12.0) merece comparación aislada. En [las pruebas históricas](REVISION-2026-12-31.md), 7 GiB mejoró código largo en 96K, pero falló con imágenes. Con 6 GiB hubo 0/4 ediciones en la posición pedida. No bajar los requisitos ni el razonamiento por estos datos. |
| Glimmer 1.5 30B y Muse | La interfaz recomienda Glimmer alto cuando está disponible. El informe histórico favorece Qwen4 estándar para velocidad en el flujo mixto. Comparar tiempo hasta una edición correcta, arranque y reintentos en 96K y 128K. Separar modelo seleccionado, recomendación y pesos instalados. [Perfil](MUSE-WINDOWS.md). |
| Programación alternativa | Mantener separados Qwen4 GGUF con tabla n-gram, Inkling 2 Mini con DSpark y los perfiles anteriores Swift, NInfer y KVMem. KVMem 0.19.1 y [0.20.poly2](https://github.com/kvmem/kvmem/releases/tag/v0.20.poly2) cubren rutas distintas. [Basalt RTX40 v0.3.21](https://github.com/FahadAlAlawi/Basalt-RTX40/releases) es específico. Repetir compatibilidad por placa antes de cambiar los perfiles. |
| Ajax, web, PDF y visión | Mantener [Ajax 9B](https://huggingface.co/pewdsiepie/Ajax-9B-GGUF), adaptador y proyector bajo demanda. Separar latencia de carga, lectura del historial, búsqueda, PDF y generación. Verificar fuentes, tablas, páginas escaneadas, cancelación, conservación de adjuntos y exportación tras despertar. [Antecedentes](AJAX-ETAPAS-CD.md). |
| Gromi y Forjita | Qwen3 4B fuera del juego, 1,7B durante el juego y Qwen3-VL 2B para imágenes. El supervisor comprueba el juego cada segundo y espera 15 muestras sin juego para volver. Medir conjuntamente con Ajax, con canales y privados aislados, comprobando nombres, daño, bajas y totales. No accionar bots reales. El SDK de Forjita está fijado en 4610e892. [Pruebas anteriores](GROMI-RENDIMIENTO.md). |
| llama.cpp y AMD | b13880 en rutas principales. [b13895](https://github.com/ggml-org/llama.cpp/releases/tag/b13895) ofrece binarios Windows CPU, CUDA 13.5 y Vulkan. El [cambio de código](https://github.com/ggml-org/llama.cpp/compare/b13880...b13895) incluye modificaciones de CUDA, Vulkan y plantillas. Los cambios específicos de expertos MoE no demuestran una mejora para Ajax. Validar las [Radeon admitidas](AMD.md) físicamente antes de atribuir ganancias. |
| Imágenes, video y edición | [ComfyUI 0.50.0](https://github.com/Comfy-Org/ComfyUI/releases/tag/v0.50.0), HiDream O1, Fibo 2.0, asistentes Gemma 4, Wan 2.2, LTX 2.5, LightX2V y Real-ESRGAN. Medir primera y segunda tarea con la misma semilla y resolución, tiempo de carga del asistente, liberación entre tareas y calidad de referencias. |
| Voz | Whisper.net 1.9.6, NAudio.WinMM 3.4.0, [Pocket TTS 4.0.2](https://github.com/kyutai-labs/pocket-tts/releases/tag/v4.0.2) y Qwen3-TTS con ONNX Runtime 1.32.0. Medir dictado en español, demora al primer audio y liberación al cancelar. |
| Herramientas y escritorio | [OpenCode](https://github.com/anomalyco/opencode/releases) 2.7.0 y 1.19.6 en la rama anterior, [Git](https://github.com/git-for-windows/git/releases) 2.56.1.windows.2, [GCM](https://github.com/git-ecosystem/git-credential-manager/releases) 3.0.2 y [Node 24](https://nodejs.org/dist/index.json) 24.24.0 coincidían con las líneas consultadas. Revisar por separado el SDK .NET 10.0.405 y el motor WebView2 del equipo. |
| Paquetes | La consulta directa de NuGet señaló [SharpCompress 0.51.0](https://www.nuget.org/packages/SharpCompress/0.51.0) frente a 0.50.12. Sin otros cambios directos señalados para PdfPig.Rendering.Skia, WebView2, NAudio y Whisper. La consulta de avisos de NuGet, incluidas dependencias transitivas, no devolvió entradas. No cubre ejecutables, Python ni modelos. |
| Python | Intérprete embebido 3.12.10. De 14 paquetes identificados en ruedas con versión, 13 coincidieron con PyPI, incluidos NumPy 2.6.0, Pillow 13.0.0 y ONNX Runtime 1.32.0. [regex 2027.1.1](https://pypi.org/project/regex/2027.1.1/) sustituiría a 2026.12.32 tras validar la rueda para Windows y las pruebas de tokenización. |

De 23 repositorios de modelos identificados en el núcleo, 17 tenían su revisión principal presente en el código. En los otros seis se compararon metadatos de archivos concretos. Coincidieron los hashes revisados de HiDream, Wan, Qwen4 GSQ, Inkling GSQ, el modelo español de Pocket y su voz Giovanni. Cambió el primer fragmento del [Qwen4 UD-IQ4_XS anterior](https://huggingface.co/unsloth/Qwen4-35B-A3B-GGUF). Conservar la revisión fijada y comprobar las migraciones antes de reemplazarlo. Esta muestra no verifica todos los archivos de cada repositorio ni demuestra una mejora de calidad.

## Orden de trabajo propuesto

1. **Reactivación y juego.** Registrar por separado detección de GPU, creación del proceso, lectura de pesos, disponibilidad del servidor, primer texto y final. Comparar caché fría y caliente, CPU a CPU, GPU a GPU y cambio de perfil. Mantener los 30 minutos, sin precargar pesos al mover el ratón. Probar cancelación, memoria insuficiente, historial y primer envío único. Medir FPS y 1 % bajo con la misma escena y al menos tres rondas por estado. Meta de pérdida media inferior al 5 %, pendiente de demostrar durante respuestas.
2. **Preparación y almacenamiento.** En [Downloads.cs](../src/MiIALocal.Core/Downloads.cs), la descarga se consulta antes de validar la instalación. Reproducido con los motores copiados sin ZIP. Evaluar validar primero el manifiesto y los binarios con una referencia confiable, reparar si hay diferencias y conservar la verificación manual. Las dos carpetas CUDA contienen 529 MiB con igual SHA-256. Comprobar enlaces físicos antes de estimar ahorro. Los directorios de descargas principal y de Ajax suman 1.987 MiB y el de actualizaciones 2.052 MiB. No asumir que son descartables. Preservar recuperación, parciales y perfiles importados.
3. **Actualizaciones aisladas.** Probar b13895, SharpCompress y regex por separado. Verificar extracción, pausa y reanudación, formato de prompts, español, imágenes y llamadas a herramientas. Comparar cinco rondas por perfil, alternando el orden. Promover únicamente cambios que conserven calidad y no empeoren la latencia fuera del ruido.
4. **Programación.** Comparar Glimmer alto y Qwen4 estándar en proyectos temporales idénticos, con herramientas, código largo, tres lotes de imágenes y comprobación automática de archivos. Mantener 96K y 128K. Informar fallos además de la mediana y el peor caso. Evaluar Basalt 0.12 por separado.
5. **Recursos compartidos y multimedia.** Probar convivencia de Ajax, Gromi, dictado y generación visual. Medir VRAM, RAM física y margen de compromiso por separado. La lectura de NVIDIA inicia un proceso cada cuatro segundos normalmente. En 20 invocaciones aisladas se observaron 60,6 ms de pared y 24,2 ms de CPU de media. Eso no equivale a un bloqueo de la interfaz. Priorizar la carga de modelos antes de sustituir este sondeo.

No se cambiaron modelos ni se limpiaron cachés. Quedan sin validar el rendimiento físico AMD, las demás GPU NVIDIA, la precisión de voz y video en esta versión y el efecto en FPS con Ajax generando durante toda la prueba.
