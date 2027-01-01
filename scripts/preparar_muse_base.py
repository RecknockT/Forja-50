"""Extrae Muse original para el control Windows, sin las optimizaciones de Forja."""
import io
from pathlib import Path
import subprocess
import zipfile

root = Path(__file__).resolve().parents[1] / "artifacts"
src = root / "muse-src"
out = root / "muse-base-src"
rev = "9be3a836d6a3df722c59a47a205c8e7ac4eaba13"


def replace(text, old, new):
    if text.count(old) != 1:
        raise ValueError(old)
    return text.replace(old, new)


def prepare():
    if subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=src, text=True).strip() != rev:
        raise ValueError("Revisión diferente")
    archive = subprocess.check_output(["git", "archive", "--format=zip", rev, "src",
                                       "third_party/basalt-changes.patch"], cwd=src)
    out.mkdir()
    with zipfile.ZipFile(io.BytesIO(archive)) as files:
        files.extractall(out)
    cmake = (src/"CMakeLists.txt").read_text(encoding="utf8")
    cmake = "\n".join(line for line in cmake.splitlines() if "vision_tiles.cpp" not in line)
    (out/"CMakeLists.txt").write_text(cmake.replace("  museglimmer_vision\n", "  museglimmer_vision_prep\n")+"\n", encoding="utf8")
    # Solo la interfaz de chat incorpora autenticación local y adjuntos HTTP.
    for name in ("chat.cpp", "chat.hpp", "server.hpp", "muse_io.hpp", "manifest.cpp"):
        (out/"src"/name).write_bytes((src/"src"/name).read_bytes())
    server = (src/"src/server.cpp").read_text(encoding="utf8")
    a = server.index("        struct ReleaseRegion")
    b = server.index("            budget -=", a)
    server = server[:a]+"""        for (auto& bytes : pictures) {
            auto& im = setup.images.emplace_back();
            if (!vision->loaded() && !vision->load(st.eng->m.man, st.opts.image_limit, err)) return false;
            if (!vision->encode_bytes(bytes.data(), bytes.size(), im.rows, im.n_rows, err)) return false;
"""+server[b:]
    (out/"src/server.cpp").write_text(server, encoding="utf8")
    for name in ("model.cpp", "vision.cpp", "main.cpp"):
        path = out/"src"/name
        text = replace(path.read_text(encoding="utf8"), "#include <unistd.h>", '#include "muse_io.hpp"')
        text = text.replace("::open(", "muse_open(").replace(".c_str(), O_RDONLY)", ".c_str())")
        text = text.replace("ssize_t n = ::pread(", "auto n = muse_read_at(").replace("(off_t) (off + got)", "(off + got)")
        if name == "main.cpp":
            text = replace(text, "ServerOptions so;", r'''std::fprintf(stderr, "[muse] context=%lld mode=base\n", (long long)ctx);
        ServerOptions so;
        so.default_effort = reasoning_effort;
        so.image_limit = 1536;''')
        path.write_text(text, encoding="utf8")


if __name__ == "__main__":
    prepare()
