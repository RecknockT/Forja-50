# Glimmer y Qwen4 al transcribir identificadores

RTX 5080, 31 de diciembre de 2026 · [Mapa](MAP.md) · [Mediciones](vision-lectura.csv) · [Caso original](SSD-5080.md)

## Por qué se perdió RTX

La explicación mejor respaldada es la interpretación de «placa sin marca». Glimmer recuperó el prefijo al pedir el identificador completo sin volver a codificar la imagen. Qwen4 también omitió RTX al recibir la consigna ambigua con la ayuda de transcripción. Lo hizo incluso al recibir la línea como texto sin imágenes. Esto reproduce el síntoma en condiciones controladas. No permite conocer el razonamiento interno de la sesión original.

Resultados del identificador en la API directa con los perfiles normales. Se mantuvieron las tres capturas y se cambió únicamente el campo pedido o la presencia de la ayuda. Las filas de imagen aislada y texto usan una consigna corta sin ayuda.

| Pedido | Glimmer 96K y 128K | Qwen4 96K y 128K |
|---|---|---|
| Tres capturas, «placa sin marca», con ayuda | 5080 | 5080 |
| Tres capturas, «placa sin marca», sin ayuda | RTX 5080 | RTX 5080 |
| Tres capturas, literal, con o sin ayuda | RTX 5080 | RTX 5080 |
| Solo la captura de carga, ambiguo | 5080 | 5080 |
| Solo la captura de carga, literal | RTX 5080 | RTX 5080 |
| Solo texto, ambiguo | placa sin marca | 5080 |
| Solo texto, literal | RTX 5080 | RTX 5080 |

La frase literal fue «identificador completo de la placa tal como se ve antes del punto medio, incluidas las letras y espacios». La ayuda pide conservar prefijos salvo que se solicite omitirlos. El resultado depende de cómo se expresa la tarea. La ayuda por sí sola no garantiza exactitud. En el flujo de chat habitual esta ayuda se aplica a Glimmer. Aquí se envió a ambos para controlar esa variable.

En los pedidos de tres capturas se puntúa por separado el campo de placa. La columna de respuesta completa también exige los tipos JSON correctos. Qwen4 devolvió números como cadenas en algunas respuestas. No se penaliza eso como fallo de lectura del identificador.

## Texto pequeño

Tres pantallas sintéticas de 1920 × 1080 con Consolas y los mismos valores y posiciones en dos tamaños de fuente. Se puntuaron tres cadenas exactas por pantalla. Los valores de terminal y código incluyen signos y combinaciones alfanuméricas. Las nueve constantes de las tres capturas de código anteriores se evaluaron aparte.

| Perfil | Tabla 14 px | Terminal 14 px | Código 14 px | Conjunto 14 px | Conjunto 32 px | Constantes anteriores |
|---|---:|---:|---:|---:|---:|---:|
| Glimmer 96K y 128K, con y sin preparación | 3/3 | 0/3 | 1/3 | 4/9 | 9/9 | 9/9 |
| Glimmer 128K, detalle | 3/3 | 3/3 | 2/3 | 8/9 | 9/9 | 9/9 |
| Qwen4 96K y 128K | 3/3 | 3/3 | 3/3 | 9/9 | 9/9 | 9/9 |

Se comprobaron los mismos bytes PNG en las siete sesiones. En Glimmer, el algoritmo de ajuste a la proporción original y los recuentos del registro indican 26 × 14 celdas de 28 px (728 × 392) con límite 384 y 48 × 27 (1344 × 756) con límite 1344. La mediana de procesamiento visual de estas seis pantallas en 128K pasó de 116,7 a 313,4 ms. El error restante fue transcribir AX-509B como AX-5098. Qwen4 registró 2040 tokens por pantalla (compatible con 1920 × 1088 a 32 px por token, dimensiones internas estimadas). Los tokens de arquitecturas distintas no son directamente comparables.

La captura de carga de 1900 × 144 usa 335 celdas (1876 × 140) en ambos modos de Glimmer. Qwen4 registró 236 tokens. Con más detalle en Glimmer cambió la tercera captura del lote, de 360 a 868 celdas. El lote ambiguo con ayuda pasó a incluir RTX, mientras que la imagen aislada con la misma consigna corta ambigua siguió produciendo 5080. El contexto del pedido también influye.

## Preparación al adjuntar

Las 15 respuestas de Glimmer coincidieron carácter por carácter al activar o desactivar la carga anticipada en cada contexto. El primer procesamiento visual observado tras enviar pasó de 713 a 350 ms en 96K y de 744 a 386 ms en 128K. La pausa previa de dos segundos está fuera de esos tiempos. El registro muestra reutilización de las tres imágenes en los cambios de consigna. No se detectó pérdida por anticipar la carga en estos casos.

En total se hicieron 105 solicitudes, con imágenes y preguntas repetidas. Recomiendo pedir transcripción literal y evaluar detalle selectivo para capturas densas. Antes de cambiar el valor por defecto conviene ampliar la muestra y medir el pico de VRAM durante la codificación. El registro de detalle mostró 1032 MiB libres al finalizar varias codificaciones, sin garantizar ese margen durante toda la operación.

## Reproducción y límites

Se usaron los paquetes locales verificados en el mismo SSD, Glimmer optimizado y Qwen4 con Basalt 0.10, alto, temperatura cero y límite de 6144 tokens. Una sesión nueva por perfil con calentamiento de texto. Cada solicitud contiene un único mensaje de usuario sin historial ni herramientas. Se mantuvo el orden de los casos y se permitió reutilizar caché. Los límites de 96K y 128K son capacidades configuradas. La prueba no llena la ventana ni reproduce toda la conversación de la interfaz.

Usar el Python de Basalt con Pillow, Consolas de Windows y las seis capturas locales de la [comparación en alto](ALTO-5080.md). Ejecutar [diagnóstico](../scripts/diagnostico_vision.py) con una raíz de salida nueva y una carpeta que contenga la copia local verificada de Glimmer. El modo normal omite la llamada anticipada. El preparado solicita `/vision/prepare` y espera dos segundos antes del primer envío. Las solicitudes siguientes reutilizan el motor. El modo detalle aumenta únicamente el límite visual de Glimmer a 1344 celdas. El [resumen](../scripts/resumir_diagnostico_vision.py) comprueba los casos y cruza las respuestas con los registros del motor.

```powershell
foreach ($perfil in 'glimmer-128-preparado','glimmer-128-normal','qwen-128-normal','qwen-96-normal','glimmer-96-normal','glimmer-96-preparado','glimmer-128-detalle') {
    $modelo,$k,$modo = $perfil.Split('-')
    & $python -B scripts/diagnostico_vision.py $salida $modelo $k $modo --data $datos --pack $carpeta
    if ($LASTEXITCODE) { throw $perfil }
    Start-Sleep -Seconds 2
}
& $python -B scripts/resumir_diagnostico_vision.py $salida $csvNuevo
```
