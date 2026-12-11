![Forja 50](src/MiIALocal.Desktop/Assets/logo.png)

# Forja 50

Aplicación de Windows 11 para trabajar con archivos, terminal y Git usando IA local. RTX 5070 Ti y RTX 5080 de escritorio (16 GB), o RTX 3090 (24 GB), con 32 GB de RAM.

La versión 0.4.33 de desarrollo ofrece Programación con Inkling o Qwen, OpenCode y Git. En RTX 50, Forja abre OpenCode sin cargar modelos. Al enviar un pedido en Plan, carga Qwen4 y espera tu aprobación antes de cargar Inkling para ejecutar en el mismo chat. Build carga Inkling directamente. El modo independiente de Imágenes y animación incluye ComfyUI administrado, HiDream-O1 Full para crear y editar, Gemma 4 12B INT8 como asistente opcional y Wan 2.2 A14B opcional (NVFP4 normal/Sol en RTX 50, GGUF Q4_K_S + LightX2V en RTX 3090). Incluye edición con la imagen seleccionada, historial, exportación PNG/MP4/GIF y descargas verificadas. Wan A14B se probó físicamente en RTX 5080. Las pruebas físicas de 5070 Ti y 3090 siguen pendientes. Setup y portable no contienen pesos de IA.

**Administrar almacenamiento** permite eliminar modelos, componentes, caché, conversaciones y ajustes, mostrando rutas y espacio y pidiendo confirmación. El desinstalador ofrece la misma limpieza opcional; conservar datos es la opción inicial. Los archivos importados, los proyectos y los repositorios Git quedan protegidos. Ver [limpieza y desinstalación](docs/PRIMEROS-PASOS.md#administrar-almacenamiento-y-desinstalar).

## Perfiles por placa

| Ajuste inicial | RTX 5080 | RTX 5070 Ti | RTX 3090 |
| --- | --- | --- | --- |
| Motor | llama.cpp b12855 · CUDA 13.5 | llama.cpp b12855 · CUDA 13.5 | KVMem 0.19.1 sm86 |
| Modelo | Inkling 2 Mini GSQ-RCO IQ3_S | Inkling 2 Mini GSQ-RCO IQ3_S | Qwen Swift IQ3_S · 12,8 GB |
| Contexto lógico | 65.536 | 65.536 | 131.072 |
| Historial / KV en GPU | KV completo | KV completo | 98.304 seleccionados + 16.384 de reserva |
| Caché KV | Q8 para K y V · Flash Attention | Q8 para K y V · Flash Attention | rk8v4 + hasta 8 GiB en RAM |
| Decodificación especulativa | DSpark Q8_0 · 3 borradores | DSpark Q8_0 · 3 borradores | MTP · 3 borradores |
| Validación física del perfil | RTX 5080 | Pendiente | Pendiente |

Inkling y el borrador DSpark ocupan juntos 11,93 GB. El perfil solicita 14.250 MiB de VRAM libre antes de arrancar. Qwen 27B con NInfer nativo queda como opción secundaria para RTX 50 y solicita 14.000 MiB libres a 64K o 15.500 MiB a 128K experimental. Qwen Swift con KVMem sigue disponible como opción de compatibilidad. Los perfiles automáticos de Qwen nativo a 64K migran a Inkling. Las selecciones personalizadas y los archivos descargados se conservan.

En la 3090 se selecciona KVMem automáticamente y se deshabilita el motor exclusivo de RTX 50. Sus 128K emplean recuperación de historial; no equivalen a atender todos los tokens a la vez en GPU. Hay alternativas de 64K y 32K, con presupuestos menores. Ver [perfil y límites de la 3090](docs/RTX3090.md).

El [análisis de experiencias en Windows](docs/NINFER-WINDOWS.md) documenta fuentes, versiones, recetas, resultados de terceros y límites de validación. Los resultados de WSL2 no se atribuyen al port nativo.

## Descarga a máxima velocidad disponible

Dieciséis conexiones con trabajadores continuos y fragmentos de 64 MiB; una conexión rápida no espera a las demás. No se impone un límite de MB/s. La red, el servidor y el disco determinan la velocidad real. El indicador muestra transferencia reciente, no el promedio de todas las esperas desde el inicio.

Pausar conserva el prefijo y los fragmentos completos, incompletos o fuera de orden. Reanudar continúa desde los bytes guardados. Los parciales anteriores son compatibles si pertenecen al mismo modelo. Cada descarga final se verifica con tamaño y SHA-256. Hay timeout de 30 segundos sin respuesta/datos, hasta tres reintentos y fallback a una conexión si el servidor no respeta Range.

## Instalar y usar

Seguí [Primeros pasos](docs/PRIMEROS-PASOS.md). El programa detecta la placa, permite elegir la carpeta del modelo y trabajar con un repositorio Git existente. El chat usa OpenCode y se comunica con el motor solo por loopback con claves efímeras.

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
.\scripts\Compilar.ps1 -Publicar -CompiladorInstalador "$PWD\.tools\inno\ISCC.exe"
```

[Compilar Windows](https://github.com/RecknockT/Forja-50/actions/workflows/windows.yml) ejecuta las comprobaciones en GitHub. Una etiqueta coincidente con `ReleaseProfile.Version`, por ejemplo `v0.2.1-dev`, genera una prerelease con Setup, portable y manifiesto de integridad.

El [workflow del motor nativo](.github/workflows/native-engine.yml) compila la revisión inmutable y las herramientas declaradas en `build/ninfer-windows.lock.json`. Usa componentes CUDA portables con hashes oficiales y MSVC 14.44 en un runner Windows; no instala controladores en la PC del usuario. Comprobar `--help` no equivale a validar inferencia.

## Estado y licencias

La validación de la descarga, configuración, rutas, cierre, pausa y migración se automatiza. Windows limpio, uso prolongado y pruebas físicas del nuevo backend en ambas placas siguen pendientes. Los paquetes son de desarrollo y no tienen firma de editor.

El [modelo oficial de Todd](https://huggingface.co/ninfer-5080/Qwen3.8-27B-RTX5080) declara Apache-2.0. Los avisos del motor, sus dependencias y CUDA están en `licenses/ninfer-native`. El modelo Swift de compatibilidad conserva sus propias condiciones en `licenses/model`. La licencia pública del código propio de Forja todavía está pendiente de elección.
