"""Monta o zip do release a partir da pasta do programa e confere o que ficou nele.

    zipar.py <pasta do programa> <commit> <zip da versão anterior>

Ficam de fora as ferramentas de terceiros, que cada um copia do StellarTool, e os símbolos do Skia, 100 MB que só servem
para depurá-lo. O zip sai ao lado da pasta e com o nome dela, SBModKit-X.Y.Z-win-x64, mas só se passar em tudo: cada
arquivo igual ao da pasta, nada de terceiros ou do jogo, e a versão e o commit certos dentro da SbModKit.dll. Aí, a saída
é 0. O que mudou na lista desde a versão anterior é só mostrado, porque pode estar certo.
"""
import hashlib
import json
import re
import sys
import zipfile
from pathlib import Path

SYMBOLS = {"libHarfBuzzSharp.pdb", "libSkiaSharp.pdb"}
FORBIDDEN = re.compile(r"\.(?:pak|uasset|ubulk|ucas|uexp|uptnl|usmap|utoc)$|oo2core|repak|retoc", re.I)
VERSION = re.compile(rb"\d+\.\d+\.\d+\+[0-9a-f]{40}")


def build(folder, commit, previous):
    folder = Path(folder).resolve()
    target, new = (folder.with_name(folder.name + end) for end in (".zip", ".zip.novo"))
    named = re.fullmatch(r"SBModKit-(\d+\.\d+\.\d+)-win-x64", folder.name)
    if not named:
        return refuse([f"a pasta se chama {folder.name}, e não SBModKit-X.Y.Z-win-x64"])
    if target.exists():
        return refuse([f"{target} já existe"])
    with zipfile.ZipFile(previous) as z:
        before = inside(z)

    files = {p.relative_to(folder).as_posix(): p for p in sorted(folder.rglob("*")) if p.is_file()}
    tools = json.loads(files["tools/versions.json"].read_text(encoding="utf-8"))["tools"].values()
    left_out = {f"tools/{t['file']}" for t in tools} | SYMBOLS
    problems = [f"não está na pasta, e devia estar para ficar de fora do zip: {n}" for n in sorted(left_out - files.keys())]
    kept = {f"{folder.name}/{n}": p for n, p in files.items() if n not in left_out}
    problems += [f"é de terceiros ou do jogo: {n}" for n in kept if FORBIDDEN.search(n)]
    version = f"{named[1]}+{commit}"
    found = {v.decode() for v in VERSION.findall(files["SbModKit.dll"].read_bytes())}
    if found != {version}:
        problems.append(f"a SbModKit.dll devia ser {version}, e nela há {', '.join(sorted(found)) or 'nenhuma versão'}")
    if problems:
        return refuse(problems)

    try:
        with zipfile.ZipFile(new, "w", zipfile.ZIP_DEFLATED, compresslevel=6) as z:
            for name, file in kept.items():
                z.write(file, name)
        with zipfile.ZipFile(new) as z:
            now, written = inside(z), set(z.namelist())
            problems = [f"não ficou no zip igual ao da pasta: {n}" for n, p in kept.items() if n not in written or z.read(n) != p.read_bytes()]
        if problems:
            return refuse(problems)
        new.rename(target)
    finally:
        new.unlink(missing_ok=True)

    print(f"{target}: {len(now)} arquivos, {target.stat().st_size / 2**20:.1f} MB, versão {version}")
    print(f"sha256 {hashlib.sha256(target.read_bytes()).hexdigest()}")
    for label, changed in (("mais", now - before), ("menos", before - now)):
        print(f"A {label} que na versão anterior: {', '.join(sorted(changed)) or 'nada'}")
    return True


def inside(z):
    """Os arquivos do zip, sem a pasta de cima, que muda de nome a cada versão."""
    return {n.split("/", 1)[1] for n in z.namelist()}


def refuse(problems):
    print("O zip não foi gerado:", *problems, sep="\n  ")
    return False


if __name__ == "__main__":
    sys.exit(0 if build(*sys.argv[1:]) else 1)
