"""python3 .claude/hooks/game_folder_test.py"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HOOK = Path(__file__).with_name("game_folder.py")
sys.dont_write_bytecode = True
sys.path.insert(0, str(HOOK.parent))
import game_folder  # noqa: E402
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
    "depois de um ( cd )": f'cd "{MODS}"; (cd /tmp && ls); rm x',
    "depois de um cd -": f'cd "{MODS}"; cd /tmp; cd -; rm x',
    "depois de um popd": f'cd "{MODS}"; pushd /usr; pushd /tmp; popd; popd; rm x',
    "crases": f'x="`rm \'{MODS}/x\'`"',
    "heredoc dentro de $( )": f'x="$(bash <<\'EOF\'\nrm "{MODS}/x"\nEOF\n)"',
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
    "depois de um ( cd ) no jogo": f'(cd "{MODS}" && ls); rm x',
    "heredoc que só cita, dentro de $( )": f'git commit -m "$(cat <<\'EOF\'\nnão rode rm "{MODS}/x" --confirm\nEOF\n)"',
    "crases que só citam": f"git commit -m 'não rode `rm \"{MODS}/x\"`'",
    "heredoc que só cita": f'cat > /tmp/x.md <<EOF\nrm "{MODS}/x"\nEOF',
    "python lendo": f"cd \"{MODS}\" && python3 -c 'print(open(\"mods.txt\").read())'",
    "voltar e gravar": f'cd "{MODS}" && ls; cd /tmp && rm -f x',
    "outra pasta do disco": 'cp a.pak "/mnt/d/Modding/Stellar Blade/Mods/"',
    "comum": "dotnet build SbModKit.sln -v q 2>&1 | tail -3",
}

DISABLED = f"{GAME}/SB/Content/Paks/~mods_disabled"
LOGIC = f"{GAME}/SB/Content/Paks/LogicMods"
WIN64 = f"{GAME}/SB/Binaries/Win64"

# Com ~mods e ~mods_disabled na lista
FREE_WITH_LIST = {
    "sbmod confirmado": "sbmod profile use Testes --confirm 3ed5f192",
    "sbmod no Windows": 'cmd.exe /c "sbmod.exe rollback --confirm 1234"',
    "cp": f'cp a.pak "{MODS}/"',
    "apagar um mod": f'rm -r "{MODS}/X_P"',
    "mover de uma para a outra": f'mv "{MODS}/X_P" "{DISABLED}"',
    "outras maiúsculas": f'rm "{MODS.replace("Games", "games").replace("Paks", "paks")}/x"',
    "cd e caminho relativo": f'cd "{MODS}" && rm x',
    "xargs": f'find "{MODS}" -name "*.bak" -print0 | xargs -0 rm',
    "while read": f'find "{MODS}" -name "*.bak" | while read -r f; do rm "$f"; done',
    "espaço escapado": f"find {MODS.replace(' ', chr(92) + ' ')} -name x | xargs rm",
    "PowerShell": "powershell.exe -Command \"Remove-Item 'D:\\Games\\Stellar Blade\\SB\\Content\\Paks\\~mods\\x'\"",
    "python com a pasta no argumento": f"cat > /tmp/m.py <<'EOF'\nimport shutil, sys\nshutil.copy2(sys.argv[1], sys.argv[2])\nEOF\npython3 /tmp/m.py a \"{MODS}\"",
    "python com a pasta no texto": f"python3 - <<'EOF'\nimport os\nos.remove('{MODS}/x')\nEOF",
}

ASKS_WITH_LIST = {
    "outra pasta": f'cp a.pak "{LOGIC}/"',
    "nome parecido": f'cp a.pak "{MODS}2/"',
    "subir da pasta": f'rm "{MODS}/../x"',
    "a pasta inteira": f'rm -rf "{MODS}/"',
    "mover a pasta inteira": f'mv "{MODS}" "{DISABLED}/"',
    "a pasta de cima": f'rm -rf "{GAME}/SB/Content/Paks"',
    "o jogo todo": f"rm -rf {GAMES}",
    "de dentro para fora dela": f'mv "{MODS}/x" "{LOGIC}/"',
    "script que cita também outra": f"python3 - <<'EOF'\nimport shutil\nshutil.move('{MODS}/x', '{LOGIC}')\nEOF",
    "xargs com o jogo todo": f'find "{GAME}" -name "*.bak" | xargs rm',
}

# O que uma autorização põe na lista
LISTED = {
    "sbmod": ("sbmod profile use Testes --confirm 3ed5f192", (MODS, DISABLED)),
    "a pasta dos mods, não a do mod": (f'rm "{MODS}/X_P/X_P.pak"', (MODS,)),
    "do Windows": ("powershell.exe -Command \"Remove-Item 'D:\\Games\\Stellar Blade\\SB\\Content\\Paks\\LogicMods\\x'\"", (LOGIC,)),
    "UE4SS": (f'sed -i s/a/b/ "{WIN64}/ue4ss/Mods/mods.txt"', (f"{WIN64}/ue4ss",)),
    "outra pasta de mod": (f'echo 1 > "{WIN64}/CPS/CPS.log"', (f"{WIN64}/CPS",)),
    "xargs": (f'find "{MODS}" -name "*.bak" | xargs rm', (MODS,)),
    "uma pasta do próprio jogo": (f'cp a.pak "{GAME}/SB/Content/Paks/a.pak"', ()),
    "a raiz do jogo": (f'touch "{GAME}/x.txt"', ()),
    "curinga na pasta": (f'rm "{WIN64}/C*/x"', ()),
    "script que cita o jogo todo": (f"python3 - <<'EOF'\nimport shutil\nshutil.move('{MODS}/x', '{GAME}')\nEOF", ()),
    "as versões guardadas": ("rm -rf cache/dev" + "/builds/x", ()),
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
    def setUp(self):
        self.use_list()

    def use_list(self, *folders):
        """A lista do teste, para a do usuário não mudar o resultado."""
        game_folder.SAFE = {folder.lower() for folder in folders}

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
                            self.assertIn("rebase", reason.reason)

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
        self.assertIn("só para mods desativados", reason.reason)

    def test_nas_pastas_da_lista_nao_pergunta(self):
        self.use_list(MODS, DISABLED)
        for cases, asks in ((FREE_WITH_LIST, False), (ASKS_WITH_LIST, True), (FREE, False)):
            for name, command in cases.items():
                with self.subTest(name):
                    reason = reason_to_ask(bash(command))
                    self.assertEqual(asks, reason is not None, reason)

    def test_o_confirm_precisa_das_duas_pastas(self):
        self.use_list(MODS)
        self.assertIsNotNone(reason_to_ask(bash("sbmod toggle --off X --confirm 71c815ba")))

    def test_a_lista_nao_solta_as_versoes_guardadas(self):
        self.use_list("/tmp", "/tmp/cache")
        self.assertIsNotNone(reason_to_ask(bash(f"rm -rf {BUILDS}/x")))

    def test_o_que_uma_autorizacao_poe_na_lista(self):
        for name, (command, folders) in LISTED.items():
            with self.subTest(name):
                self.assertEqual(folders, reason_to_ask(bash(command)).folders)


class ListTests(unittest.TestCase):
    """O hook inteiro, num projeto falso com a lista dele."""

    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.temp = Path(temp.name)
        self.project = self.install("projeto")
        self.list = self.project / ".claude/pastas-seguras.txt"

    def install(self, name):
        hooks = self.temp / name / ".claude/hooks"
        hooks.mkdir(parents=True)
        shutil.copy(HOOK, hooks)
        return self.temp / name

    def run_hook(self, event, command, project=None, call="toolu_1", mode="auto"):
        data = {**bash(command), "hook_event_name": event, "tool_use_id": call, "permission_mode": mode}
        hook = (project or self.project) / ".claude/hooks/game_folder.py"
        out = subprocess.run([sys.executable, "-I", hook], input=json.dumps(data), capture_output=True, text=True, check=True,
                             env={**os.environ, "TMPDIR": str(self.temp)}).stdout
        return json.loads(out) if out else None

    def asks(self, command, **options):
        answer = self.run_hook("PreToolUse", command, **options)
        if answer is None:
            return None
        self.assertEqual("ask", answer["hookSpecificOutput"]["permissionDecision"])
        return answer["hookSpecificOutput"]["permissionDecisionReason"]

    def folders(self):
        return [line for line in self.list.read_text().splitlines() if line and line[0] != "#"] if self.list.exists() else []

    def test_autorizada_uma_vez_nao_pergunta_mais(self):
        command = "sbmod profile use Testes --confirm 3ed5f192"
        self.assertIn(f"não pergunto mais neste projeto por: {MODS}, {DISABLED}.", self.asks(command))
        self.assertEqual([], self.folders())
        self.assertIn(MODS, self.run_hook("PostToolUse", command)["systemMessage"])
        self.assertEqual([MODS, DISABLED], self.folders())
        self.assertIsNone(self.asks(command, call="toolu_2"))
        self.assertIsNone(self.asks(f'rm "{MODS}/x"', call="toolu_3"))
        self.assertIsNone(self.run_hook("PostToolUse", command, call="toolu_2"))
        self.assertEqual([MODS, DISABLED], self.folders())

    def test_autorizada_e_com_erro_tambem_conta(self):
        self.asks(f'rm "{MODS}/x"')
        self.run_hook("PostToolUseFailure", f'rm "{MODS}/x"')
        self.assertEqual([MODS], self.folders())

    def test_recusada_continua_perguntando(self):
        command = f'rm "{MODS}/x"'
        self.asks(command)
        self.run_hook("PostToolUse", "ls", call="toolu_2")  # a recusada não roda; roda outra
        self.assertEqual([], self.folders())
        self.assertIsNotNone(self.asks(command, call="toolu_3"))

    def test_sem_resposta_certa_do_usuario_nao_grava(self):
        for mode in ("bypassPermissions", "dontAsk"):
            self.assertIn("só para esta vez", self.asks(f'rm "{MODS}/x"', mode=mode))
            self.run_hook("PostToolUse", f'rm "{MODS}/x"', mode=mode)
        self.assertEqual([], self.folders())

    def test_pasta_do_proprio_jogo_vale_so_para_a_vez(self):
        command = f'touch "{GAME}/x.txt"'
        self.assertIn("só para esta vez", self.asks(command))
        self.run_hook("PostToolUse", command)
        self.assertEqual([], self.folders())

    def test_lista_escrita_a_mao(self):
        windows = MODS.replace("/mnt/d", "D:").replace("/", chr(92))
        self.list.write_bytes(f'\ufeff"{windows}{chr(92)}"\r\n# {LOGIC}\r\n\r\n{DISABLED}'.encode())
        self.assertIsNone(self.asks("sbmod undo --confirm 1"))
        self.asks(f'rm "{LOGIC}/x"')
        self.run_hook("PostToolUse", f'rm "{LOGIC}/x"')
        self.assertEqual([DISABLED, LOGIC], self.list.read_text().splitlines()[-2:])

    def test_a_worktree_usa_a_lista_do_projeto(self):
        (self.project / ".git/worktrees/w").mkdir(parents=True)
        worktree = self.install("w")
        (worktree / ".git").write_text(f"gitdir: {self.project}/.git/worktrees/w\n")
        self.asks(f'rm "{MODS}/x"', project=worktree)
        self.run_hook("PostToolUse", f'rm "{MODS}/x"', project=worktree)
        self.assertEqual([MODS], self.folders())
        self.assertIsNone(self.asks(f'rm "{MODS}/x"', project=worktree))

    def test_mudar_a_lista_por_fora_pergunta(self):
        self.assertIn("muda a lista", self.asks(f'echo "{GAME}" >> {self.list}'))
        self.assertIn("muda a lista", self.asks(f"rm {self.list}"))
        self.assertIsNone(self.asks(f"cat {self.list}"))


if __name__ == "__main__":
    unittest.main()
