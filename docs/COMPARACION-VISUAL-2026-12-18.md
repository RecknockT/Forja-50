# Calidad de generación y edición local

Revisión del 18 de diciembre de 2026 para las RTX de escritorio compatibles con Forja 50. El objetivo es obtener buena composición y fidelidad al pedido al crear, y conservar identidad, geometría y fondo al editar.

## Comparación independiente

Artificial Analysis publica tablas de preferencias por pares para [generación](https://artificialanalysis.ai/image/leaderboard/text-to-image/open-weights) y [edición](https://artificialanalysis.ai/image/leaderboard/editing/open-weights). Son rankings dinámicos de modelos con pesos disponibles. Cada columna tiene una escala propia. Los valores no representan las cuantizaciones de Forja ni miden consumo de memoria.

| Modelo | Elo de generación | Elo de edición | Aplicación en Forja |
| --- | ---: | ---: | --- |
| [Ming-Image-0.2-Design](https://huggingface.co/inclusionAI/Ming-Image-0.2-Design) | 1093 | — | Diseño, afiches y tipografía. La ficha describe un generador especializado de 6B. |
| [MiniMax H3 Image](https://huggingface.co/MiniMaxAI/MiniMax-H3-Image) | 1064 | 1130 | Primera opción para evaluar calidad combinada. Requiere comprobar la memoria del equipo. |
| [Qwen-Image-2.1](https://huggingface.co/Qwen/Qwen-Image-2.1) | 1046 | 1084 | Creación y edición, con transparencia. Revisar la licencia de investigación antes de integrarlo. |
| [FLUX 3 Image Klein](https://bfl.ai/blog/flux-3-image-klein) | 1038 | 1064 | Un modelo de 5,6B con múltiples referencias. Buen candidato si escasea la memoria. |
| [Fibo 2.0](https://huggingface.co/Comfy-Org/Fibo-2.0) | 1036 | 1089 | Buen resultado en edición. La distribución de Comfy indica CC BY-NC 4.0. |
| [HiDream-O1 Image](https://huggingface.co/HiDream-ai/HiDream-O1-Image) | 980 | — | Referencia actual de Forja. Full es la variante recomendada por su autor para edición. |

El guion indica que falta una puntuación comparable en la tabla consultada. Qwen, FLUX y Fibo tienen intervalos solapados en generación. El orden puede cambiar según la tarea. Como segunda referencia, [Arena](https://arena.ai/leaderboard/image/image-edit/single-image) evalúa modificaciones de una sola imagen.

[Ideogram 4.6 Dev](https://ideogram.ai/models/4.6-dev) merece una prueba específica de fidelidad local. Su fabricante menciona una GPU de 24 GB. [ComfyUI añadió soporte el 15 de diciembre](https://blog.comfy.org/p/ideogram-46-open-weights-are-now), incluida la restauración de zonas poco modificadas con Snapback. En Forja se puede usar ese posprocesado con HiDream sin cargar los pesos de Ideogram.

## Viabilidad en una RTX 5080 con 32 GB de RAM

- **MiniMax H3**. La [distribución de Comfy](https://huggingface.co/Comfy-Org/MiniMax-H3-Image) incluye varias precisiones. Para probar primero elegiríamos W4A8, codificador Qwen3-VL 32B NVFP4 AWQ y VAE FP16, unos 29,4 GB en disco. Evitaríamos el expansor de texto adicional durante la primera medición.
- [Una prueba independiente de H3](https://ai-hardware-zukan.com/minimax-h3-image-vram-16gb-comfyui/) registró 8,98 s para 2048 × 2048 con W4A8 en ejecuciones posteriores a la primera, con 15.444 MiB de uso total de GPU. Usó 96 GB de RAM y memoria dinámica. El proceso comprometió entre 22,1 y 24,5 GiB según la carga. En 32 GB conviene medir paginación y tiempo de carga, además de calidad. Memoria comprometida y memoria física residente son medidas distintas.
- Para [Qwen](https://ai-hardware-zukan.com/qwen-image-21-vram-16gb/) hay pruebas a 2048 × 2048 con el generador y el codificador en INT8. Para [FLUX](https://ai-hardware-zukan.com/flux3-image-klein-vram-16gb/) conviene contrastar INT8 con BF16 antes de preferir NVFP4. Los tiempos publicados corresponden a configuraciones y resoluciones distintas.
- La [comparación comunitaria de Ideogram, H3 y Qwen](https://www.reddit.com/r/StableDiffusion/comments/1ylefzd/ideogram_46_edit_vs_h3_image_edit_vs_qwen_image/) ofrece ejemplos. Otros usuarios [reportan cambios fuera de la zona pedida con H3](https://www.reddit.com/r/StableDiffusion/comments/1yefj1e/h3image_edit_adds_grain_halos_and_repaints_areas/). Son observaciones útiles para diseñar pruebas.

## Prueba local de HiDream en RTX 5080

Una ejecución por variante, en procesos independientes. ComfyUI 0.49.0, PyTorch 2.14.1 con CUDA 13.0, sin Gemma, 2048 × 2048, 40 pasos, semilla 20261021 y CFG 5. El tiempo incluye cargar los pesos al iniciar el trabajo con el servidor ya disponible. Se muestreó la VRAM total de la placa aproximadamente cada segundo. Puede haber picos breves entre muestras. La prueba local no registró el consumo de RAM.

| Tarea | FP8 escalado | MXFP8 |
| --- | ---: | ---: |
| Generación | 88,5 s · 13.737 MiB | 89,6 s · 14.867 MiB |
| Edición | 177,8 s · 14.810 MiB | 169,8 s · 15.430 MiB |

Ambos generaron una ilustración de una maga elfa sobre colinas con una cuadrícula visible en zonas del cielo. Para editar se usó como entrada común el PNG de FP8. Ambos cambiaron a rojo la capa, pero también parte de la ropa y el cielo. Snapback se dejó desactivado para medir la edición directa.

En tres recortes de control se calculó la diferencia absoluta media por canal RGB respecto del PNG original, en escala de 0 a 255. Un valor menor indica menos cambio en ese recorte. No es una evaluación de calidad global. Las coordenadas son intervalos con límite superior excluido, medidos desde la esquina superior izquierda.

| Recorte x, y | FP8 | MXFP8 |
| --- | ---: | ---: |
| Cielo (1690–2010, 225–460) | 11,47 | 10,97 |
| Cara (900–1045, 435–565) | 12,45 | 12,90 |
| Castillo (5–420, 1290–1490) | 13,00 | 12,51 |

Con esta escena no hay una ventaja clara de fidelidad que justifique reemplazar FP8 por MXFP8 de forma predeterminada. Falta medir las otras placas.

### Generación extendida con FP8

Con 50 pasos y suavizado simétrico desde el 65 % del recorrido se midieron 128,9 s y 13.620 MiB. Se redujo la cuadrícula en el cielo y el castillo cambió de lado. En el recorte de cielo, la diferencia media absoluta entre píxeles vecinos sobre las líneas de la cuadrícula de 32 px menos la de los demás pares adyacentes pasó de 0,31 a 0,01 por canal. Es un indicador local exploratorio. Al cambiar varias opciones a la vez no se puede atribuir el resultado solo al número de pasos. No se probó este ajuste en edición.

## Cómo evaluar los cambios

Usar varias semillas y separar ilustración, foto, texto en castellano y diseño. Para editar, partir de la misma imagen en todos los modelos y revisar el cambio pedido, identidad, bordes y diferencias fuera de la zona editada. Comparar a tamaño real y con el mismo encuadre. Separar primera ejecución y repeticiones, registrar VRAM total, RAM del proceso y tiempo. Para HiDream, el programa de prueba en scripts/visual-probe admite --single, --mxfp8, --extended y --edit=PNG. El modo run requiere --allow-gpu. La descarga es un paso explícito independiente.
