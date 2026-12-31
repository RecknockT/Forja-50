![Forja 50](src/MiIALocal.Desktop/Assets/logo.png)

# Forja 50

En desarrollo, el [selector de motores](docs/MUSE-WINDOWS.md#selector-de-desarrollo) elige Glimmer optimizado en alto cuando está disponible en el perfil recomendado de RTX 50. Usá 128K para programación o 96K para ahorrar VRAM. Qwen4 con Basalt 0.10 es la alternativa rápida y sigue siendo el predeterminado del instalador. Basalt 0.12 permanece experimental.

[Mapa de código, documentación y pruebas](docs/MAP.md) · [Guía para agentes](AGENTS.md)

[Comparación en el mismo SSD con RTX 5080, 96K y 128K](docs/SSD-5080.md)

[Permisos, proyectos, historial e instrucciones para todos los chats](docs/PRIMEROS-PASOS.md#permisos-proyectos-e-instrucciones)

Aplicación de Windows 11 para trabajar con archivos, terminal y Git usando IA local. RTX 4080, RTX 5070 Ti y RTX 5080 de escritorio (16 GB), o RTX 3090 (24 GB), con 32 GB de RAM.

La [RTX 4080 de escritorio](docs/RTX4080.md) tiene un perfil experimental de programación con Qwen Swift a 64K y Qwen4 con llama.cpp como alternativa. Forja filtra el selector según la placa. **Mostrar modelos avanzados** permite ver los respaldos técnicos de RTX 50.

La versión en desarrollo ofrece Programación con Inkling o Qwen, [OpenCode 2.7.0 con migración del historial](docs/PRIMEROS-PASOS.md#actualización-a-opencode-2) y Git. En RTX 50 el perfil principal es Qwen4 NVFP4 con Basalt y DFlash 2. En RTX 3090 se usa Qwen4 GSQ-RCO IQ3_XXS con KVMem PolyStrata sm86. Como alternativa podés elegir Inkling 2 Mini en RTX 50 o Swift en la RTX 3090. **Iniciar IA** carga el modelo seleccionado antes de abrir OpenCode. El modelo elegido planifica y ejecuta desde un único chat. En 128K la voz queda desactivada para reservar RAM. Con un contexto menor admite dictado local con Whisper en CPU por turnos y lectura de respuestas con Estilo JARVIS por defecto o dos voces opcionales de Qwen3-TTS en CPU. [Configuración de voz](docs/PRIMEROS-PASOS.md#un-solo-chat-en-opencode). El modo independiente de Imágenes y animación incluye ComfyUI administrado, HiDream-O1 Full FP8 como generador principal, Fibo 2.0 Dev INT8 como alternativa con VGL automático y Real-ESRGAN ×2 en las RTX 50 (solo uso no comercial, [CC BY-NC 4.0](licenses/visual/CC-BY-NC-4.0.txt)), Gemma 4 12B INT8 como asistente opcional, [LTX-2.5 Distilled NVFP4](licenses/visual/LTX-2.x-LICENSE.md) como animador principal en RTX 50 y Wan 2.2 A14B como alternativa (NVFP4 normal/Sol en RTX 50, GGUF Q4_K_S + LightX2V en RTX 3090). Incluye edición con la imagen seleccionada, historial, exportación PNG/MP4/GIF y descargas verificadas. Wan A14B se probó físicamente en RTX 5080. Las pruebas físicas de 5070 Ti y 3090 siguen pendientes. Setup y portable no contienen pesos de IA.

**Administrar almacenamiento** permite eliminar modelos, componentes, caché, conversaciones y ajustes, mostrando rutas y espacio y pidiendo confirmación. El desinstalador ofrece la misma limpieza opcional; conservar datos es la opción inicial. Los archivos importados, los proyectos y los repositorios Git quedan protegidos. Ver [limpieza y desinstalación](docs/PRIMEROS-PASOS.md#administrar-almacenamiento-y-desinstalar).

## Perfiles por placa

En RTX 50, Qwen4 con Basalt a 96K y 128K requiere **19 GiB de RAM libre (19.456 MiB) y un mínimo de 13.000 MiB de VRAM libre para 96K o 13.600 MiB para 128K**. Los demás motores de programación conservan el mínimo de 15.000 MiB de RAM libre. Los contextos experimentales de 192K y 256K requieren 36 GiB libres. Este control se aplica antes de cargar el modelo y no interrumpe una sesión activa.

| Ajuste inicial | RTX 5080 | RTX 5070 Ti | RTX 3090 | RTX 4080 |
| --- | --- | --- | --- | --- |
| Motor | Basalt 0.10.0 | Basalt 0.10.0 | KVMem 0.20.poly2 sm86 | KVMem 0.19.1 sm89 |
| Modelo | Qwen4 NVFP4 | Qwen4 NVFP4 | Qwen4 GSQ-RCO IQ3_XXS | Qwen Swift 1.5 |
| Contexto | 96K o 128K | 96K o 128K | 96K o 128K | 64K inicial, 32K opcional |
| Historial / KV en GPU | KV completo | KV completo | 65.536 seleccionados + 8.192 de reserva | 24.576 seleccionados + 8.192 de reserva |
| Caché KV | INT8 | INT8 | Q8 con recuperación en RAM | rk8v4 con recuperación en RAM |
| Decodificación especulativa | DFlash 2 · 8 borradores | DFlash 2 · 8 borradores | MTP · 3 borradores | MTP · 3 borradores |
| Validación física del perfil | RTX 5080 | Pendiente | Pendiente | Pendiente |

Con Qwen4 en el motor principal, **Automático** elige 96K o 128K según la VRAM libre antes de iniciar. En RTX 3090 usa 128K desde 20.000 MiB y 96K entre 18.500 y 19.999 MiB. En RTX 50 usa 128K desde 13.600 MiB de VRAM libre y 96K entre 13.000 y 13.599 MiB. Con 13.000 a 13.499 MiB, el perfil experimental de 96K aumenta la reserva de 1.050 a 1.536 MiB para que Basalt asigne menos VRAM a la caché de expertos. Puede aumentar el consumo de RAM o bajar la velocidad. Estos mínimos de inicio aún requieren validación física. Podés fijar cualquiera de los dos. [Umbrales, pruebas de calidad y evaluación de alternativas](docs/REVISION-0.5.3.md). [Pruebas de memoria con OpenCode y voz](docs/BASALT.md). El respaldo seleccionable usa llama.cpp b13581 con MTP de 2 borradores y Qwen4 GSQ-RCO IQ3_XXS con su tabla Q8. Cada motor necesita su propio modelo. Inkling 2 Mini con DSpark queda como alternativa seleccionable, con 64K predeterminados. Las selecciones manuales y los archivos descargados se conservan.

En la 3090 se selecciona KVMem automáticamente y se deshabilita el motor exclusivo de RTX 50. Sus 128K emplean recuperación de historial; no equivalen a atender todos los tokens a la vez en GPU. Podés elegir 96K para reducir el consumo. Ver [perfil y límites de la 3090](docs/RTX3090.md).

El [análisis de experiencias en Windows](docs/NINFER-WINDOWS.md) documenta fuentes, versiones, recetas, resultados de terceros y límites de validación. Los resultados de WSL2 no se atribuyen al port nativo.

## Descarga a máxima velocidad disponible

Dieciséis conexiones con trabajadores continuos y fragmentos de 64 MiB; una conexión rápida no espera a las demás. No se impone un límite de MB/s. La red, el servidor y el disco determinan la velocidad real. El indicador muestra transferencia reciente, no el promedio de todas las esperas desde el inicio.

Pausar conserva el prefijo y los fragmentos completos, incompletos o fuera de orden. Reanudar continúa desde los bytes guardados. Los parciales anteriores son compatibles si pertenecen al mismo modelo. Cada descarga final se verifica con tamaño y SHA-256. Hay timeout de 30 segundos sin respuesta/datos, hasta tres reintentos y fallback a una conexión si el servidor no respeta Range.

## Instalar y usar

Seguí [Primeros pasos](docs/PRIMEROS-PASOS.md). El programa detecta la placa, permite elegir la carpeta del modelo y trabajar con un repositorio Git existente. El [chat propio de Forja](docs/PRIMEROS-PASOS.md#espacio-de-trabajo-de-forja) usa OpenCode 2 y se comunica con el motor solo por loopback con claves efímeras.

Las instalaciones nuevas usan `%LOCALAPPDATA%\Programs\Forja 50` para el programa y `%LOCALAPPDATA%\Forja 50` para datos y modelos. El instalador cambia la carpeta predeterminada anterior a `Forja 50` y conserva ubicaciones personalizadas. Las actualizaciones reutilizan `%LOCALAPPDATA%\MiIALocal` si existe, sin mover ni duplicar descargas. El portable usa `app\datos` junto al ejecutable; `--data-root` permite datos aislados. Se conserva el AppId para reconocer versiones anteriores; el ejecutable ahora se llama `Forja 50.exe`.

## Desarrollar y generar paquetes

```powershell
.\scripts\Preparar-Desarrollo.ps1
.\scripts\Compilar.ps1
.\scripts\Abrir-Desarrollo.ps1
```

El SDK queda en `.tools`; las pruebas no descargan el modelo ni cargan la GPU. `Abrir-Desarrollo.ps1` usa `.dev-data`. Para Setup y portable autocontenidos:

```powershell
.\scripts\Preparar-Instalador.ps1
.\scripts\Compilar.ps1 -Publicar -CompiladorInstalador "$PWD\.tools\inno-7.1.1\ISCC.exe"
```

[Compilar Windows](https://github.com/RecknockT/Forja-50/actions/workflows/windows.yml) ejecuta las comprobaciones en GitHub. Una etiqueta coincidente con `ReleaseProfile.Version`, por ejemplo `v0.2.1-dev`, genera una prerelease con Setup, portable y manifiesto de integridad.

El [workflow del motor nativo](.github/workflows/native-engine.yml) compila la revisión inmutable y las herramientas declaradas en `build/ninfer-windows.lock.json`. Usa componentes CUDA portables con hashes oficiales y MSVC 14.44 en un runner Windows; no instala controladores en la PC del usuario. Comprobar `--help` no equivale a validar inferencia.

## Estado y licencias

La validación de la descarga, configuración, rutas, cierre, pausa y migración se automatiza. Windows limpio, uso prolongado y pruebas físicas del nuevo backend en ambas placas siguen pendientes. Los paquetes son de desarrollo y no tienen firma de editor.

El [modelo oficial de Todd](https://huggingface.co/ninfer-5080/Qwen3.8-27B-RTX5080) declara Apache-2.0. Los avisos del motor, sus dependencias y CUDA están en `licenses/ninfer-native`. El modelo Swift de compatibilidad conserva sus propias condiciones en `licenses/model`. La licencia pública del código propio de Forja todavía está pendiente de elección.
