# Forja 50 · Mapa del repositorio

[Auditoría de Forja 0.5.60 y prioridades](AUDITORIA-060.md) · [Memoria de Ajax durante la suspensión](ajax-suspension-060.csv)

[Optimización de Forja · Etapas A a F](ETAPAS-AF-060.md)

[Asistente personal, programación y multimedia · Etapas H a K](ETAPAS-HK-061.md)

[Ajax personal · Memoria, agenda, voz, equipo y actualizaciones oficiales](AJAX-PERSONAL.md)

[Optimización U–Z · Ajax, recursos, Glimmer y recuperación](AJAX-UZ.md)

[Forja 50 AMD experimental · Ajax y Gromi con Vulkan](AMD.md)

[Ajax · Etapa A](AJAX-ETAPA-A.md) · [Tiempos y memoria por ronda](ajax-etapa-a.csv)

[Ajax · Etapa B](AJAX-ETAPA-B.md)

[Ajax · Etapa C en evaluación](AJAX-ETAPA-C.md)

[Ajax · Etapas C y D sin Warzone](AJAX-ETAPAS-CD.md) · [Mediciones por turno](ajax-etapas-cd.csv)

[Forja 50 0.5.42-dev](RELEASE-0542.md) · [Caché e imágenes](cache-muse-8829.csv) · [Código largo](glimmer-cache-largo-8829.csv) · [Basalt oficial](qwen-oficial-012.csv)

**Glimmer en 0.5.41-dev** · [Decisión y reproducción](GLIMMER-0541.md) · [Ediciones](ediciones-glimmer-0541.csv) · [Código largo](atencion-mixta-5080.csv) · [Controles](atencion-mixta-controles.csv) · [Chat](atencion-mixta-chat.csv) · [Referencia del chat](glimmer-auditoria-chat.csv)

**Glimmer en Setup y portable** · [Perfil público y verificación](GLIMMER-PUBLICO.md) · [Integración en el empaquetado](../scripts/Integrar-Glimmer.ps1) · [Avisos](../licenses/glimmer/NOTICE.md)

**Glimmer en Setup y portable · 0.5.39-dev** · [Resultados de visión](GLIMMER-PUBLICO.md) · [Mediciones](glimmer-publico-0539.csv) · [Verificador](../scripts/resumir_glimmer_publico.py)

**Glimmer base y corrección en 0.5.40-dev** · [Diagnóstico de memoria](GLIMMER-BASE.md) · [Mediciones](glimmer-base.csv) · [Control original](../scripts/preparar_muse_base.py) · [Verificación](../scripts/comparar_glimmer_base.py)

**Modelos según la placa** · [Selector de programación](../src/MiIALocal.Desktop/MainWindow.Models.cs) · [RTX 4080 experimental y pruebas](RTX4080.md) · [Verificación de perfiles](../scripts/Verificar-Perfiles.ps1)

**Inicio de desarrollo en RTX 50** · [Glimmer en alto y Qwen4 rápido](MUSE-WINDOWS.md#selector-de-desarrollo) · [Selección](../src/MiIALocal.Desktop/MainWindow.Glimmer.cs) · [Pruebas de perfiles en SmokeGpuProfiles](../src/MiIALocal.Desktop/MainWindow.xaml.cs)

**Comparación en alto** · [Glimmer con RAM y Qwen4](GLIMMER-QWEN-RAM.md) · [Correcciones](ram-correcciones-5080.csv) · [Texto](ram-texto-5080.csv) · [Herramientas](ram-herramientas-5080.csv) · [Visión](ram-vision-5080.csv) · [Regiones](ram-regiones-5080.csv) · [Frío](ram-frio-5080.csv)

**RAM de Glimmer** · [Checkpoints, conversaciones e imágenes](GLIMMER-RAM.md) · [Mediciones por turno](glimmer-ram.csv)

**Glimmer tras 0.5.37** · [Reutilización de código y regiones 4K](GLIMMER-REUTILIZACION.md) · [Tiempos de código](glimmer-reutilizacion.csv) · [Tiempos 4K](glimmer-regiones.csv)

**Visión adaptativa** · [Glimmer con 1536 celdas y Qwen4](VISION-ADAPTATIVA.md) · [VRAM y precisión por caso](vision-adaptativa.csv)

**Lectura de imágenes** · [Interpretación, prefijos y texto pequeño](VISION-LECTURA.md) · [Resultados por pedido](vision-lectura.csv)

**Comparación vigente en RTX 5080** · [Ambos motores en el mismo SSD](SSD-5080.md) · [Frío y visión](ssd-frio-5080.csv) · [Texto y caché](ssd-texto-5080.csv) · [Herramientas](ssd-herramientas-5080.csv) · [Correcciones](ssd-correcciones-5080.csv)

**Visión de Glimmer** · [Preparación al adjuntar y validación del selector](GLIMMER-PREPARACION.md) · [14 sesiones de chat](glimmer-preparacion-5080.csv)

**Optimización continua detenida.** Última prueba puntual de [tiempo hasta resolver con correcciones](TIEMPO-CORRECTO.md) y [datos por intento](tiempo-correcto-5080.csv). Comparación previa de [Qwen4 y Glimmer en alto](ALTO-5080.md) con resultados de [texto](alto-texto-5080.csv), [herramientas](alto-herramientas-5080.csv) y [chat con imágenes](alto-chat-5080.csv). Consultá también la [revisión previa](REVISION-2026-12-31.md) y el [historial de optimización](OPTIMIZACION.md).

[Reglas](../AGENTS.md) · [Guía para agentes](../CLAUDE.md) · [Producto y compilación](../README.md) · [Manual de uso](PRIMEROS-PASOS.md)

**Para cambiar algo**, buscá el área en [Código y pruebas](#código-y-pruebas). **Para comprobarlo**, consultá [Cómo ejecutar](#cómo-ejecutar). **Para saber qué se midió**, saltá a [Resultados](#resultados). Los informes son fotografías de una versión. Para resolver discrepancias comprobá la revisión y el perfil en el código.

## Código y pruebas

Rutas relativas a [Core](../src/MiIALocal.Core), [Desktop](../src/MiIALocal.Desktop) y [pruebas .NET](../tests/MiIALocal.Tests). Usá los nombres de archivo y símbolos como términos de búsqueda. `MainWindow.xaml.cs`, `Program.cs`, `VisualTests.cs`, `VisualPane.cs` y [ESTADO](ESTADO.md) son extensos. Abrí solo la sección relevante.

| Área | Dónde empezar y qué revisar junto | Pruebas relacionadas |
|---|---|---|
| Inicio, ajustes y versiones | Desktop `App.xaml.cs`, `MainWindow.xaml` y sus parciales → Core [Configuration.cs](../src/MiIALocal.Core/Configuration.cs), `Updates.cs` | `Program.cs`, [configuración](../scripts/Verificar-Configuracion.ps1), [modos](../scripts/Verificar-Modos.ps1) |
| Placa, contexto y memoria | `Hardware.cs` → [GpuProfiles.cs](../src/MiIALocal.Core/GpuProfiles.cs) → `BasaltProfile`, `QwenPlannerProfile`, `InklingProfile` o `PolyStrataProfile`. Revisar `MainWindow.Profile.cs` y `MainWindow.Memory.cs` | `Rtx3090Tests.cs`, [perfiles](../scripts/Verificar-Perfiles.ps1), `ContextProbe.cs` en Core y en pruebas |
| Arranque y cierre de IA | [RuntimeSupervisor.cs](../src/MiIALocal.Core/RuntimeSupervisor.cs), `OwnedProcess.cs`, `EngineTuning.cs` → `OpenCodeStartup.cs` | `Program.cs`, `Integration.cs`, [cierre](../scripts/Verificar-Cierre.ps1) |
| Razonamiento y herramientas | `LaunchBasalt` → [basalt_chat.py](../src/MiIALocal.Core/basalt_chat.py) (`selected_profile`, `generate`), `AgentConfiguration.cs`, `AgentSessions.cs` | [Cambio de nivel](../tests/basalt_reasoning_test.py), `Program.cs` |
| Chat, proyectos e historial | Desktop [Workspace](../src/MiIALocal.Desktop/Workspace) y `MainWindow.Chats.cs`, `MainWindow.ChatActions.cs` → Core `ChatHistory.cs`, `ChatMigration.cs`, `ChatPreload.cs` | [Historial web](../tests/chat-history.cjs), `Program.cs`, `MainWindow.PreloadTests.cs` |
| GitHub, descargas y limpieza | `GitHubConnection.cs`, `Downloads.cs`, `ModelIntegrity.cs`, `PreparationStorage.cs`, `StorageCleanup.cs` y `StorageWindow.cs` | `GitHubTests.cs`, `DownloadTests.cs`, `StorageCleanupTests.cs`, [cuenta](../scripts/Verificar-CuentaYLimpieza.ps1), [almacenamiento](../scripts/Verificar-Almacenamiento.ps1), [origen de los datos de prueba](../tests/Fixtures/README.md) |
| Gromi y Forjita | `MainWindow.Gromi.cs` → `GromiBridge.cs`, `GromiLight.cs`, `GromiGame*.cs`, `GromiVision.cs`, `Scoreboard.cs`. Ver [conector Forjita](../src/Forjita/README.md) | [GromiTests.cs](../tests/MiIALocal.Tests/GromiTests.cs), opción `--gromi` |
| Voz y dictado | `LocalDictation.cs`, `ReplySpeech.cs`, `qwen_voice.py` → `VoiceTurn.cs`, `PocketVoice.cs`, `QwenVoice*.cs` | Buscar `Voice` en `Program.cs` y revisar el límite de contexto en el [manual](PRIMEROS-PASOS.md) |
| Imágenes y video | `VisualPane.cs` → `VisualModels.cs`, `VisualProvisioner.cs`, `VisualRuntime.cs`, `VisualWorkflows.cs`, `FiboWorkflows.cs`, `VisualAnimation.cs` | `VisualTests.cs`, [puente](../tests/visual_bridge_test.py), [Wan](../tests/wan_stage_test.py), [contratos](../tests/visual_contract_test.py) y [exportación](../tests/visual_video_export_test.py) |
| Distribución | [Compilación](../scripts/Compilar.ps1), [instalador](../installer), [CI Windows](../.github/workflows/windows.yml), [CI nativa](../.github/workflows/native-engine.yml), [licencias](../licenses) | [Instalador](../scripts/Verificar-Instalador.ps1), [motor nativo](../scripts/Verificar-Motor-Nativo.ps1) |
| Glimmer experimental | [Parche de Muse](../build/muse-windows.patch) y [compilación](../scripts/Compilar-Muse.ps1). Buscar `Engine::prefill`, `resize_kv`, `reasoning_strength` | [Comparador](../scripts/comparar_muse.py), [proyectos](../scripts/muse_proyectos.py), [sesiones](../scripts/muse_sesiones.py), [código largo](../scripts/muse_codigo.py), [caché](../scripts/muse_kv.py) |

## Cómo ejecutar

Desde la raíz en PowerShell, con las herramientas ya disponibles. Elegí el bloque correspondiente al cambio.

Para comprobar los enlaces locales de entrada y la cobertura de informes y CSV, ejecutá [Verificar-Mapa.ps1](../scripts/Verificar-Mapa.ps1) con PowerShell 7. La comprobación omite los fragmentos de sección y las URL externas.

```powershell
# Compilar y ejecutar las comprobaciones de desarrollo con el SDK local
./scripts/Compilar.ps1

# Repetir solo la suite .NET tras compilar Release
./.tools/dotnet/dotnet.exe run --project tests/MiIALocal.Tests -c Release --no-build

# Ejecutar solo el grupo de Gromi
./.tools/dotnet/dotnet.exe run --project tests/MiIALocal.Tests -c Release --no-build -- --gromi
```

El [ejecutable de pruebas](../tests/MiIALocal.Tests/Program.cs) selecciona grupos por argumentos. La compilación también verifica la aplicación de escritorio. Si está definido `FORJA_TEST_PYTHON`, añade el puente visual y las etapas de Wan. La verificación del instalador pertenece al flujo de publicación.

```powershell
# Adaptador de razonamiento y pruebas del comparador sin cargar pesos
python -B tests/basalt_reasoning_test.py
python -B -m unittest discover -s tests -p 'test_*muse*.py'
```

Para el historial, `node tests/chat-history.cjs <ruta-a-opencode.exe>` requiere `jsdom` y el ejecutable local. Los contratos visuales y la exportación requieren componentes de ComfyUI. Los ensayos con modelos y GPU tienen requisitos y pasos propios en cada informe. Revisá los argumentos y la carpeta de datos antes de iniciarlos.

## Resultados

**Empezá por el [estado de optimización y las pruebas pendientes](OPTIMIZACION.md).** La prioridad es 96K y 128K. Los contextos de 192K y 256K quedan para el final.
El [CSV de atención temporal de Glimmer](muse-atencion-5080.csv) separa lectura y generación en 96K y 128K con y sin el límite experimental de 96 MiB.
El [ensayo de KV durante la generación](muse-kv-diario-5080.csv) compara la reserva de 190 y 144 MiB con el [consolidador de resultados](../scripts/resumir_kv_diario.py) y la [segunda tanda de 128K](muse-kv-diario-128-r2.csv).

### Decisiones vigentes y comparaciones de motores

[Herramientas e imágenes en 128K con perfiles diarios](perfil-diario-128.csv) · [Interpretación y límite de muestreo](OPTIMIZACION.md#evidencia-y-pruebas).
[Repetición en 128K con la clase de memoria explícita](perfil-clase-128.csv) · [Consolidador de lectura y visión](../scripts/resumir_perfil_diario.py).
[Control en 96K con clase explícita y dos configuraciones de visión de Glimmer](perfil-clase-96.csv).
[Lecturas y visión en 96K con la clave spec explícita, caché y DFlash](perfil-spec-96.csv).
Comparación con refuerzo de formato en las lecturas en [96K](perfil-estricto-96.csv) y [128K](perfil-estricto-128.csv).
Repetición intercalada e inmediata con una o dos copias KV en RAM en [96K](prefijos-96.csv) y [128K](prefijos-128.csv).
[Ediciones largas de Glimmer con una lectura corta intercalada en 96K y 128K](muse-intercalada.csv).
[Glimmer en alto con la pregunta antes o después de dos archivos](muse-orden-lectura.csv).
[Glimmer en alto con la consigna antes o después del código en 96K y 128K](muse-orden-edicion.csv).
[Glimmer con cambios en el código antes y después del prefijo guardado](muse-cambio-prefijo.csv).
Basalt con 768 MiB de caché de conversaciones en [96K](basalt-ram768-96.csv) y [128K](basalt-ram768-128.csv).
Basalt con un mínimo de 1.024 tokens por conversación guardada en [96K](basalt-rammin-96.csv) y [128K](basalt-rammin-128.csv).
Basalt con un límite de 256 MiB para checkpoints en [96K](basalt-ck256-96.csv) y [128K](basalt-ck256-128.csv).
Basalt con 512 frente a 768 MiB para conversaciones en [96K](basalt-ram512-96.csv) y [128K](basalt-ram512-128.csv).
Repetición en orden inverso con 512 MiB en [96K](basalt-inversa-96.csv) y [128K](basalt-inversa-128.csv).
Basalt con 512 MiB para conversaciones y 256 MiB para checkpoints en [96K](basalt-combo512-96.csv) y [128K](basalt-combo512-128.csv).
[Visión bajo demanda en Basalt 0.12](BASALT-VISION.md) · [Parche de laboratorio](../build/basalt-0.12-vision-diferida.patch) · Controles de texto en [96K](basalt-sinvision-96.csv) y [128K](basalt-sinvision-128.csv).
[Ciclo de carga, liberación y recarga de visión en 128K](basalt-vision-diferida-128.csv) · Comparación de representaciones visuales en [96K](basalt-vision-diferida-96.csv) y [128K](basalt-vision-vectores-128.csv).

[Formato estructurado en 96K](basalt-vision-esquema-96.csv) y [128K](basalt-vision-esquema-128.csv). [Retorno al código con caché en 96K](basalt-vision-cache-96.csv) y [128K](basalt-vision-cache-128.csv). [Tres variantes con 7 GiB para expertos en 96K](basalt-vision-7g-96.csv) y [128K](basalt-vision-7g-128.csv). [Repetición inversa en 96K](basalt-vision-7g-inversa-96.csv) y [128K](basalt-vision-7g-inversa-128.csv).
[Glimmer en 128K, bloques visuales y espacio de trabajo de cuBLAS](muse-vision-bloques-128.csv) · [Resultados y límites](OPTIMIZACION.md#bloques-visuales-en-128k).
Glimmer con reutilización de memoria visual en [96K](muse-vision-reuso-96.csv) y [128K](muse-vision-reuso-128.csv) · [Parche experimental del codificador](../build/muse-vision-reuse.patch).
Repetición en orden inverso del ensayo de memoria visual en [96K](muse-vision-inversa-96.csv) y [128K](muse-vision-inversa-128.csv).
[Imágenes entre ediciones largas de Glimmer](muse-vision-larga.csv) · [Repetición en 128K](muse-vision-larga-128-r2.csv) · Liberación de cuBLAS en [96K](muse-vision-handle-96.csv) y [128K](muse-vision-handle-128.csv) · [Reapertura con imagen nueva en 96K](muse-reapertura-96.csv) y [128K](muse-reapertura-128.csv) · [Preparar código en tres resoluciones](../scripts/Preparar-CapturasCodigo.ps1) · [Resultados de resoluciones en 96K](muse-resoluciones-96.csv) y [128K](muse-resoluciones-128.csv) · [Carga de visión en Basalt y control de texto](OPTIMIZACION.md#carga-de-visión-en-basalt).

En 96K, ver la [comparación de Qwen4 estándar en Basalt 0.10 y 0.12 ajustada](basalt-012-5080/serie-96k.csv) y la [segunda tanda en orden inverso](basalt-012-5080/serie-96k-r2.csv).

Para retomar la optimización de Qwen4, consultá el [seguimiento de Basalt 0.12](basalt-012-5080/SEGUIMIENTO.md) y la [comparación con 91.000 tokens de código](basalt-012-5080/codigo91.csv).
La [serie de DFlash, checkpoints y lectura inicial](basalt-012-5080/serie-basalt.csv) compara ocho configuraciones con el [plan de 91K](../scripts/plan_basalt91.json), la [repetición en orden inverso](basalt-012-5080/serie-basalt-r2.csv) y el [consolidador de Basalt](../scripts/resumir_serie_basalt.py).
El [control de lectura con herramientas](../scripts/basalt_herramientas.py) compara el formato JSON, los valores, la caché y el tiempo por episodio. Ver [resultados](basalt-012-5080/herramientas.csv) y [consolidador](../scripts/resumir_basalt_herramientas.py).

| Pregunta | Informe y datos |
|---|---|
| ¿Qué motor usa cada placa? | [Qwen4 y Basalt en RTX 50](BASALT.md) · [KVMem en RTX 3090](RTX3090.md) · [Actualizaciones y decisión de conservar Basalt 0.10.0](ACTUALIZACIONES-2026-12-30.md) · [CSV](ACTUALIZACIONES-2026-12-30.csv) |
| ¿Cómo cambia el razonamiento de Qwen4? | [Niveles y presupuestos por turno](QWEN4-RAZONAMIENTO.md) · [CSV](QWEN4-RAZONAMIENTO.csv) |
| ¿Qué se comparó antes? | [Basalt del 28](BASALT-2026-12-28.md) · [CSV](BASALT-2026-12-28.csv) · [integración del 29](BASALT-2026-12-29.md) · [chat 0.10 y 0.11](BASALT-CHAT-5080.md) · [MTP y DFlash](BASALT-MTP-5080.md) · [generación](BASALT-MTP-5080.csv) · [lectura](BASALT-MTP-LECTURA.csv) |
| ¿Dónde están las 36 corridas de Basalt 0.12? | [Resumen](basalt-012-5080/README.md) · [expertos](basalt-012-5080/RESULTADOS.md) · [prefijos](basalt-012-5080/PRUEBAS.md) · [ventanas](basalt-012-5080/DFLASH.md) · [transferencias](basalt-012-5080/GPU.md). Cada serie enlaza su JSON. |

### Motores de desarrollo en el chat

Liberación temporal de anillos de DFlash en Glimmer [96K](muse-anillos-96.csv) · [128K](muse-anillos-128.csv) · [Parche experimental](../build/muse-draft-vision.patch).
Pruebas de anillos en el chat de desarrollo [96K](chat-anillos-96.csv) · [128K](chat-anillos-128.csv).
Repetición de lectura y visión de Qwen4 en [96K](chat-basalt-repeticion-96.csv) y [128K](chat-basalt-repeticion-128.csv).
Lectura y dos lotes visuales de Qwen4, presupuestos de expertos y compromiso de Windows en [96K](chat-basalt-codigo-96.csv) y [128K](chat-basalt-codigo-128.csv).
[Último ensayo de Basalt 0.12 a 96K con 6,25 GiB para expertos](chat-basalt-625-96.csv).
[Glimmer alto en 128K con lectura fija, interfaz y código en imágenes](chat-glimmer-codigo-128.csv).
Glimmer con ejemplos directos y dos lotes visuales en [96K](chat-glimmer-directos-96.csv) y [128K](chat-glimmer-directos-128.csv).
Qwen4 con 91.000 tokens y presupuestos de 6 y 7 GiB en [96K](basalt-012-5080/serie-6g-96.csv) y [128K](basalt-012-5080/serie-6g-128.csv).

Control, parche y repetición en orden inverso con RAM residente [96K](chat-anillos-abba-96.csv) · [128K](chat-anillos-abba-128.csv).
Lectura fija en el chat con Glimmer y capturas en [96K](chat-anillos-fijo-96.csv) y [128K](chat-anillos-fijo-128.csv).

Lectura y tres capturas con agente en [96K](chat-vision-96.csv) y [128K](chat-vision-128.csv) · [Resumen de las sesiones de prueba](../scripts/resumir_chat_vision.py) · [Evaluación del formato y el contenido](MUSE-WINDOWS.md#prueba-del-chat-con-herramientas).

[Lectura real en el chat a 96K](chat-lectura-96.csv) · [Protocolo de solo lectura](MUSE-WINDOWS.md#prueba-del-chat-con-herramientas) · [Ejecutor de Windows](../scripts/Verificar-LecturaChat.ps1).

Lectura en bloques de 16K con Qwen4 en [96K](basalt-012-5080/lectura-16k-96.csv) y [128K](basalt-012-5080/lectura-16k-128.csv) · [Velocidad y fallos de formato](basalt-012-5080/SEGUIMIENTO.md#bloques-de-lectura-de-16k).

Glimmer recompilado con código e imágenes en [96K](muse-desarrollo-96.csv) y [128K](muse-desarrollo-128.csv) · [Método y memoria en la RTX 5080](MUSE-WINDOWS.md#comprobación-del-servidor-de-desarrollo).

[Qwen4 en 128K con orden invertido](basalt-012-5080/serie-7g-128-repeticion.csv) incluye las dos tandas válidas, uso de memoria, tokens de entrada y controles de edición.

[Selector y requisitos](MUSE-WINDOWS.md#selector-de-desarrollo) · [Compilación optimizada](../build/muse-optimized.cmake) · [Pruebas de perfiles](../tests/MiIALocal.Tests/DevelopmentEngineTests.cs).
Qwen4 con 91.000 tokens y presupuesto de 7 GiB en 0.12 frente a 0.10 instalada, en [96K](basalt-012-5080/serie-7g-96.csv) y [128K](basalt-012-5080/serie-7g-128.csv). Ver [interpretación y reproducción](basalt-012-5080/SEGUIMIENTO.md#serie-mixta-con-91000-tokens).

### Glimmer frente a Qwen4 en la RTX 5080

Leé primero el ensayo que corresponde a la tarea. Las distintas versiones del port cambiaron la visión y la gestión de memoria.

| Alcance | Evidencia |
|---|---|
| Consumo al cargar, editar y analizar imágenes | [RAM, VRAM y potencia de la placa](MUSE-MEMORIA.md) · [CSV por fase](muse-memoria-5080.csv) |
| Traslado de dos tablas a RAM | [Decisión y reproducción](MUSE-MEMORIA.md#tablas-del-borrador-trasladadas-a-ram) · [CSV de Glimmer](muse-ram-5080.csv) |
| Alto predeterminado en Glimmer | [Configuración y prueba](MUSE-KV.md#elección-del-razonamiento-de-glimmer) · [CSV de alto](muse-alto-5080.csv) |
| Glimmer optimizado, caché KV automática y alto predeterminado | [Política y ensayo en la 5080](MUSE-MEMORIA.md#caché-kv-en-ram-con-razonamiento-alto) · [Mediciones](muse-kv-ram-5080.csv) · [Control de regresión](../tests/test_memoria_muse.py) |
| Contexto de Glimmer de 96K a 256K | [Opciones y umbrales](MUSE-MEMORIA.md#contexto-de-glimmer) · [Panel de desarrollo](../src/MiIALocal.Desktop/MainWindow.Glimmer.cs) · [Selector independiente](../scripts/Iniciar-Glimmer.ps1) |
| Caché KV y niveles de razonamiento | [Glimmer de low a xhigh y Qwen4 estándar](MUSE-KV.md) · [CSV](muse-kv-5080.csv). Separa lectura inicial, repetición y cambios en el código. |
| 91.000 tokens de código, auditoría y edición | [Contextos de 96K y 128K](MUSE-CODIGO.md) · [14 solicitudes](muse-codigo-5080.csv). Distingue texto idéntico de cantidad comparable de tokens. |
| Imágenes y memoria | [Visión CUDA y KV dinámica](MUSE-CUDA.md). La recuperación de un identificador con 91.175 tokens es una prueba distinta de las dos tareas de código. |
| Agente, herramientas y repositorios | [Sesiones completas](MUSE-SESIONES.md) · [CSV](muse-sesiones-5080.csv) · [ensayo inicial de proyectos](MUSE-PROYECTOS.md) · [CSV](muse-proyectos-5080.csv) |
| Programación y razonamiento máximo | [xhigh](MUSE-XHIGH.md) · [96 respuestas](muse-qwen4-xhigh-5080.csv). Se repitieron 16 problemas tres veces por modelo. |
| Port inicial y reproducción | [Windows nativo](MUSE-WINDOWS.md) · [60 respuestas](muse-qwen4-5080.csv) |

### Gromi y creación visual

- [Chat y visión bajo demanda](GROMI-CHAT.md) · [perfil adaptativo](GROMI-ADAPTATIVO.md) y [CSV](GROMI-ADAPTATIVO.csv) · [chat frente a FPS](GROMI-RENDIMIENTO.md) y [CSV](GROMI-FPS.csv).
- [Animación Wan en 5080](WAN-BENCHMARK-RTX5080.md) · [procedimiento](../scripts/wan-benchmark/README.md) · [migración HiDream](HIDREAM-MIGRACION.md) · [referencias y calidad](REFERENCIAS-Y-CALIDAD.md).

### Historial y propuestas

- [Estado por versión](ESTADO.md) · [revisión 0.5.3](REVISION-0.5.3.md) · [revisión de octubre](REVISION-2026-10-21.md) · [contexto antiguo de 32K y 64K](CONTEXTO.md) · [NInfer en Windows](NINFER-WINDOWS.md).
- [Plan de producto](PLAN.md) · [modos de programación y creación](PLAN-MODOS-PROGRAMACION-Y-CREACION.md) · [selección visual inicial](SELECCION-MODELOS-VISUALES-2026-10-21.md).

Al agregar una serie, enlazá el informe y los datos desde la fila correspondiente. Conservá la revisión, el equipo, el procedimiento y los límites de la prueba en el informe para evitar que dos copias de los resultados diverjan.
