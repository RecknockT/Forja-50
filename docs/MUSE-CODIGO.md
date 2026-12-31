# Forja 50 con 91.000 tokens de código real

La [comparación posterior con reutilización de KV](MUSE-KV.md) repite estas tareas en cuatro niveles de Glimmer y en Qwen4 estándar.

**Mantendría Qwen4 estándar como principal general. Para análisis complejo de código largo elegiría Glimmer con 128K y xhigh.** Glimmer interpretó mejor la lógica que cruza archivos. Qwen4 estándar devolvió las dos respuestas en 26,27 s en total, frente a 143,40 s de Glimmer con una cantidad comparable de tokens. Ambos escribieron una función que pasó los 19 controles de JavaScript. El margen de VRAM fue mayor en Qwen4. No cambiaría el principal basándome solo en dos tareas.

[Resultados completos de las 14 solicitudes](muse-codigo-5080.csv) · [Visión y memoria del port](MUSE-CUDA.md) · [Sesiones anteriores con herramientas](MUSE-SESIONES.md)

## Resultado por modelo con 128K de contexto

| Medida con al menos 91.000 tokens de fuentes | Qwen4 estándar | Qwen4 xhigh | Glimmer xhigh |
|---|---:|---:|---:|
| Perfil, tiempo hasta finalizar | 13,67 s | 52,52 s | 62,81 s |
| Edición, tiempo hasta finalizar | 12,59 s | 48,82 s | 80,59 s |
| Perfil, apartados recuperables | 8/10 | Sin respuesta | 10/10 con corrección de formato |
| Edición, predicciones correctas | 4/5 | Sin respuesta | 5/5 |
| Función JS, controles superados | 19/19 | Sin código | 19/19 |
| Respuestas JSON válidas | 2/2 | 0/2 | 1/2 |
| Pedidos íntegramente correctos en formato estricto | 0/2 | 0/2 | 1/2 |
| Menor VRAM libre muestreada entre ambos pedidos | 1.167 MiB | 1.100 MiB | 458 MiB |

En el control de **texto idéntico**, Glimmer xhigh completó los dos pedidos con JSON válido y los 15 apartados correctos, además de los 19 controles JS. Tardó 58,96 y 68,70 s. El mismo texto representó entre 82.940 y 83.153 tokens de fuentes en Glimmer. Para Qwen4 los resultados de esa comparación son los de la tabla.

### Qué falló

- **Glimmer** omitió el primer corchete de la auditoría de perfil con 91.111 tokens de fuentes. La salida fue idéntica en 96K y 128K. Verifiqué que agregar solo ese carácter permite decodificar el array y que los diez apartados son exactos. El CSV conserva el resultado original inválido y cero aciertos automáticos en esas dos filas. La edición con 91.062 tokens de fuentes fue correcta sin intervención.
- **Qwen4 estándar** aplicó el nivel bajo demasiado pronto al continuar una herramienta en el mismo turno. Calculó mal las posiciones del registro de prueba y dos pares de dimensiones de video. Sí corrigió la función de velocidad.
- **Qwen4 xhigh** agotó la salida durante el razonamiento en las cuatro solicitudes, sin texto final. Los tiempos de esas filas miden cuánto tardó en agotar el límite. El registro del servidor confirmó el motivo.

### Qué cambia con 96K

Con 91.000 tokens de fuentes, el espacio para responder es escaso. En xhigh con 6.144 tokens de salida, ninguno entregó la función. Glimmer devolvió la auditoría con el defecto de formato descrito. Qwen4 agotó la salida en ambos pedidos. En la ventana de 128K, Glimmer usó 8.200 tokens para resolver la edición larga. En el control de texto idéntico usó 6.932. Ambos superan el límite de la ronda de 96K.

La reserva de reproducción de Forja es de 512 MiB y el monitor de ContextProbe usa un umbral preventivo de 768 MiB. Son comprobaciones distintas. Glimmer bajó de ambos valores durante los pedidos de 91.000 tokens en el banco independiente. Esto no prueba que la aplicación vaya a interrumpir un chat normal. También significa que falta validar la integración con la interfaz abierta antes de promoverlo a motor general.

## Método

El ensayo del 30 de diciembre de 2026 usó Windows, RTX 5080 de escritorio de 16 GB y 32 GB de RAM. Glimmer 1.5 30B corrió en el [port nativo de Muse](MUSE-CUDA.md) y Qwen4 35B A3B NVFP4 en Basalt 0.10.0. Los motores se cargaron de a uno, sin tocar la aplicación ni sus ajustes. Los pesos, la configuración de borradores y los tokenizadores difieren. No se validó físicamente la 5070 Ti.

Se tomaron archivos de C#, JavaScript y Python de Forja en la revisión `495f8090f5c9354f0172da0794ac3a0b8d1fd25d`. El [programa del ensayo](../scripts/muse_codigo.py) lee un archivo de Git en memoria. Mantiene completos los diez archivos de los que dependen las respuestas. Intercala otros archivos reales y corta el último archivo auxiliar por una línea completa. Los bloques relevantes aparecen al principio, en el medio y al final. El orden de los bloques se invierte entre las dos tareas.

- **Perfil** pide diez respuestas compuestas sobre el contexto automático, la reserva de VRAM, la configuración del motor, la transmisión de perfiles entre C# y Python, el nivel persistente por turno y los umbrales del monitor. Se verificaron los cálculos y las condiciones con el código de Forja, incluidas la ejecución de C# y las funciones del adaptador Python con ajustes temporales.
- **Edición** pide cinco predicciones sobre valores de retorno de C# y JavaScript, más un reemplazo de `generationRate` en `Chat.js`. Los [19 controles](../tests/muse-chat.cjs) verifican conteo, formato, marcas temporales alternativas y valores inválidos. El ensayo pide que el modelo entregue el código, sin darle acceso a la terminal ni al repositorio de trabajo. Las pruebas de [sesiones con herramientas](MUSE-SESIONES.md) son independientes.

Los tiempos van desde el envío del pedido hasta el fin del flujo. Incluyen lectura del contexto, razonamiento y respuesta. Excluyen arranque, calentamiento, verificación de pesos y pruebas JS posteriores. Se midió la memoria libre del sistema con NVIDIA SMI cada 0,75 s más la duración de la consulta. El mínimo observado puede omitir picos breves. Una ejecución por combinación describe estos casos y no permite estimar la tasa de éxito en proyectos en general.

### Dos controles para la longitud

| Tarea | Código idéntico en Qwen4 | Código idéntico en Glimmer | Glimmer con más código |
|---|---:|---:|---:|
| Perfil | 91.085 | 83.153 | 91.111 |
| Edición | 91.081 | 82.940 | 91.062 |

Los números cuentan el bloque de fuentes con sus separadores, antes de la consigna y la plantilla. El [contador de Muse](../tests/MuseCount.cpp) usa las mismas reglas y vocabulario que el servidor. Para Qwen4 se usó el tokenizador del paquete instalado. En la columna adicional de Glimmer entraron unos 33.000 a 35.000 caracteres más. Esa entrada supera los 98.304 tokens con el tokenizador de Qwen4. Se conservaron las mismas preguntas y respuestas esperadas. La variante `igual` del CSV permite comparar los mismos bytes por SHA-256. La variante `91k` los complementa para Glimmer y `estandar` es el control de presupuesto de Qwen4.

Se usó temperatura cero. En xhigh, el tope de salida fue 6.144 tokens para la ventana de 98.304 y 16.384 para la de 131.072. Ese tope incluye el razonamiento. El control estándar de Qwen4 usó la ventana de 131.072 y el mismo texto, con 6.144 tokens de salida y 2.048 de razonamiento, sin enviar esfuerzo explícito. Se preserva el presupuesto del ajuste estándar de Forja. No se midió toda la aplicación en ese modo.

El criterio estricto exige un array JSON válido, cada respuesta compuesta exacta y, para edición, la función aprobada en los 19 controles. Se distingue una salida mal formada de una ausencia de respuesta. No se cuentan como errores de comprensión las preguntas para las que se agotó la salida sin texto visible.

## Reproducción local

Usar los [requisitos del port](MUSE-WINDOWS.md) y los pesos instalados. La receta de compilación actualizada incluye el contador de Muse. Definir `$datos` con la carpeta de datos de Forja, usar carpetas de resultados nuevas y mantener la GPU libre. El cálculo del plan se hace sin cargar los modelos en la placa. Si el plan ya existe en una carpeta con resultados, conservarlo.

```powershell
$py = Join-Path $datos 'runtime/basalt-0.10.0/basalt-v0.10.0-windows-x64/python.exe'
$a = 'artifacts/codigo96-nuevo'
$b = 'artifacts/codigo128-nuevo'
& $py -B scripts/muse_codigo.py plan --data $datos --work $a
New-Item -ItemType Directory -Path $b
Copy-Item "$a/plan.json" "$b/plan.json"
& $py -B scripts/muse_codigo.py qwen --data $datos --work $a
& $py -B scripts/muse_codigo.py glimmer --data $datos --work $a
& $py -B scripts/muse_codigo.py glimmer --data $datos --work $b --expanded
& $py -B scripts/muse_codigo.py qwen --data $datos --work $b --expanded
```

Revisar las respuestas de edición antes de ejecutar las funciones generadas. El verificador escribe las candidatas en la carpeta de resultados y usa el entorno aislado de Node del ensayo anterior.

```powershell
foreach ($dir in $a,$b) {
    foreach ($model in 'qwen','glimmer') {
        ./scripts/Verificar-CodigoMuse.ps1 -Work $dir -Model $model
    }
}
& $py -B scripts/resumir_codigo_muse.py $a $b
```
