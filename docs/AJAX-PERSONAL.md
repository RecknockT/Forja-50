# Ajax como asistente personal

Se abre desde **Asistente → Personal**, la bandeja o el mini chat. El perfil personal se cifra para el usuario actual de Windows mediante DPAPI y se guarda separado del historial. Los avisos requieren que Forja esté abierta. Los temporizadores no arrancan el modelo.

## Memoria y agenda

- «Recordá que prefiero respuestas cortas» agrega una nota. «Mis recuerdos» las enumera. Personal permite editar y olvidar cada una. Hasta 50 notas de 200 caracteres. La conversación local usa primero las recientes dentro de un presupuesto de 950 bytes de notas.
- El modo privado separa la conversación, desactiva la web y evita guardar historial o usar recuerdos y tareas personales. Salir descarta esa conversación. Los archivos exportados explícitamente y el portapapeles de Windows quedan fuera de esta protección.
- «Avisame en 20 minutos de la reunión», «Recordame cada miércoles a las 14:30 llamar» y «Avisame 30 minutos antes del partido mañana a las 18» usan hora local. Los avisos con hora escrita usan ese horario fijo.
- «Avisame 30 minutos antes del próximo partido de River» y «Avisame 15 minutos antes de que juegue la selección argentina» consultan el calendario de ESPN por equipo. La consulta transmite solo el código de equipo. Con web activa, Forja revisa el horario cada dos horas y cada 15 minutos durante las últimas tres horas fuera de juegos. Un horario provisional queda pendiente. Si el partido cambia de horario, el aviso sigue su identificador. Una interrupción de conexión puede dejar vigente el último horario conocido.
- En Memoria podés elegir nombre, estilo y reacciones. El modo privado usa un saludo neutro.
- Los avisos vencidos se recuperan al abrir. La repetición diaria o semanal salta al siguiente horario futuro. El resumen desde las 8 es opcional. La detección de juegos puede silenciar voz y diferir notificaciones.

## Voz, pantalla y web

El micrófono permite dictar con Whisper local y revisar antes de enviar. La primera descarga exige confirmación. La conversación continua requiere activación explícita, Ajax encendido y chat visible. Puede exigir una palabra inicial. El botón del micrófono interrumpe la sesión o la lectura. Las voces y la velocidad usan las opciones locales de Windows.

La captura permite elegir monitor, ventana visible tras una cuenta breve o región mediante Recortes y Ctrl+V. Revisá el adjunto antes de enviarlo. Una ventana parcialmente cubierta puede incluir otras aplicaciones.

Las consultas de horarios sobre imágenes usan el reconocimiento local de Windows cuando está disponible. La imagen se transmite por la entrada estándar al proceso local. El asistente contrasta las cifras con dos lecturas y avisa si discrepan. Este control reduce errores, sin garantizar exactitud.

El seguimiento web opcional consulta temas públicos cada seis horas fuera de partidas. Compara títulos y extractos de hasta dos resultados. Un cambio de redacción puede disparar un aviso. La búsqueda de actualizaciones tiene su propio catálogo independiente del seguimiento general.

## Equipo

«Salud de mi PC» toma una muestra de CPU, RAM, VRAM y espacio en el disco del sistema. «Errores de Windows» agrupa por origen e identificador hasta 100 eventos críticos o errores del registro Sistema en 24 horas. No exporta mensajes ni modifica servicios. Si activás el muestreo, conserva hasta 288 muestras locales, con intervalos de cinco minutos fuera de partidas. Los límites figuran en Personal → Equipo.

## Actualizaciones oficiales

«Buscá actualizaciones» o **Personal → Actualizaciones → Buscar actualizaciones** consulta las fuentes HTTPS predefinidas del fabricante o el repositorio del propio proyecto. El inventario se lee localmente. Las consultas usan rutas de producto públicas y pueden indicar la familia de GPU y el sistema operativo. No se envía el inventario, el historial ni números de serie. No se usan intermediarios de actualización ni un buscador general para seleccionar instaladores.

- Se compara la rama Game Ready certificada para RTX 5080, 5070 Ti, 4080 y 3090 en Windows 11 x64. En la ASUS PRIME B650M-A II se identifica la BIOS y, para Windows 11 x64, el controlador Realtek RTL8125, el audio Realtek compatible y el chipset B650. Para Radeon RX 5700 XT, 9060 y 9060 XT se compara el paquete de AMD Software con Adrenalin recomendado en la página del modelo. La versión interna del dispositivo se mantiene aparte. El catálogo no cubre todas las placas. Nunca se instala automáticamente un controlador, BIOS o firmware.
- Se consultan Edge estable x64, Brave, Firefox, Chrome, Git para Windows, GitHub CLI, Bitwarden de escritorio, Node.js de la misma versión mayor, .NET Desktop Runtime x64 del mismo canal y Forja de desarrollo. Una coincidencia de versión no certifica que la rama siga teniendo soporte. Otros productos tienen enlaces de revisión manual o quedan fuera del catálogo.
- Si el origen falla, el modelo no coincide o las versiones no son comparables, se informa «sin verificar». El panel distingue entradas fuera de catálogo. Las versiones publicadas son información para revisar, sin implicar que convenga instalarlas.
- La revisión semanal está desactivada inicialmente. La búsqueda web debe estar habilitada. Por defecto solo se informa. Las instalaciones integradas para Windows x64 cubren Edge estable, GitHub CLI y Node.js de la misma versión mayor. Deben estar cerrados. Se requiere confirmación individual. Solo Edge admite autorización automática con revisión semanal. Se vuelve a comprobar el inventario, la versión ofrecida, el dominio y la ruta exacta del MSI, tamaño, SHA-256 y firma válida del editor correspondiente. Se evita reiniciar el sistema. Los permisos de Windows pueden impedir la instalación.
- El texto del chat nunca ejecuta un instalador. Desde el panel se puede revocar el permiso. Los demás programas se revisan en su sitio oficial o en su actualizador propio.

## Validación

Las pruebas de Ajax personal en `tests/MiIALocal.Tests/Program.cs` usan datos simulados para cubrir comparaciones, fallos remotos, cancelación, permisos, metadatos del paquete, preferencias y agenda. La validación manual debe usar un perfil temporal. Verificar panel, cierre, historial y navegación primero. Para evitar cambios en el equipo, comprobar las ofertas sin ejecutar paquetes.

### Pruebas en copia aislada con Ajax 9B

En una RTX 5080 con 32 GiB de RAM, se realizaron dos recorridos finales del mini chat usando los pesos locales. Se simuló el vencimiento del temporizador tras comprobar el intervalo de 30 minutos. Se utilizó un perfil temporal y se detuvo el servidor al terminar.

| Prueba | Resultado observado |
|---|---|
| Memoria y conversación | Recuperó el nombre de una mascota guardado previamente y ordenó dos actividades por horario |
| Hora, procesos, RAM y VRAM | Resolvió las consultas sin volver a cargar el motor suspendido |
| PDF | Extrajo el turno de las 16:35 |
| Visión | Dos rondas con tres imágenes sintéticas por ronda. Se verificaron las 17:45, 09:20 y 21:35. Las seis respuestas incluyeron la hora correcta |
| Calendarios | River con hora local y rival. La selección quedó pendiente ante un calendario vacío |
| Seguimiento | Se recibieron extractos para una consulta pública de ejemplo |
| Perfil cifrado | Se recuperaron recuerdos y tareas, se notificó una sola vez tras reabrir y se preservó un archivo ilegible |
| Voz | Síntesis de Windows a WAV mono de 16 kHz, detección de voz y pausa con el audio generado |
| Pantallas | Se probaron coordenadas negativas, pantalla principal y ventana que atraviesa dos pantallas mediante geometría simulada |
| Mantenimiento | Se validaron los hashes y firmas de los MSI oficiales de Node.js y GitHub CLI. No se ejecutaron instaladores |

La primera ronda dejó 15.152 MiB de VRAM libres al suspender, 9.215 MiB en conversación y 8.065 MiB durante visión. La diferencia de memoria libre del equipo no mide el consumo exclusivo de los pesos. Al reanudar y ordenar la agenda, la respuesta tardó aproximadamente 3,2 segundos.

Con el perfil de juego forzado y sin Warzone se observaron 6.092 MiB de RAM residente al final y 15.152 MiB de VRAM libres tanto al inicio como al final. Los tres turnos tardaron entre 9,4 y 12,2 segundos. Esta prueba mide el perfil de dos hilos y no permite inferir FPS.

Las dos ediciones compilaron y pasaron las comprobaciones de edición. La suite general completó 190 pruebas sin fallos. El soporte de otras GPU se verificó mediante datos de prueba, sin validación física.

Siguen pendientes la transcripción con Whisper y micrófono real, capturas en dos pantallas físicas, FPS de Warzone y el ciclo de instalación en una máquina descartable.
