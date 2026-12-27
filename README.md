# Rastro

**[Descargar el instalador](https://github.com/VictorAlonsoMarques/rastro/releases/latest)** · [Ver el vídeo (20 s)](https://github.com/VictorAlonsoMarques/rastro/releases/download/v1.0/rastro.mp4)

![Rastro muestra el mejor resultado mientras escribes](docs/capturas/1-boda-final.png)

![Búsqueda dentro de los archivos](docs/capturas/2-contenido.png)

![Archivos repetidos](docs/capturas/3-duplicados.png)

<img src="docs/capturas/4-renombrar.png" width="420" alt="Renombrar en lote con vista previa">


Buscador de archivos para Windows: interfaz propia (WPF, .NET 9) sobre el motor de [Everything](https://www.voidtools.com), que tiene que estar instalado con su servicio.

- `src/Rastro.Core`: canal IPC, sintaxis en español, relevancia, contenido, duplicados y renombrado. Sin interfaz.
- `src/Rastro`: la app. `ListaRapida` dibuja solo las filas visibles.
- `src/Rastro.Pruebas`: `Rastro.Pruebas.exe logica` (comprobaciones) o `Rastro.Pruebas.exe <datos>` (velocidad del motor).
- `scripts/probar.sh`: publica en `dist/Rastro`, recorre la app fuera de pantalla y deja capturas y tiempos en `.datos/fotos`. Necesita antes el motor de pruebas: `Rastro.Pruebas.exe .datos/b motor`.

Rastro arranca una instancia propia y oculta del motor (`-instance Rastro`) con datos en `%LOCALAPPDATA%\Rastro`; no toca la configuración de Everything. Opciones: `--bandeja`, `--buscar "texto"`, `--en "carpeta"`.

Decisiones que salen de medir (2,8 millones de archivos):
- El motor es un 30-40 % más rápido en orden de nombre: con relevancia se pide así y se ordena en la app.
- Con menos de 10 000 resultados se traen todos, y al seguir escribiendo se filtra en memoria (3-6 ms).
- Excluir carpetas en la consulta cuesta unos 370 ms: el ruido se hunde por puntuación, no con filtros.
- Google Drive se anuncia como disco FAT32 fijo: solo se indexan volúmenes físicos.
