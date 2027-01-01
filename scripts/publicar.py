"""Gera a pasta do programa para o Windows: compila, copia tools/ e confere os hashes com tools/versions.json.

    python3 scripts/publicar.py                    gera out/SBModKit-win-x64
    python3 scripts/publicar.py --destino <pasta>  gera em outra pasta; aceita D:\\... no WSL

A pasta que estava no destino só sai quando a nova está pronta e conferida, e fica ao lado, com .anterior no nome.
"""
import argparse
import hashlib
import json
import os
import re
import shutil
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
TOOLS = ROOT / "tools"
APP = ROOT / "src" / "SbModKit.App"
EXE = "SbModKit.exe"


def main():
    parser = argparse.ArgumentParser(description="Gera a pasta do programa para o Windows.")
    parser.add_argument("--destino", type=folder, default=ROOT / "out" / "SBModKit-win-x64", metavar="PASTA",
                        help="a pasta do programa; sem isto, out/SBModKit-win-x64")
    target = parser.parse_args().destino
    new, leaving, previous = (target.with_name(target.name + end) for end in (".novo", ".saindo", ".anterior"))

    check_target(target)
    if leaving.exists():
        sys.exit(f"{leaving} ficou de uma troca interrompida. Veja o que há nela e em {target} antes de continuar.")
    tools = json.loads((TOOLS / "versions.json").read_text(encoding="utf-8"))["tools"].values()
    check_tools(TOOLS, tools)

    print(f"Compilando {version()}…", flush=True)
    remove(new)
    try:
        build(new)
        (new / "tools").mkdir()
        for file in ["versions.json", *(t["file"] for t in tools)]:
            shutil.copyfile(TOOLS / file, new / "tools" / file)
        check_tools(new / "tools", tools)
        if not (new / EXE).is_file():
            sys.exit(f"A compilação não gerou o {EXE}. A pasta de antes não mudou.")
        only_before = names(target) - names(new)
        swap(new, target, leaving, previous)
    except subprocess.CalledProcessError:
        sys.exit("A compilação falhou. A pasta de antes não mudou.")
    finally:
        remove(new)

    print(f"Pronto: {target}")
    if previous.exists():
        print(f"A versão anterior está em {previous}, até a próxima publicação.")
    if only_before:
        print(f"Só existia na anterior: {', '.join(sorted(only_before))}. Se for algo seu, tire de lá antes de publicar de novo.")


def build(new):
    # Com a pasta obj de sempre, um restore de outro programa, como a extensão de C# do VS Code, tira dela o win-x64
    # no meio da compilação, e ela falha com NETSDK1047
    subprocess.run(["dotnet", "publish", str(APP), "-c", "Release", "-r", "win-x64", "--self-contained",
                    "--disable-build-servers", "-nologo", "-v", "quiet",
                    "--artifacts-path", str(ROOT / "out" / ".compilacao"), "-o", str(new)], check=True)


def folder(text):
    """O caminho dado; no WSL, D:\\Pasta vira /mnt/d/Pasta."""
    if os.name != "nt" and (m := re.match(r"([A-Za-z]):[\\/](.*)", text)):
        text = f"/mnt/{m[1].lower()}/" + m[2].replace("\\", "/")
    return Path(text).resolve()


def check_target(target):
    if any((p / "SB" / "Content" / "Paks").is_dir() for p in (target, *target.parents)):
        sys.exit(f"{target} fica na pasta do jogo. Escolha uma pasta fora dela.")
    if not target.exists():
        return
    if not target.is_dir() or (names(target) and not (target / EXE).is_file()):
        sys.exit(f"{target} já existe e não é uma pasta do programa. Nada foi feito.")
    if (target / EXE).is_file():
        try:
            # O Windows não deixa abrir para escrita um programa que está em uso; abrir assim não muda o arquivo
            open(target / EXE, "r+b").close()
        except OSError:
            sys.exit(f"O programa de {target} está aberto. Feche-o e rode de novo. Nada foi feito.")


def check_tools(where, tools):
    wrong = [t["file"] for t in tools if not (where / t["file"]).is_file() or sha256(where / t["file"]) != t["sha256"]]
    if wrong:
        sys.exit(f"Em {where}, falta ou não é a versão de versions.json: {', '.join(wrong)}. A pasta de antes não mudou.")


def swap(new, target, leaving, previous):
    had = target.exists()
    try:
        if had:
            target.rename(leaving)
        new.rename(target)
    except OSError as e:
        if leaving.exists() and not target.exists():
            leaving.rename(target)
        sys.exit(f"Não deu para trocar a pasta ({e.strerror}). Feche o programa e as janelas abertas nela. A de antes não mudou.")
    if had:
        remove(previous)
        leaving.rename(previous)


def version():
    def git(*args):
        return subprocess.run(["git", "-C", str(ROOT), *args], capture_output=True, text=True, encoding="utf-8").stdout.strip()

    changed = " com mudanças ainda não commitadas" if git("status", "--porcelain", "--untracked-files=no") else ""
    return f"{git('rev-parse', '--abbrev-ref', 'HEAD')} {git('log', '-1', '--format=%h (%cs)')}{changed}"


def names(path):
    return {p.name for p in path.iterdir()} if path.is_dir() else set()


def remove(path):
    if path.exists():
        shutil.rmtree(path)


def sha256(path):
    with open(path, "rb") as f:
        return hashlib.file_digest(f, "sha256").hexdigest()


if __name__ == "__main__":
    main()
