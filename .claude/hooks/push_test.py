"""python3 .claude/hooks/push_test.py"""
import json
import os
import random
import shutil
import subprocess
import sys
import tempfile
import unittest
from concurrent.futures import ThreadPoolExecutor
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
    "pelo caminho": ("/usr/bin/git push origin feat/x", [("feat/x", "feat/x")]),
    "o do Windows": ("git.exe push origin feat/x", [("feat/x", "feat/x")]),
    "duas branches": ("git push origin feat/x main", [("feat/x", "feat/x"), ("main", "main")]),
    "com a saída num arquivo": ("git push origin feat/x 2>/dev/null >/tmp/x", [("feat/x", "feat/x")]),
    "com o que vem depois": ("command git push origin feat/x 2>&1 | tail -3; gh pr create --fill && for i in 1 2; do echo $i; done", [("feat/x", "feat/x")]),
    "numa variável": ('B=feat/x; V=1 && C="$B"\ngit push origin "${C}-$V"', [("feat/x-1", "feat/x-1")]),
    "com comentários": ("# don`t (esperar\ngit push origin feat/x  # depois d'a `revisão", [("feat/x", "feat/x")]),
    "depois de uma barra": ("cd /tmp && \\\n  git push \\\n  origin feat/x", [("feat/x", "feat/x")]),
    "depois de um comentário com barra": ("# veja \\\ngit push origin feat/x", [("feat/x", "feat/x")]),
    "depois de um comentário com heredoc": ("# cat <<E\ngit push origin feat/x\nE", [("feat/x", "feat/x")]),
    "na linha de um heredoc": ("git push origin feat/x && cat <<'E'\ngit commit\nE", [("feat/x", "feat/x")]),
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
    "heredoc com as aspas do texto": ("cat > a.md <<-\"E\"\n\tgit push origin 'feat/x\n\tE\ngit status", []),
    "texto com escapes": ("echo $'o \\'git push origin feat/x\\''; git status", []),
    "crases escapadas": ('git commit -m "o \\`git push origin feat/x\\` espera"', []),
    "busca": ("grep -rn 'git push' docs", []),
    "push do docker": ("docker compose -f $F push; docker -H $H push imagem", []),
    "push num argumento": ("python3 $S/x.py --msg push", []),
    "variável que não é o programa": ('if [ -n "$X" ]; then docker push a; fi; case "$1" in push) ls;; esac; source $V/bin/activate; pushd $D; for f in $L; do ls; done', []),
    "script numa pasta de uma variável": ("if true; then $S/x.sh --msg push; fi", []),
    "variável nos argumentos de um script": ('bash x.sh "$V"; python3 $F 1 bash; git push origin "refs/tags/v$V"', []),
    "variável nos argumentos de um bash -c": ("bash -lc 'ls \"$1\"' _ \"$V\"; docker push a", []),
    "eco": ("echo git push origin feat/x", []),
}

# Os que enviam algo que o texto do comando não deixa conferir, com uma parte do motivo
UNCLEAR = {
    "todas as branches": ("git push --all origin", "várias"),
    "espelho": ("git push --mirror origin", "várias"),
    "as de mesmo nome": ("git push origin :", "várias"),
    "curinga": ("git push origin 'refs/heads/*'", "várias"),
    "variável desconhecida": ('git push origin "feat/$NAO_EXISTE_AQUI"', "$NAO_EXISTE_AQUI"),
    "destino desconhecido": ('B=$(cat nome); git push origin "HEAD:$B"', "O valor de `B`"),
    "valor só do próprio comando": ('B=feat/x git push origin "$B"', "$B"),
    "chaves": ("git push origin HEAD:feat/{x,y}", "feat/{x,y}"),
    "destino sem valor": ('git push origin "HEAD:$NAO_EXISTE_AQUI"', "$NAO_EXISTE_AQUI"),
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
    "a branch atual por um comando": ('git push -u origin "$(git branch --show-current)"', "`$( )`"),
    "opção por um comando": ('git push -o "$(git commit -qam x)" origin feat/x', "`$( )`"),
    "commit numa variável": ("OUT=$(git commit -qam x 2>&1); git push origin feat/x", "O valor de `OUT`"),
    "commit num eco": ('echo "$(git commit -qam x | tail -1)"; git push origin feat/x', "`echo"),
    "merge entre crases": ("x=`git merge main`; git push origin feat/x", "O valor de `x`"),
    "cd que pode não rodar": ("[ -d /nao ] && cd /usr; git push origin feat/x", "pode não rodar"),
    "variável que pode não valer": ('B=feat/x; [ -n "" ] && B=main; git push origin "$B"', "`["),
    "variável depois de um cd que falha": ('B=feat/x; cd /nao && B=main; cd /usr; git push origin "$B"', "Não achei a pasta /nao"),
    "pasta pessoal": ("cd ~ && git push origin feat/x", "a que pasta"),
    "PATH": ("PATH=/x git push origin feat/x", "`PATH`"),
    "só leitura antes": ("git status; git push origin feat/x", "`git status`"),
    "heredoc antes": ("cat > /tmp/a <<'E'\ngit commit; (cd x\nE\ngit push origin feat/x", "`cat`"),
    "marca de heredoc num texto": ('grep "<<E" x\ngit push origin feat/x\ncat <<E\nE', "`grep"),
    "crases num heredoc que o shell lê": ("cat <<E\nO `git push origin feat/x` espera.\nE", "dentro de outro comando"),
    "commit no mesmo pipe": ("git push origin feat/x | git commit -qam x", "depois do `|`"),
    "commit num filtro": ('git push origin feat/x | grep "$(git commit -qam x)"', "depois do `|`"),
    "commit ao mesmo tempo": ("git push origin feat/x & git commit -qam x", "depois do `&`"),
    "commit depois de um eco ao mesmo tempo": ("git push origin feat/x && echo ok & git commit -qam x", "depois do `&`"),
    "commit no destino da saída": ('> "$(git commit -qam x)"; git push origin feat/x', "`$( )`"),
    "commit no destino da saída de um cd": ('cd . >"$(git commit -qam x)"; git push origin feat/x', "`$( )`"),
    "commit numa conta": ("> $(( $(git commit -qam x) )); git push origin feat/x", "`$( )`"),
    "redirecionamento antes": ("> .git/refs/heads/feat/x; git push origin feat/x", "redirecionamento"),
    "variável com espaços": ('A="-u origin feat/w"; git push $A', "tem espaços"),
    "variável sem valor nas opções": ("git push $A origin feat/x", "`$A`"),
    "IFS": ("IFS=/; B=feat/x; git push origin $B", "`IFS`"),
    "timeout com bash -c": ('timeout 60 bash -c "git push origin feat/x"', "dentro de outro comando"),
    "eval em partes": ('eval "git" "push origin feat/x"', "dentro de outro comando"),
    "configuração na hora": ("git -c push.default=matching push", "push.default"),
    "todas, abreviado": ("git push --al origin", "várias"),
    "opção com o nome de outra": ("git commit -qam x; git push -o -d origin feat/x", "`git commit"),
    "tag para uma branch": ("git commit -qam x; git push origin refs/tags/v1:refs/heads/feat/x", "`git commit"),
    "commit num ( ) do pipe": ("git push origin feat/x | (git commit -qam x)", "depois do `|`"),
    "commit num >( )": ("git push origin feat/x > >(git commit -qam x)", "depois do `(`"),
    "programa numa variável": ("g=git; $h push origin feat/x", "`$h push origin feat/x`"),
    "cd por um command": ("command cd /usr; git push origin feat/x", "`command`"),
    "timeout com uma variável": ("timeout $T git push origin feat/w", "`timeout`"),
    "sudo com uma variável": ("sudo -u $USER git push origin feat/w", "`sudo`"),
    "env com uma variável": ('env GIT_SSH_COMMAND="ssh -i $KEY" git push origin feat/w', "`env`"),
    "comando inteiro numa variável": ('A="git push"; $A origin feat/w', "`$A origin feat/w`"),
    "comando inteiro numa variável que já tinha valor": ('A=x; A="git push"; $A origin feat/w', "`$A origin feat/w`"),
    "variável depois de then": ("g=$(which git); if true; then $g push origin feat/w; fi", "`then $g push origin feat/w`"),
    "variável depois de do": ("for g in git; do $g push origin feat/w; done", "`do $g push origin feat/w`"),
    "variável depois de command": ("command -p $g push origin feat/w", "`command -p $g push origin feat/w`"),
    "variável depois de time": ("! time A=b $g push origin feat/w", "`! time A=b $g push origin feat/w`"),
    "variável depois de uma chave": ("function f { $g push origin feat/w; }; f", "`function f { $g push origin feat/w`"),
    "subcomando numa variável": ("if true; then git $B origin feat/w; fi  # push", "`then git $B origin feat/w`"),
    "variável mudada por export": ("G=ls; export G=git; $G push origin feat/w", "`$G push origin feat/w`"),
    "variável mudada por +=": ('A=x; A+="git push"; $A origin feat/w', "`$A origin feat/w`"),
    "variável mudada por for": ("G=ls; for G in git; do $G push origin feat/w; done", "`do $G push origin feat/w`"),
    "variável com uma lista": ("G=(git); $G push origin feat/w", "`$G push origin feat/w`"),
    "variável que pode não ter mudado": ('[ -n "$X" ] && O=--dry-run; git push $O origin feat/w', "`[ -n"),
    "variável mudada dentro de um if": ("if [ -d x ]; then ls; O=--dry-run; fi; git push $O origin feat/w", "`if`"),
    "programa que pode ser outro": ('[ -n "$X" ] && E=echo; $E git push origin feat/w', "`$E`"),
    "variável vazia": ("O=; git push $O origin", "`$O`"),
    "variável de fora num eval": ("G=ls; eval 'G=git; $G push origin feat/w'", "dentro de outro comando"),
    "variável de fora num bash -c": ("O=--dry-run; bash -o pipefail -c 'git push $O origin feat/w'", "dentro de outro comando"),
    "dois pushes": ("git push origin main; git push origin feat/x", "`git push"),
    "commit antes": ("git commit -qam x && git push origin feat/x", "`git commit"),
    "merge antes": ("git merge origin/main; git push", "`git merge"),
    "commit em outra pasta": ("git commit -qam x && cd src && git push origin feat/x", "pode não rodar"),
    "commit dentro de bash -c": ("bash -c 'git commit -qam x'; git push origin feat/x", "`bash"),
    "outro programa antes": ("gh pr checkout 3 && git push", "`gh pr checkout 3`"),
    "branch movida": ("git branch -f feat/x outra && git push origin feat/x", "`git branch"),
    "branch refeita": ("git branch -D feat/x; git branch feat/x outra; git push origin feat/x", "`git branch"),
    "branch trazida": ("git fetch origin main:feat/x && git push origin feat/x", "`git fetch"),
}

# Pedaços que, misturados, formam o que já enganou o hook. O git deles é de mentira: só anota o que recebeu
PIECES = [
    *["git push origin feat/x"] * 5, *["git push", 'git push origin "$B"', 'git push origin HEAD:"$B"', 'B=main git push origin "$B"', "git -C sub push origin feat/x"] * 2,
    "command git push origin feat/x", "git \\\n push origin feat/x", "git 'push' origin feat/x", "git push origin feat/{x,y}", "git push --all origin", "git push origin :feat/y",
    "B=main", "B=feat/x", "B=$(echo main)", "cd sub", "cd nao", "cd -", "cd ..", "pushd sub", "popd", "(cd sub)", "{ cd sub; }", "cd sub | cat",
    "# nota \\", "# <<E", "# don't", "# a `b", "echo 'a # b'", 'echo "#" \\#', 'echo "a\\\\"', "echo $'it\\'s'", 'echo "${B:-x y}" $((1+2))', 'echo "<<E"',
    "false", '[ -n "" ]', 'git commit -m "git push origin feat/y"', "git branch -f feat/x y", 'echo "$(git commit -m x)"', "x=`git merge y`",
    'echo "`git push origin feat/y`"', 'echo "\\`git push origin feat/y\\`"', "x=$(git push origin feat/y)", 'echo "$(echo ")")"',
    "cat <<'E'\ngit push origin feat/y\nE", "cat <<E\n`git push origin feat/y` \"\nE", "cat <<-'E'\n\tdon't (\n\tE", "cat <<A <<'B'\na\nA\ngit push origin feat/y\nB",
    '> "$(git commit -m x)"', 'cd . >"$(git commit -m x)"', "> $(( $(git commit -m x) ))", 'A="-u origin feat/y"', "git push $A", "git push origin $A", "IFS=/", "git push origin $B",
    'git push origin feat/x > "$(git commit -m x)"', 'git push -o "$(git commit -m x)" origin feat/x', "git push origin feat/x <<E\n$(git commit -m x)\nE", "B=x C=main", "B+=y", "g=git; $g push origin feat/y", "command cd sub",
    "env $X git push origin feat/y", 'env A="ssh -i $KEY" git push origin feat/y', "timeout ${T:-5} git push origin feat/y", 'A="git push"; $A origin feat/y',
    "g=$(echo git)", "if true; then $g push origin feat/y; fi", "for g in git; do $g push origin feat/y; done", "command $g push origin feat/y", "time $g push origin feat/y", "{ $g push origin feat/y; }",
    "g=ls", "export g=git", 'g=; g+=git', "g=(git)", "$g push origin feat/y",
    "false && O=--dry-run", "git push $O origin feat/y", "false && E=echo", "$E git push origin feat/y", "eval 'g=git; $g push origin feat/y'", "O=--dry-run; bash -c 'git push $O origin feat/y'",
    "git push -o -d origin feat/x", "git push origin refs/tags/v:refs/heads/feat/y", 'timeout 5 bash -c "git push origin feat/y"', 'eval "git" "push origin feat/y"',
    "echo \"$(cat <<'E'\ndon't ) `x\nE\n)\"", "if true; then git push origin feat/y; fi", 'for b in a b; do git push origin "$b"; done', "case a in a) cd sub;; esac",
    "f() { git push origin feat/y; }; f", 'bash -c "git push origin feat/y"', "bash <<'E'\ngit push origin feat/y\nE", "env git push origin feat/y", "echo git push origin feat/y", "echo ok >out 2>&1",
]
JOINTS = [*[" && ", "; ", "\n"] * 4, " || ", " | ", " & ", " && \\\n"]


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
                                ('S=/usr; cd "$S/lib"\ngit push', "/usr/lib")):
            with self.subTest(command):
                self.assertEqual([((folder,), "")], [(p.folders, p.unclear) for p in push.find(command, "/tmp")])


class AgainstBash(unittest.TestCase):
    def test_nenhum_push_que_o_bash_faz_passa_de_outro_jeito(self):
        """Mistura os pedaços e roda cada comando no bash: o push que ele faz tem de ser o que o hook viu, ou ter sido recusado."""
        rng = random.Random(1)
        with tempfile.TemporaryDirectory() as folder:
            self.base = Path(folder).resolve()
            (self.base / "bin").mkdir()
            git = self.base / "bin/git"
            git.write_text('#!/bin/bash\n{ printf "%s" "$PWD"; printf "\\x1f%s" "$@"; printf "\\x1e"; } >> "$LOG"\n', encoding="utf-8")
            git.chmod(0o755)
            commands = []
            for _ in range(1500):
                commands.append(rng.choice(PIECES) + "".join(rng.choice(JOINTS) + rng.choice(PIECES) for _ in range(rng.randrange(5))))
            with ThreadPoolExecutor(4) as pool:
                seen = [(command, self.problem(command, folder, calls)) for command, folder, calls in pool.map(self.run_bash, enumerate(commands))]
        self.assertEqual([], [f"{problem}\n{command}" for command, problem in seen if problem][:3])
        self.assertGreater(sum(problem == "" for _, problem in seen), 50)  # os que passam iguais: sem eles, a comparação não diria nada

    def run_bash(self, numbered):
        number, command = numbered
        folder, log = self.base / str(number), self.base / f"{number}.log"
        (folder / "sub").mkdir(parents=True)
        subprocess.run(["bash", "-c", command], cwd=folder, capture_output=True, timeout=20, stdin=subprocess.DEVNULL,
                       env={"PATH": f"{self.base / 'bin'}:/usr/bin:/bin", "HOME": str(folder), "LOG": str(log)})
        return command, folder, [line.split("\x1f") for line in log.read_text(encoding="utf-8").split("\x1e")[:-1]] if log.exists() else []

    @staticmethod
    def problem(command, folder, calls):
        """None se não há o que comparar, "" se o hook e o bash concordam, ou o que passou."""
        sent, changed = [], False
        for where, *args in calls:
            name, rest, where = push.git_command(args, where)
            changed = changed or name in {"commit", "merge", "branch"}
            sent += [(where, *branch, changed) for branch in push.branches(rest)] if name == "push" else []
        try:
            found = push.find(command, str(folder))
        except ValueError:
            return None  # com um push no texto, o hook recusa o que não consegue ler
        if not sent or any(p.unclear for p in found):
            return None
        seen = [(p.folders[0], p.source, p.target, False) for p in found]
        return "" if sent == seen[:len(sent)] else f"O bash fez {sent}, e o hook viu {seen}:"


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
        self.assertEqual("", self.refused(f"R={self.base / 'outro'}; git -C $R commit -qam x; git -C $R push"))
        # Sem saber em qual das duas pastas ele roda, vale a que é daqui
        self.assertIn("num comando só dele", self.refused(f"R={self.base / 'outro'}; export R=.; git -C $R push"))
        self.assertIn("num comando só dele", self.refused(f"(cd {self.base / 'outro'} && ls); git push"))

    def test_o_que_nao_da_para_conferir_e_recusado_mesmo_com_a_aprovacao(self):
        self.write("src/a.txt", "1")
        self.reviews((self.change(), "APROVADO"))
        self.assertEqual("", self.refused())
        for name, (command, _) in UNCLEAR.items():
            with self.subTest(name):
                self.assertIn("num comando só dele", self.refused(command))

    def test_um_comentario_ou_um_heredoc_nao_derruba_um_push_aprovado(self):
        self.reviews((self.change(), "APROVADO"))
        for command in ("git push origin feat/x  # depois d'a revisão", "git push origin feat/x; gh pr create --body \"$(cat <<'E'\nO `git push`\nE\n)\""):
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
        self.assertIn("num comando só dele", self.refused("gi''t pu\\\nsh origin feat/x; echo \"$(case a in a) ls;; esac)\""))
        self.assertEqual("", self.refused("echo 'feat/x"))

    def test_um_comando_que_se_repete_sem_fim_nao_para_o_trabalho(self):
        self.assertEqual("", self.refused('x=$(eval "$x"); bash -c "$x $x"; eval "$x"'))


if __name__ == "__main__":
    unittest.main()
