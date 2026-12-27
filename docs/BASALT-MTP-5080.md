# MTP y DFlash 2 en Forja con Basalt 0.11.0

Ensayo local en Windows con RTX 5080 de 16 GB, 32 GB de RAM, Qwen4 NVFP4 con razonamiento, KV INT8 y SPEC 16 solicitado. Se mantuvieron el perfil mixto de expertos, un intercambio de base por ronda, decaimiento 0,97, prefill auto:16384, memoria de archivo recuperable y reserva de 1.050 MiB de VRAM. La instalación de Forja conserva Basalt 0.10.0.

Cada fila corresponde a un arranque nuevo del chat de prueba. En 96K se alternaron MTP, DFlash 2, DFlash 2 y MTP. En 128K se invirtió el orden. La referencia es la propia 0.11.0 con los ajustes anteriores. En el perfil ajustado se modificaron tres variables juntas.

- La fracción de expertos transmitidos que calcula la CPU al procesar el prompt pasa del valor predeterminado de 0,60 a 0,15. No es el porcentaje de uso del procesador.
- Una instrucción pide reutilizar lecturas de archivos sin cambios y evitar verificaciones duplicadas. Se mantuvieron los permisos limitados a búsqueda, lectura y edición en copias.
- La precarga espera 120 ms en vez de 450 ms y se permite si quedan más de 16.384 tokens. El control la omite desde el 80 % de uso. Se conservaron los demás filtros de seguridad de la precarga.

Se probó cada combinación una vez. Los resultados describen estos pedidos y no separan el efecto causal de cada ajuste.

## Programación en el chat

Se buscaron dos índices de casillas y se editaron una función JavaScript del motor de ajedrez y una propiedad C# de Forja. Las tres duraciones se miden desde el envío hasta que el chat muestra el tiempo de respuesta. No incluyen el arranque del motor ni pausas entre pedidos. La velocidad es el total de tokens del motor dividido por los segundos de generación de las llamadas de programación, excluyendo títulos auxiliares. El razonamiento se obtuvo de los mensajes del agente.

| Caso | Leer (s) | JS (s) | C# (s) | Total (s) | Tokens/s | Tokens | Razonamiento | Herramientas |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 96K · MTP · base | 5,426 | 3,865 | 3,900 | 13,191 | 292,8 | 1792 | 779 | 10 |
| 96K · DFlash 2 · base | 5,526 | 2,562 | 2,558 | 10,646 | 271,1 | 1337 | 720 | 5 |
| 96K · DFlash 2 · ajustado | 5,482 | 5,250 | 3,036 | 13,768 | 263,2 | 1903 | 1289 | 6 |
| 96K · MTP · ajustado | 5,509 | 2,083 | 3,041 | 10,633 | 310,9 | 1409 | 717 | 5 |
| 128K · DFlash 2 · base | 5,054 | 1,700 | 2,129 | 8,883 | 256,7 | 786 | 224 | 5 |
| 128K · MTP · base | 5,040 | 2,170 | 2,568 | 9,778 | 298,1 | 1154 | 560 | 6 |
| 128K · MTP · ajustado | 5,433 | 3,962 | 2,968 | 12,363 | 302,1 | 1801 | 1015 | 7 |
| 128K · DFlash 2 · ajustado | 6,358 | 2,557 | 2,638 | 11,553 | 274,8 | 1484 | 908 | 5 |

## Historial sintético con una clave de control

Se cargaron 6.070 o 8.000 registros, se abrió otro chat y se volvió al anterior. La primera lectura neta corresponde a la solicitud auxiliar inicial sobre los mismos registros en cada contexto. El pedido largo incluye además el procesamiento de la respuesta. La apertura incluye la espera hasta confirmar u omitir la precarga. El regreso suma apertura y repregunta. Es una secuencia automatizada que espera a que termine la preparación antes de enviar.

| Caso | Entrada | Lectura neta (s) | Pedido largo (s) | Apertura (s) | Pregunta (s) | Regreso (s) | Caché leída |
|---|---:|---:|---:|---:|---:|---:|---:|
| 96K · MTP · base | 80786 | 5,470 | 13,848 | 0,492 | 5,972 | 6,464 | 2957 |
| 96K · DFlash 2 · base | 80786 | 5,404 | 11,758 | 0,487 | 5,627 | 6,114 | 2957 |
| 96K · DFlash 2 · ajustado | 80865 | 5,333 | 11,742 | 4,692 | 1,048 | 5,740 | 80865 |
| 96K · MTP · ajustado | 80865 | 5,501 | 12,576 | 4,721 | 1,014 | 5,735 | 80865 |
| 128K · DFlash 2 · base | 105879 | 7,750 | 17,697 | 0,478 | 7,430 | 7,908 | 2960 |
| 128K · MTP · base | 105879 | 7,144 | 17,389 | 0,491 | 8,252 | 8,743 | 2960 |
| 128K · MTP · ajustado | 105958 | 7,706 | 16,554 | 6,393 | 1,041 | 7,434 | 105958 |
| 128K · DFlash 2 · ajustado | 105958 | 7,112 | 16,014 | 6,251 | 0,713 | 6,964 | 105958 |

## Picos de memoria en MiB

RAM residente y VRAM dedicada del proceso del motor durante toda la sesión. Las columnas del grupo suman la aplicación y sus descendientes. La RAM del grupo puede contar páginas compartidas varias veces. El margen de compromiso es el mínimo del sistema. Las muestras periódicas pueden omitir picos instantáneos.

| Caso | RAM motor | VRAM motor | RAM grupo | VRAM grupo | Margen de compromiso |
|---|---:|---:|---:|---:|---:|
| 96K · MTP · base | 16830 | 13249 | 18070 | 13302 | 4479 |
| 96K · DFlash 2 · base | 16568 | 13255 | 17797 | 13310 | 4353 |
| 96K · DFlash 2 · ajustado | 17004 | 13259 | 18205 | 13311 | 4244 |
| 96K · MTP · ajustado | 16736 | 13278 | 17963 | 13286 | 4256 |
| 128K · DFlash 2 · base | 17156 | 13451 | 18369 | 13492 | 3989 |
| 128K · MTP · base | 17096 | 13421 | 18304 | 13460 | 4033 |
| 128K · MTP · ajustado | 17504 | 13426 | 18757 | 13426 | 4964 |
| 128K · DFlash 2 · ajustado | 17842 | 13199 | 19049 | 13240 | 4934 |

## Verificación y decisión

Las ocho corridas recuperaron la clave y produjeron las dos modificaciones solicitadas. Sobre las copias se comprobaron las diferencias, 18 pruebas del motor de ajedrez, las 64 casillas, diez entradas inválidas y cinco estados de la clase de voz. Las pruebas se ejecutaron fuera del agente. No se compilaron los proyectos completos.

MTP tuvo mayor velocidad de generación en los cuatro pares. DFlash 2 terminó las tres tareas antes en tres de los cuatro pares. MTP ajustado en 96K y DFlash 2 base en 96K difirieron en solo 13 ms. No hay evidencia suficiente para cambiar el motor predeterminado ni para prometer 400 tokens/s en el chat.

La instrucción de reutilizar lecturas coincidió con un descenso de diez a cinco llamadas en MTP 96K, pero en los otros tres pares la cantidad se mantuvo o aumentó. La lectura inicial neta con menos participación de CPU mejoró en DFlash 2 y empeoró en MTP. Para confirmar cada efecto hay que variar un ajuste por vez y repetir cada combinación.

La precarga se omitió en los cuatro controles y se completó en los cuatro perfiles ajustados. El regreso completo se acortó entre 0,374 y 1,309 s. Conviene seguir probando la precarga con margen fijo, especialmente con historiales cerca de la compactación. Este ensayo midió un lote sintético largo y una repregunta. No evaluó historiales de muchos turnos con herramientas intercaladas.

Los datos de las tablas se conservan en [mediciones.csv](BASALT-MTP-5080.csv) y [lectura neta](BASALT-MTP-LECTURA.csv). No se instaló la variante experimental.
