# Glimmer en el instalador y el portable

Desde 0.5.38-dev el perfil recomendado para RTX 5080 y 5070 Ti de escritorio usa Glimmer 1.5 con razonamiento alto y contexto de 128K. Se puede fijar 96K. El inicio requiere 14 600 MiB de VRAM y 19 456 MiB de RAM libres. El margen observado a 128K en una RTX 5080 fue estrecho. Consultá la [comparación](GLIMMER-QWEN-RAM.md) y los [ensayos de cachés](GLIMMER-RAM.md).

## Preparación

En Modelo y contexto, elegí Glimmer y revisá la licencia. Preparar IA descarga las bibliotecas CUDA, las herramientas y el [modelo del autor](https://huggingface.co/stort0/Muse-Glimmer-1.5-30B-Muse/tree/cda40e63b31461b6fa8498c3b227a8fd8bef56d5). El archivo mide 16 738 419 272 bytes. Para reutilizarlo, elegí **Archivos del modelo → Usar modelo ya descargado**. Forja comprueba el SHA-256 completo al importar. La ruta es independiente de Qwen4. La integridad se comprueba antes del arranque y se conserva la verificación rápida para archivos sin cambios.

Al actualizar, el perfil recomendado de Basalt estándar a 96K o 128K pasa a Glimmer y requiere revisar las licencias. Se conservan las rutas anteriores y el contexto manual compatible. Para volver, detené la IA y elegí **Qwen4 · Rápido**. Esa elección se guarda. Los perfiles manuales de respaldo, Uncensored y los contextos ampliados de Basalt conservan su motor. Glimmer admite imágenes. Para PDF usá Qwen4.

## Distribución y pruebas

El [port](MUSE-WINDOWS.md) se compiló a partir de Muse 9be3a836 con los parches de Forja. El [empaquetador del motor](../scripts/empaquetar_motor_glimmer.py) verifica la huella del binario ensayado y convierte tres rutas absolutas de diagnóstico en rutas relativas en la copia pública. El ZIP independiente contiene solo el ejecutable y los [avisos](../licenses/glimmer/NOTICE.md). La [integración de Windows](../scripts/Integrar-Glimmer.ps1) fija las huellas del ZIP y el ejecutable, comprueba los avisos y prueba el selector dentro de la aplicación publicada antes de generar Setup y portable. La versión de desarrollo sin empaquetar conserva el laboratorio independiente.

Se ejecutaron 172 verificaciones locales, las pruebas de perfiles simulados de ambas compilaciones y un arranque del chat público autenticado en RTX 5080, 131 072 tokens configurados, usando el archivo local. El arranque verifica la apertura del chat. Las mediciones de calidad y velocidad provienen de la serie anterior con el mismo código de inferencia. Quedan pendientes la descarga completa desde una instalación nueva y el ensayo físico en RTX 5070 Ti.
