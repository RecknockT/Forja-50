# Forjita en Forja 50

Este conector opcional procesa únicamente la mención exacta `@Forjita lecheá` o `@Forjita lechea` con una imagen en el mismo mensaje. Usa su propia identidad de bot. El agente de chat ya instalado en Gromi sigue siendo independiente. Evitá dos agentes llamados Forjita en el mismo canal porque ambos pueden intentar responder.

## Compilación y prueba aislada

En Windows, con Rust, Git, las herramientas de compilación de C++ y una copia de Gromi que contenga la revisión indicada en el script, ejecutá desde la raíz de Forja lo siguiente.

```powershell
./scripts/Compilar-Forjita.ps1 -Gromi ../Gromi -Pruebas
```

El script extrae la revisión fija a una carpeta de compilación de Forja. El proyecto de escritorio incluye el ejecutable si existe al compilar o publicar. Compilá el escritorio después del conector. Sin archivo de configuración, Forja no arranca ese proceso.

La prueba levanta un servidor de Gromi en loopback, dos miembros y dos bots temporales. Envía un PNG de prueba. Si `FORJITA_TEST_READER` apunta al ejecutable de pruebas .NET, pasa el JPEG al lector de Forja con una transcripción simulada y comprueba la respuesta estructurada. Sin esa variable se inyecta el informe equivalente. No mide la precisión del modelo visual.

## Desde el menú Gromi

1. Abrí **Gromi → Forjita · Lecheo → Conexión**. Si Gromi guardó una única dirección QUIC y el campo está vacío, Forja la completa. Si hay varias, elegí una de la lista. «Última sesión» indica la última conexión guardada, que podría estar cerrada. También podés pegar la dirección manualmente. Creá la identidad y copiá su clave pública. **Consultar servidor** registra el manifiesto de Forjita. Pedile al administrador que instale esa clave con acceso a mensajes, contenido y miembros, y que autorice a Forjita a llamar a CheleBot.
2. Volvé a consultar, elegí la comunidad y el canal de texto. En **CheleBot** seleccioná el bot y comprobá la clave. Si conocés los identificadores y las claves públicas hexadecimales podés pegarlos directamente.
3. En **Jugadores**, elegí al miembro de Gromi, escribí el alias exacto con su tag y pulsá **Vincular jugador**. Usá **Autorizar solicitante** por separado para quienes puedan pedir el lecheo. Solo se conserva la configuración de una comunidad. Cambiarla limpia los vínculos del editor. Cancelar conserva lo guardado.
4. Elegí **Simulación**, guardá e iniciá el chat adaptativo con visión. La simulación muestra la cantidad de candidatos en el menú. No comprueba que CheleBot aceptaría el comando.
5. Para activar **Automático**, completá los cuatro identificadores internos en **CheleBot** y confirmá el envío al guardar. **Apagado** desconecta el bot sin borrar los datos y permite guardar borradores. Si el chat con visión ya está activo, guardar reinicia solo el conector. Apagarlo no revierte comandos ya enviados.

## Configuración manual opcional

1. Creá la subcarpeta `Forjita` dentro de la carpeta de datos que usa Forja. Abrí una terminal allí. Ejecutá `forjita.exe --init` mediante la ruta al ejecutable compilado. Crea `forjita.dpapi` cifrado para el usuario de Windows y muestra la clave pública. Volver a ejecutarlo conserva la identidad. Nunca compartas el archivo.
2. Desde esa misma carpeta, `forjita.exe --inspect "quic://…"` conecta al servidor indicado y registra el manifiesto firmado del bot. Esto es una acción de configuración en ese servidor. Un administrador debe instalar la clave pública con ese manifiesto y aprobar el acceso al canal, los eventos de mensajes, su contenido y la lista de miembros. En Integraciones debe autorizar que esta identidad llame a CheleBot. Repetí la inspección para consultar los ID y las claves públicas. Comprobá las claves por un medio de confianza.
3. Pedile al creador de CheleBot que habilite `callable_by_apps` y confirme los cuatro identificadores internos del comando. Verificá también que pasar solo el juego y los miembros sume exactamente una leche por persona. Gromi no envía el catálogo inicial de comandos a las conexiones de bot. Los textos visibles del formulario pueden diferir de los identificadores.
4. Guardá `forjita.json` en esa carpeta, en UTF-8 sin BOM, con valores reales en lugar de los marcadores. Usá claves públicas hexadecimales de 64 caracteres en minúscula. Los vínculos se guardan en Forja y se aplican a la única comunidad y canal configurados.

```json
{
  "host": "quic://<servidor>",
  "guild": "<uuid de comunidad>",
  "channel": "<uuid del canal de texto>",
  "chelebot": "<clave pública de CheleBot>",
  "lechear": {
    "command": "<id de Lechear>",
    "game": "<id de Juego>",
    "cod": "<valor de Call of Duty>",
    "members": "<id de A quién lechear>"
  },
  "callers": ["<clave pública de un miembro autorizado para solicitarlo>"],
  "players": [
    {"alias": "[TAG] Alias exacto", "key": "<clave pública de ese jugador>"}
  ],
  "live": false,
  "enabled": true
}
```

5. Iniciá el chat adaptativo con visión y consultá el estado en el menú Gromi. La simulación procesa la imagen y muestra la cantidad de candidatos localmente. No invoca Lechear ni comprueba la aceptación del servidor. Para aplicar cambios reiniciá el chat adaptativo. Solo `live: true` permite invocar el comando real. Para desactivar el conector detené el chat y retirá el JSON.

## Límites

- La aplicación comprueba el canal, el remitente, la referencia de la imagen, los miembros actuales y la suma del daño. Solo incluye daños menores a 2000. Ante un candidato desconocido o un vínculo ambiguo cancela el envío entero. No usa coincidencias aproximadas ni toma órdenes del contenido de la imagen.
- El servidor decide si permite la llamada y valida los parámetros actuales. El estado «enviado» indica envío del comando. Una respuesta de CheleBot tampoco certifica por sí sola que cambió el ranking.
- El conector guarda en `reservas` dos huellas por comunidad, una de la referencia de imagen y otra de los nombres y daños ordenados antes de enviar. No reintenta automáticamente una operación incierta, incluso ante un rechazo. Una partida diferente con idéntico marcador puede quedar bloqueada. Una imagen recortada con cifras reconocidas de forma distinta podría pasar. No hay garantía de autenticidad de las capturas ni de precisión del reconocimiento. Limitá los solicitantes a personas de confianza.
- Solo procesa una imagen a la vez, con un intervalo mínimo de cinco segundos entre solicitudes. La simulación no guarda reservas. Los mensajes privados, el texto sin imagen y las respuestas de otros bots no disparan el comando.
