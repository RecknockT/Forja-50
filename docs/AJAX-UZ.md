# Forja 50 · Optimización U–Z

Base 0.5.63-dev. Se aisló el código de los experimentos de otros motores. Sin instalar, cambiar Windows, descargar pesos ni modificar el perfil del usuario.

## U · Ajax

Se actualizaron las referencias y hashes de los paquetes correspondientes de CPU, CUDA y Vulkan de [llama.cpp b13917](https://github.com/ggml-org/llama.cpp/releases/tag/b13917). Se conserva el perfil automático en CPU con dos hilos al jugar. El perfil híbrido experimental se elige en Asistente con el motor detenido. Al detectar un juego admite un objetivo de 4096 MiB para capas con 8192 MiB libres o más. Si queda menos de 3072 MiB durante cuatro segundos y hay margen de RAM y compromiso, puede bajar a CPU entre mensajes. No vuelve a subir durante esa sesión de juego. La ventana de reutilización de visión pasa de 45 a 20 segundos. Cuando no conviene retenerla se descarta el motor visual y se reactiva al siguiente pedido que requiera inferencia.

### Mediciones

RTX 5080 de 16 GB, 32 GB de RAM, interfaz WPF en perfil aislado. Se activó el modo de juego en el ensayo sin ejecutar Warzone. Tiempo hasta completar el mensaje, RAM residente al finalizar la serie del perfil de juego, VRAM por diferencia global respecto de 15.152 MiB libres. Las mediciones son muestras individuales, sin normalizar la longitud de salida.

| Perfil | Recuerdo de mascota | Respuesta breve | RAM MiB | VRAM adicional MiB |
|---|---:|---:|---:|---:|
| CPU b13895 | 9,399 s | 11,534 s | 6092 | 0 |
| CPU b13917, repetición | 9,427 s | 10,520 s | 6033 | 0 |
| Híbrido b13917 | 1,573 s | 3,935 s | 6378 | 4465 |
| Híbrido b13917, repetición | 1,982 s | 3,869 s | 6315 | 4463 |

El consumo total supera el presupuesto de capas. Hubo variabilidad en CPU, incluida una primera consulta de unos 19 s con otras tareas en paralelo. El beneficio principal provino del cambio de perfil. Falta medir FPS y mínimos del 1 % antes de recomendarlo para jugar.

En escritorio, el tiempo desde inicio del ensayo hasta la carga fue 4,36 s con b13895 y 23,90 s en la primera ejecución de b13917. Dos repeticiones de b13917 dieron 2,95 s. Respuesta breve con el motor caliente de 0,362 s frente a 0,439, 0,314 y 0,297 s. La agenda después de simular inactividad tardó 3,099 s con b13895 y 3,089 s en una repetición con b13917. No se atribuye la diferencia de arranque a una causa determinada.

## V · Recursos compartidos

Consultar «¿Cuánto consume cada IA?» o abrir Equipo. Se muestran memoria residente y dedicada por proceso, con lectura de todos los adaptadores. Puede haber páginas compartidas. Si falta una lectura se informa. Para iniciar programación con poco margen se intenta suspender Ajax inactivo y luego Gromi si sigue haciendo falta. Se vuelve a consultar el hardware y se mantienen las comprobaciones finales de inicio.

Con el marcador cargado, Ajax registró 6076 MiB de RAM y 5944 MiB de VRAM, Gromi 2878 y 3806, y su motor visual 1742 y 3428. Se comprobó la suspensión manual del motor de Gromi en el ensayo y su retorno con otra imagen por canal local aislado. No se conectó a la comunidad.

## W · Asistente personal

La sugerencia de recordar preferencias está desactivada inicialmente. Para esas sugerencias hace falta pulsar el botón de guardado. El contexto prioriza recuerdos relacionados y mantiene el límite anterior. Se omiten sugerencias en privado. Se reconocen pedidos exactos de Calculadora, Bloc de notas y Administrador de tareas. Cada apertura requiere confirmación con negativa predeterminada, sin aceptar argumentos. Se probaron las reglas sin abrir esos programas.

Se cotejan fechas, horas y versiones con las referencias de cada frase. El control deportivo compara coincidencias explícitas de equipos, fecha y hora argentina entre dominios distintos. Se advierte si difieren. No cubre todos los alias, formatos ni husos horarios.

## X · Programación e imágenes

Se evita adjuntar dos veces la misma imagen con idéntico nombre y contenido. Los reintentos con el mismo objeto reutilizan recortes mediante referencias débiles, conservando el original. Una preparación visual HTTP fallida puede reintentarse.

Con el ejecutable de Glimmer, SPEC 15 y razonamiento alto, dos consultas breves en Python dieron 55 en ambos contextos. La imagen de prueba se leyó como 21:35 en ambos. En 96K la carga tardó 52,316 s, el cálculo 0,617 y 0,608 s, y la consulta visual 12,736 s. En 128K, ejecutado después, fueron 2,542 s, 0,611 y 0,608 s, y 1,168 s. La consulta visual se cronometró después de la preparación. Quedaron unos 1275 MiB de VRAM libres al finalizar cada lectura. La primera tentativa se interrumpió por límite de espera y se repitió con más margen. El orden y las cachés impiden inferir una ventaja de 128K. Se configuró la capacidad sin llenar la ventana.

Se conservan Glimmer, Qwen4 y Basalt 0.10.0. [Cascade 3](https://huggingface.co/nvidia/Nemotron-Labs-Cascade-3-30B-A3B) y [Agent Venus](https://huggingface.co/inclusionAI/Agent-Venus-35BA3B) quedan como candidatos documentales hasta evaluar integración, herramientas, memoria y exactitud con las mismas cargas locales.

## Y y Z · Segundo plano y recuperación

Historial por tandas de 25 títulos. Se verificaron 56 conversaciones sintéticas y la apertura de páginas sucesivas. Se espació el refresco del avatar en reposo y de la bandeja inactiva. Gromi omite la consulta de juegos mientras está suspendido. Los avisos locales de interrupción se limitan por motor sin incluir textos del chat.

La caída provocada del proceso aislado de Ajax se recuperó al siguiente mensaje. Se comprobó la suma 12 + 13, el orden de agenda, la lectura de un PDF con hora 16:35 y tres imágenes con 17:45, 09:20 y 21:35. En 40 sumas consecutivas se obtuvieron 40 aciertos. La RAM residente pasó de 6111 a 6144 MiB, la memoria privada de 8752 a 9291 MiB y la VRAM libre de 9203 a 9175 MiB. Una serie corta no basta para excluir fugas.

Para repetir las comprobaciones automáticas, compilar MiIALocal.slnx en Release con ForjaEdition AMD y NVIDIA por separado y ejecutar el proyecto MiIALocal.Tests con --check-edition para cada edición. Ejecutar después la suite general con NVIDIA y node --test tests/glimmer-attach.cjs. Se incluyen red simulada sin conexión, reanudación de descargas y presión de memoria. Quedan pendientes las sesiones de varias horas, la medición de FPS en Warzone y la validación física con Radeon.
