# Basalt 0.10.0 base frente a 0.11.0 optimizada en Forja

RTX 5080 de 16 GB, 32 GB de RAM, Windows. Prueba local de desarrollo desde el chat de escritorio.

**Recomendación.** Conservar la 0.11.0 r1 como motor principal y la 0.10.0 como recuperación. En estas cuatro sesiones, la ventaja más clara de r1 fue el margen de memoria comprometida. La 0.10.0 quedó cerca de agotar las reservas posibles del sistema. Los cambios experimentales de carga siguen aislados.

- **96K.** La 0.10.0 generó más rápido en los tres ejercicios. Alcanzó 401,4 tokens/s en ventas y 395,2 en conjunto. La 0.11.0 perdió un 9,8 % en velocidad y terminó un 25,7 % antes en promedio. Produjo 4.575 tokens frente a 6.891. La 0.10.0 llegó dos veces al presupuesto de razonamiento. La aceptación de borradores cayó nueve puntos en r1. El contenido distinto de cada respuesta también influye en esa tasa.
- **128K.** La 0.11.0 dejó el agente listo 1,97 s antes, usó 2.134 MiB menos de RAM en el pico y ganó un 1,7 % en generación conjunta. La 0.10.0 fue más rápida generando ventas e intervalos. En ventas también terminó antes en el chat, con 1,70 s frente a 2,59 s.
- **Memoria.** La 0.11.0 gastó 15 y 97 MiB más de VRAM respectivamente. La diferencia de unos 6.000 MiB en el margen de compromiso corresponde a todo Windows. No equivale al ahorro de RAM física del motor. Con los datos disponibles no se justifica bajar los mínimos de inicio.
- **Calidad y alcance.** Ninguna de las dos sostuvo 400 tokens/s en el conjunto. Una sola sesión completa por versión y contexto con memoria inicial comparable permite describir lo observado. No determina una ventaja estable para otros proyectos, edición con herramientas, imágenes o conversaciones que llenen el contexto.

## Resultados desde el chat

La diferencia se calcula como la actual menos la base antes de redondear. Las tasas porcentuales se comparan en puntos porcentuales. El tiempo hasta el primer token incluye tokens de razonamiento y procede del motor. Los tiempos del saludo y de los ejercicios proceden de la interfaz.

### 96K

| Medida | Base 0.10.0 | Actual 0.11.0 r1 | Diferencia de la actual |
|---|---:|---:|---:|
| Motor listo (s) | 19,95 | 19,81 | -0,14 |
| Agente listo (s) | 20,50 | 19,81 | -0,69 |
| Calentamiento (s) | 3,20 | 2,70 | -0,50 |
| Saludo (s) | 2,68 | 2,73 | 0,06 |
| Arranque + saludo (s) | 23,18 | 22,55 | -0,63 |
| Respuesta por ejercicio (s) | 6,44 | 4,78 | -1,65 |
| Generación conjunta (tokens/s) | 395,2 | 356,4 | -38,8 |
| Fusión (tokens/s) | 390,4 | 316,7 | -73,7 |
| Ventas (tokens/s) | 401,4 | 373,6 | -27,8 |
| Intervalos (tokens/s) | 394,9 | 373,8 | -21,1 |
| Tokens por ejercicio | 2297,0 | 1525,0 | -772,0 |
| Primer token del motor (s) | 0,23 | 0,17 | -0,07 |
| Aceptación DFlash (%) | 79,0 | 70,0 | -9,0 |
| Aciertos de expertos (%) | 94,0 | 93,7 | -0,4 |
| Pico RAM (MiB) | 15166 | 14416 | -750 |
| Pico VRAM (MiB) | 13404 | 13419 | 15 |
| Mínimo libre RAM del equipo (MiB) | 6182 | 6949 | 767 |
| Mínimo libre VRAM del equipo (MiB) | 1109 | 1063 | -46 |
| Margen mínimo de compromiso (MiB) | 264 | 6268 | 6004 |
| Pico de memoria privada (MiB) | 18457 | 18004 | -453 |

### 128K

| Medida | Base 0.10.0 | Actual 0.11.0 r1 | Diferencia de la actual |
|---|---:|---:|---:|
| Motor listo (s) | 19,56 | 18,14 | -1,42 |
| Agente listo (s) | 20,11 | 18,14 | -1,97 |
| Calentamiento (s) | 3,30 | 2,80 | -0,50 |
| Saludo (s) | 2,76 | 2,74 | -0,02 |
| Arranque + saludo (s) | 22,87 | 20,88 | -1,99 |
| Respuesta por ejercicio (s) | 1,97 | 1,80 | -0,17 |
| Generación conjunta (tokens/s) | 363,3 | 369,6 | 6,3 |
| Fusión (tokens/s) | 332,5 | 373,1 | 40,6 |
| Ventas (tokens/s) | 390,8 | 372,3 | -18,5 |
| Intervalos (tokens/s) | 378,4 | 362,6 | -15,8 |
| Tokens por ejercicio | 567,3 | 516,3 | -51,0 |
| Primer token del motor (s) | 0,23 | 0,17 | -0,07 |
| Aceptación DFlash (%) | 68,0 | 71,3 | 3,3 |
| Aciertos de expertos (%) | 94,6 | 90,3 | -4,3 |
| Pico RAM (MiB) | 15311 | 13177 | -2134 |
| Pico VRAM (MiB) | 13312 | 13409 | 97 |
| Mínimo libre RAM del equipo (MiB) | 5922 | 8230 | 2308 |
| Mínimo libre VRAM del equipo (MiB) | 1066 | 1073 | 7 |
| Margen mínimo de compromiso (MiB) | 265 | 6198 | 5933 |
| Pico de memoria privada (MiB) | 18506 | 18147 | -359 |

### Desglose de ejercicios

Los valores de cada celda siguen el orden de fusión de listas, ventas e intervalos. El razonamiento es el tiempo aproximado informado por el chat.

| Versión y contexto | Tiempo total por ejercicio (ms) | Razonamiento (s) | Tokens generados |
|---|---|---|---|
| 0.10.0 96K | 6530 / 5788 / 6990 | 6,1 / 5,0 / 6,2 | 2411 / 2026 / 2454 |
| 0.11.0 96K | 4354 / 4766 / 5229 | 3,9 / 4,2 / 4,7 | 1237 / 1558 / 1780 |
| 0.10.0 128K | 2089 / 1703 / 2108 | 1,9 / 1,2 / 1,5 | 625 / 486 / 591 |
| 0.11.0 128K | 1168 / 2594 / 1633 | 0,9 / 2,0 / 1,2 | 358 / 739 / 452 |

Las 12 funciones pasaron 100 casos adicionales cada una. Se verificaron listas con negativos, duplicados y entradas vacías, ventas con importes negativos y empates, e intervalos solapados, anidados y contiguos. También se comprobó la conservación de la entrada de ventas e intervalos. Se probó cada función extraída del mensaje. En la fusión de 128K de r1 hubo títulos de pruebas intercalados en la respuesta de texto. No se calificó ese formato como código ejecutable.

## Qué se comparó

Se conservó el mismo chat de Forja con una carpeta de datos nueva por arranque, la misma GPU de escritorio y el mismo modelo. La comparación mide la combinación de motor y configuración que usaría Forja. No permite atribuir toda diferencia únicamente a la versión de Basalt.

| Componente | 0.10.0 base | 0.11.0 optimizada actual |
|---|---|---|
| Origen | [Basalt oficial](https://github.com/jesdga95/basalt/releases/tag/v0.10.0), opción de recuperación de Forja | [Compilación r1 de Forja](https://github.com/RecknockT/Forja-50/releases/tag/basalt-forja-0.11.0-r1), con los ajustes de la rama local |
| Expertos fuera de la GPU | Presupuesto histórico de 8 GiB en memoria residente fijada | Archivos mapeados, precarga y memoria recuperable por Windows |
| Selección de expertos | Política del motor oficial | Perfil de frecuencia de Forja, un intercambio adaptativo y decaimiento 0,97 |
| Lectura del prompt | Ajuste interno de 0.10.0 | Automática hasta 16.384 tokens por bloque, fracción CPU de 0,15 |
| Caché de conversación | Comportamiento del motor | Bloqueo de páginas desactivado |
| Arranque del agente | Después del motor | En paralelo si hay al menos 20.480 MiB de RAM disponible |
| Ajustes comunes | Qwen4-35B-A3B NVFP4, DFlash 2 SPEC 8, KV int8 | Idénticos |
| Contexto y razonamiento | 98.304 o 131.072 tokens, visión dinámica, presupuesto de 2.048 tokens de razonamiento | Idénticos |

El archivo oficial 0.10.0 se cotejó con el SHA-256 del manifiesto de Forja. Tanto el ejecutable como el servidor Python utilizados coincidieron con el contenido del archivo en ambos contextos. La configuración base conserva los 8 GiB explícitos de la integración histórica. Al omitir ese parámetro el motor puede reservar más memoria para préstamos durante la lectura. Esta situación se distingue de los valores de fábrica sin integración.

| Archivo | SHA-256 |
|---|---|
| Paquete oficial 0.10.0 | `4b73a23ae413702caa71bf60c27fcbc089a5cdb1756b135b4dc9d1ab848a19b6` |
| Motor 0.10.0 | `b3b6e948514c869d5a371e83a6c89db24ffaf726bd81bbb004ce72ee990db614` |
| Servidor 0.10.0 | `6a48765995d4981dc4f93833e14eea5a5e77b0a87332db8a31209417fd786786` |
| Motor 0.11.0 r1 | `38a4e9335b587b06b37d7fc97603667bfbc8ee491ef5d17b4b3a5a472c058ce4` |

## Método

- Chat de escritorio con WebView2, historial nuevo, títulos automáticos y herramientas disponibles. Qwen4-35B-A3B NVFP4, KV int8, DFlash 2, reserva de 1.050 MiB y presupuesto de razonamiento de 2.048 tokens. Se habilitaron 96K y 128K sin llenar el historial.
- Tras pedir que conteste únicamente LISTO, se enviaron tres tareas en el mismo chat. Se pidió fusionar listas ordenadas en Python sin usar sorted, agrupar ventas y desempatar por cliente en JavaScript y unir intervalos sin mutar la entrada en Python. Cada tarea pedía cuatro pruebas y solo código.
- La carga empieza al lanzar el motor desde Forja y termina cuando el agente está disponible. El calentamiento forma parte de la carga. La respuesta es el tiempo medio por ejercicio desde el envío en el chat. La velocidad se calcula dividiendo los tokens generados, incluido el razonamiento, por la suma de los tiempos de generación del motor. Se excluyen el saludo y el título de esa tasa.
- RAM y VRAM son picos observados del motor en MiB. Se muestrearon el conjunto de trabajo y la memoria dedicada por proceso aproximadamente cada 160 ms. Los picos pueden ocurrir en momentos diferentes. No representan requisitos mínimos.
- Las respuestas varían de longitud. El presupuesto se mantuvo fijo y las pruebas funcionales cubren los ejercicios seleccionados. No demuestran equivalencia general de razonamiento.


### Reproducción y datos

El [CSV por sesión](BASALT-BASE-5080.csv) incluye las 16 corridas completas. Para la comparación principal se toman únicamente memBase10G128, memActual96, memActual128 y memBase10I96, en ese orden. Se iniciaron con 22.278 a 22.312 MiB de RAM física disponible, 14.433 a 14.536 MiB de VRAM y 25.506 a 25.609 MiB de margen de compromiso. Windows administró su propia caché. Los intentos previos pudieron calentarla.

1. Usar el mismo perfil de Forja en modo de solo lectura, sin instrucciones personalizadas, con el contexto fijado. Abrir una instancia aislada por prueba. La instrumentación registra el lanzamiento del motor, su disponibilidad y la del agente con el reloj monotónico. El campo proceso_s del CSV empieza al abrir la aplicación y sirve para detectar demoras previas a la aparición del motor.
2. Enviar el saludo y los tres textos exactos indicados abajo. Detectar el indicador de tiempo en WebView2 cada 75 ms y esperar 1,4 s entre respuestas. Las pausas quedan fuera de los tiempos publicados. Arranque + saludo se obtiene sumando ambas mediciones.
3. Leer los tres finales de generación del registro del servidor. Para cada ejercicio dividir los tokens por los tokens/s. Dividir la suma de tokens por la suma de esas duraciones. Promediar sin ponderar la aceptación, los aciertos de caché y el tiempo al primer token. La media de respuesta usa los tres intervalos de la interfaz.
4. Registrar los picos del motor por PID y el margen del equipo. La memoria privada se obtiene del contador de bytes privados. El margen es el límite de compromiso de Windows menos la memoria comprometida. Se registran también las reservas del sistema y de otros procesos en esta última métrica.

- Respondé únicamente LISTO.
- Escribí una función en Python que fusione dos listas ordenadas de enteros sin usar sorted. Agregá cuatro pruebas con assert. Devolvé solo código.
- Implementá en JavaScript una función agruparVentas(ventas) que reciba objetos {cliente, importe}, sume por cliente sin mutar la entrada y devuelva un array de objetos {cliente, total} por total descendente y cliente ascendente en empate. Incluí cuatro pruebas con console.assert. Solo código.
- Implementá en Python una función unir_intervalos(intervalos) que acepte pares de enteros desordenados y devuelva tuplas ordenadas, fusionando los solapamientos y los que comparten un extremo. Sin mutar la entrada. Incluí cuatro pruebas con assert. Solo código.

### Incidencias de carga

El monitor del laboratorio detuvo cuatro intentos adicionales de la 0.10.0 en 96K por margen de compromiso bajo. Los registros A y C se detuvieron a 600 y 698 MiB con un umbral inicial de 700 MiB. El registro E se detuvo a 377 MiB con el umbral histórico de 384. Para distinguir caídas breves se probó el corte a tres muestras consecutivas por debajo de 384 MiB o una por debajo de 256 MiB. G se interrumpió a 253 MiB. G128 e I96 finalizaron bajo este último control. Estas protecciones eran del laboratorio y no se incorporaron en la aplicación. Los cortes no indican fallos internos del motor. No se probó quitar el límite de 8 GiB tras observar lo ajustado del margen.

### Ensayos anteriores a la liberación de memoria

En el CSV, memRefA y memRefB son repeticiones de r1. En 96K el agente quedó listo en 35,64 y 19,36 s. En la primera sesión el proceso se detectó a los 21,33 s desde la apertura. En 128K las mismas cargas duraron 19,44 y 23,77 s. No se usaron estas corridas para estimar la diferencia frente a 0.10.0.

Los registros memMotor5S8 corresponden al parche con SPEC 8, dos corridas por contexto. El tiempo medio hasta el agente fue 17,41 s en 96K y 18,61 s en 128K. La velocidad conjunta fue 319,3 y 340,6 tokens/s frente a 336,0 y 308,7 de las repeticiones de r1. En 128K, pese a generar más rápido, la respuesta media subió de 5,02 a 6,13 s. Las salidas fueron más largas.

Con el mismo parche, memMotor5S16 alcanzó 318,2 y 308,3 tokens/s. memMotor5Mixto obtuvo 301,7 y 334,4 tokens/s. Fueron sesiones individuales. En la mixta de 96K el motor omitió parte del calentamiento y el saludo tardó 3,62 s. Ninguna variante experimental muestra una mejora consistente en ambas capacidades.

### Parche experimental

El parche de carga de laboratorio (`basalt-0.11.0-5080.patch`) se aplica al código fuente de la variante híbrida r1. Reduce los dos bloques iniciales de calentamiento a un máximo de 3.073 y 513 tokens para DFlash con expertos mapeados y una sola GPU. Ordena las lecturas iniciales por capa y experto manteniendo el destino de cada peso. Se conserva la verificación de la primera posición. La variante mixta usa además un perfil de frecuencia de expertos obtenido en otra conversación con cinco ejercicios de Python, JavaScript y C#. El perfil experimental se generó localmente.
