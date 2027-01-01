# Glimmer base y corrección de memoria en 0.5.40-dev

[Mapa](MAP.md) · [Mediciones por consulta](glimmer-base.csv) · [Versión pública de referencia](GLIMMER-PUBLICO.md)

## Decisión

Conservar la reutilización de memoria temporal y corregir el puntero de las activaciones del generador especulativo en el [parche de decodificación](../build/muse-decode-scratch.patch). Se mantienen los pesos, las 13 capas, la especulación y la recuperación automática de emergencia. La versión 0.5.40-dev incluye la corrección en glimmer-sm120a-3. La columna Público corresponde a 0.5.39-dev.

## Comparación completa antes de aislar la optimización

RTX 5080 de escritorio, mismo archivo local Glimmer 1.5 en SSD, razonamiento alto, especulación 15. Se ejecutaron primero la base y el motor público por contexto. Luego se probaron la corrección y el control sin reutilización. Cada fila reúne tres chats A/B/A con una llamada de lectura por chat, cuatro archivos reales de Forja como historial y tres capturas por consulta. B cambia la primera constante y la captura vertical. Cada lote ocupa 4524 celdas. Los contextos son límites configurados. Las entradas no llenaron las ventanas.

| Contexto | Motor | Lectura total (s) | Visión total (s) | Suma (s) | Reintentos | VRAM libre mínima (MiB) | RAM libre mínima (MiB) |
|---|---|---:|---:|---:|---:|---:|---:|
| 96K | Base | 128,73 | 439,64 | 568,36 | 0 | 448 | 16 779 |
| 96K | Público | 68,90 | 28,20 | 97,10 | 3 | 1093 | 15 878 |
| 96K | Corregido | 70,21 | 13,87 | 84,09 | 0 | 1093 | 15 853 |
| 96K | Sin reutilizar memoria temporal | 68,76 | 13,24 | 82,01 | 0 | 1121 | 15 883 |
| 128K | Base | 133,65 | 444,77 | 578,42 | 0 | 398 | 16 376 |
| 128K | Público | 69,76 | 31,04 | 100,79 | 3 | 1149 | 15 809 |
| 128K | Corregido | 70,21 | 13,88 | 84,09 | 0 | 1119 | 15 778 |
| 128K | Sin reutilizar memoria temporal | 70,98 | 13,83 | 84,80 | 0 | 1105 | 15 796 |

Todas las filas acertaron 30/30 valores y 3/3 lecturas. Los tiempos suman los dos turnos de cada chat con los reintentos incluidos. Excluyen el inicio y las pausas del ensayo. Se redondeó cada columna por separado. Las muestras de memoria se tomaron desde antes del arranque, aproximadamente cada medio segundo, y pueden omitir picos. El mínimo global de la placa también depende de otros procesos.

La versión pública redujo el tiempo combinado frente a la base en un 82,9 % y un 82,6 %. La corrección redujo el tiempo visual frente a la versión pública en un 50,8 % y un 55,3 %, y el combinado en un 13,4 % y un 16,6 %. Una sesión por combinación permite detectar la repetición sistemática. Las diferencias pequeñas de tiempo y memoria entre controles requieren más repeticiones antes de atribuirlas al motor.

En los historiales mixtos el corregido acertó otros 60/60 valores sin reintentar. La visión sumó 13,20 s en 96K y 13,63 s en 128K. La [serie pública anterior](glimmer-publico-0539.csv) sumó 13,38 s y 12,71 s. Estas entradas no activan la compactación durante la consulta visual. No se repitió el motor público con historial mixto en esta serie.

## Causa y control

Las consultas visuales con código real reservaron 66 560 filas KV, por encima del umbral de 65 536 que activa el traslado de capas a RAM. Al terminar la lectura del contexto, el motor compacta sus buffers de cálculo para verificar hasta 16 filas. Usa parte del espacio liberado para alojar capas KV en la GPU.

La copia de la estructura de trabajo trasladaba `act` pero dejaba `dact` apuntando a la ubicación anterior. El generador especulativo podía escribir sus activaciones sobre claves o valores de atención. En las seis consultas, el registro confirmó que la dirección anterior caía dentro del espacio reutilizado. La corrección vuelve a asociar los dos punteros antes de activar el nuevo esquema de memoria. El generador secuencial evita la escritura problemática, lo que explica el éxito del reintento.

El control fijó `loan = 0` en la copia de compilación de `Model::rebalance_kv` y mantuvo las demás optimizaciones. También eliminó las repeticiones, pero necesita reservar aparte los 36,6 MiB reutilizados para las consultas de 66 560 filas. No se deduce ese ahorro restando mínimos globales de VRAM. Con el ajuste, la caché de texto recuperó 44 288 tokens y la de imágenes reutilizó 0, 2 y 3 elementos.

## Reproducción

1. Partir de los archivos y dependencias de Muse de [Compilar-Muse.ps1](../scripts/Compilar-Muse.ps1). Para el control ejecutar [preparar_muse_base.py](../scripts/preparar_muse_base.py) en un destino nuevo. Extrae la revisión original 9be3a836. Mantiene el motor original, la visión CPU y la caché original. Se adapta la E/S de Windows, el servidor local autenticado y la recepción de adjuntos, con límite de 1536 celdas por imagen. El servidor original por sí solo no ofrece el mismo flujo de imágenes del chat.
2. Configurar CMake con Ninja en Release para CUDA 120a sobre `artifacts/muse-base-src`, sin la inclusión de optimizaciones. Apuntar `BASALT_SOURCE_DIR`, `GLAZE_SOURCE_DIR` y `ASIO_SOURCE_DIR` a las dependencias locales de Muse en `third_party`. Compilar el objetivo `muse`. Comparar con el ejecutable del ZIP de 0.5.39-dev, el parche corregido y el control descrito arriba.
3. Usar una copia de pruebas de Forja 0.5.39-dev. En cada ejecución colocar el ejecutable correspondiente en el directorio de ensayo `artifacts/muse-release` para seleccionar el lote público de [Verificar-LecturaChat.ps1](../scripts/Verificar-LecturaChat.ps1). Seguir los parámetros del [ensayo público](GLIMMER-PUBLICO.md) con historial real en ambos contextos. Incluir historial mixto para el corregido. Con visión CPU prever 15 minutos para los tres chats. Se excluyeron dos arranques iniciales que buscaron otro lote y terminaron antes de enviar imágenes.
4. Ejecutar [comparar_glimmer_base.py](../scripts/comparar_glimmer_base.py) con Python 3.11 o posterior, una salida CSV nueva, las diez carpetas de sesiones completas y cuatro argumentos `--motor nombre=ruta` con los nombres `base`, `publico`, `corregido` y `sin_prestamo`. Comprueba huellas de motores, código y lotes, informes, herramientas, valores exactos en la base del chat y uso de memoria temporal. Las [pruebas sin pesos](../tests/test_glimmer_base.py) verifican los criterios de regresión.
