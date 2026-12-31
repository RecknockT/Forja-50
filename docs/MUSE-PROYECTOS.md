# Forja 50 · Edición, herramientas y visión

El rechazo HTTP de imágenes que se documenta aquí se corrigió en la [versión posterior del port](MUSE-SESIONES.md). El nuevo ensayo usa el agente instalado y copias completas de los repositorios.

Windows nativo, RTX 5080 de escritorio con 16 GB de VRAM, 32 GB de RAM. Ensayo local del 30 de diciembre de 2026. Se usaron los [perfiles de la comparación anterior](MUSE-XHIGH.md), 98.304 tokens de contexto, temperatura 0, esfuerzo máximo y hasta 16.384 tokens por llamada, sin límite independiente de razonamiento.

## Recomendación

Mantener Qwen4 como principal general de Forja 50 por el soporte de capturas en el chat, su menor latencia y su margen de VRAM. Para editar código y producir salidas estructuradas elegiría Glimmer. Antes de cambiar el motor general conviene implementar el envío de imágenes en el servidor de Muse y repetir la evaluación con el agente de Forja y repositorios distintos. Los [42 registros del ensayo](muse-proyectos-5080.csv) separan las tareas por ronda.

| Resultado | Qwen4 | Glimmer 1.5 |
|---|---:|---:|
| Ediciones que pasaron todas sus pruebas | 9/12 | 12/12 |
| Mediana de tiempo por edición, incluidos fallos | 9,64 s | 14,31 s |
| Tiempo total de edición | 190,98 s | 237,41 s |
| Consultas con datos correctos | 6/6 | 6/6 |
| Consultas con datos correctos y JSON estricto | 2/6 | 6/6 |
| Llamadas a herramientas aceptadas | 63/63 | 48/48 |
| Lecturas, búsquedas y reemplazos | 35, 11, 17 | 27, 0, 21 |
| Lotes de tres capturas correctos por chat | 3/3 | 0/3, HTTP 400 |
| VRAM libre del sistema al quedar listo | 1.171 MiB | 482 MiB |

### Cambios de código

| Archivo y tarea | Qwen4 | Glimmer | Mediana Qwen4 | Mediana Glimmer |
|---|---:|---:|---:|---:|
| Chat.js · normalización y deduplicación de claves | 3/3 | 3/3 | 5,30 s | 10,75 s |
| Chat.js · tasa y manejo de marcas temporales | 3/3 | 3/3 | 8,44 s | 17,98 s |
| VisualAnimation.cs · formatos 4:3 y 3:4 | 3/3 | 3/3 | 10,84 s | 6,72 s |
| Scoreboard.cs · límites de daño inclusivos | 0/3 | 3/3 | 37,50 s | 43,75 s |

Glimmer produjo los mismos cuatro parches en las tres rondas, comprobados por SHA-256. Pasó los 87 controles en cada ronda. En el marcador amplió también el reconocimiento de «dano» sin eñe para las comparaciones anteriores. Es una diferencia de alcance que revisaría antes de integrar el parche. Qwen4 omitió «al menos» en un intento y exigió un «de» adicional en otro. En ambos desplazó el valor de un modo existente. En el último agotó la salida sin editar. Los otros tres cambios pasaron en ambos motores. La ventaja observada depende de un único problema distinto.

Las dos consultas combinaban información de dos archivos. Los cuatro fallos de formato de Qwen4 incluyeron texto o bloques Markdown alrededor de los valores correctos. Los resultados evalúan el uso de herramientas y el cumplimiento de formato de manera independiente.

### Capturas de pantalla

Qwen4 devolvió los 16 campos correctos en cada ronda por la API de chat, con una mediana de 3,52 s por lote. El servidor de Muse rechazó los tres envíos antes de la inferencia. En una ejecución independiente con `--image` y las mismas capturas, Glimmer devolvió los 16 campos correctos en la primera respuesta final. Su proceso siguió generando hasta agotar 16.384 tokens. El registro informó 37,34 s de procesamiento visual en CPU y 32,38 s de generación completa. Esa ejecución por consola tiene una plantilla distinta y no sirve para comparar directamente latencias de chat. Los rechazos HTTP no son errores de percepción.

## Diseño del ensayo

La base de las copias fue la revisión `1cd11c78db27d55083018b6f1cdf6731775d9d0e` de Forja 50. Se copiaron los proyectos de escritorio y núcleo con sus fuentes y tests. El agente de prueba podía buscar y leer cinco archivos y reemplazar fragmentos únicos del archivo asignado después de leerlo. No recibió acceso a la terminal, la red, los resultados esperados ni las pruebas. Cada tarea comenzó sin conversación previa. El máximo fue de nueve turnos por tarea. Se usaron llamadas de herramientas nativas mediante la API local de chat sin streaming.

Cada ronda incluyó cuatro ediciones acotadas y dos consultas de solo lectura. Para visión se enviaron juntas tres capturas de Forja. Se repitió cada caso tres veces por modelo. Los tiempos incluyen las llamadas al modelo y las herramientas hasta terminar el episodio. Excluyen arranque, copia de archivos, revisión y pruebas posteriores. Los casos repetidos miden estabilidad y no equivalen a problemas nuevos.

### Qué se verificó

| Edición | Comprobaciones por intento |
|---|---|
| Historial de chat | 6 pruebas de claves hexadecimales, normalización, duplicados, selección de sesión y compatibilidad anterior |
| Velocidad de generación | 19 pruebas de primer token, contadores válidos, razonamiento sin salida, marcas temporales y presentación |
| Formatos de animación | 28 combinaciones de proporción, perfil, detalle, límites de píxeles y formatos existentes |
| Marcador | 32 controles de comparaciones inclusivas, miles, enteros extremos, sumas, modos anteriores y orden de resultados |

Se revisaron los cambios antes de ejecutar las pruebas independientes. Node comprobó la sintaxis de Chat.js completo y ejecutó la función candidata con entradas controladas. El compilador de .NET 10 compiló cada archivo C# afectado junto con el banco de pruebas. Se contabiliza una edición resuelta si cambió el archivo y pasó todos sus controles. Las operaciones de herramientas aceptadas solo acreditan que la operación fue válida. No garantizan la corrección del cambio.

Para las consultas se exigió leer BasaltProfile.cs y QwenPlannerProfile.cs. Se evaluaron los datos de reserva de memoria y la configuración del modelo por separado del formato JSON. Para las imágenes se pidieron en conjunto 16 campos de una barra de carga, un menú y una pantalla de perfil, sin nombres personales. No se usaron imágenes de chats privados.

El alcance es el subconjunto de archivos indicado, con un controlador local específico. No se ejecutó el flujo completo de la interfaz ni se permitió a los modelos probar y corregir sus cambios a partir de las pruebas externas. No se evaluaron otros repositorios, fotografías generales, video ni la RTX 5070 Ti.

## Reproducción local

Se requieren los modelos y el entorno descritos en [Muse para Windows](MUSE-WINDOWS.md), las tres capturas locales de prueba, Node.js y el SDK local de .NET 10. Usar una carpeta de resultados nueva. El controlador evita sobrescribir las copias de cada modelo. Definir `$datos` con la carpeta de datos de Forja y ejecutar con la placa libre.

```powershell
$python = Join-Path $datos 'runtime/basalt-0.10.0/basalt-v0.10.0-windows-x64/python.exe'
New-Item -Type Directory -Force artifacts/muse-proyectos | Out-Null
git archive --format=zip --output=artifacts/muse-proyectos/base.zip 1cd11c78db27d55083018b6f1cdf6731775d9d0e src tests Directory.Build.props global.json
& $python -B tests/test_muse_proyectos.py
& $python -B scripts/muse_proyectos.py vision --data $datos
& $python -B scripts/muse_proyectos.py qwen --data $datos
& $python -B scripts/muse_proyectos.py glimmer --data $datos
```

Después de inspeccionar las modificaciones de cada ronda, ejecutar `scripts/Verificar-Muse.ps1 -Model qwen -Round 1` con los valores correspondientes a cada modelo y ronda. Los parches, comprobaciones y registros quedan en `artifacts/muse-proyectos`.
