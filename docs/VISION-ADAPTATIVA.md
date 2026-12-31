# Visión adaptativa en RTX 5080

31 de diciembre de 2026 · [Mapa](MAP.md) · [Mediciones](vision-adaptativa.csv) · [Uso](MUSE-WINDOWS.md#visión-adaptativa)

## Resultados

| Motor | Contexto | Pedidos exactos | Tiempo de 13 pedidos (s) | 4K completa (s) | 4K con regiones (s) | VRAM libre mínima (MiB) |
|---|---:|---:|---:|---:|---:|---:|
| Qwen4 | 96K | 13/13 | 25,92 | 4,17 | 2,84 | 1146,5 |
| Glimmer fijo | 96K | 12/13 | 46,34 | 2,92 | 6,00 | 1048,5 |
| Glimmer automático | 96K | 12/13 | 46,41 | 2,95 | 6,00 | 1048,5 |
| Qwen4 | 128K | 12/13 | 26,42 | 4,16 | 2,69 | 1108,5 |
| Glimmer fijo | 128K | 12/13 | 46,28 | 2,94 | 5,99 | 1048,5 |
| Glimmer automático | 128K | 12/13 | 46,37 | 2,94 | 5,98 | 1048,5 |

En todos los perfiles se conservó RTX 5080, se leyeron las nueve constantes y se acertaron los 9/9 campos de 14 px y los 9/9 de 32 px. En el [diagnóstico previo](VISION-LECTURA.md) Glimmer logró 4/9 a 384 celdas y 8/9 a 1344 con otra instrucción. Esta serie mide el conjunto de cambios. Se verificó el uso de 1536 celdas reales en la imagen de 1344 × 896. Las capturas 1920 × 1080 usaron 1508 celdas, a 1456 × 812. Su procesamiento visual mediano en automático fue de unos 357 ms, frente a 360 y 352 ms de Qwen4 en 96K y 128K.

En la captura 4K completa Glimmer confundió QT-83B con QT-838 y CB-04Z con CB-042. Con las regiones recuperó 4/4 en ambos contextos. Qwen4 obtuvo 4/4 en ambas modalidades. Su único fallo de 128K fue devolver cuatro números como cadenas al repetir la interfaz. La selección automática para imágenes de texto igualó la exactitud del límite fijo. Se conserva automática para reducir el trabajo en imágenes simples. Qwen4 sigue siendo el principal y tardó menos en completar esta serie.

Se recogieron 20 698 muestras entre seis sesiones y un control, con intervalos medianos de 15,3 a 15,4 ms y máximo de 42,5 ms. Ninguna bajó de 1024 MiB. Los 24,5 MiB adicionales de Glimmer son un margen estrecho. No se midieron otras GPU ni aplicaciones exigentes en paralelo.

El control adicional de 128K acertó 4/4 desde el ejecutable seleccionado. Una imagen azul de 1920 × 1080 pasó por el límite 384 (364 celdas), una captura de código del mismo tamaño por el de 1536 (1508 celdas), la primera imagen se reutilizó en 0,9 ms de procesamiento visual y se verificó una suma sin imágenes. Se comprobó el mismo mínimo de 1048,5 MiB. Los registros de las siete sesiones están en `artifacts/adaptativa-01`. El ejecutable probado en `artifacts/muse-prepare` y copiado a `artifacts/muse-optimized/muse.exe` tiene SHA-256 `f8ddd826c2ecb5b410dee5c8789ca8a3e4861ef8bc24fafcf0418c4a48eddf41`. La copia anterior se conservó fuera del selector.

## Implementación

El [parche del port](../build/muse-adaptive.patch) se aplica con [CMake](../build/muse-optimized.cmake). El servidor examina una muestra de diferencias horizontales de color. En imágenes mayores que el presupuesto básico elige el límite alto si detecta al menos 32 bordes con diferencia de 48 sobre 255 y al menos la mitad de las muestras son planas. Se conserva el ajuste a la proporción de la imagen. La cuadrícula usa celdas de 28 × 28 píxeles. El límite fijo se usa como control.

Mientras el bloqueo del motor impide generar, se sincroniza CUDA y se presta parte del espacio temporal de texto al codificador. El préstamo termina al liberar la región visual antes de volver al texto. Quedan fuera los pesos, la caché KV y los datos persistentes. Antes de reservar la región se comprueba si quedarían 1032 MiB libres y, si falta memoria, se usa la ruta existente de CPU. La comprobación es puntual. Otros procesos y asignaciones posteriores pueden reducir el margen.

El [chat](../src/MiIALocal.Desktop/Workspace/Chat.js) conserva la preparación anticipada, aclara el significado de «sin marca» y agrega regiones cuando corresponde. Las [pruebas del chat](../tests/glimmer-attach.cjs) simulan el lienzo y verifican el tamaño, la orientación, los límites y la edición. Las mediciones de inferencia son por API y usan recortes equivalentes generados localmente. No cronometran el navegador ni el historial completo.

## Método

RTX 5080 de 16 GB, 32 GB de RAM. Paquetes verificados sobre el mismo SSD. Qwen4 con Basalt 0.10 y visión dinámica. Glimmer optimizado con 15 propuestas, preparación anticipada y dos segundos previos al envío. Ambos en alto, temperatura cero y máximo de 6144 tokens de salida. Una sesión por combinación, con 13 consultas y caché permitida. Los contextos indican capacidad configurada. El mayor lote no llena la ventana. Se repitió el mismo pedido y las mismas imágenes en los tres perfiles, con la misma ayuda literal para aislar diferencias entre motores.

Los tiempos cubren la solicitud hasta el final de la respuesta, sin carga del motor ni pausa previa. La prueba por regiones incluye el original ya codificado y cuatro ampliaciones. El orden favorece la reutilización. El tiempo de una captura completa se informa aparte. La última consulta repite una lectura de interfaz tras las imágenes de mayor tamaño. El CSV registra la coincidencia estricta del JSON y también sus campos individuales, con tipos. Se registró la VRAM libre global por NVML desde el lanzamiento hasta el cierre. Los mínimos son observaciones y no garantizan un valor entre muestras.

## Reproducción

Con el binario compilado por [Compilar-Muse](../scripts/Compilar-Muse.ps1), los recursos de [lectura](VISION-LECTURA.md) y el mismo SSD para los paquetes, usar una carpeta nueva. El [ensayo](../scripts/vision_adaptativa.py) admite `--binary` para apuntar a una carpeta de compilación alternativa bajo artifacts. El [resumen](../scripts/resumir_vision_adaptativa.py) valida preguntas, capturas sintéticas, recuentos y uso de la GPU.

```powershell
foreach ($perfil in 'qwen-128','qwen-96','fijo-96','auto-128','fijo-128','auto-96','control-128') {
    $modo,$k = $perfil.Split('-')
    & $python -B scripts/vision_adaptativa.py $salida $modo $k --data $datos --pack $carpeta
    if ($LASTEXITCODE) { throw $perfil }
    Start-Sleep -Seconds 3
}
& $python -B scripts/resumir_vision_adaptativa.py $salida $csvNuevo
```
