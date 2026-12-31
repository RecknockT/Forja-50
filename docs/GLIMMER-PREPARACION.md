# Glimmer en alto · Preparación del primer lote de imágenes

31 de diciembre de 2026 · Windows · RTX 5080 de 16 GB · 32 GB RAM · [Mapa](MAP.md) · [Mediciones](glimmer-preparacion-5080.csv)

## Cambios

El [lector nativo](../build/muse-vision-ordered.patch) ordena las lecturas de los 659 tensores visuales por posición en disco. Cada tensor conserva su destino y sus validaciones. Se mantienen los pesos originales. El [servidor](../build/muse-prepare.patch) acepta un POST autenticado a `/vision/prepare` y prepara el codificador en segundo plano. El primer envío con imágenes recoge el resultado o usa la carga habitual si falla. La reserva de trabajo para codificar en GPU sigue bajo demanda.

El [chat](../src/MiIALocal.Desktop/Workspace/Chat.js) avisa al aceptar la primera imagen del lote sin enviar su contenido. El [supervisor](../src/MiIALocal.Core/RuntimeSupervisor.cs) comprueba el proceso, el modelo activo y al menos 4096 MiB de RAM física disponible. Envía una sola solicitud por proceso en condiciones normales. Si se quita la imagen, el codificador ya preparado puede conservar unos 1659 MiB de RAM fijada hasta cerrar el motor. El chat de texto sin adjuntos no dispara la preparación. La ayuda para conservar prefijos de identificadores solo se agrega a mensajes con imágenes de Glimmer.

## Resultados

Se midieron 14 sesiones independientes, cada una con lectura previa, tres capturas de interfaz y tres nuevas de código junto con el historial. Las seis imágenes se repiten entre sesiones. Las operaciones de lectura previa variaron entre una y dos. El CSV conserva su huella. Las sesiones con dos segundos de pausa entre adjuntar y enviar tuvieron una operación previa cada una. En ellas los tiempos desde el envío excluyen la pausa.

| Con pausa | Preparación tras enviar (ms) | Espera del codificador (ms) | Respuesta desde envío (s) | Campos de ambos lotes |
|---|---:|---:|---:|---:|
| Control 96K | 797,7 | Carga normal | 7,37 | 24/25 |
| Anticipada 96K | 375,1 | 0,0 | 5,32 | 25/25 |
| Anticipada y transcripción 96K | 381,0 | 0,0 | 3,88 | 25/25 |
| Control 128K | 791,4 | Carga normal | 5,31 | 25/25 |
| Anticipada 128K | 375,0 | 0,0 | 5,51 | 24/25 |
| Anticipada y transcripción 128K | 383,1 | 0,0 | 4,88 | 25/25 |

La preparación se redujo entre 52 y 53 % cuando hubo tiempo de anticiparla. La generación varió incluso con el mismo resultado. En envío inmediato, la versión final de laboratorio tardó 3,90 y 4,26 s desde que se empezó a adjuntar, con 404 y 222 ms de espera del codificador. El control con caché caliente tardó 6,16 y 4,31 s. La mejora en tiempo total es incierta, especialmente donde el historial difiere. El primer control de 96K tuvo una carga de 13,98 s y un arranque de 231,50 s mientras se compilaba. No se reprodujo el mismo estado de caché fría en el candidato ni se vació la caché del sistema.

Las cuatro sesiones finales de laboratorio con la ayuda de transcripción acertaron 100/100 campos. El selector de desarrollo normal en 128K agregó 25/25 con 4,27 s para el primer lote y 3,63 s para el segundo. La falta del prefijo RTX se observó en controles y en la variante sin ayuda. No se ha medido la generalización a otras capturas. Las cinco sesiones finales reutilizaron las tres imágenes previas. El RSS del motor llegó a 3404 MiB y el mínimo muestreado de VRAM libre fue 1031 MiB. El margen sobre 1 GiB es de solo 7 MiB.

## Reproducción

* El [script de compilación](../scripts/Compilar-Muse.ps1) usa la [receta optimizada](../build/muse-optimized.cmake). Se compiló localmente en `artifacts/muse-prepare` con ambas opciones de anillos y ejemplos directos activadas. El ejecutable probado se copió al destino de desarrollo `artifacts/muse-optimized/muse.exe` con SHA-256 `895c2a5aea1053df22addafa8a4be17fa87deb7efae06ab8e1bffd86e817c524`. La copia anterior queda en `artifacts/muse-prepare/control-bf38.bak`. El control de la tabla es `muse-direct-tools`, que ya usaba anillos y ejemplos directos.
* Usar [Verificar-LecturaChat](../scripts/Verificar-LecturaChat.ps1) con `-Motor glimmer -Alto -Imagenes -LecturaFija -CapturasCodigo -ContextoK 128` más los parámetros locales de datos y aplicación de desarrollo. Para comparar binarios agregar `-AnillosVision -EjemplosDirectos` y, para el candidato, `-PrepararVision`. Agregar `-PausaAdjunto` para la pausa de laboratorio de 2 s. Repetir con 96K. Las primeras nueve sesiones usaron la compilación aislada smoke-read-v7 sin la ayuda de transcripción. Las cuatro siguientes usaron smoke-read-v8 y la última usó el selector normal de desarrollo.
* [Resumen](../scripts/resumir_preparacion.py) con un CSV de salida nuevo y grupos de carpetas `--control`, `--preparar` y `--transcripcion`. Comprueba las respuestas almacenadas, el contexto y la preparación. El grupo de transcripción se indica por compilación. Para las primeras sesiones no se registró el instante del clic y los campos correspondientes quedan vacíos.
* Ejecutar `node --test tests/glimmer-attach.cjs` y la suite .NET del [mapa](MAP.md). Mantener el ensayo de frío y las capturas nuevas como pendientes. No se probaron otras placas.
