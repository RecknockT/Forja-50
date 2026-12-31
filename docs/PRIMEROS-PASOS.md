# Primeros pasos con Forja 50

Versión de desarrollo para Windows 11 x64, RTX 4080 / RTX 5070 Ti / RTX 5080 de escritorio (16 GB) o RTX 3090 (24 GB), con 32 GB de RAM o más. La prueba de inferencia de los nuevos perfiles en Forja está pendiente.

La RTX 4080 de escritorio tiene un perfil experimental solo para programación. El perfil recomendado usa Qwen4 en alto a 96K con Basalt-RTX40 0.3.21 y un SSD. Forja comprueba la VRAM al cargar y durante el uso. Con menos de 1 GiB libre aparece un aviso naranja junto a **Detener IA**. La conversación continúa y el aviso desaparece al recuperar memoria. Si el paquete de Windows no está disponible o falta memoria, elegí Qwen Swift 1.5 (12,8 GB) con KVMem sm89 a 64K o 32K y pulsá **Preparar IA**. También podés elegir Qwen4 con llama.cpp a 96K. La versión Laptop y la 4080 SUPER quedan fuera de este perfil.

En RTX 5080 y 5070 Ti, Forja recomienda Glimmer 1.5 en alto. Requiere 19 456 MiB de RAM y 14 600 MiB de VRAM libres al iniciar. Elegí 128K o 96K. Revisá las licencias y usá **Preparar IA** para obtener los 16,74 GB de pesos en un SSD o **Usar modelo ya descargado** para seleccionar Muse-Glimmer-1.5-30B.muse. No hace falta descargar Qwen4 antes. Si ya tenés Qwen4, podés conservarlo y seleccionarlo para tareas rápidas o PDF.

En RTX 50, Qwen4 con Basalt a 96K y 128K requiere **19 GiB de RAM libre (19.456 MiB) y un mínimo de 13.000 MiB de VRAM libre para 96K o 13.600 MiB para 128K**. Los motores de programación distintos de Basalt y Glimmer conservan el mínimo de 15.000 MiB de RAM libre. Los contextos experimentales de 192K y 256K requieren 36 GiB libres. Este control se aplica antes de cargar el modelo y no interrumpe una sesión activa.

1. Instalá el Setup, o extraé el ZIP portable y ejecutá `app\Forja 50.exe`. No hace falta instalar CUDA ni compiladores.
2. Revisá la placa detectada en **Este equipo**. En la barra lateral elegí **Modelo y contexto**. Para cambiar la ubicación o importar un modelo, abrí **Archivos del modelo**. Las opciones de voz están en **Voz y micrófono** y la verificación automática en **Chat y permisos**. En **Contexto de la conversación**, **Disponibles ahora** indica qué opciones cumplen los mínimos de RAM y VRAM del motor. El listado cambia al liberar memoria y conserva tu elección. En RTX 50 con 64 GB de RAM o más, Basalt permite probar 192K y 256K. Detené la IA, elegí 192K y pulsá **Probar memoria**. Si supera la prueba, repetila con 256K. Podés ver los informes en **Diagnóstico y registros**. En el motor principal de Qwen4, **Automático** elige 96K o 128K según la VRAM libre en las RTX 50 y 3090. Para conservar la voz, fijá 96K. [Cómo se elige el contexto](REVISION-0.5.3.md). En RTX 50 la opción Qwen4 rápida usa Basalt 0.10.0 con NVFP4 y DFlash 2. La 3090 usa KVMem PolyStrata para RTX 30 y está pendiente de validación física.
3. Si elegís Qwen4 rápido, usá un SSD para el archivo de Basalt (34,4 GB). Si ya lo tenés, pulsá **Usar modelo ya descargado** y elegí el archivo .basalt. El respaldo y el perfil de RTX 3090 usan dos archivos GGUF (37,3 GB en total). En RTX 50 también podés elegir Inkling 2 Mini con DSpark (11,93 GB). En la 3090 la alternativa es Swift (12,8 GB).
4. Revisá las licencias y pulsá **Preparar IA**. Se descargan motor y modelo automáticamente. El descargador usa 16 conexiones y muestra GB, MB/s recientes y tiempo restante aproximado.
5. **Pausar** conserva los bytes y fragmentos guardados. **Reanudar preparación** continúa incluso después de cerrar. No borres el `.part` ni la carpeta `.chunks-*` mientras la descarga esté incompleta.
6. La carpeta se elige en la barra lateral de Forja, después de iniciar la IA. Forja trabaja sobre la carpeta original.
7. Cuando quieras hacer la prueba, cerrá otras aplicaciones que usen mucha VRAM y pulsá **Iniciar IA**. La IA no arranca automáticamente al instalar, descargar o configurar.
8. **Detener** libera la memoria usada por la IA. Al cerrar Forja aparece una confirmación con **No** como opción inicial. **Sí** pausa descargas, detiene sus procesos propios y cierra la aplicación. **No** mantiene la aplicación y sus operaciones activas. Los archivos y chats se conservan.

El Setup reúne carpeta de instalación, **Crear acceso directo en el escritorio** (marcado por defecto) y **Abrir Forja al terminar** en una sola pantalla. El acceso al menú Inicio se crea automáticamente. La carpeta del modelo se elige luego en Forja y no inicia ninguna descarga durante la instalación. El modo silencioso no abre la aplicación y respeta la selección de tareas indicada en sus argumentos.

## Configuración avanzada

Con la IA detenida, podés cambiar contexto, prefill, razonamiento, salida máxima, MTP, temperatura, CUDA Graph y presupuesto de visión. Prefill 0 recupera el valor automático por placa. La visión viene desactivada para dar prioridad al código. 128K es experimental en Windows nativo y puede no entrar en la memoria libre. Un valor numéricamente válido no garantiza que entre en VRAM.

La alternativa Swift en la 3090 tiene opciones KVMem de 128K, 64K y 32K. Al cambiar desde los valores del perfil, se ajustan también historial y reserva para que quepan en el contexto elegido. Las personalizaciones incompatibles requieren corregirse en Configuración avanzada. **Restaurar recomendada** recupera los valores específicos de la placa. El motor sm120a de las RTX 50 permanece deshabilitado en la 3090.

## Cuenta de GitHub

Forja usa Git por HTTPS para acceder a repositorios. GitHub CLI (`gh`) dentro de OpenCode tiene su propia sesión. Si `gh auth status` indica que falta iniciar sesión, Git todavía puede funcionar. Podés pedirle a la IA que compruebe la cuenta configurada y la lectura del remoto con `git ls-remote origin HEAD`. Esa consulta no cambia archivos ni comprueba permisos de escritura.

Con la IA detenida, abrí **Cuenta de GitHub**. **Conectar con GitHub** prepara Git portable y Git Credential Manager oficiales (sin modelos de IA) y abre la autorización en tu navegador. Completá vos el inicio de sesión y los permisos en GitHub. Forja no pide tu contraseña. El apartado muestra la cuenta guardada localmente; GitHub verifica permisos y vigencia al operar sobre cada repositorio.

La sesión se guarda cifrada mediante Windows DPAPI en `github-auth`; `github-account.json` contiene únicamente el nombre público de cuenta. Se usa un almacén separado de otros programas. El agente recibe la configuración del gestor para GitHub por HTTPS, sin inyectar un token en su configuración ni guardarlo en registros. No se modifica tu configuración global de Git. Si no conectás una cuenta de Forja, conserva la autenticación externa que ya uses.

**Cerrar sesión** elimina la sesión local de Forja; no revoca la autorización de la aplicación en GitHub ni cierra otras herramientas. También aparece como categoría independiente en Administrar almacenamiento y en la limpieza antes de desinstalar. Para cambiar de cuenta, cerrá la sesión y conectá de nuevo. La sesión portable está vinculada al usuario de Windows que la creó: en otro usuario/PC hay que autorizar de nuevo.

Esto no cambia el autor/correo de los commits ni las claves SSH. Los repositorios SSH mantienen su método de autenticación. Conectar no crea repositorios ni sube archivos. Automático y Supervisado solicitan permiso para `git push`.

## Si venís de una versión anterior

En RTX 50, el perfil automático pasa a Glimmer al actualizar desde Qwen4 estándar a 96K o 128K. Si necesitás el respaldo, activá **Mostrar modelos avanzados** y elegí **Qwen4 · llama.cpp · Respaldo**. La elección se guarda. Los perfiles personalizados y KVMem conservan su selección. Para cambiar de modelo, detené la IA, elegí el perfil, revisá sus licencias y pulsá **Preparar IA**. Forja conserva los archivos ya descargados.

Para probar un contexto mayor con Inkling, detené la IA y elegí **96K** (98.304 tokens, mínimo provisional de 14.750 MiB libres) o **128K** (131.072 tokens, mínimo de 15.150 MiB libres). Ambas opciones son experimentales, usan caché Q8 para K y Q4 para V, y comparten los archivos de 64K. La validación física en RTX 5070 Ti sigue pendiente.

### Permisos, proyectos e instrucciones

Elegí el modo en **Permisos** antes de iniciar. También podés cambiarlo en el editor del chat de Forja cuando no haya tareas activas. Esto reinicia el agente local y conserva el modelo cargado si su perfil no cambió. Se aplica a todos los proyectos que abras durante esa ejecución.

- **Automático** aparece en el editor como **Aprueba por mí** y es el predeterminado. Permite ediciones y comandos habituales de desarrollo. Pide confirmación para rutas externas y comandos reconocidos de borrado, descarte y publicación con Git.
- **Solo lectura** deja explorar y consultar archivos del proyecto. Bloquea la terminal y la edición.
- **Supervisado** permite consultar archivos y pregunta antes de editar o ejecutar comandos.
- **Acceso total** requiere confirmación y vuelve a Automático al detener la IA. Permite borrar, publicar y acceder fuera del proyecto sin preguntar.

Las reglas de OpenCode se aplican por herramienta y patrón de comando. Un script, un instalador o una edición pueden modificar o borrar archivos. Para repositorios desconocidos usá Supervisado y revisá los comandos antes de aceptarlos.

**Instrucciones para todos los chats → Editar** permite guardar hasta 6.000 caracteres en la configuración local. Las instrucciones se incluyen desde el siguiente mensaje de OpenCode, incluso en chats anteriores. Para quitarlas, vaciá el campo y guardá. Evitá incluir credenciales. Los permisos se controlan por separado.

Podés iniciar la IA sin proyecto. En la barra lateral de Forja usá **Abrir proyecto** o elegí un chat de **Proyectos recientes** para cambiar de carpeta sin recargar el modelo. Buscá por título o proyecto. **Nuevo chat** crea una conversación en la carpeta activa y el botón **+** junto a cada proyecto abre otra en esa carpeta. Para ocultar una carpeta, pulsá **×** junto a su nombre o hacé clic derecho y elegí **Quitar de recientes**. Los archivos y chats se conservan. Usá **Abrir proyecto** para volver a mostrarla. **Configuración** permite volver a los ajustes y **Volver al chat** conserva la sesión. Forja recuerda el último chat seleccionado por carpeta. Si se eliminó, busca la conversación más reciente. La barra lateral consulta hasta 200 sesiones principales y omiten los chats archivados. Borrar el historial desde Administrar almacenamiento elimina esas conversaciones.

### Espacio de trabajo de Forja

El chat de Forja usa la API local de OpenCode 2 y su historial. Para volver desde la interfaz original, detené la IA y desmarcá **Usar la interfaz original de OpenCode**.

- En **Archivo** podés guardar los mensajes cargados en Markdown. **Ver** abre Git, los cambios o el consumo del equipo. **Más** permite detener la IA. El título del chat abre sus acciones.
- Desplegá la actividad y elegí una operación para ver su salida. Los comandos con código de salida distinto de cero se identifican como fallidos.
- **Enter** envía y **Mayús+Enter** agrega una línea. Durante una tarea podés poner un pedido en cola o usar **Orientar** para agregar una indicación. El cuadrado interrumpe la tarea y mantiene el modelo cargado.
- **Ctrl+F** busca dentro de los mensajes cargados. Para buscar más atrás usá **Cargar mensajes anteriores**.
- **Abrir chats** permite volver desde la configuración a Proyectos y Recientes sin cargar el modelo. Con Programación preparada, esta pantalla se abre al arrancar Forja. El servicio local de OpenCode permite leer conversaciones y versiones anteriores. Elegí el chat y pulsá **Iniciar IA** junto a minimizar para escribir. **Detener IA** devuelve el chat al modo de lectura.
- **Tiempo de respuesta** incluye la medición local y las herramientas. El desglose aproxima la espera hasta el primer token de cada paso, el razonamiento, la ejecución de herramientas y la generación. Los intervalos superpuestos cuentan una sola vez. La coordinación adicional puede quedar fuera del desglose.
- En consultas de rendimiento del equipo, Forja agrega al pedido una muestra local del uso de RAM y VRAM, los procesos principales, su CPU y servicios asociados. Queda guardada en el historial local. Los valores de memoria de los procesos incluyen páginas compartidas. La VRAM corresponde a toda la placa. El diagnóstico no detiene procesos.
- **Tokens/s** indica la velocidad de la generación final desde el primer token hasta el fin de la transmisión. Incluye salida y razonamiento. Pasá el puntero sobre la cifra para ver el cálculo. Si faltan tiempos o contadores, se omite la velocidad.
- **Bifurcar en chat nuevo** copia el historial hasta la respuesta elegida, incluida. Podés continuar desde ahí sin repetir el pedido.
- **Editar** abre tu mensaje en el mismo chat. Usá **Guardar y enviar** o Enter para continuar desde el pedido corregido con sus adjuntos. Mayús+Enter agrega una línea y Esc cancela.
- **‹ 1/2 ›** debajo de un mensaje editado permite leer sus versiones y las respuestas que siguieron a cada una. Usá **Volver a la actual** para seguir escribiendo. Las ediciones se guardan en el equipo dentro del historial del chat, sin crear conversaciones nuevas. Al abrir el original, Forja integra las copias reconocidas de **Antes de editar** de 0.5.4 y las archiva. Las bifurcaciones manuales siguen separadas. Cambiar de versión no revierte archivos ni vuelve a ejecutar comandos.
- **Ajustes** permite cambiar el tamaño del texto y guardar instrucciones locales por carpeta. Estas se incluyen en el historial de los pedidos enviados desde ese proyecto. No guardes secretos.
- Abrí el porcentaje de contexto para ver su estimación, el umbral de compactación del motor, la última velocidad y la memoria del equipo. Podés solicitar un resumen cuando no haya tareas pendientes.
- **Cambios** reúne las ediciones registradas por las herramientas. Se aplican directamente. **Deshacer esta edición** comprueba las líneas modificadas y guarda una copia del archivo en `review-backups` dentro de los datos de Forja. Empezá por la última edición. Los archivos nuevos, eliminados, binarios, diffs parciales o cambios por terminal pueden requerir revisión manual.
- **Ver → Git** muestra las ramas y el diff de Git, incluido el trabajo del usuario. Preparar un commit o una publicación crea un borrador de pedido para revisar antes de enviarlo.
- Los atajos escritos `/git`, `/cambios`, `/ajustes`, `/buscar` y `/compactar` abren sus paneles.

### Organización de conversaciones

- **Ctrl+N** inicia otro chat y **Ctrl+K** lleva a la búsqueda por título o carpeta. El botón de la esquina superior permite plegar la barra lateral.
- Cada proyecto muestra cinco conversaciones recientes, además de las fijadas y la activa. **Ver más** despliega el resto de los resultados cargados.
- Usá **···** junto a un chat o hacé clic derecho para fijarlo, cambiarle el nombre, archivarlo o eliminarlo. **Archivar** en esta barra lo oculta localmente en Forja. Abrí **Archivados** para restaurarlo. **Eliminar chat** pide confirmación y borra la conversación de OpenCode de forma permanente.
- En un chat nuevo podés elegir una sugerencia, editarla y enviarla cuando quieras. Usá **+ → Adjuntar archivos**. **Ctrl+O** abre una carpeta y **Ctrl+B** pliega la barra lateral. Con el editor vacío, **↑** recupera el último pedido. También podés arrastrarlos o pegar capturas. Para comandos y referencias propios de la interfaz original, elegí **Ajustes → Interfaz original de OpenCode**.
- En RTX 5070 Ti y 5080 de escritorio, elegí Qwen4 con Basalt y usá **+** para consultar capturas, fotos y PDF. La visión se activa al recibir imágenes con 96K o 128K. El modelo NVFP4 ya incluye el componente visual. Para aplicar la actualización, reiniciá la IA.
- Para registros extensos, pedí que lea el archivo del proyecto por partes. OpenCode puede recortar un mensaje muy largo. Cuando necesites cifras precisas de una tabla, pedí el desglose por fila y verificá los totales.

### Un solo chat en OpenCode

Pulsá **Preparar IA** para descargar el modelo seleccionado. Pulsá **Iniciar IA**. Forja comprueba la VRAM, carga el modelo seleccionado y abre OpenCode cuando el motor está listo. **Detener** libera la memoria de la IA. Pedile al modelo que planifique y, cuando quieras avanzar, que ejecute el plan en el mismo chat.

El reconocimiento usa [Whisper Large v3 Turbo Q5](https://huggingface.co/ggerganov/whisper.cpp) en CPU con [Whisper.net](https://github.com/sandrohanea/whisper.net). Al pulsar **Dictar mensaje** o **Charlar** por primera vez, confirmá la descarga de 574 MB. Tras verificarla, volvé a pulsar para hablar. Necesitás permiso de Windows para usar el micrófono, pero podés transcribir en español sin conexión ni paquetes de reconocimiento de Windows.

**Probar micrófono** muestra la transcripción en la configuración sin abrir OpenCode ni enviar el texto. **Dictar mensaje** deja el texto en el editor para que lo revises. **Charlar** inicia una conversación continua con la voz preparada. Forja envía cada turno automáticamente, apaga el micrófono mientras procesa el mensaje y vuelve a escuchar cuando termina de leer la respuesta. Con **Ninguno** o sin una voz preparada, se envía un solo mensaje y la respuesta queda en texto. Si ya hay un borrador o se detecta una repetición al final, revisá el texto antes de enviarlo.

Pulsá **Detener** para terminar la charla. También se detiene si cambiás de ventana o de conversación. Mientras esté activa y espere tu voz, Forja descarta los intervalos de silencio y sigue escuchando. Cada turno termina tras dos segundos de pausa o un máximo de 25 segundos de captura. El dictado individual y la prueba de micrófono se cancelan tras ocho segundos sin voz. El audio se procesa en memoria, sin guardarlo en disco ni enviarlo a servicios externos.

Para escuchar a la IA con **Estilo JARVIS**, pulsá **Probar voz** y confirmá la descarga inicial (unos 232 MB). [Pocket TTS de Kyutai](https://huggingface.co/kyutai/pocket-tts-without-voice-cloning) funciona sin conexión en la CPU, sin claves de API. Forja aplica una modulación electrónica moderada y dos ecos cortos a la voz Giovanni de Kyutai, disponible bajo [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/).

JARVIS sigue siendo la voz predeterminada. Elegí **Ninguno** si preferís recibir solo texto.

Para usar **Relator grave** o **Narradora cálida**, elegí la voz en **Voz de las respuestas** y pulsá **Probar voz**. Ambas comparten una descarga opcional de unos 2,3 GB con el motor, Python aislado y [Qwen3-TTS VoiceDesign 1.7B INT4](https://huggingface.co/eigami/qwen3-tts-voicedesign-onnx). Forja verifica los archivos y usa ONNX Runtime en CPU con seis hilos. El audio se reproduce por bloques mientras se genera. Durante la charla el motor permanece en memoria entre turnos y se libera al detenerla. La voz puede variar de una frase a otra.

Activá **Leer respuestas** para escuchar cada respuesta nueva cuando termina de generarse. **Silenciar ahora** interrumpe la lectura actual. La elección se guarda y la lectura se desactiva al cambiar de voz o cerrar el chat. Podés eliminar los archivos de Pocket TTS desde **Administrar almacenamiento**, junto con los demás componentes.

**La voz está desactivada en 128K** para reservar RAM. Para dictar, charlar o escuchar respuestas, detené la IA, elegí 96K o un contexto menor e iniciá la IA de nuevo.

Basalt admite 128K o 96K, con caché INT8, DFlash 2 de 8 borradores y una reserva habitual de 1.050 MiB de VRAM. Automático elige 128K desde 13.600 MiB libres y 96K entre 13.000 y 13.599 MiB. Entre 13.000 y 13.499 MiB, 96K usa una reserva de 1.536 MiB para reducir la caché de expertos en GPU. Este ajuste experimental también se aplica a 96K manual. Si fijás 128K, necesitás al menos 13.600 MiB libres.

El respaldo llama.cpp con MTP de 2 borradores usa 96K por defecto y ofrece **128K experimental** (131.072 tokens), con Flash Attention y caché KV Q8/Q8. A 128K requiere al menos 13.312 MiB de VRAM libre antes de iniciar. Forja comprueba que después del arranque queden al menos 512 MiB libres para otras aplicaciones.

En una RTX 5080 con video en el navegador, la prueba de 128K procesó 126.291 tokens de entrada, recuperó la marca de prueba y mantuvo 1.176 MiB de VRAM libre como mínimo. El pico de RAM física del motor fue de 14.654 MiB. La validación física en RTX 5070 Ti sigue pendiente.

Si usabas Qwen 27B con NInfer nativo, la aplicación pasa al perfil recomendado para tu placa y vuelve a pedirte que revises su licencia. Los archivos anteriores se conservan y podés administrar su espacio desde Forja.

Al arrancar, Forja consulta las versiones públicas en GitHub en segundo plano. La consulta funciona sin iniciar sesión y sin enviar tus chats. Si no hay conexión, podés seguir usando la aplicación y volver a consultar desde **Ayuda → Buscar actualizaciones**.

Cuando haya una versión compatible más reciente, aparecerá una flecha verde junto a tu nombre en el chat. Pulsala para descargar. El indicador muestra el progreso y la verificación con SHA-256. Cuando aparezca **Reiniciar** en azul, guardá tu trabajo y pulsalo para instalar. Forja vuelve a verificar el archivo, detiene la IA, actualiza en la misma carpeta y se abre automáticamente. Se conservan los modelos, chats, ajustes y la elección del acceso directo. La edición portable descarga un ZIP y requiere reemplazo manual.

En la edición portable, **Descargar portable** guarda el ZIP verificado y muestra cómo conservar la carpeta `datos`. El reemplazo del portable sigue siendo manual.

### Actualización a OpenCode 2

Forja usa OpenCode 2.7.0. Si falta el nuevo componente, pulsá **Preparar IA**. Al iniciar la IA por primera vez, Forja convierte una copia de los chats de OpenCode 1 y los incorpora al historial de la versión 2. Dejá espacio en el disco para esa copia temporal. La duración depende del tamaño del historial.

Se conservan los originales, los proyectos ocultos, los chats fijados y archivados y la última selección por carpeta. Si ya probaste la versión 2, tienen prioridad sus conversaciones y selecciones. Una interrupción permite reintentar al iniciar la IA. La migración no traslada autorizaciones de herramientas.

Para consultar el historial original, cerrá Forja e iniciala con la variable de entorno `FORJA_OPENCODE_V2=0`. Al quitarla volvés a la versión 2. La migración se hace una vez. Los cambios posteriores en cada versión se guardan por separado.

## Datos y diagnóstico

## Imágenes y animación (0.4.0 experimental)

Elegí **Imágenes y animación** en Modo de uso. No hace falta elegir un proyecto ni instalar Qwen de programación, OpenCode o Git. En **Modelos y descargas** elegí el generador con el motor detenido. El generador principal es **HiDream-O1 Full FP8** en todas las placas compatibles. En RTX 5070 Ti y 5080 podés elegir **Fibo 2.0 Dev INT8** como alternativa. El cambio conserva los archivos descargados. Cada generador requiere una aceptación independiente. Desmarcá **Incluir animaciones MP4 y GIF** si solo querés crear y editar imágenes, revisá las licencias y pulsá **Descargar y preparar**. Cuando termine, pulsá **Iniciar IA**.

**Fibo es solo para uso no comercial** bajo CC BY-NC 4.0. El paquete de unos 13,7 GB incluye el modelo, Qwen3-VL 4B INT8, el VAE y Real-ESRGAN x2plus. El motor se descarga aparte. Escribí tu pedido en español. Qwen3-VL lo convierte localmente a una descripción estructurada VGL. Para editar, indicá el cambio puntual. La galería permite revisar la descripción utilizada. Si el formato es inválido se usa una estructura mínima con tu pedido.

Fibo usa 50 pasos, CFG 5 y Euler. A 2048 × 2048 genera primero a 1024 × 1024 y amplía al doble. En imágenes de hasta 1.048.576 píxeles se omite el escalado. La reserva de 3,6 GiB de ComfyUI ayuda a mantener margen para Windows, que también depende de otras aplicaciones.

HiDream (8,07 GB) genera a resolución nativa con 50 pasos, CFG 5, DPM++ 2M SDE y suavizado de costuras. Para edición se recomiendan 2048 píxeles. Si usás una referencia, se elige un formato cercano a sus proporciones.

**Gemma 4 12B INT8** (12,06 GB) es opcional. Podés revisar y corregir su descripción antes de continuar. Con Fibo, VGL se prepara después de esa revisión y funciona también con Gemma desactivado.

Al iniciar, Forja muestra primero cuántos GB verificó y después el tiempo de arranque de ComfyUI. Si el arranque con DynamicVRAM falla o no responde en 3 minutos, Forja cierra su proceso e intenta una sola vez sin DynamicVRAM durante un máximo de 5 minutos. El respaldo puede tardar más en generar. Cancelar detiene el inicio sin disparar otro intento. El próximo inicio manual vuelve a probar el perfil normal. En **Diagnóstico y registros** buscá el par de archivos con la misma fecha y hora, terminados en `.err.log` y `-respaldo.err.log`.

En RTX 50, **LTX-2.5 Distilled NVFP4** viene seleccionado para animar. Revisá y aceptá la [licencia LTX-2.x](../licenses/visual/LTX-2.x-LICENSE.md), incluidas la sección 4 y el anexo A. Al compartir resultados de LTX, indicá claramente que se generaron con IA. Revisá especialmente las condiciones para entidades con ingresos anuales de al menos USD 10 millones y para productos que compitan directamente con Lightricks. Son unos 26,6 GB adicionales. Para reutilizar Wan 2.2, elegilo con el motor detenido en **Modelos y descargas**. Se conserva la elección y se descarga solo el perfil elegido. La RTX 3090 sigue con Wan GGUF.

Para convertir un personaje de anime en una foto, elegí **Editar**, adjuntá la imagen y escribí el pedido en la descripción. Por ejemplo, «Hacela una persona real. Mantené las pecas y la campera azul. Usá luz de ventana». Pulsá **Aplicar cambio**. Con HiDream y Gemma, el asistente describe los rasgos de la referencia y el generador reconstruye la fotografía desde el texto para evitar copiar los rasgos dibujados. El parecido puede variar. Revisá la descripción antes de generar. Con el asistente desactivado, HiDream usa directamente la referencia. En Fibo, Qwen3-VL analiza una vista previa local para describir los rasgos visibles y el generador recibe la referencia original.

Para **Animar**, elegí una imagen inicial y describí su movimiento. Usá **Automático** para adaptar el lienzo a sus proporciones sin franjas de relleno; los formatos fijos recortan el encuadre. Con LTX seleccioná **Cuadrada** para 960 × 960 nativo a 24 fps y 8 pasos. Empezá por 3 segundos. El MP4 admite audio y el GIF es mudo. En RTX 50, Forja interrumpe la animación si detecta menos de 768 MiB libres. Evitá abrir juegos mientras se genera el video porque el consumo puede variar entre controles. En Wan la opción **Más detalle** aumenta la resolución y es experimental: empezá con 3 segundos y comprobá memoria y tiempo. El tamaño real aparece debajo de los controles. Se conserva Wan A14B: NVFP4 normal/Sol experimental en RTX 50 y GGUF en 3090. El asistente puede preparar también la descripción del movimiento. El panel muestra la descarga exacta según tu placa y las opciones; lo descargado se reutiliza y los parciales se conservan al pausar.

Dev FP8/BF16 y Gemma E4B quedan en **Modelos anteriores**, con borrado individual en Administrar almacenamiento. Tus creaciones se conservan. La prueba física del perfil unificado está pendiente; no hay tiempos ni consumo garantizados. [Configuración y plan de pruebas](HIDREAM-MIGRACION.md).

## Ubicación de los datos

Desde 0.2.4 las instalaciones nuevas usan `%LOCALAPPDATA%\Programs\Forja 50` para el programa y `%LOCALAPPDATA%\Forja 50` para los datos (modelos en `models`). Al actualizar se reemplaza la carpeta predeterminada anterior por `Forja 50`; las ubicaciones personalizadas se conservan. Se reutilizan los datos anteriores en `%LOCALAPPDATA%\MiIALocal` si existen; no se mueven ni se vuelven a descargar. La portable guarda `app\datos`. Conservá esa carpeta al mover o actualizar la portable; los modelos importados de una ubicación externa dependen de esa ruta.

## Administrar almacenamiento y desinstalar

Con la IA detenida, abrí **Administrar almacenamiento**. Verás el espacio y las rutas de modelos, componentes, caché/descargas incompletas, conversaciones, ajustes y sesión de GitHub. Podés marcar categorías o usar **Seleccionar todo**; **Eliminar seleccionados** pide una confirmación con No como respuesta inicial. La eliminación es permanente. Borrar componentes permite descargarlos de nuevo; borrar parciales pierde ese progreso. Al borrar conversaciones o ajustes, Forja libera el navegador y reinicia la vista sin cerrar la aplicación. Si borraste ajustes, muestra los valores iniciales para preparar de nuevo la IA.

## Cambio de nombre de los paquetes

Desde 0.2.3 los paquetes se llaman `Forja-50-VERSION-Setup.exe` y `Forja-50-VERSION-Portable-win-x64.zip`, en el repositorio `RecknockT/Forja-50`. La aplicación conserva sus identificadores y AppId, y detecta la carpeta de datos anterior para mantener instalaciones existentes. El nuevo actualizador reconoce ambos nombres de paquetes y los dos nombres conocidos del repositorio.

Las versiones hasta 0.2.2 validaban de forma estricta la URL antigua; tras renombrar el repositorio pueden no detectar esta actualización. En ese caso instalá manualmente 0.2.3 una vez desde la publicación oficial. No hace falta borrar tus datos para actualizar.

Los archivos importados y sus carpetas se conservan. Se bloquea la limpieza de carpetas enlazadas, repositorios Git y la carpeta de proyecto seleccionada; también se conservan archivos desconocidos fuera de las carpetas administradas. Un modelo descargado en una ubicación personalizada aparece por su ruta exacta, sin borrar el resto de esa carpeta.

Al desinstalar con Setup, elegí si querés abrir esta misma limpieza antes de quitar el programa. **No** conserva los datos. **Sí** abre la selección y su confirmación; cerrar esa ventana conserva los datos restantes. La desinstalación silenciosa y las actualizaciones conservan los datos. La limpieza solo se abre si Forja no está ejecutándose.

**Diagnóstico y registros** abre los mensajes de la aplicación. Si falta WebView2 Runtime, instalalo desde la [página oficial de Microsoft](https://developer.microsoft.com/microsoft-edge/webview2/). Su preparación automática sigue pendiente.

El análisis de fuentes y la diferencia entre Windows nativo y WSL2 están en [NInfer en Windows](NINFER-WINDOWS.md).


## Correcciones 0.4.1

El asistente visual se carga en la GPU seleccionada aun con ahorro de memoria. Si no completa la preparación en cinco minutos, se detiene e informa cómo continuar; podés desactivar el asistente y usar tu descripción. El texto preparado se puede revisar antes de generar. Detener libera el proceso y sus modelos. La velocidad de esta corrección todavía requiere una nueva medición física.

Podés cerrar Administrar almacenamiento mientras calcula el espacio; eso cancela el cálculo y conserva los datos. Durante una eliminación confirmada, esperá a que termine. La desinstalación silenciosa conserva datos por diseño.

En Administrar almacenamiento, los modelos de programación y los de imágenes/animación aparecen en apartados separados. Cada modelo tiene una casilla propia: borrar uno no selecciona los demás. La confirmación enumera exactamente los elementos elegidos.

### Referencias con Gemma

En Crear imagen, activá el asistente y Buscar referencias en Wikipedia con Gemma. Escribí el pedido con naturalidad: por ejemplo «un bosque de noche con Frieren dibujada como anime de los 90». Gemma identifica el personaje y propone la consulta; Forja busca en Wikipedia, Gemma ordena las candidatas por título/dimensiones y después elegís la imagen. El estilo se conserva para generar; no se busca una serie concreta por pedir una estética general.

Podés forzar el nombre en Opciones de la referencia, elegir una imagen de tu PC o crear sin referencia. Editar y animar conservan la imagen elegida. La búsqueda agrega análisis local y requiere internet para Wikipedia; no da a Gemma navegación general ni envía imágenes locales. Si desactivás el asistente, la búsqueda vuelve a la detección simple de nombres.

## Verificación automática

Con la IA detenida podés desmarcar **Verificar y corregir cambios automáticamente**. Está activa de forma predeterminada en OpenCode 2. Dejá abierto el chat mientras trabaja. Si querés omitirla en un pedido, escribí «sin pruebas».

Después de editar con las herramientas de archivos, Forja busca una prueba local reconocida y su código de salida. Si falta, solicita una verificación. Si falla, pide hasta dos correcciones en el mismo chat y que se repita el comando en la misma carpeta. Se mantienen los permisos elegidos. Un rechazo interrumpe el ciclo.

Si el recuento de fallos empeora, se pide al agente deshacer solo sus cambios posteriores al mejor resultado y volver a comprobarlo. Esto no crea copias de seguridad. Revisá el diagnóstico y los cambios antes de publicarlos. Una prueba exitosa solo cubre lo que se ejecutó.
