# Forja 50 AMD experimental

Esta edición para Windows 11 x64 y 32 GB de RAM permite usar el Asistente Ajax y el chat adaptativo de Gromi. Se necesita el controlador de AMD con Vulkan. El instalador incluye la aplicación y el conector de Forjita. Los modelos y motores se descargan al iniciar cada servicio.

| Placa de escritorio | VRAM | Objetivo máximo automático de Ajax |
|---|---:|---:|
| Radeon RX 5700 XT | 8 GB | 6 GiB |
| Radeon RX 9060 | 8 GB | 6 GiB |
| Radeon RX 9060 XT | 8 GB | 6 GiB |
| Radeon RX 9060 XT | 16 GB | 8 GiB |

Elegí el instalador o portable con AMD en el nombre. Usá una carpeta propia para cada edición. El instalador y los ajustes locales están separados de NVIDIA. En la versión portable, extraé cada edición en su propia carpeta. Cada actualizador selecciona los archivos de su edición. Usá un solo servidor de Gromi a la vez.

Abrí Asistente para configurar Ajax, activar el avatar o usar el mini chat. En automático reserva un margen de al menos 1,5 GiB para otras aplicaciones y pasa a CPU al detectar un juego. El modo mixto apunta a 4 GiB. Son objetivos de reparto de capas. El consumo real depende también de la caché, la visión y el controlador.

Desde Gromi se puede activar el chat adaptativo y permitir Vulkan fuera de los juegos. La visión respeta su opción independiente para usar GPU durante una partida. Ante falta de margen de VRAM se prioriza CPU. La edición no ofrece programación, Basalt, Glimmer, generación de imágenes ni sensores exclusivos de NVIDIA.

El perfil requiere una única Radeon compatible. Se contrasta la placa detectada por Windows con la enumeración del motor. Windows debe informar la memoria dedicada para habilitar aceleración. Las pruebas físicas de rendimiento, estabilidad, visión y consumo en las tres familias están pendientes. No se garantiza un límite de pérdida de FPS.
