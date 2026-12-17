# Qwen4 en RTX 50

El perfil automático usa [Basalt 0.8.0](https://github.com/jesdga95/basalt/releases/tag/v0.8.0) y un [archivo NVFP4 de 34,4 GB](https://huggingface.co/jesdga/Qwen4-35B-A3B-Basalt/tree/e986e975935d96b01f491dd9f9bf4ca9dce112d5). El motor lee la tabla de embeddings directamente del SSD, usa KV INT8 y MTP con hasta ocho borradores. El límite de 8 GiB se aplica a la memoria residente de expertos. El proceso también necesita memoria para trabajar.

## Prueba local del 17 de diciembre de 2026

RTX 5080 de escritorio con monitor conectado, 32 GB de RAM y OpenCode 1.19.6. Dos turnos por sesión. El primero asignó una clave y el segundo pidió recuperarla después de añadir registros sintéticos. Se midió la memoria del equipo completo cada 100 ms desde el inicio de la prueba hasta el cierre del motor. Los valores son máximos observados y pueden variar con otros procesos.

| Perfil | Tokens totales del segundo turno según OpenCode | RAM máxima | VRAM máxima | RAM libre mínima | VRAM libre mínima |
| --- | ---: | ---: | ---: | ---: | ---: |
| Basalt 96K con voz | 89.125 | 28.839 MiB | 15.214 MiB | 3.069 MiB | 1.088 MiB |
| Basalt 128K con texto | 120.502 | 28.997 MiB | 15.189 MiB | 2.911 MiB | 1.113 MiB |

Ambas sesiones recuperaron la clave. En 96K, Whisper transcribió dos grabaciones y Qwen3-TTS generó audio PCM de ambas respuestas en CPU, manteniendo el sintetizador cargado entre turnos. La prueba usó la API local de OpenCode y los componentes de Forja sin activar el micrófono ni reproducir audio en los parlantes. Los recuentos incluyen caché, razonamiento y salida.

En una prueba previa con asignación automática y voz a 128K, la protección de RAM de Basalt interrumpió el segundo turno. Forja desactiva la voz a 128K y permite volver a usarla al seleccionar un contexto menor. Se cambiaron tanto el presupuesto de memoria como la carga de voz, por lo que estos resultados no permiten atribuir la diferencia solo al contexto.

El respaldo llama.cpp b13435 con MTP completó una prueba corta a 96K con dos turnos de voz. Recuperó la clave con 8.176 tokens totales y dejó al menos 954 MiB de VRAM y 2.765 MiB de RAM libres. La carga fue menor que en las pruebas largas de Basalt.

La RTX 5070 Ti sigue pendiente de prueba física. La RTX 3090 conserva KVMem sm86.
