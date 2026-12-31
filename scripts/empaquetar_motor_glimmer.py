"""Empaqueta el motor validado sin directorios privados de compilación."""
from hashlib import sha256
from pathlib import Path
from zipfile import ZIP_DEFLATED, ZipFile, ZipInfo

root = Path(__file__).resolve().parents[1]
artifacts = root / "artifacts"
source = artifacts / "muse-src"
binary = bytearray((artifacts / "muse-optimized/muse.exe").read_bytes())
if sha256(binary).hexdigest() != "a636341bb1be66d27bd44d39c42947b14a7613fdfe673a8baf3fcbd58fc761b7":
    raise ValueError("Se requiere el binario validado para este paquete")

# Solo acortar las tres cadenas de diagnóstico __FILE__ dentro de la copia.
prefix = str(source).encode("ascii") + b"\\"
if binary.count(prefix) != 3:
    raise ValueError("Cambió el formato de las rutas")
for name in (b"http_server.hpp", b"mmq_host.cu", b"mmq.cuh"):
    start = binary.index(prefix)
    end = binary.index(0, start)
    diagnostic = binary[start:end]
    if not diagnostic.endswith(name):
        raise ValueError("Cadena inesperada")
    binary[start:end] = diagnostic[len(prefix):].ljust(end-start, b"\0")
if str(root).lower().encode() in binary.lower():
    raise ValueError("Quedan rutas locales en el binario")
print("muse.exe", sha256(binary).hexdigest())
dest = artifacts / "glimmer-sm120a-1.zip"
with ZipFile(dest, "w", ZIP_DEFLATED) as archive:
    archive.writestr(ZipInfo("muse.exe"), binary, ZIP_DEFLATED)
    for notice in sorted((root / "licenses/glimmer").iterdir()):
        archive.writestr(ZipInfo("licenses/" + notice.name), notice.read_bytes(), ZIP_DEFLATED)
print(dest.name, sha256(dest.read_bytes()).hexdigest())
