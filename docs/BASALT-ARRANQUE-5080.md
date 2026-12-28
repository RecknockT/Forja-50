# Forja 50 en la RTX 5080 · Arranque y lectura de historiales largos

Comparación del código de 0.5.21-dev con el perfil ajustado. Windows, RTX 5080 de escritorio con 16 GB y equipo con 32 GB de RAM. Se usó Qwen4-35B-A3B NVFP4 en Basalt 0.11.0 optimizado, DFlash 2 SPEC 8, KV int8, visión dinámica y presupuesto de razonamiento de 2.048 tokens. Se conservaron los límites de memoria y contexto.

## Decisión para la versión 0.5.21-dev

Se conserva el perfil publicado en la revisión `dd55c42`. Las tres modificaciones se probaron juntas. Ninguna de ellas se activa mediante esta documentación.

| Cambio evaluado | Ventaja posible | Costo y decisión |
|---|---|---|
| Iniciar el agente mientras carga el modelo | El tiempo adicional de herramientas cayó de unos 550 a 8 ms | Ambos procesos compiten por recursos durante la carga. Candidato a validar con el umbral de 20.480 MiB |
| Consultar la disponibilidad de Basalt cada 100 ms en vez de 300 ms | Detectar antes que el modelo está listo | Hasta tres veces más consultas locales durante el arranque. Candidato a validar |
| Fijar `prefill-cpu-share` en 0,15 | Aprovechar CPU disponible al leer el historial | Puede competir con otras aplicaciones. La lectura mejoró en 96K y bajó en 128K. Mantener el valor predeterminado |

El conjunto redujo la espera de arranque en 1,09 s a 96K y 1,27 s a 128K. El pedido breve tardó 0,22 y 0,09 s más, respectivamente. El largo terminó 0,44 y 0,67 s antes. Dos repeticiones por perfil y capacidad permiten describir estas sesiones, con evidencia insuficiente para asegurar que la mejora se mantenga.

## Arranque y respuesta

Medias de dos ejecuciones por perfil y contexto. Tiempos en segundos. El reloj empieza al lanzar Basalt, después de la verificación de archivos. La columna de herramientas indica el tiempo adicional hasta confirmar que el agente responde. El chat se habilita después de comprobar ambos procesos. Las dos últimas columnas miden desde el envío hasta que aparece el tiempo de respuesta en el chat. Excluyen el arranque.

| Contexto | Perfil | Motor | Herramientas | Ambos listos | Pedido breve | Pedido largo |
|---|---|---:|---:|---:|---:|---:|
| 96K | Antes | 18,922 | 0,562 | 19,484 | 2,531 | 7,066 |
| 96K | Después | 18,390 | 0,008 | 18,398 | 2,753 | 6,626 |
| 128K | Antes | 18,985 | 0,547 | 19,532 | 2,692 | 9,494 |
| 128K | Después | 18,250 | 0,008 | 18,258 | 2,785 | 8,825 |

## Velocidad del pedido largo y picos de memoria

La lectura y la generación son medias de las tasas que registró Basalt para el pedido largo. Los picos en MiB son los máximos de ambas rondas. El total de Forja incluye el árbol de procesos y puede contar páginas compartidas más de una vez. Los máximos se muestrearon aproximadamente cada 0,16 s y pueden darse en momentos distintos.

| Contexto | Perfil | Lectura (tokens/s) | Generación (tokens/s) | RAM motor | VRAM motor | RAM Forja | VRAM Forja |
|---|---|---:|---:|---:|---:|---:|---:|
| 96K | Antes | 14.966,0 | 293,0 | 16.271 | 13.387 | 17.541 | 13.445 |
| 96K | Después | 15.267,0 | 314,4 | 16.305 | 13.365 | 17.575 | 13.423 |
| 128K | Antes | 15.219,0 | 277,0 | 17.034 | 13.363 | 18.232 | 13.403 |
| 128K | Después | 15.076,5 | 288,9 | 17.049 | 13.365 | 18.258 | 13.405 |

## Método y límites

- Ocho sesiones con datos aislados, proyecto vacío y permisos de lectura. Se alternó el orden de los contextos. El chat recibió un pedido breve y después un registro sintético de 6.700 o 9.100 líneas, unos 89.000 y 120.000 tokens de entrada. Las ventanas no se llenaron por completo. Se comprobó la recuperación de la clave BRUMA472 y la suma 201.
- El perfil nuevo prepara el agente en paralelo con Basalt si hay al menos 20.480 MiB de RAM libre. Entre 19.456 y 20.479 MiB se conserva el inicio secuencial. Se redujo de 300 a 100 ms el intervalo de consulta de disponibilidad de Basalt. La lectura usa un reparto de 0,15 para los expertos que admite la CPU y un límite automático de 16.384 tokens por bloque.
- Las pruebas exploratorias de precarga del archivo, bloques fijos de 20.480 y topes de 12.288, 24.576 y 32.768 quedan fuera de estas medias. No mostraron una ventaja consistente en velocidad y memoria. El primer prototipo de lectura anticipada apuntaba al índice del archivo. Se corrigió y se descartó también la variante que leía los pesos.
- Las respuestas difieren en longitud. La caché de archivos de Windows se mantuvo activa. El ajuste de CPU, el inicio paralelo y la frecuencia de consulta se probaron juntos. Las variaciones del tiempo del motor no se pueden atribuir en su totalidad al cambio. La comprobación de una clave y una suma no evalúa todo el razonamiento de Qwen4.

[Mediciones individuales](BASALT-ARRANQUE-5080.csv)

## Cómo retomar las pruebas

En el CSV, los casos que comienzan con memAnt corresponden al control y los que comienzan con memPost al conjunto ajustado. Agrupar por prefijo y K. Promediar tiempos en ms y tasas en tokens/s. Tomar máximos de RAM y VRAM en MiB. Las columnas ram y vram miden el motor y las terminadas en procesos abarcan todo el árbol. La columna saludo_ms corresponde al pedido breve y respuesta_ms al largo.

Para decidir sobre el arranque, comparar el perfil publicado con el inicio paralelo y la consulta de 100 ms juntos, dejando el reparto de CPU predeterminado. Alternar el orden, separar arranques en frío y en caliente, y verificar cancelación, recuperación y arranque secuencial con menos de 20.480 MiB libres. Registrar la longitud de las respuestas. Esa combinación de dos ajustes sigue pendiente.

## Otros ensayos de la RTX 5080

- [Comparación entre 0.10.0 y 0.11.0 r1](BASALT-BASE-5080.md). El perfil r1 del ensayo incluye ajustes locales. Los resultados de esa tanda no aíslan el efecto de la versión.
- [Aceptación de borradores de DFlash 2](DFLASH-5080.md).
- [Ancho de las ventanas de verificación](DFLASH-VENTANAS-5080.md).
- [Transferencias, sincronización y verificación CUDA](BASALT-CICLO-5080.md).
- [Pruebas de MTP frente a DFlash 2](BASALT-MTP-5080.md).

Los parches y programas de laboratorio citados en los informes experimentales se conservaron por separado. Los CSV permiten revisar mediciones sin instalar el motor. Algunas tablas reutilizan sesiones de referencia. Para combinar resultados, identificar cada corrida por su nombre antes de contarla.
