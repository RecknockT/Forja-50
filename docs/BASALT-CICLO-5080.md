# DFlash 2 en Forja con RTX 5080 y 32 GB

## Resultado desde el chat

La precarga y la grilla variable redujeron el tiempo medio de verificación por ventana, pero el avance cayó más. No se alcanzaron 400 tokens/s en los tres ejercicios agrupados de ninguna sesión.

| K | Variante | Verificación ms | Ciclo ms | Aceptación | Tokens/s | Respuesta media s | RAM MiB | VRAM MiB |
|---:|---|---:|---:|---:|---:|---:|---:|---:|
| 96 | RealBase | 10,45 | 11,98 | 72,10 % | 324,0 | 3,73 | 14649 | 13041 |
| 96 | RealMotor9MapaGrid | 9,73 | 11,28 | 63,82 % | 279,7 | 4,95 | 14851 | 13053 |
| 128 | RealBase | 9,81 | 11,34 | 71,04 % | 317,6 | 5,82 | 14905 | 13043 |
| 128 | RealMotor9MapaGrid | 9,40 | 10,92 | 68,65 % | 303,4 | 4,80 | 15325 | 13019 |

Una sesión por variante y contexto. La caída observada fue del 13,7 % y 4,5 %. En 96K el candidato usó herramientas en la primera tarea, con 14.040 tokens acumulados de caché frente a 2.993. En 128K produjo 3.969 tokens frente a 4.934, lo que explica buena parte de la menor duración. También se redujo el ancho medio. No se puede separar el efecto de la variante de las diferencias de contenido. Con el avance efectivo observado, para 400 tokens/s el candidato necesitaría ciclos de unos 7,9 ms en 96K y 8,3 ms en 128K.

Las 42 funciones superaron 100 casos cada una, verificados por separado en Python y Node. Se evaluó el código devuelto. Esto no demuestra equivalencia general del razonamiento.

## Qué se midió

14 sesiones aisladas de Forja con WebView2 y Basalt 0.11.0-r1, dos capacidades configuradas, siete variantes por capacidad. Cada sesión arranca de nuevo, genera título y saludo, y resuelve en orden fusión de listas ordenadas en Python, agrupación de ventas en JavaScript y combinación de intervalos en Python. Proyecto vacío de solo lectura. La conversación crece dentro de cada sesión. No se llenaron 96K ni 128K tokens. Qwen4-35B-A3B NVFP4, KV INT8, SPEC 8, temperatura 1, reserva de VRAM 1050 MiB y presupuesto de razonamiento de 2048 tokens. Sin semilla fija. Se conservaron las continuaciones después del límite de razonamiento.

En el [CSV](BASALT-CICLO-5080.csv) hay una fila por ejercicio. La velocidad conjunta divide los tokens generados, incluido razonamiento, por la suma de los tiempos de generación del motor. La respuesta media usa el reloj del chat. Título y saludo quedan fuera de ambos cálculos. Los picos muestreados de RAM residente y VRAM corresponden al motor durante toda la sesión. El margen es el mínimo disponible de memoria comprometible del sistema.

Los campos desde `ciclos` se repiten por sesión. n1…n8 cuentan ventanas por ancho, ms1…ms8 son medianas de la suma de las tres etapas registradas por ancho en ms. El ciclo medio usa generación total dividida por ventanas. Verificación es la media de la fase registrada por ventana. El avance medio suma ancla y borradores aceptados y puede diferir levemente de la salida efectiva al terminar. Lanzamiento, host y copias provienen de los bloques compartidos de decode ponderados por ventanas. La espera de pool promedia los bloques completos de diagnóstico de la sesión. Un campo vacío indica ausencia de medición.

## Cuatro líneas de trabajo

### 1. Transferencias de expertos

Con estadísticas de espera, BaseA y SwapStage comparan un intercambio nominal y seis con la ruta de staging solicitada. El motor puede variar el número efectivo. Se mide la entrada por intercambios, una parte del tráfico PCIe. No se aisló el efecto del staging.

| K | Variante | MiB entrantes/ciclo | Espera CPU ms | Verificación ms | Tokens/s |
|---:|---|---:|---:|---:|---:|
| 96 | BaseA | 2,27 | 2,88 | 10,15 | 330,8 |
| 96 | SwapStage | 13,55 | 5,62 | 13,74 | 281,5 |
| 96 | Motor9Mapa | 2,26 | 2,51 | 9,82 | 348,8 |
| 128 | BaseA | 2,27 | 3,05 | 10,03 | 352,6 |
| 128 | SwapStage | 11,57 | 4,07 | 10,90 | 298,1 |
| 128 | Motor9Mapa | 2,27 | 2,72 | 9,86 | 300,0 |

Se conserva un intercambio y decaimiento 0,97. Copiar más elevó el costo en ambos contextos.

### 2. Sincronización CPU y GPU

Motor9Mapa permite que el predictor lea el experto elegido desde el archivo mapeado cuando falta el complemento residente y la selección de expertos lo admite. La consulta queda limitada al hilo del predictor. El trabajo especulativo revisa la señal de parada cada 1024 bytes frente a 4096. Bajó la espera medida en ambos casos. En 128K también cayó el avance, de 4,06 a 3,44 tokens por ventana. Por eso ahorrar tiempo por ventana puede coexistir con menor velocidad. El lanzamiento del grafo ronda 0,026 ms en BaseA. Las esperas de varios ms merecen más atención. No sumar tiempos solapados.

### 3. Kernels CUDA

Parche de perfilado de laboratorio (`basalt-5080-perfil.patch`) para obtener el desglose en la ruta individual cada 100 ventanas. Diag es el intento inicial sin ese informe. Motor8Diag lo incluye. Se promediaron bloques completos de toda la sesión, incluyendo el inicio y descartando el resto incompleto. Suma de GDN y QSA cuando corresponde, en ms por ventana.

| K | Bloques | Total GPU | Espera CPU | Expertos en VRAM | QKV GDN | Router con lectura | Salida head | Copia y combinación |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 96 | 11 | 10,83 | 2,85 | 2,16 | 1,07 | 1,02 | 0,56 | 0,15 |
| 128 | 15 | 10,75 | 2,59 | 2,25 | 1,09 | 1,03 | 0,56 | 0,14 |

El perfilado modifica los lanzamientos dependientes. Se descartó el contador inválido de entrada del host. Las estadísticas de espera también cambian la sincronización. Por eso RealBase y RealMotor9MapaGrid solo usan registros de ventanas y tiempos de decode.

Parche experimental de laboratorio (`basalt-5080-ciclo.patch`) sobre las fuentes locales r1. Compilar aparte en Windows x64 con CUDA para sm120a. Motor9Mapa usa `FORJA_WARM_MAP=1`. RealMotor9MapaGrid agrega `FORJA_LAZY_GRID=1` y ajusta los bloques del kernel auxiliar de commit y precarga GDN a un tercio del presupuesto con hasta tres filas, mitad con cuatro o cinco y dos tercios desde seis. Ambos controles se activan por presencia en el entorno. El intervalo de parada cambia al compilar. Sin cambios en las decisiones de aceptación, pesos o muestreo. Esta comparación mide el conjunto y no permite atribuir el efecto a la grilla por separado.

### 4. Diferencias con 0.10.0

Se contrastaron los fuentes de la [versión oficial 0.10.0](https://github.com/jesdga95/basalt/tree/v0.10.0) con la rama local 0.11.0-r1. Cambiaron 31 de 65 archivos comunes de decode de qwen4exp. Entre los cambios están la preparación asíncrona condicional de PLE y las especializaciones por tamaño en verify_kernels.cu. La ruta histórica con 8 GiB residentes ofrecía punteros directos de expertos al predictor. En la variante mapeada de r1, resident_blob puede devolver un puntero nulo al faltar el complemento. Eso motivó el ensayo de precarga. No se aisló una única regresión de versión.

La [medición anterior](BASALT-BASE-5080.md) dio 395,2 y 363,3 tokens/s en 0.10.0 con apenas 264 y 265 MiB libres de compromiso. La r1 de aquella tanda dio 356,4 y 369,6. Son referencias históricas de otras respuestas. La comparación actual usa la r1 como control.

## Qué publicó la comunidad

- La [última versión publicada encontrada](https://github.com/jesdga95/basalt/releases/tag/v0.11.0) es 0.11.0. La etiqueta r1 identifica la adaptación local. El [registro oficial](https://github.com/jesdga95/basalt/blob/main/docs/changelog/0.11.0.md) incluye cambios en memoria de Windows, KV en disco y paralelismo entre dos GPU. El [atajo de 32 filas](https://github.com/jesdga95/basalt/pull/3946) se orienta a secuencias repetitivas con selección greedy. Este chat usa muestreo.
- [Windows y caché de grafos](https://github.com/jesdga95/basalt/pull/4205). El cambio integrado reutiliza grafos individuales al alcanzar 16 claves de lote. El autor midió alrededor de 8,4 % menos tiempo en una salida JSON con expertos residentes en la primera clave excluida. En conversación admitida el efecto fue pequeño. [El caso original](https://github.com/jesdga95/basalt/issues/4204) depende de la rotación de claves. Nuestros arranques cortos no reproducen esa condición.
- [Presupuesto de memoria fijada con Windows y 16 GB](https://github.com/jesdga95/basalt/issues/4175) y [complemento paginable con 12 GB](https://github.com/jesdga95/basalt/issues/5029). Los reportes justifican medir residencia, fallos de página y tasa de aciertos de expertos por separado. No extrapolar sus pérdidas a esta 5080.
- [5080 y 32 GB](https://www.reddit.com/r/LocalLLM/comments/1ye8fy2/qwen435ba3b_on_a_single_rtx_5080_16gb_vram_32gb/). A 256K con razonamiento desactivado, 280–283 tokens/s en código y 569–577 en salida estructurada según caché. Los máximos publicados dependen mucho de la tarea.
- [5080 y 64 GB en Fedora](https://www.reddit.com/r/LocalLLaMA/comments/1ygsep0/guide_qwen435ba3b_on_a_single_rtx_5080_16gb_32gb/). El autor informa unos 450 tokens/s al reproducir 108 solicitudes de agente y 322–375 al variar la profundidad de texto. MTP ganó 2,5 % en el agente, DFlash 2 ganó 9 % en contenido estructurado y DMTP perdió 15 % en su prueba. Bajar la reserva de VRAM a 200 MiB con la GPU dedicada al motor solo sumó alrededor de 1 % en generación. Se evita en esta PC con escritorio activo.
- [Paquete alternativo en Hugging Face](https://huggingface.co/kaushikvira/Qwen4-35B-A3B-nvfp4-basalt). Incluye MTP y DFlash 2. Las cifras corresponden a tarjetas de 32 y 72 GB de VRAM. Se mantuvo el paquete local.

## Decisión

Mantener el motor actual. Para separar la variación del texto del costo del verificador, repetir entradas y borradores idénticos con orden alternado, registrar aceptación y fallos de página por capa, y después contrastar con varias sesiones libres de chat. Para el caso de Windows, registrar primero las claves de grafo y verificar si se llega al límite. Reservar el cambio de drafter para una comparación específica con conversaciones de agente.
