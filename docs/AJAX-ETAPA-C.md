# Ajax · Continuidad del chat y costo del historial

Trabajo local posterior a 0.5.53-dev. El contexto temporal pertenece a la ventana de chat y sobrevive a una recarga del motor. Un chat nuevo recibe su propia caché de fuentes y sus propias mediciones. Desactivar la web descarta sus fuentes. La vigencia sigue siendo de dos minutos y termina al cambiar el día. El historial visible continúa en memoria hasta limpiar o cerrar el chat.

Las repreguntas breves consecutivas pueden usar las referencias de la pregunta original. El cambio de tema corta la cadena. No se reenvía el historial al buscador. Las consultas de red o discos ya no sustituyen la muestra previa de RAM. Consultar solo la VRAM total tampoco necesita enumerar los procesos.

## Prueba aislada

Comparación entre el árbol de 9900c5b y ese mismo árbol con los cambios locales de Ajax. En ambos casos se usó el núcleo de Forja en Release con un controlador HTTP simulado que devuelve una respuesta fija. Para medir la preparación se generaron pares con preguntas numeradas y respuestas de 160 caracteres. Tras 12 llamadas de calentamiento se tomó la mediana de nueve lotes de cien llamadas. Se incluyó la serialización y el controlador de prueba. La huella de los mensajes enviados, excluido el mensaje de sistema con reloj, coincidió en las tres longitudes.

| Turnos | Antes | Después | Bytes asignados por consulta antes | Después |
|---|---:|---:|---:|---:|
| 10 | 35,3 µs | 35,5 µs | 34.976 | 30.816 |
| 1.000 | 50,2 µs | 49,7 µs | 77.528 | 53.216 |
| 10.000 | 63,5 µs | 49,8 µs | 221.941 | 53.488 |

Las asignaciones corresponden al hilo de prueba. No representan la RAM residente del modelo. Se evita copiar el historial entero en orden inverso y concatenar cada pareja para contar bytes. El límite de contexto y los parámetros de generación se mantienen.

## Lecturas locales

Medianas de siete consultas después de una de calentamiento, primero la referencia y luego la etapa C. La consulta de RAM pasó de 1,74 a 1,48 ms, la de VRAM de 61,40 a 57,72 ms y la de red de 501,44 a 515,33 ms. Las diferencias son pequeñas y pueden variar con la carga del equipo.

La compilación de escritorio terminó sin errores ni advertencias y pasaron 176 pruebas. Se comprobaron el aislamiento de contexto, la eliminación de fuentes, las repreguntas y los cambios de tema. Queda pendiente una transición real de perfil con el juego abierto. Estas mediciones no evalúan la generación del modelo, los FPS ni el pico de VRAM.
