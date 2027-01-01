# Glimmer en el instalador y el portable

En [0.5.41-dev](GLIMMER-0541.md) el paquete glimmer-sm120a-4 incorpora atención mixta en las capas globales, reutilización de caché al editar y más memoria compartida con el codificador visual. El archivo de pesos se conserva. Los apartados siguientes registran las versiones anteriores.

Desde 0.5.38-dev el perfil recomendado para RTX 5080 y 5070 Ti de escritorio usa Glimmer 1.5 con razonamiento alto y contexto de 128K. Se puede fijar 96K. El inicio requiere 14 600 MiB de VRAM y 19 456 MiB de RAM libres. El margen observado a 128K en una RTX 5080 fue estrecho. Consultá la [comparación](GLIMMER-QWEN-RAM.md) y los [ensayos de cachés](GLIMMER-RAM.md).

## Visión en 0.5.40-dev

El motor glimmer-sm120a-3 corrige el uso de memoria durante la generación especulativa. Las seis consultas de código real que requerían reintentos en 0.5.39-dev se resolvieron al primer intento. Consultá la [comparación con Muse base y los controles](GLIMMER-BASE.md).

## Visión en 0.5.39-dev

El motor `glimmer-sm120a-2` conserva 13 capas en RAM y los mismos pesos. Reutiliza el prefijo de texto compatible hasta la primera imagen. Si la generación especulativa con imágenes y selección determinista empieza repitiendo el mismo token al menos 32 veces desde el primer o segundo token, el motor descarta ese comienzo antes de mostrarlo. Restablece la caché KV activa y reintenta una sola vez sin especulación. Qwen4 conserva Basalt 0.10.

Probamos el ejecutable del ZIP en una RTX 5080 con razonamiento alto. Cada sesión abrió tres chats en orden A/B/A, con una lectura mediante herramienta y una consulta visual por chat. Usamos cuatro capturas nuevas de código con fondo claro. Cada consulta incluía una horizontal, una vertical y una 4K. En B se cambiaron la constante inicial del historial y la captura vertical. En el último chat se volvió al lote original.

Las 12 lecturas mediante herramienta fueron correctas. Las 12 respuestas finales acertaron los 120 valores esperados. En cada sesión se reutilizaron 0, 2 y 3 imágenes en ese orden. El prefijo recuperado fue de 44 288 tokens con código real y 29 696 con historial mixto. Los contextos indican capacidad configurada. Ninguna prueba llenó toda la ventana.

| Contexto | Historial | Segundos de visión A / B / A | Reintentos | VRAM libre mínima (MiB) | RAM libre mínima (MiB) |
|---|---|---|---:|---:|---:|
| 96K | Código real | 9,84 / 10,82 / 9,02 | 3 | 895 | 15 631 |
| 128K | Código real | 10,22 / 8,98 / 8,42 | 3 | 940 | 15 354 |
| 96K | Mixto | 5,29 / 4,25 / 3,84 | 0 | 960 | 16 723 |
| 128K | Mixto | 4,72 / 4,27 / 3,72 | 0 | 974 | 16 466 |

El tiempo visual incluye la recuperación y excluye arranque y lectura previa. Los [datos por consulta](glimmer-publico-0539.csv) separan ambos turnos. Los mínimos de memoria corresponden a la sesión completa desde antes del arranque. El margen de 1 GiB de VRAM libre no está garantizado. El reintento recuperó las seis respuestas de código real, aunque persiste la repetición inicial. Esta tanda no mide la mejora frente a la versión anterior.

Para repetir la prueba, generá las capturas con [Preparar-CapturasCodigo.ps1](../scripts/Preparar-CapturasCodigo.ps1) y `-LotePublico`. Extraé el ejecutable distribuido en `artifacts/muse-release/muse.exe`. Ejecutá [Verificar-LecturaChat.ps1](../scripts/Verificar-LecturaChat.ps1) con `-Datos` apuntando a los datos locales, `-Aplicacion` al ejecutable de pruebas y `-CopiaFria` al directorio del modelo en SSD. Usá `-Motor glimmer -Alto -Imagenes -LecturaFija -CapturasCodigo -CapturasNuevas -PrefijoChat muse-release`. Combiná `-ContextoK 96` y `-ContextoK 128` con `-HistorialReal -SinDiagnostico` y `-HistorialMixto`. Pasá una ruta CSV nueva y las cuatro carpetas de sesión al [verificador](../scripts/resumir_glimmer_publico.py) con Python 3.11 o posterior.

## Preparación

En Modelo y contexto, elegí Glimmer y revisá la licencia. Preparar IA descarga las bibliotecas CUDA, las herramientas y el [modelo del autor](https://huggingface.co/stort0/Muse-Glimmer-1.5-30B-Muse/tree/cda40e63b31461b6fa8498c3b227a8fd8bef56d5). El archivo mide 16 738 419 272 bytes. Para reutilizarlo, elegí **Archivos del modelo → Usar modelo ya descargado**. Forja comprueba el SHA-256 completo al importar. La ruta es independiente de Qwen4. La integridad se comprueba antes del arranque y se conserva la verificación rápida para archivos sin cambios.

Al actualizar, el perfil recomendado de Basalt estándar a 96K o 128K pasa a Glimmer y requiere revisar las licencias. Se conservan las rutas anteriores y el contexto manual compatible. Para volver, detené la IA y elegí **Qwen4 · Rápido**. Esa elección se guarda. Los perfiles manuales de respaldo, Uncensored y los contextos ampliados de Basalt conservan su motor. Glimmer admite imágenes. Para PDF usá Qwen4.

## Distribución y pruebas iniciales de 0.5.38-dev

El [port](MUSE-WINDOWS.md) se compiló a partir de Muse 9be3a836 con los parches de Forja. El [empaquetador del motor](../scripts/empaquetar_motor_glimmer.py) verifica la huella del binario ensayado y convierte tres rutas absolutas de diagnóstico en rutas relativas en la copia pública. El ZIP independiente contiene solo el ejecutable y los [avisos](../licenses/glimmer/NOTICE.md). La [integración de Windows](../scripts/Integrar-Glimmer.ps1) fija las huellas del ZIP y el ejecutable, comprueba los avisos y prueba el selector dentro de la aplicación publicada antes de generar Setup y portable. La versión de desarrollo sin empaquetar conserva el laboratorio independiente.

Se ejecutaron 172 verificaciones locales, las pruebas de perfiles simulados de ambas compilaciones y un arranque del chat público autenticado en RTX 5080, 131 072 tokens configurados, usando el archivo local. El arranque verifica la apertura del chat. Las mediciones de calidad y velocidad provienen de la serie anterior con el mismo código de inferencia. Quedan pendientes la descarga completa desde una instalación nueva y el ensayo físico en RTX 5070 Ti.
