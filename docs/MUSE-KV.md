# Glimmer y Qwen4 con 91.000 tokens de código y reutilización de KV

[Mapa de pruebas](MAP.md) · [Ensayo previo sin reutilización de Muse](MUSE-CODIGO.md) · [Mediciones por solicitud](muse-kv-5080.csv)

**Configuración actual.** Qwen4 estándar sigue como principal en Forja 50. El port de Glimmer usa [caché dinámica automática](MUSE-MEMORIA.md#caché-kv-en-ram-con-razonamiento-alto) en todas las consultas de generación. Las comparaciones de niveles y de reservas anteriores se conservan como referencia histórica.

## Elección del razonamiento de Glimmer

**Alto es el nivel predeterminado del port de Glimmer** para el chat interactivo y el servidor local. Acertó las cinco predicciones de edición y mantuvo la estructura pedida en las dos respuestas. El servidor admite otro valor inicial mediante `--reasoning-effort`. Cada solicitud puede elegir su propio nivel mediante `reasoning_effort`. Los bancos de pruebas que piden xhigh explícitamente conservan ese nivel.

La [verificación con las tablas de selección en RAM](muse-alto-5080.csv) usó la opción `--alto` del [ensayo de memoria](MUSE-MEMORIA.md#reproducción). El servidor anunció `high`. La edición sin especificar nivel tardó 60,82 s y su repetición explícita en alto tardó 26,39 s con 88.320 tokens reutilizados. Las dos respuestas fueron idénticas, con 5/5 predicciones y 19/19 pruebas JS. La placa mantuvo al menos 716 MiB libres en las muestras.

Para priorizar la velocidad, **bajo** entregó 14/15 apartados y 19/19 pruebas JS. **Medio** no mejoró el resultado de bajo en esta muestra. **xhigh** recuperó los 15 apartados tras una corrección manual y puede ser útil para una segunda revisión que justifique el tiempo.

El port traduce los cuatro niveles a 8, 32, 256 y 512 en la plantilla. El salto entre 32 y 256 deja margen para probar 64 y 128 en laboratorio. El servidor actual no reconoce esos números como niveles de la API y una etiqueta desconocida cae en 512. Al cambiar la intensidad se modifica el principio del prompt y se pierde la reutilización del prefijo del turno previo. Conviene medir sesiones completas antes de automatizar cualquier cambio de nivel.

## Resultados de la primera serie

Tiempo total de auditoría más edición. Los dos pedidos iniciales tienen distinto orden de archivos. Las repeticiones se hicieron justo después de cada original.

| Configuración | Inicial | Repetición | Auditoría inicial | Edición inicial | JS inicial | Mínimo libre en las cuatro solicitudes |
|---|---:|---:|---:|---:|---:|---:|
| Qwen4 estándar | 29,56 s | 13,74 s | 6/10 | 1/5 | 17/19 | 1.164 MiB |
| Glimmer bajo | 88,46 s | 13,38 s | 10/10 | 4/5 | 19/19 | 477 MiB |
| Glimmer medio | 95,73 s | 19,37 s | 8/10 | 4/5 | 19/19 | 403 MiB |
| Glimmer alto | 122,04 s | 44,79 s | 9/10 | 5/5 | 19/19 | 415 MiB |
| Glimmer xhigh | 139,03 s | 68,38 s | 0/10 por formato | 5/5 | 19/19 | 546 MiB |

Glimmer recuperó 89.600 tokens en la auditoría y 89.344 en la edición, con unos 407–408 MiB de KV en RAM. El primer token pasó de 36,44–39,52 s a 1,24–1,38 s. El texto de las ocho repeticiones coincidió exactamente con el original. En bajo, la reducción del tiempo total fue del 84,9 %. La decodificación sigue ocupando buena parte del tiempo en xhigh.

- **Bajo** falló la comprobación de claves de la edición. **Medio** equivocó una reserva de VRAM y los índices del historial y devolvió un número como cadena. **Alto** falló los índices del historial.
- **xhigh** devolvió las dos respuestas exactas del [ensayo anterior](MUSE-CODIGO.md), incluido el corchete inicial ausente en la auditoría. Agregarlo permite recuperar 10/10. El CSV puntúa el JSON original.
- **Qwen4** reutilizó 91.638 y 91.567 tokens. El primer token llegó en 0,056 y 0,054 s al repetir. Cambió ambas respuestas a temperatura cero. En la repetición falló el formato de la auditoría, acertó 4/5 en la edición y pasó 19/19 controles JS. En la primera función aceptó dos enteros fuera del rango seguro. En la serie anterior con otro límite de salida obtuvo 8/10 y 4/5. La variación impide atribuir el resultado a la caché o generalizar el puntaje de una sola ejecución.

## Control con el parche final

En xhigh, al acortar la pregunta sobre el mismo código, el tiempo pasó de **40,63 a 5,95 s** y el primer token de 36,31 a 1,63 s. El motor recuperó 88.320 tokens desde 403,1 MiB de KV en RAM aunque la capacidad en GPU bajó de 114.688 a 98.304 filas. Al cambiar la constante cerca del inicio, descartó la coincidencia, releyó el código en una solicitud de 39,18 s y devolvió 617 en lugar de 512.

Las cuatro filas `margen` del CSV corresponden a esta segunda compilación. Las cuatro respuestas coincidieron con las de la primera serie. La edición inicial y repetida tardó 77,84 y 43,22 s y ambas pasaron 19/19 controles JS. El margen agrega trabajo al repetir el pedido idéntico. Solo se repitieron la edición xhigh y los controles con esta compilación. Falta medir los otros niveles con el margen, imágenes intercaladas y conversaciones prolongadas.

## Qué conserva el servidor

El [port de Windows](../build/muse-windows.patch) mantiene en RAM una sola copia de las claves y valores de atención de un prefijo de texto. La copia se toma antes de generar, en el límite de un bloque. Guarda los anillos de atención local en su posición y las filas ocupadas de las demás capas. Se vuelve a procesar el tramo final necesario para reconstruir el estado del borrador. El motor genera cada respuesta desde cero.

- Se exige coincidencia exacta de los identificadores de tokens guardados. Cambiar el nivel de razonamiento modifica la plantilla al comienzo del pedido. Cambiar la pregunta al final puede conservar el prefijo.
- La copia requiere al menos 8.192 tokens de prefijo y admite hasta 512 MiB de KV en RAM, más los identificadores. Una extensión de 8.192 tokens reutilizables permite avanzar el punto de guardado. Un pedido corto o con imágenes omite la reutilización. La caché de imágenes es independiente.
- El acceso está serializado por motor. El prefijo puede sobrevivir al cambio de conversación dentro del mismo proceso local. Se reemplaza al guardar otro prefijo y se descarta al cerrar el motor. El port no lo escribe en archivos. La KV en GPU se libera al terminar cada solicitud.
- Para comparar con la lectura completa, definir `FORJA_MUSE_NO_PREFIX=1` antes de lanzar el servidor. Quitar la variable al terminar el diagnóstico. La [reserva dinámica de KV](MUSE-MEMORIA.md#caché-kv-en-ram-con-razonamiento-alto) sigue activa en ambos casos.

## Método

Windows, RTX 5080 de escritorio con 16 GB y 32 GB de RAM. Se usa la [revisión y las dos tareas del ensayo anterior](MUSE-CODIGO.md#método), con el mismo plan verificado por SHA-256. La auditoría y la edición incluyen 91.111 y 91.062 tokens de código para Glimmer, y 91.085 y 91.081 para Qwen4. Los diez archivos necesarios son los mismos. El relleno de otros archivos reales varía según el tokenizador.

Cada servidor se carga por separado y se calienta con una consulta corta. Ventana de 131.072 tokens, temperatura cero y hasta 16.384 tokens de salida. Glimmer usa las intensidades 8, 32, 256 y 512 de Muse. Qwen4 con Basalt 0.10.0 usa [estándar](QWEN4-RAZONAMIENTO.md), con presupuesto de 2.048 tokens de razonamiento. Las intensidades de Muse son señales de la plantilla, no presupuestos de tokens.

Cada tarea se repite inmediatamente. La repetición comprueba la caché y la estabilidad de la respuesta. Hay dos tareas distintas por configuración. El tiempo al primer token incluye el inicio del razonamiento y el CSV registra aparte el primer texto visible. La VRAM libre se muestrea para toda la placa cada 0,75 s aproximadamente. Puede haber mínimos menores entre muestras.

Los dos controles finales usan 6.144 tokens de salida. Se cambia la pregunta sobre las fuentes de edición y luego se sustituye en memoria el valor de `PlaybackReserveMiB` de 512 a 617 cerca del inicio. Se pide también el array de índices de `ContextProbe.History`. Los controles quedan fuera del puntaje de las tareas.

En la primera serie ambos motores releyeron todo al acortar la pregunta y al cambiar la constante. Ambos dieron los valores correctos. Qwen4 usó objetos en lugar de los arrays pedidos, por lo que el verificador estricto les asignó cero. Glimmer necesitaba conservar suficiente texto después del prefijo para reconstruir el anillo del borrador. El parche final adelanta el guardado en 1.024 tokens para admitir preguntas más cortas.

## Reproducción

Con los binarios y pesos locales del [port](MUSE-WINDOWS.md), el Python de Basalt y las variables `$py` y `$datos` del [procedimiento de código real](MUSE-CODIGO.md#reproducción-local), elegir una carpeta nueva y ejecutar de a un motor.

Para replicar la primera serie con el mismo punto de guardado, compilar una copia de laboratorio con `(n - tail)` en lugar de `(n - tail - 1024)` en `Engine::prefill`. Con el parche vigente, la serie completa ya incluye el margen adicional. Para reproducir solo la comprobación final, usar la opción `--control` con el binario vigente.

```powershell
$work = 'artifacts/kv91-nuevo'
& $py -B scripts/muse_codigo.py plan --data $datos --work $work
& $py -B scripts/muse_kv.py glimmer --data $datos --work $work
& $py -B scripts/muse_kv.py qwen --data $datos --work $work
```

Tras compilar el port con el margen adicional, conservar el mismo plan en una carpeta nueva.

```powershell
$control = 'artifacts/kv91-control'
New-Item -ItemType Directory -Path $control
Copy-Item "$work/plan.json" "$control/plan.json"
& $py -B scripts/muse_kv.py glimmer --data $datos --work $control --control
```

Revisar el JavaScript de cada respuesta de edición antes de probarlo en Node. El [resumen](../scripts/resumir_kv_muse.py) contrasta el orden de las solicitudes con los registros de ambos servidores.

```powershell
foreach ($model in 'glimmer','qwen') {
    ./scripts/Verificar-CodigoMuse.ps1 -Work $work -Model $model
}
./scripts/Verificar-CodigoMuse.ps1 -Work $control -Model glimmer
& $py -B scripts/resumir_kv_muse.py $work --control $control
```
