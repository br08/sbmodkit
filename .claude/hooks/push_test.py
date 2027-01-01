"""python3 .claude/hooks/push_test.py"""
import json
import os
import shutil
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

HOOKS = Path(__file__).resolve().parent
ROOT = HOOKS.parent.parent
sys.dont_write_bytecode = True
sys.path.insert(0, str(HOOKS))
import push  # noqa: E402

# (comando, as branches enviadas: origem e destino)
COMMANDS = {
    "simples": ("git push", [("HEAD", "")]),
    "com a branch": ("git push -u origin feat/x", [("feat/x", "feat/x")]),
    "HEAD com destino": ("git push origin HEAD:refs/heads/feat/x", [("HEAD", "feat/x")]),
    "forçado": ("git push --force-with-lease origin +feat/x", [("feat/x", "feat/x")]),
    "com opção de valor": ("git push -o ci.skip origin feat/x", [("feat/x", "feat/x")]),
    "opções do git antes": ("git -c a=b --no-pager push origin feat/x", [("feat/x", "feat/x")]),
    "depois de outro comando": ("dotnet build && command git push origin feat/x 2>&1 | tail -3", [("feat/x", "feat/x")]),
    "com a saída num arquivo": ("git push origin feat/x 2>/dev/null >/tmp/x", [("feat/x", "feat/x")]),
    "numa variável": ('B=feat/x; git push origin "$B"', [("feat/x", "feat/x")]),
    "variável desconhecida": ('git push origin "feat/$NAO_EXISTE_AQUI"', [("HEAD", "")]),
    "dentro de bash -c": ('bash -c "git push origin feat/x"', [("feat/x", "feat/x")]),
    "dentro de $( )": ('x="$(git push origin feat/x 2>&1)"', [("feat/x", "feat/x")]),
    "num if": ("if true; then git push; fi", [("HEAD", "")]),
    "todas as branches": ("git push --all origin", [("HEAD", "")]),
    "apagar uma branch": ("git push origin --delete feat/x", []),
    "apagar com dois-pontos": ("git push origin :feat/x", []),
    "tag": ('git push origin "refs/tags/v$V"', []),
    "tag pelo nome": ("git push origin tag v1.0", []),
    "só as tags": ("git push --tags", []),
    "ensaio": ("git push --dry-run origin feat/x", []),
    "guardar mudanças": ("git stash push -m x", []),
    "mensagem que cita": ('git commit -m "docs: quando rodar git push"', []),
    "heredoc que cita": ("cat > a.md <<'E'\ngit push origin feat/x\nE", []),
    "busca": ("grep -rn 'git push' docs", []),
}


class Commands(unittest.TestCase):
    def test_acha_cada_push_e_so_ele(self):
        for name, (command, expected) in COMMANDS.items():
            with self.subTest(name):
                self.assertEqual(expected, [(p.source, p.target) for p in push.find(command, "/tmp")])

    def test_sabe_a_pasta_de_cada_push(self):
        for command, folder in (("git push", "/tmp"), ("cd /usr && git push", "/usr"), ("git -C /usr push", "/usr"), ("cd /usr; git -C lib push", "/usr/lib")):
            with self.subTest(command):
                self.assertEqual([folder], [p.folder for p in push.find(command, "/tmp")])


class Documents(unittest.TestCase):
    def test_acha_na_rubrica_os_comandos_que_decidem(self):
        rubric = (ROOT / "docs/RUBRIC.md").read_text(encoding="utf-8")
        self.assertEqual(3, len(push.commands(rubric, push.NEEDS_REVIEW)))
        unseen = push.commands(rubric, push.UNSEEN)
        self.assertEqual(1, len(unseen))
        self.assertIn(push.REVIEWED, unseen[0])

    def test_uma_secao_sem_comandos_e_um_erro_e_nao_um_sim(self):
        with self.assertRaises(ValueError):
            push.commands(f"### {push.NEEDS_REVIEW}\n\nNada.\n\n### Outra\n\n```bash\ngit diff\n```\n", push.NEEDS_REVIEW)


class Hook(unittest.TestCase):
    """Um repositório de mentira, com a rubrica de verdade, e o hook rodando como o Claude Code o roda."""

    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.base = Path(folder.name).resolve()
        self.repo, self.session = self.base / "repo", self.base / "claude/projects/repo/sessao"
        self.env = {**os.environ, "GIT_CONFIG_GLOBAL": "/dev/null", "GIT_CONFIG_SYSTEM": "/dev/null",
                    **{f"GIT_{who}_{what}": "teste@exemplo.com" for who in ("AUTHOR", "COMMITTER") for what in ("NAME", "EMAIL")},
                    "PATH": f"{self.base / 'bin'}:{os.environ['PATH']}"}
        (self.base / "bin").mkdir()
        self.github("[]")
        subprocess.run(["git", "init", "-q", "--bare", "-b", "main", str(self.base / "origin.git")], check=True, env=self.env)
        subprocess.run(["git", "init", "-q", "-b", "main", str(self.repo)], check=True, env=self.env)
        self.write("docs/RUBRIC.md", (ROOT / "docs/RUBRIC.md").read_text(encoding="utf-8"))
        self.write("src/SbModKit.Cli/Plan.cs", "// Confirmation")
        for name in ("push.py", "game_folder.py"):
            (self.repo / ".claude/hooks").mkdir(parents=True, exist_ok=True)
            shutil.copy(HOOKS / name, self.repo / ".claude/hooks")
        self.commit("início")
        self.git("remote", "add", "origin", str(self.base / "origin.git"))
        self.git("push", "-q", "origin", "main")
        self.git("switch", "-q", "-c", "feat/x")

    def git(self, *args):
        return subprocess.run(["git", "-C", str(self.repo), *args], check=True, capture_output=True, text=True, env=self.env).stdout.strip()

    def write(self, name, text):
        (self.repo / name).parent.mkdir(parents=True, exist_ok=True)
        (self.repo / name).write_text(text, encoding="utf-8")

    def commit(self, message):
        self.git("add", "-A")
        self.git("commit", "-q", "-m", message)
        return self.git("rev-parse", "--short", "HEAD")

    def change(self, name="src/SbModKit.Core/Merge.cs", text="1"):
        self.write(name, text)
        return self.commit(f"muda {name}")

    def github(self, answer, code=0):
        gh = self.base / "bin/gh"
        gh.write_text(f"#!/bin/sh\ncat <<'E'\n{answer}\nE\nexit {code}\n", encoding="utf-8")
        gh.chmod(0o755)

    def reviews(self, *answers, agent="revisor", tool=True):
        """Como o Claude Code guarda a conversa de um subagente. Cada resposta é (commit, veredito)."""
        folder = self.session / "subagents"
        folder.mkdir(parents=True, exist_ok=True)
        n = len(list(folder.glob("*.jsonl")))
        (folder / f"agent-{n}.meta.json").write_text(json.dumps({"agentType": agent}), encoding="utf-8")
        lines = []
        for i, (commit, verdict) in enumerate(answers):
            text = f"Commit revisto: {commit}\n\n| Item | Resposta |\n\n{verdict}"
            block = {"type": "tool_use", "name": "SubagentHandback", "input": {"message": text}} if tool else {"type": "text", "text": text}
            lines.append(json.dumps({"type": "assistant", "timestamp": f"2027-01-01T0{n}:0{i}:00.000Z", "message": {"content": [block]}}))
            lines.append(json.dumps({"type": "api-request-blob", "message": {"content": [block]}}))  # cópia sem data, que não conta
        (folder / f"agent-{n}.jsonl").write_text("\n".join(lines), encoding="utf-8")

    def run_hook(self, command="git push -u origin feat/x", cwd=None):
        call = {"hook_event_name": "PreToolUse", "tool_name": "Bash", "tool_input": {"command": command}, "cwd": str(cwd or self.repo),
                "transcript_path": f"{self.session}.jsonl"}
        r = subprocess.run([sys.executable, "-I", str(self.repo / ".claude/hooks/push.py")], input=json.dumps(call).encode(), capture_output=True, env=self.env)
        self.assertEqual((0, b""), (r.returncode, r.stderr))
        return json.loads(r.stdout) if r.stdout else {}

    def refused(self, *args, **kwargs):
        output = self.run_hook(*args, **kwargs).get("hookSpecificOutput")
        if not output:
            return ""
        self.assertEqual("deny", output["permissionDecision"])
        return output["permissionDecisionReason"]

    def test_sem_revisor_so_passa_o_que_nao_precisa_dele(self):
        self.change("docs/DECISOES.md")
        self.assertEqual("", self.refused())
        self.change()
        self.assertIn("Merge.cs", self.refused())

    def test_a_aprovacao_libera_e_a_reprovacao_nao(self):
        commit = self.change()
        for verdict, free in (("REPROVADO", False), ("APROVADO", True), ("**APROVADO COM LACUNAS**", True), ("Falta ver o resto.", False)):
            with self.subTest(verdict):
                self.reviews((commit, verdict))
                self.assertEqual(free, not self.refused())

    def test_vale_a_ultima_resposta_sobre_a_branch(self):
        first = self.change()
        self.reviews((first, "APROVADO"))
        second = self.change(text="2")
        self.reviews((first, "REPROVADO"), (second, "APROVADO"))
        self.assertEqual("", self.refused())
        self.reviews((second, "REPROVADO"))
        self.assertIn("reprovou", self.refused())

    def test_a_resposta_sem_a_ferramenta_de_entrega_tambem_vale(self):
        self.reviews((self.change(), "APROVADO"), tool=False)
        self.assertEqual("", self.refused())

    def test_so_o_revisor_aprova(self):
        self.reviews((self.change(), "APROVADO"), agent="general-purpose")
        self.assertIn("ainda não respondeu", self.refused())

    def test_a_aprovacao_de_outra_branch_nao_conta(self):
        other = self.change()
        self.reviews((other, "APROVADO"))
        self.git("switch", "-q", "-c", "feat/y", "main")
        self.change(text="3")
        self.assertIn("ainda não respondeu", self.refused("git push origin feat/y"))

    def test_codigo_depois_da_aprovacao_volta_ao_revisor(self):
        self.reviews((self.change(), "APROVADO COM LACUNAS"))
        self.change("tests/MergeTests.cs")
        self.change("docs/DECISOES.md")
        self.assertEqual("", self.refused())
        self.change(text="4")
        self.assertIn("ele não viu", self.refused())

    def test_afrouxar_a_rubrica_na_propria_branch_nao_libera(self):
        self.change()
        self.write("docs/RUBRIC.md", (self.repo / "docs/RUBRIC.md").read_text(encoding="utf-8").replace("-- . ':!docs'", "-- docs"))
        self.commit("afrouxa")
        self.assertIn("ainda não respondeu", self.refused())

    def test_confere_a_branch_enviada_e_nao_a_atual(self):
        self.change()
        self.git("switch", "-q", "main")
        self.assertIn("ainda não respondeu", self.refused())
        self.assertEqual("", self.refused("git push origin main"))

    def test_numa_subpasta_e_numa_worktree(self):
        self.change()
        self.assertIn("ainda não respondeu", self.refused("cd src && git push origin feat/x"))
        self.git("worktree", "add", "-q", str(self.base / "outra"), "-b", "feat/z")
        self.assertIn("ainda não respondeu", self.refused("git push origin feat/z", cwd=self.base / "outra"))

    def test_outro_repositorio_nao_e_da_conta_dele(self):
        self.change()
        subprocess.run(["git", "clone", "-q", str(self.repo), str(self.base / "outro")], check=True, env=self.env)
        self.assertEqual("", self.refused("git push", cwd=self.base / "outro"))

    def test_o_commit_e_o_push_vao_em_comandos_separados(self):
        self.reviews((self.change(), "APROVADO"))
        for command in ("git commit -qam x && git push origin feat/x", "git merge origin/main; git push"):
            with self.subTest(command):
                self.assertIn("num comando à parte", self.refused(command))

    def test_espera_os_testes_do_github(self):
        self.change("docs/DECISOES.md")
        for status, free in (("in_progress", False), ("queued", False), ("completed", True)):
            with self.subTest(status):
                self.github(json.dumps([{"status": status, "databaseId": 7}]))
                self.assertEqual(free, not self.refused())

    def test_sem_o_gh_avisa_e_deixa_passar(self):
        self.change("docs/DECISOES.md")
        self.github("", code=4)
        output = self.run_hook()
        self.assertNotIn("hookSpecificOutput", output)
        self.assertIn("testes do GitHub", output["systemMessage"])

    def test_sem_conseguir_conferir_a_revisao_recusa(self):
        self.change()
        self.git("update-ref", "-d", "refs/remotes/origin/main")
        self.assertIn("Não consegui conferir", self.refused())

    def test_um_comando_ilegivel_com_push_e_recusado_e_sem_push_nao(self):
        self.assertIn("num comando à parte", self.refused("git push origin 'feat/x"))
        self.assertEqual("", self.refused("echo 'feat/x"))


if __name__ == "__main__":
    unittest.main()
