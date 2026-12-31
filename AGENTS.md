# Forja 50

Leé [la guía para agentes](CLAUDE.md) al empezar. Para ubicar código, pruebas e informes, abrí el [mapa del repositorio](docs/MAP.md). Las reglas de este archivo se aplican a todo el proyecto.

Aplicación Windows para RTX 4080, RTX 5070 Ti y RTX 5080 de escritorio (16 GB) y RTX 3090 (24 GB), con 32 GB de RAM. La 4080 es experimental y solo para programación con Swift en KVMem sm89 o Qwen4 en llama.cpp. La 3090 requiere KVMem sm86. El motor nativo sm120a es exclusivo de las RTX 50 compatibles. Ningún otro hardware está dentro del alcance actual.

- No incluir "codex" en nombres de ramas.
- El usuario pidió retirar también la instalación manual, todos sus ajustes y datos. La aplicación y su carpeta de datos se retiraron el 21 de octubre de 2026. Conservar el checkout y los proyectos; no reinstalar, restaurar ajustes ni descargar modelos hasta un nuevo pedido explícito.
- El nombre público es Forja 50; los identificadores y nombres de paquetes heredados se conservan por compatibilidad.
- El instalador no contiene pesos de IA: el programa los descarga después, con reanudación e integridad.
- Configuración pública sin rutas, credenciales, historial ni datos de esta máquina.
- No anunciar la validación física de la 4080, la 5070 Ti ni la 3090 hasta realizarla.
- Cambios de procesos, descargas y selección de proyecto requieren pruebas pertinentes.
- La entrega inicial es una versión de desarrollo; no afirmar que un instalador de producción está terminado.
