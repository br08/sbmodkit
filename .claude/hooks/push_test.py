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
    "pelo caminho": ("/usr/bin/git push origin feat/x; git.exe push origin feat/x", [("feat/x", "feat/x")] * 2),
    "duas branches": ("git push origin feat/x main", [("feat/x", "feat/x"), ("main", "main")]),
    "com a saída num arquivo": ("git push origin feat/x 2>/dev/null >/tmp/x", [("feat/x", "feat/x")]),
    "com o que vem depois": ("command git push origin feat/x 2>&1 | tail -3; gh pr create --fill && for i in 1 2; do echo $i; done", [("feat/x", "feat/x")]),
    "depois do que só lê": ("GIT_PAGER=cat git status -sb | head -3 && git fetch -q origin; git branch --show-current\ngit log -1; which git; echo 'a; b' > /tmp/x\ngit push origin feat/x",
                            [("feat/x", "feat/x")]),
    "numa variável": ('export B=feat/x; V=1; git push origin "${B}-$V"', [("feat/x-1", "feat/x-1")]),
    "com comentários": ("# don`t (esperar\ngit push origin feat/x  # depois d'a `revisão", [("feat/x", "feat/x")]),
    "depois de um heredoc": ("cat > /tmp/a <<'E'\ngit commit; (cd x\nE\ngit push origin feat/x", [("feat/x", "feat/x")]),
    "entre aspas": ("git 'push' \"origin\" feat/\\x", [("feat/x", "feat/x")]),
    "apagar uma branch": ("git push origin --delete feat/x", []),
    "apagar com dois-pontos": ("git push origin :feat/x", []),
    "apagar depois do merge": ("gh pr merge 1 --body \"$(cat <<'E'\nx\nE\n)\" && git switch main && git push origin --delete feat/x", []),
    "tag": ('git tag -a "v$V" && git push origin "refs/tags/v$V"', []),
    "tag pelo nome": ("git push origin tag v1.0", []),
    "só as tags": ("git push --tags", []),
    "ensaio": ("git push --dry-run origin feat/x", []),
    "guardar mudanças": ("git stash push -m x", []),
    "mensagem que cita": ('git commit -m "docs: quando rodar git push"', []),
    "mensagem que cita entre crases": ("git commit -m 'docs: o `git push origin feat/x` espera'", []),
    "commit com heredoc que cita": ("git commit -m \"$(cat <<'E'\ndocs: o git push origin feat/x\nE\n)\"", []),
    "PR com heredoc que cita": ("gh pr create --body \"$(cat <<'E'\nO `git push` espera o revisor.\nE\n)\"", []),
    "depois de um bash -c": ('bash -c "echo $(date)"; gh pr create --body "o git push espera"', []),
    "heredoc que cita": ("cat > a.md <<'E'\ngit push origin feat/x\nE", []),
    "busca": ("grep -rn 'git push' docs", []),
    "eco": ("echo git push origin feat/x", []),
}

# Os que enviam algo que o texto do comando não deixa conferir, com uma parte do motivo
UNCLEAR = {
    "todas as branches": ("git push --all origin", "várias"),
    "espelho": ("git push --mirror origin", "várias"),
    "as de mesmo nome": ("git push origin :", "várias"),
    "curinga": ("git push origin 'refs/heads/*'", "várias"),
    "variável desconhecida": ('git push origin "feat/$NAO_EXISTE_AQUI"', "$NAO_EXISTE_AQUI"),
    "destino desconhecido": ('B=$(cat nome); git push origin "HEAD:$B"', "$(cat nome)"),
    "pasta desconhecida": ('cd "$NAO_EXISTE_AQUI" && git push origin feat/x', "a que pasta"),
    "pasta anterior": ("cd /usr; cd -; git push origin feat/x", "a que pasta"),
    "outro repositório por opção": ("git --git-dir=/usr/.git push origin feat/x", "--git-dir"),
    "outro repositório por variável": ("GIT_DIR=/usr/.git git push origin feat/x", "GIT_DIR"),
    "depois de um ( )": ("(cd /usr && ls); git push origin feat/x", "`(`"),
    "dentro de um ( )": ("(cd /usr && git push origin feat/x)", "`(`"),
    "depois de um popd": ("pushd /usr; popd; git push origin feat/x", "`pushd`"),
    "depois de um &": ("cd /usr && ls & git push origin feat/x", "`&`"),
    "depois de um ||": ("cd /usr || git push origin feat/x", "`||`"),
    "cd num pipe": ("cd /usr | ls; git push origin feat/x", "`|`"),
    "case": ("case a in a) cd /usr;; esac; git push origin feat/x", "`case`"),
    "if": ("if true; then git push origin feat/x; fi", "`then`"),
    "for": ('for b in main feat/x; do git push origin "$b"; done', "`do`"),
    "while": ('git branch -a | while read -r b; do git push origin "$b"; done', "`do`"),
    "xargs": ("echo feat/x | xargs git push origin", "`xargs`"),
    "env": ("env -u X git push origin feat/x", "`env`"),
    "setsid": ("setsid /usr/bin/git push origin feat/x", "`setsid`"),
    "função": ('f() { git push origin "$1"; }; f feat/x', "`{`"),
    "bash -c": ('bash -c "git push origin feat/x"', "dentro de outro comando"),
    "bash com heredoc": ("bash <<'E'\ngit push origin feat/x\nE", "dentro de outro comando"),
    "$( )": ('x="$(git push origin feat/x 2>&1)"', "dentro de outro comando"),
    "crases": ("x=`git push origin feat/x`", "dentro de outro comando"),
    "crases entre aspas": ('echo "foi: `git push origin feat/x`"', "dentro de outro comando"),
    "<( )": ("cat <(git push origin feat/x)", "`(`"),
    "commit antes": ("git commit -qam x && git push origin feat/x", "`git commit"),
    "merge antes": ("git merge origin/main; git push", "`git merge"),
    "commit em outra pasta": ("git commit -qam x && cd src && git push origin feat/x", "`git commit"),
    "commit dentro de bash -c": ("bash -c 'git commit -qam x'; git push origin feat/x", "`bash"),
    "outro programa antes": ("gh pr checkout 3 && git push", "`gh pr checkout 3`"),
    "branch movida": ("git branch -f feat/x outra && git push origin feat/x", "`git branch"),
    "branch refeita": ("git branch -D feat/x; git branch feat/x outra; git push origin feat/x", "`git branch"),
    "branch trazida": ("git fetch origin main:feat/x && git push origin feat/x", "`git fetch"),
}


class Commands(unittest.TestCase):
    def test_acha_cada_push_e_so_ele(self):
        for name, (command, expected) in COMMANDS.items():
            with self.subTest(name):
                self.assertEqual([(*e, "") for e in expected], [(p.source, p.target, p.unclear) for p in push.find(command, "/tmp")])

    def test_nao_supoe_o_que_o_comando_nao_diz(self):
        for name, (command, reason) in UNCLEAR.items():
            with self.subTest(name):
                self.assertIn(reason, " ".join(p.unclear for p in push.find(command, "/tmp")))

    def test_sabe_a_pasta_de_cada_push(self):
        for command, folder in (("git push", "/tmp"), ("cd /usr && git push", "/usr"), ("git -C /usr push", "/usr"), ("cd /usr; git -C lib push", "/usr/lib"),
                                ('S=/usr; cd "$S/lib"\ngit push', "/usr/lib"), ("cd ~ && git push", str(Path.home()))):
            with self.subTest(command):
                self.assertEqual([((folder,), "")], [(p.folders, p.unclear) for p in push.find(command, "/tmp")])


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
        self.assertEqual("", self.refused(f"cd {self.base / 'outro'} && git commit -qam x; dotnet build; git push"))
        # Sem saber em qual das duas pastas ele roda, vale a que é daqui
        self.assertIn("num comando só dele", self.refused(f"(cd {self.base / 'outro'} && ls); git push"))

    def test_o_que_nao_da_para_conferir_e_recusado_mesmo_com_a_aprovacao(self):
        self.write("src/a.txt", "1")
        self.reviews((self.change(), "APROVADO"))
        self.assertEqual("", self.refused())
        for name, (command, _) in UNCLEAR.items():
            with self.subTest(name):
                self.assertIn("num comando só dele", self.refused(command))

    def test_a_branch_atual_por_extenso_e_a_da_pasta_em_que_se_pergunta(self):
        self.reviews((self.change(), "APROVADO"))
        for command in ('git push -u origin "$(git branch --show-current)"', 'B=$(command git rev-parse --abbrev-ref HEAD)\ngit push origin "HEAD:$B"',
                        'cd "$(git rev-parse --show-toplevel)" && git push'):
            with self.subTest(command):
                self.assertEqual("", self.refused(command, cwd=self.repo / "src"))
        other = self.base / "outra"
        self.git("worktree", "add", "-q", str(other), "-b", "feat/w", "main")
        (other / "src/novo.cs").write_text("1", encoding="utf-8")
        for args in (("add", "-A"), ("commit", "-qm", "sem revisão")):
            subprocess.run(["git", "-C", str(other), *args], check=True, env=self.env)
        self.assertIn("ainda não respondeu", self.refused(f'cd "{other}" && B=$(git branch --show-current); cd "{self.repo}" && git push origin "$B"'))

    def test_um_comentario_ou_um_heredoc_nao_derruba_um_push_aprovado(self):
        self.reviews((self.change(), "APROVADO"))
        for command in ("git push origin feat/x  # depois da revisão", "echo \"$(cat <<'E'\ngit push\nE\n)\"; git push origin feat/x"):
            with self.subTest(command):
                self.assertEqual("", self.refused(command))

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
        for part in ("testes do GitHub de feat/x", "o push seguiu", "gh auth status"):
            self.assertIn(part, output["systemMessage"])

    def test_sem_conseguir_conferir_a_revisao_recusa(self):
        self.change()
        self.git("update-ref", "-d", "refs/remotes/origin/main")
        self.assertIn("Não consegui conferir", self.refused())

    def test_um_comando_ilegivel_com_push_e_recusado_e_sem_push_nao(self):
        self.assertIn("num comando só dele", self.refused("git push origin 'feat/x"))
        self.assertEqual("", self.refused("echo 'feat/x"))

    def test_um_comando_que_se_repete_sem_fim_nao_para_o_trabalho(self):
        self.assertEqual("", self.refused('x=$(eval "$x"); bash -c "$x $x"; eval "$x"'))


if __name__ == "__main__":
    unittest.main()
