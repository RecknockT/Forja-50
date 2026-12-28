# Velocidad de chat frente a FPS en Call of Duty

Ensayo aislado de Forja con el proveedor original de Gromi. Ryzen 7 9700X, RTX 5080 de 16 GB y 32 GB de RAM. Qwen3 1.7B y Qwen3 4B Instruct 2507 en Q4_K_M. La aplicación instalada, el juego y sus ajustes se mantuvieron intactos.

## Decisión

Para jugar, el candidato de CPU más rápido con una caída media observada inferior al 5 % fue 1,7B a unos 13 tokens/s. Para conversar con mejor seguimiento de instrucciones, 4B respondió mejor en la muestra. No se verificó una configuración que asegure a la vez buena calidad, baja latencia y menos del 5 % de pérdida en cada escena.

## Comparación con un hilo

La serie inicial incluye una muestra de 9 s por combinación. Cada par de columnas indica FPS del juego y tokens/s de generación. Los topes se aproximaron con cuotas de CPU de Windows Job Objects sobre el servidor aislado. Las cuotas se calibraron con la velocidad sin limitar de cada modelo. El juego y el cliente de Gromi conservaron su afinidad original.

| Prueba | 1,7B FPS | 1,7B tokens/s | 4B FPS | 4B tokens/s |
|---|---:|---:|---:|---:|
| Afinidad libre | 111,3 | 20,1 | 111,0 | 9,3 |
| Procesador lógico 14 | 111,9 | 21,6 | 108,6 | 10,3 |
| Fijo, objetivo 8 | 122,0 | 8,7 | 108,4 | 8,3 |
| Fijo, objetivo 6 | 116,3 | 6,3 | 106,2 | 5,8 |

RAM residente máxima muestreada durante generación en CPU, 2.046 MiB y 3.636 MiB respectivamente. En los perfiles con objetivo 8, el servidor usó 0,38 y 0,78 núcleos lógicos de media. En los de objetivo 6, 0,27 y 0,57. Las ejecuciones con un hilo sin cuota utilizaron aproximadamente un núcleo. El control con dos hilos de 1,7B dio 25,6 tokens/s y 100,2 FPS. El de 4B perdió el foco y queda excluido. La [serie anterior de 4B](GROMI-CHAT.md) sirve como referencia histórica.

## Repetición del perfil rápido de 1,7B

La serie mat-013807 alternó tres veces cada cuota con un hilo fijo. Se agruparon los intervalos de presentación válidos. Mediana o promedio de tasas por separado pueden dar números distintos.

| Estado | Muestras válidas | FPS | 1 % bajo | CPU del motor en núcleos | Saludo completo |
|---|---:|---:|---:|---:|---:|
| Apagado | 1 | 137,37 | 84,59 | 0 | — |
| Reposo | 5 | 134,37 | 71,40 | <0,01 | — |
| 3,5 % de CPU total | 3 | 130,91 | 79,52 | 0,56 | 1,36 s |
| 2,1 % de CPU total | 3 | 129,37 | 78,13 | 0,33 | 2,46 s |

La primera cuota produjo 12,6–13,6 tokens/s sostenidos, la segunda 7,7–8,0. En ambos casos el saludo tuvo 33 caracteres. En el perfil intermedio se observaron 129,5, 142,4 y 120,8 FPS. La diferencia conjunta fue −4,7 % contra apagado y −2,6 % contra reposo. El 1 % bajo cayó un 6,0 % contra apagado. La dispersión de las escenas y la única referencia válida con la IA apagada impiden afirmar que el límite se cumple de forma estable. La menor cuota tardó más y no mejoró los FPS en esta serie.

## Calidad

Se probó un diálogo con datos previos sobre Luna Azul, los viernes y el capitán Nico, seguido de un pedido de tres líneas con recuerdo, humor y dos consejos para calmarse en 65 palabras como máximo. Una muestra por modelo con afinidad fija, sin cuota y semilla 42. El tiempo de chat incluye el procesamiento de la entrada y la entrega completa.

- 1,7B tardó 3,98 s. Mencionó el viernes pasado en lugar de la frecuencia semanal y sugirió buscar un compañero mejor. Conservó el nombre del equipo y el capitán.
- 4B tardó 11,82 s. Recordó los tres datos, sugirió respirar y enfocarse en lo positivo. El chiste fue poco natural. La ventaja corresponde a este ejercicio, sin evaluación general de calidad.

## Aceleración parcial

Se usó llama.cpp b13581 con CUDA, un hilo fijado al procesador lógico 14 y contexto de 4.096 tokens. Las pruebas de CPU tenían 8.192. El texto era corto en ambos casos. Las cifras de VRAM indican el mínimo libre de todo el equipo durante la serie del modelo incluyendo la carga. La RAM es el máximo residente muestreado en el proceso del motor. Los controles son las dos capturas apagadas adyacentes a cada perfil.

| Modelo y capas solicitadas | Serie | FPS apagado | FPS generando | Tokens/s | RAM MiB | VRAM libre MiB | Saludo | Diálogo |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 4B, 16 | mat-014051 | 133,1 | 123,8 | 7,4 | 3.247 | 2.196 | 5,00 s | 9,70 s |
| 1,7B, 14 | mat-014323 | 139,1 | 112,2 | 41,0 | 1.821 | 3.474 | 0,48 s | 2,06 s |
| 4B, 24 | mat-014323 | 128,3 | 124,8 | 10,9 | 3.119 | 2.431 | 2,95 s | 7,79 s |

Se repitió la medición de 1,7B porque la primera respuesta terminó durante la captura. El saludo de 4B tuvo 92 caracteres y el de 1,7B tuvo 31 en la segunda serie. La latencia incluye la longitud elegida por cada modelo. El 4B con 24 capas recordó los tres datos y dio consejos pertinentes. El 1,7B volvió a confundir la frecuencia semanal con el viernes pasado. El 4B con 24 capas perdió el 2,7 % frente a los controles cercanos. Frente a todas las capturas apagadas de esa tanda (135,8 FPS) la diferencia sería 8,1 %. Por eso se repitió la prueba.

### Validación de 4B con 24 capas

En mat-014550 se alternaron tres respuestas y cuatro intervalos de reposo entre dos controles de juego sin IA. Cada respuesta de carga generó 150 tokens. Se midieron 125,0, 116,4 y 112,5 FPS con el chat respondiendo a 11,1–11,9 tokens/s. El conjunto dio 118,0 FPS contra 135,6 con el motor apagado (−13,0 %). El 1 % bajo fue 67,8 y 60,7 respectivamente, con una caída puntual del segundo control. No se infiere una mejora de estabilidad. El saludo tardó 2,74 s. La RAM residente del servidor llegó a 3.110 MiB y quedaron al menos 2.594 MiB libres de VRAM. Los cuatro intervalos de reposo oscilaron entre 127,8 y 137,7 FPS. La variabilidad impide atribuir toda la diferencia al modelo.

De 58 capturas de las cinco series, 53 cumplieron los controles de foco y cobertura. En la última serie, run identifica generación y rest los descansos entre respuestas.

## Lectura de los datos

[CSV por captura](GROMI-FPS.csv). S corresponde a 1,7B y L a 4B. off indica motor apagado, idle y post reposo, free un hilo libre, pin un hilo fijo, cap la tasa objetivo y base dos hilos. mid y slow son las cuotas repetidas. En las series CUDA, el primer dígito indica los hilos de CPU y los siguientes las capas solicitadas. load indica generación.

PresentMon 2.6.1 midió la cadena de presentación principal del juego, con 8 o 9 segundos por intervalo. FPS = 1.000 dividido por la media de MsBetweenPresents. El 1 % bajo aplica la misma fórmula al 1 % de intervalos más largos. Se excluyeron capturas cuando el juego perdió el foco o el cliente terminó antes del final. Los tiempos del saludo y la prueba de calidad se midieron aparte. Las cuotas de CPU limitaron el trabajo real del motor. La tasa de generación corresponde al servidor, sin contar lectura. La RAM privada y residente se superponen. gpu_ms es el tiempo ocupado por la GPU del juego por cuadro, no el uso de VRAM.

El cliente de ensayo invocó el proveedor de Gromi con mensajes locales. No se usó su ventana ni se enviaron mensajes a contactos. El pedido de carga fue un relato de 300 palabras, truncado a distintos presupuestos para mantener activa la generación durante la captura. La escena del juego y la caché de entrada no fueron idénticas. Estos perfiles son ensayos y no cambian los valores predeterminados de la aplicación.
