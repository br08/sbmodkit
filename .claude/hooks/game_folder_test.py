"""python3 .claude/hooks/game_folder_test.py"""
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HOOK = Path(__file__).with_name("game_folder.py")
sys.dont_write_bytecode = True
sys.path.insert(0, str(HOOK.parent))
from game_folder import reason_to_ask  # noqa: E402

# Em partes, para o hook não perguntar quando este arquivo roda
GAMES = "/mnt/d/Games"
GAME = f"{GAMES}/Stellar Blade"
MODS = f"{GAME}/SB/Content/Paks/~mods"

ASKS = {
    "sbmod confirmado": "dotnet src/SbModKit.Cli/bin/Debug/net10.0/sbmod.dll profile use Testes --confirm 3ed5f192 < /dev/null | tail -3",
    "sbmod numa função": 'sb() { dotnet sbmod.dll "$@"; }\nsb install 00_Merged_P --confirm=9c6b464f',
    "sbmod no Windows": 'cmd.exe /c "sbmod.exe rollback --confirm 1234"',
    "sbmod com --game no jogo": f'sbmod --game "{GAME}" toggle --on X --confirm 71c815ba',
    "cp": f'cp a.pak "{MODS}/"',
    "cp com espaço escapado": f"cp a.pak {GAMES}/Stellar\\ Blade/SB/",
    "cp -t": f'cp -t "{MODS}" a.pak b.pak',
    "variável": f'P="{GAME}/SB"; rm -r -- "$P/Content/Paks/~mods/X_P"',
    "variável em ${}": f'P="{GAME}/SB"\nmv x "${{P}}/x"',
    "cd e caminho relativo": f'cd "{GAME}" && if true; then rm SB/x; fi',
    "for": f'for f in "{MODS}"/*.pak; do rm "$f"; done',
    "mover para fora": f'mv "{MODS}/X_P.pak" /tmp/',
    "redirecionamento": f'echo 1 > "{GAME}/SB/x.txt"',
    "tee": f'echo 1 | sudo tee -a "{GAME}/SB/x.txt"',
    "sed -i": f'sed -i s/a/b/ "{GAME}/SB/Binaries/Win64/ue4ss/Mods/mods.txt"',
    "find -delete": f'find "{MODS}" -name "*.bak" -delete',
    "find -exec": f'find "{MODS}" -name "*.bak" -exec rm {{}} \\;',
    "xargs": f'find "{MODS}" -name "*.bak" -print0 | xargs -0 rm',
    "while read": f'find "{MODS}" -name "*.bak" | while read -r f; do rm "$f"; done',
    "bash -c": f"bash -c 'rm \"{MODS}/x\"'",
    "$( )": f'x="$(rm "{MODS}/x")"',
    "unzip -d": f'unzip -o mod.zip -d "{MODS}"',
    "unzip na pasta atual": f'cd "{MODS}" && unzip mod.zip',
    "retoc": f'tools/retoc.exe to-zen saida "D:\\Games\\Stellar Blade\\SB\\Content\\Paks\\~mods\\X_P.utoc"',
    "PowerShell": "powershell.exe -Command \"Remove-Item 'D:\\Games\\Stellar Blade\\SB\\x'\"",
    "python na pasta": f'cd "{MODS}" && python3 - <<\'EOF\'\nimport os\nos.rename("a", "b")\nEOF',
    "python com a pasta no argumento": f"cat > /tmp/m.py <<'EOF'\nimport shutil, sys\nshutil.copy2(sys.argv[1], sys.argv[2])\nEOF\npython3 /tmp/m.py a \"{MODS}\"",
    "script do shell": f"cat > /tmp/m.sh <<'EOF'\nrm \"$1/x\"\nEOF\nbash /tmp/m.sh \"{MODS}\"",
    "a pasta de cima": f"rm -rf {GAMES}",
    "curinga": f"rm -rf {GAMES}/Stellar*",
    "aspas que não fecham": f'rm "{MODS}/x',
}

FREE = {
    "plano sem código": "sbmod profile use Testes",
    "--game em outra pasta": "sbmod --game /tmp/jogo-falso toggle --off X --confirm 71c815ba",
    "procurar por --confirm": "grep -rn -- --confirm src/SbModKit.Cli",
    "commit que cita --confirm": f'git commit -m "fix(cli): o --confirm grava em {GAME}"',
    "ls com 2>&1": f'cd "{MODS}" && ls -la 2>&1 | head',
    "copiar do jogo": f'S=/tmp/s; mkdir -p $S && cp "{GAME}/SB/Binaries/Win64/CPS/CPS.log" $S/',
    "redirecionar para fora": f'cd "{MODS}"; ls > /tmp/lista.txt 2>/dev/null',
    "find com parênteses": f'cd "{MODS}" && find . \\( -iname "*.pak" -o -iname "*.utoc" \\) | sort',
    "while read só lendo": f"find \"{MODS}\" -print0 | while IFS= read -r -d '' f; do echo \"$f\" | tr -d '\\r'; done",
    "unzip -l": f'cd "{MODS}" && unzip -l X.zip',
    "retoc lendo": f'tools/retoc.exe to-legacy "{MODS}" /tmp/saida',
    "teste de existência": f'[ -d "{MODS}" ] && echo ok',
    "heredoc que só cita": f'cat > /tmp/x.md <<EOF\nrm "{MODS}/x"\nEOF',
    "python lendo": f"cd \"{MODS}\" && python3 -c 'print(open(\"mods.txt\").read())'",
    "voltar e gravar": f'cd "{MODS}" && ls; cd /tmp && rm -f x',
    "outra pasta do disco": 'cp a.pak "/mnt/d/Modding/Stellar Blade/Mods/"',
    "comum": "dotnet build SbModKit.sln -v q 2>&1 | tail -3",
}

# Também em partes, pelo mesmo motivo; {root} é uma cópia vazia das pastas do projeto
CACHE = "cache/dev"
BUILDS = f"{CACHE}/builds"

REMOVES_BUILDS = {
    "rm": f"rm -rf {BUILDS}/cd3d0b17e6ee",
    "a pasta toda": f"rm -rf {BUILDS}/",
    "mv": f"mv {BUILDS} /tmp/x",
    "uma pasta que a contém": f"rm -rf {CACHE}",
    "o cache todo": "rm -rf cache",
    "o projeto todo": "rm -rf {root}",
    "curinga": "rm -rf cache/*",
    "cd": f"cd {CACHE} && rm -rf builds",
    "variável": 'C={root}/cache; rm -rf "$C/dev"',
    "find -delete": f"find {BUILDS} -type f -delete",
    "xargs": f"ls -d {BUILDS}/* | xargs rm -rf",
    "for": f'for b in $(ls {BUILDS}); do rm -rf "$b"; done',
    "git clean -x": "git clean -fdx",
    "git clean -X com -C": "cd /tmp; git -C {root} clean -fX",
    "git clean só no cache": "git clean -fdx cache",
    "python": f"python3 -c 'import shutil; shutil.rmtree(\"{BUILDS}/x\")'",
    "python no cache todo": "python3 -c 'import shutil; shutil.rmtree(\"cache\")'",
    "Windows": f"cmd.exe /c 'rd /s /q \\\\wsl.localhost\\Debian\\p\\{BUILDS.replace('/', chr(92))}'",
    "aspas que não fecham": f'rm -rf "{BUILDS}',
}

KEEPS_BUILDS = {
    "ler": f"ls {BUILDS} && du -sh {BUILDS}/*",
    "copiar": f"cp -r {BUILDS}/x /tmp/",
    "o banco do cache": f"rm -f {CACHE}/cache.db*",
    "o cache dos testes": "rm -rf cache/testes",
    "um link para o cache": "rm link",
    "saídas da compilação": "rm -rf src/bin out",
    "git clean sem -x": "git clean -fd",
    "git clean que só mostra": "git clean -ndx",
    "git clean noutra pasta": "git clean -fdx src",
    "vanilla build": f"sbmod vanilla build --cache {CACHE}",
    "commit que cita": f'git commit -m "não apagar {BUILDS} com rm"',
}


def bash(command, cwd="/tmp"):
    return {"tool_name": "Bash", "tool_input": {"command": command}, "cwd": cwd}


class GameFolderTests(unittest.TestCase):
    def test_gravar_no_jogo_pede_confirmacao(self):
        for name, command in ASKS.items():
            with self.subTest(name):
                self.assertIsNotNone(reason_to_ask(bash(command)))

    def test_ler_e_gravar_fora_continuam_livres(self):
        for name, command in FREE.items():
            with self.subTest(name):
                self.assertIsNone(reason_to_ask(bash(command)))

    def test_a_pasta_atual_da_sessao_conta(self):
        self.assertIsNotNone(reason_to_ask(bash("rm x", GAME)))
        self.assertIsNone(reason_to_ask(bash("ls", GAME)))

    def test_apagar_as_versoes_guardadas_pede_confirmacao(self):
        with tempfile.TemporaryDirectory() as root:
            Path(root, BUILDS, "cd3d0b17e6ee").mkdir(parents=True)
            Path(root, "cache/testes").mkdir()
            Path(root, "src").mkdir()
            Path(root, "link").symlink_to(Path(root, "cache"))
            for cases, asks in ((REMOVES_BUILDS, True), (KEEPS_BUILDS, False)):
                for name, command in cases.items():
                    with self.subTest(name):
                        reason = reason_to_ask(bash(command.replace("{root}", root), root))
                        self.assertEqual(asks, reason is not None, reason)
                        if asks:
                            self.assertIn("rebase", reason)

    def test_ferramentas_de_edicao(self):
        def write(path):
            return reason_to_ask({"tool_name": "Write", "tool_input": {"file_path": path}, "cwd": "/tmp"})

        self.assertIsNotNone(write(f"{GAME}/SB/x.txt"))
        self.assertIsNotNone(write(f"/tmp/..{GAME}/x"))
        self.assertIsNone(write("/tmp/x.txt"))

    def test_link_simbolico_para_o_jogo(self):
        with tempfile.TemporaryDirectory() as folder:
            link = Path(folder, "jogo")
            link.symlink_to(GAME)
            self.assertIsNotNone(reason_to_ask({"tool_name": "Edit", "tool_input": {"file_path": f"{link}/x"}, "cwd": "/"}))

    def test_o_motivo_lembra_a_regra_da_mods_disabled(self):
        reason = reason_to_ask(bash(f'cp a.zip "{GAME}/SB/Content/Paks/~mods_disabled/"'))
        self.assertIn("só para mods desativados", reason)

    def test_resposta_do_hook(self):
        def run(call):
            return subprocess.run([sys.executable, HOOK], input=json.dumps(call), capture_output=True, text=True, check=True).stdout

        answer = json.loads(run(bash(f'rm "{MODS}/x"')))["hookSpecificOutput"]
        self.assertEqual(("PreToolUse", "ask"), (answer["hookEventName"], answer["permissionDecision"]))
        self.assertEqual("", run(bash("ls")))


if __name__ == "__main__":
    unittest.main()
