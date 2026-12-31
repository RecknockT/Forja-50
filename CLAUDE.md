# Forja 50 · Guía para agentes

Las reglas comunes están en [AGENTS.md](AGENTS.md). El [mapa del repositorio](docs/MAP.md) organiza el código, las pruebas y la evidencia por tarea. Consultá la fila del componente antes de buscar en todo el árbol.

## Cómo empezar

1. Revisá `git status --short --branch`. Puede haber trabajo de otros chats, incluidos archivos nuevos sin seguimiento. Conservá lo que ya estaba.
2. Para saber qué recibe el usuario, consultá [README](README.md) y [Primeros pasos](docs/PRIMEROS-PASOS.md). Para confirmar la versión buscá `ReleaseProfile.Version` en [Configuration.cs](src/MiIALocal.Core/Configuration.cs). Los planes y los ensayos describen su propia revisión.
3. Usá el [mapa](docs/MAP.md) para seguir el flujo desde la interfaz hasta el componente y su prueba. Buscá por símbolo. Evitá cargar completos los archivos grandes, las mediciones en bruto y el historial.
4. Al entregar, indicá qué cambió, qué ejecutaste, qué resultado observaste y qué quedó sin verificar. Si cambia una decisión, enlazá el informe nuevo desde el mapa y conservá la evidencia previa.

## Límites que importan al modificar el código

- **Aplicación.** La interfaz WPF y la vista web están en [Desktop](src/MiIALocal.Desktop). Los perfiles, la supervisión y los datos viven en [Core](src/MiIALocal.Core). Revisá ambos lados cuando cambien los mensajes, la selección de modelo o el ciclo de vida del motor.
- **Procesos y datos.** Seguí la propiedad del proceso en `RuntimeSupervisor` y `OwnedProcess`. Separá la carpeta de desarrollo, los datos del usuario y las copias de prueba. Verificá qué rutas usa cada script antes de ejecutar una integración o limpieza.
- **Hardware.** Confirmá el perfil en `GpuProfiles` y las condiciones de arranque del motor. Una ventana configurada de 128K no demuestra que se hayan procesado 128K tokens. Distinguí la memoria libre de la placa del consumo del proceso.
- **Laboratorio.** El [selector de desarrollo](docs/MUSE-WINDOWS.md#selector-de-desarrollo) permite probar Glimmer y Basalt 0.12 en el chat sin cambiar el catálogo de Forja. Para reproducirlo se necesitan el parche de [build](build/muse-windows.patch) y el [script de compilación](scripts/Compilar-Muse.ps1). Los cambios que queden solo en `artifacts/` se pierden al recrear el entorno.
- **Evidencia.** Una prueba sin pesos valida lógica. Un ensayo de API mide el motor. Una sesión con herramientas también ejercita el agente. Para comparar, identificá placa, motor, modelo, contexto, entrada real, razonamiento y estado de la caché. Separá el tiempo hasta el primer token del tiempo total.
