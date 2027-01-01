# Forja 50 0.5.42-dev

[Mapa](MAP.md) · [Motor de Glimmer conservado](GLIMMER-0541.md)

## Selección y compatibilidad

| Placa de escritorio | Perfil recomendado | Alternativas |
|---|---|---|
| RTX 5080 y RTX 5070 Ti | Glimmer 1.5 en alto | Qwen4 rápido con Basalt 0.10. En avanzados se ofrecen Qwen4 Uncensored, Qwen4 con llama.cpp y Swift |
| RTX 4080 | Qwen4 en alto a 96K con Basalt-RTX40 | Swift y Qwen4 con llama.cpp |
| RTX 3090 | Qwen4 con KVMem PolyStrata | Swift con KVMem |

En RTX 50, Inkling sigue disponible si está activo, importado o quedan sus archivos de modelo o borrador. Cerrar las opciones avanzadas conserva la selección activa. Los planes aprobados y el historial ya no atribuyen a Inkling las respuestas de otros modelos. Se retiraron la descarga y los argumentos del antiguo motor nativo NInfer-5080. Se conserva la migración de sus ajustes. Esta actualización no elimina pesos.

## Preparación de la RTX 4080

La [etiqueta de Basalt-RTX40 0.3.21](https://github.com/FahadAlAlawi/Basalt-RTX40/releases/tag/Basalt-RTX40-v0.3.21) cambió de revisión. El [verificador](../src/MiIALocal.Core/BasaltAda.cs) exige el commit 1ff0a76972138503a592871c622ab3dc50caba24 y el ZIP oficial de Windows x64 de 80 705 012 bytes con SHA-256 df4de975e41ce5d49bb1d1f6ee82210fac0bac4258c50b1ba7e37834aeb25936. Si cambia otra vez, usar Swift mientras se revisa el nuevo paquete.

Se verificaron la descarga, extracción y preparación aislada del motor y las dependencias. El validador de Basalt aceptó la configuración de Forja. La prueba opcional del [proyecto de tests](../tests/MiIALocal.Tests/Program.cs) recibe `--verificar-ada <directorio-absoluto>`. Usar una carpeta nueva con los ZIP de Ada y CUDA y las dependencias de BasaltProfile.Packages en downloads. Consulta los metadatos públicos y prepara los archivos locales sin cargar pesos.

## Pruebas en RTX 5080 con 32 GB de RAM

- [llama.cpp b13880](https://github.com/ggml-org/llama.cpp/releases/tag/b13880) es una compilación preliminar para CPU y CUDA 13.5. En la [prueba de Gromi](../scripts/probar_llama_0542.py), el modelo 4B pasó tres turnos por dispositivo tanto con b13815 como con b13880. El de 1,7B agregó texto o puntuación en ambas versiones. Se comprobaron los parámetros de Qwen4 GGUF e Inkling sin ejecutar inferencia con sus pesos.
- [Caché e imágenes](cache-muse-8829.csv) y [ediciones de código largo](glimmer-cache-largo-8829.csv). El control y el candidato de Glimmer acertaron las 16 consultas largas entre ambos. La caché experimental recuperó 512 tokens adicionales al repetir la edición, pero usó 228 MiB más de RAM y la diferencia de tiempo total fue inferior a 0,03 s por contexto. Se conserva el motor de 0.5.41-dev.
- [Qwen4 con Basalt 0.10 y 0.12 oficial](qwen-oficial-012.csv). En alto a 96K y 128K, 0.12 resolvió dos consultas completas de ocho frente a una de 0.10. Tardó entre un 12 y un 14 % más y falló siete comprobaciones de código en una repetición. La 0.10 pasó 76/76 comprobaciones de código. Las ediciones también exigían cinco datos correctos. Ninguna de las dos versiones cumplió todos los requisitos de edición. Se conserva 0.10.

Los tiempos de estas series incluyen respuestas incorrectas y excluyen el arranque. Se hizo una pasada por combinación. Los contextos son capacidades configuradas. Las comprobaciones de interfaz simulan cuatro perfiles. Sigue pendiente la validación física de las RTX 5070 Ti, 4080 y 3090.
