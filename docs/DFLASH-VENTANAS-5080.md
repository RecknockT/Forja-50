# Verificación de borradores de DFlash 2 en la RTX 5080

**Decisión.** Conservar Basalt 0.11.0 r1 sin los parches experimentales. Ninguna de las variantes sostuvo 400 tokens/s en programación ni mejoró la referencia en ambos contextos. La mayor velocidad de un ejercicio completo fue 399,59 tokens/s al unir intervalos en 128K con la política de confianza.

## Resultados desde Forja

| K | Política | Sesiones | Aceptación % | Ancho | Avance | Tokens/s | Respuesta s | Tokens | Inicio s | RAM MiB | VRAM MiB |
|---:|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 96 | adaptativo | 1 | 70,95 | 4,43 | 3,43 | 315,1 | 6,87 | 5951 | 19,42 | 15904 | 12857 |
| 96 | base | 2 | 71,04 | 5,03 | 3,86 | 358,3 | 3,97 | 7329 | 19,81 | 15243 | 13149 |
| 96 | confianza | 2 | 71,41 | 4,58 | 3,55 | 312,7 | 3,58 | 6028 | 20,80 | 15889 | 13073 |
| 96 | fijo | 1 | 66,51 | 4,22 | 3,14 | 304,8 | 5,38 | 4443 | 18,81 | 15073 | 12907 |
| 128 | adaptativo | 1 | 69,07 | 4,41 | 3,35 | 327,7 | 6,28 | 5703 | 26,69 | 15969 | 12837 |
| 128 | base | 2 | 70,65 | 4,78 | 3,66 | 335,9 | 3,74 | 6598 | 19,18 | 14715 | 13167 |
| 128 | confianza | 2 | 68,66 | 4,46 | 3,37 | 333,0 | 5,82 | 10661 | 23,90 | 15637 | 13067 |
| 128 | fijo | 1 | 73,44 | 5,19 | 4,07 | 335,9 | 2,25 | 1713 | 19,31 | 14370 | 12869 |

- **96K.** La referencia conservó 3,86 tokens por ciclo. La política de confianza mejoró la aceptación en 0,37 puntos pero avanzó solo 3,55 tokens por ciclo. Perdió 12,7 % en generación. El tiempo medio menor coincidió con 1.301 tokens menos en sus seis respuestas.
- **128K.** La política de confianza llegó a 368,0 tokens/s en su primera sesión. Al sumar la repetición quedó en 333,0 frente a 335,9 de la base. El perfil fijo igualó la tasa redondeada de la referencia en una única sesión con respuestas cortas. Las medias de tiempo no son comparables como estimación de un trabajo de longitud fija.
- **Calidad.** De 36 ejercicios, 35 devolvieron funciones que pasaron 100 casos adicionales cada una. En la segunda sesión de confianza de 128K la respuesta de fusión fue «LISTO», confirmada en el historial de la sesión aislada. La tabla incluye el costo de ese intento. Al excluirlo la variante llega a 337,3 tokens/s en cinco ejercicios. No se puede atribuir un error aislado al algoritmo. El presupuesto de razonamiento permaneció intacto y las pruebas no demuestran equivalencia de calidad general.
- **Alcance.** Se probaron las funciones extraídas por separado del resto del mensaje. Se comprobó el orden y los duplicados en fusión, los totales y los desempates en ventas y los solapamientos en intervalos. Se verificó que ventas e intervalos conservaran los datos de entrada. Las tres variantes pasaron 50.000 pruebas sintéticas de selección de ventana cada una. En desarrollo se detectó y corrigió un descuento insuficiente para alcanzar ocho posiciones con confianza máxima en la tercera variante.

## Qué se modificó

La referencia es Basalt 0.11.0 r1 optimizado para Forja. En la ruta de Qwen4, `Session::timed_windows()` devuelve falso. Basalt aprende de las propuestas aceptadas, pero en `DraftPolicy::observe_cost` sustituye los tiempos reales por una curva de costos estimados. En esta prueba cada ciclo incluye un token inicial y hasta siete propuestas. La ventana decide cuántas verificar juntas. Qwen4 sigue siendo quien acepta o rechaza cada una.

Se hicieron dos compilaciones experimentales independientes del mismo código fuente, sin el parche anterior de carga. Los cambios se activan explícitamente con un argumento de laboratorio para ventanas máximas de ocho. La identificación del hardware se hizo al elegir el entorno de prueba. Los parches no detectan automáticamente la GPU.

| Variante | Implementación |
|---|---|
| Base | Ejecutable r1 del perfil actual, sin parámetros experimentales |
| Fijo | Parche de costos de laboratorio (`basalt-5080-costos.patch`) con `--exp forja5080=1`. Usa los costos relativos de ocho anchos medidos en la 5080 |
| Adaptativo | Mismo parche con `--exp forja5080=2`. Combina el costo medido con el inicial, dando hasta 75 % de peso a observaciones recientes. Después de ocho ciclos limita el efecto de un retraso aislado a 1,5 veces la estimación |
| Confianza | Parche de confianza de laboratorio (`basalt-5080-confianza.patch`) con `--exp forja5080=1`. Calcula el avance esperado por milisegundo a partir de la probabilidad conjunta del prefijo. Reduce el costo estimado de filas adicionales hasta un 30 % y hasta 12 puntos extra en ancho ocho según la confianza. Difiere el corte anticipado hasta tener las probabilidades del bloque |

La tabla inicial de costos procede de los primeros 762 ciclos de programación de la referencia en 96K. Las medianas para anchos de uno a ocho fueron 6,26 / 7,11 / 7,58 / 8,20 / 9,13 / 10,10 / 11,78 / 15,24 ms. Para la tercera variante se actualizaron con la sesión completa a 6,25 / 7,05 / 7,58 / 8,19 / 9,19 / 9,87 / 11,15 / 13,80 ms. Los casos con más confianza reciben ventanas mayores, de modo que comparar el rendimiento por ancho en el registro no basta para elegir un ancho fijo. Se usaron las mismas tareas para ajustar y evaluar. Sigue pendiente validar en ejercicios independientes.

## Método y controles

- Forja de desarrollo, WebView2, proyecto vacío de solo lectura, almacenamiento aislado por sesión y títulos automáticos. Windows, RTX 5080 de 16 GB y 32 GB de RAM. Se usaron las mismas tres [consignas de programación](BASALT-BASE-5080.md) después del saludo. Se habilitaron 96K y 128K sin llenar los historiales.
- Qwen4-35B-A3B NVFP4, KV int8, DFlash 2, SPEC 8, escala de borrador predeterminada 0,4 y 2.048 tokens de presupuesto de razonamiento. Sin cambios en el muestreo de Qwen4, la verificación del token, la precisión del modelo ni las herramientas. Sin semilla fija. Las respuestas varían entre sesiones.
- En todas las variantes se activó `--draft-log` para observar el ancho, el avance y el costo por ciclo. Se excluyeron el título y el saludo. El CSV incluye los contadores nativos de propuestas y generación por ejercicio. Se agruparon las continuaciones al terminar el presupuesto de razonamiento. Para turnos con herramientas se sumaron las llamadas hasta que sus lecturas de caché coincidieron con el contador de la interfaz.
- Generación conjunta en tokens/s = total de tokens generados, incluido razonamiento, dividido por la suma de los tiempos nativos de generación. Aceptación = aceptados sobre propuestos. Ancho = posiciones verificadas por ciclo. Avance = tokens generados por ciclo. El tiempo de respuesta es la media por ejercicio desde el envío hasta que la interfaz informa su duración. El inicio mide desde el lanzamiento del motor hasta que el agente está listo. RAM y VRAM son los picos observados del proceso del motor, muestreados aproximadamente cada 160 ms.

## Reproducción

1. Partir del árbol de fuentes de Basalt 0.11.0 r1 de Forja con el que se generó la compilación híbrida. Ambos parches modifican `src/spec/draft_policy.cpp`. Aplicar solo uno por árbol. Los dos definen el mismo argumento experimental con comportamiento propio. Las compilaciones de laboratorio se enlazaron con MSVC x64 en Release y Ninja.
2. Verificar el parche con `git apply --check`, aplicarlo al árbol aislado y recompilar el motor de ese árbol. Para comprobar los límites de la política, compilar la prueba de C++ de laboratorio (`basalt_ventanas.cpp`) junto con el archivo modificado, con C++17 y la carpeta include del motor. Mantener las aserciones habilitadas. Para costos ejecutar la prueba con argumento 1 y después 2. Para confianza ejecutar con argumentos `1 full`. Cada ejecución usa 50.000 casos con capacidades 1, 4, 8, 16 y 32. Se verifican los límites, la compatibilidad con el corte anticipado y los casos de confianza nula o máxima. El perfil de costos puede preferir siete posiciones aun con confianza máxima. La variante de confianza debe admitir ocho.
3. Usar la copia de desarrollo con un directorio de datos limpio por sesión. Seleccionar el ejecutable correspondiente, adjuntar el argumento del cuadro anterior y `--draft-log` con una ruta de salida exclusiva. Repetir las tres consignas con un solo motor en ejecución. El registro de diagnóstico se activó también en la referencia.
4. El [CSV](DFLASH-VENTANAS-5080.csv) incluye métricas por respuesta y estadísticas por sesión. Los campos desde `ciclos` se repiten en las tres filas de una sesión. Los campos n1 a n8 cuentan ventanas de cada ancho. Los campos ms1 a ms8 indican la mediana de los tiempos de ciclo para ese ancho. El campo margen_MiB indica el mínimo de memoria comprometible disponible en todo Windows. Para obtener la velocidad conjunta, dividir la suma de tokens generados por la suma de los tiempos de generación en segundos.

Se omitió cualquier cambio al perfil de inicio, la instalación local, el paquete de recuperación y la configuración de Windows. El objetivo de 400 tokens/s se mide sobre ejercicios completos. Una lectura instantánea del servidor o la media de un único bloque de texto no se considera cumplimiento.
