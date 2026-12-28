# Gromi con Call of Duty en primer plano

Ryzen 7 9700X, RTX 5080 de 16 GB y 32 GB de RAM. Se ejecutó el motor de Forja en una carpeta aislada. Un cliente local compilado con el proveedor de Gromi usó el canal real de Forja. No se automatizó la interfaz de Gromi ni se enviaron mensajes a terceros. El juego conservó sus ajustes, prioridad y afinidad.

## Cómo se adapta

En este equipo, el servidor de Qwen3 1,7B usa un hilo de CPU con prioridad inferior a la normal y afinidad por el procesador lógico 14. Durante el juego la IA se ejecuta en CPU. PresentMon mide los cuadros presentados, sin capturar entradas. La cuota se aplica al servidor por medio de un objeto de trabajo de Windows.

La referencia se calcula en reposo en intervalos de aproximadamente 750 ms, omitiendo los dos primeros después de responder. Se congela durante cada respuesta. El perfil gradual empieza con el 2,1 % de CPU total una vez calibrado. Baja tras dos muestras con pérdida superior al 2 % o inmediatamente al perder el 5 %. Sube 0,45 puntos después de cuatro muestras con al menos el 99 % de la referencia. Límites de 1,35 % y 3,5 %. Si el juego pierde el foco o faltan datos vuelve al 1,8 %. La referencia en reposo ya incluye la carga del monitor. El controlador no puede distinguir una escena más exigente del trabajo extra del chat.

## Medición

Se alternaron controles de 9 s con la IA apagada, 9 s en reposo y 10 s de generación a partir de 1,5 s después del pedido de un relato de 300 palabras sobre una victoria accidental. Ese pedido mantiene ocupado al servidor. El límite de 256 tokens puede truncarlo. Se midieron por separado un mensaje de ánimo de menos de 15 palabras y una prueba de recuerdo, humor y consejos. Los tiempos de chat miden la entrega completa. La tasa de generación proviene del registro del servidor para el relato entero.

La [tabla por intervalo](GROMI-ADAPTATIVO.csv) usa la cadena de presentación principal y comprueba el foco aproximadamente cada 250 ms. Se excluyen intervalos con pérdida de foco o final anticipado de la solicitud. Se agrupan los tiempos entre presentaciones y se divide 1.000 por su media para calcular FPS. El 1 % bajo usa la media del 1 % de tiempos más altos. Los porcentajes comparan estados de la misma serie. La escena varía. GPU en ms corresponde al trabajo de la placa por cuadro del juego. La memoria residente y privada del motor se superponen.

## Resultados

| Serie | FPS apagado | Reposo | Respondiendo | Cambio al responder | 1 % bajo apagado → activo | Tokens/s del relato | Mensaje breve |
|---|---:|---:|---:|---:|---:|---:|---:|
| v1 inicial | 129,24 | 128,50 | 122,37 | −5,32 % | 81,98 → 73,97 | 4,73–7,69 | 2,26 s |
| v2 arranque rápido | 122,10 | 120,60 | 115,82 | −5,14 % | 77,03 → 73,02 | 7,63–8,04 | 1,78 s |
| v3 gradual | 127,10 | 126,31 | 120,85 | −4,92 % | 81,59 → 80,59 | 5,22–5,28 | Falló las tres veces |
| v4 gradual con instrucciones corregidas | 123,13 | 119,94 | 128,19 | +4,11 % | 84,24 → 85,25 | 10,95 | 1,54 y 2,32 s |

Las tres primeras series incluyen tres rondas y cuatro controles cada una. El tiempo breve de v1 y v2 es la mediana. La última serie confirma una ronda entre dos controles con el mismo regulador de v3 y otro texto de instrucciones. La segunda consulta breve se repitió después del ejercicio de calidad y se informa aquí por separado. Los controles finales oscilaron entre 127,47 y 118,78 FPS. La variabilidad de la escena explica por qué un valor positivo no demuestra una mejora causada por la IA.

En v3 la tercera ronda dio 113,01 FPS frente a 123,42 y 124,40 en los controles adyacentes (−8,8 %). Los promedios de v3 y v4 cumplen la meta del 5 % durante la generación, sin garantizarla en cada escena. También varió el 1 % bajo, en particular en reposo durante v4. El servidor llegó a 2.046 MiB residentes y usó 0,21–0,43 núcleos lógicos de media durante esos cuatro intervalos. El motor se ejecutó sin descargar capas a la GPU. No se midió la VRAM de forma independiente en esta serie.

## Calidad y decisión

La primera versión agregó una introducción innecesaria. La segunda fue rápida pero llegó a sugerir buscar otro compañero. En la tercera el modelo repitió la petición de ánimo las tres veces. Se descartaron esas instrucciones. Con el texto final respondió «¡Vamos a volver a ganar!» y «¡Vamos a recuperar el control!». El ejercicio de tres líneas tardó 17,21 s. Conservó el equipo y el capitán, confundió «los viernes» con «el viernes pasado» y dio consejos genéricos. El relato de carga quedó corto. La muestra de calidad es limitada.

Se conserva el perfil gradual durante la partida. La [prueba histórica de 4B en CPU](GROMI-CHAT.md) registró una caída del 22,2 % y la [aceleración parcial](GROMI-RENDIMIENTO.md) perdió el 13 %. Los ensayos corresponden a escenas distintas. El modelo 4B queda para fuera del juego por su mejor seguimiento de instrucciones en pruebas previas. Se verificaron las reglas de selección con pruebas automáticas. El cambio físico al cerrar el juego y la ejecución de 4B con todas las capas en GPU quedan pendientes de validación en este perfil.
