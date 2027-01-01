"""Recusa um git push do agente antes da hora (AGENTS.md, "Um push só").

Lê a chamada em JSON na entrada, no PreToolUse, e a recusa quando:
1. a mudança passa pelo revisor, e ele ainda não aprovou o que vai ser enviado. Se ela passa, quem diz são os comandos da
   docs/RUBRIC.md, lidos da origin/main, para a branch não afrouxar o próprio critério. A resposta dele é lida nas conversas
   dos subagentes, que o Claude Code guarda ao lado da conversa principal;
2. os testes do GitHub daquela branch ainda estão rodando;
3. o texto do comando não deixa saber o que vai ser enviado, como num laço, com --all ou com um commit no mesmo comando.
   Ele não supõe: pede o push à parte.

Apagar uma branch e enviar uma tag continuam livres, e outro repositório não é da conta dele. O que ele vê é o texto do
comando: um push feito por dentro de um programa, ou por um apelido do shell ou do git, passa. Conferir depois de mudar: python3 .claude/hooks/push_test.py
"""
import glob
import json
import os
import re
import subprocess
import sys
from typing import NamedTuple

sys.dont_write_bytecode = True
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))  # o python3 -I não a inclui
from game_folder import KEYWORDS, READERS, SHELLS, SUBSTITUTION_MARK, Command  # noqa: E402

NEEDS_REVIEW = "Quando a camada 2 se aplica"  # as duas seções da rubrica
UNSEEN = "Nenhum código sem revisão"
REVIEWED = "<commit revisto>"
REVIEW = re.compile(r"\W*Commit revisto:\W*([0-9a-f]{7,40})\b")

GIT_VALUES = {"-C", "-c", "--git-dir", "--work-tree", "--namespace", "--exec-path"}
PUSH_VALUES = {"-o", "--push-option", "--receive-pack", "--exec", "--repo"}
LOOPS = {"for", "while", "until", "select", "xargs"}
# Os que não movem nenhuma branch. Qualquer outro, antes do push, muda o que seria conferido
READS = {"status", "log", "diff", "show", "fetch", "branch", "tag", "add", "rev-parse", "rev-list", "ls-remote", "ls-files", "merge-base",
         "grep", "cat-file", "describe", "remote", "config", "shortlog", "blame", "show-ref", "for-each-ref", "check-ignore"}
MOVES_BRANCH = re.compile(r"-[a-zA-Z]*[fmMcC]|--force|--move|--copy|[^-].*:.*")
CURRENT_BRANCH = re.compile(r"\s*(?:command\s+)?git\s+(?:branch\s+--show-current|rev-parse\s+--abbrev-ref\s+HEAD|symbolic-ref\s+--short\s+HEAD)\s*")
CURRENT_FOLDER = re.compile(r"\s*(?:pwd|(?:command\s+)?git\s+rev-parse\s+--show-toplevel)\s*")
SEVERAL = "Ele envia várias branches de uma vez."
APART = "Faça o `git push` num comando à parte, só com a branch da mudança e o nome dela por extenso"


class Push(NamedTuple):
    folder: str
    source: str
    target: str   # "" é a branch atual
    unclear: str  # por que o texto do comando não deixa conferir este push, ou ""


class Pushes(Command):
    """Percorre um comando do shell como o game_folder.py e guarda cada git push, com a pasta em que ele roda."""

    def __init__(self, cwd, variables=None, files=None, bodies=None, found=None, state=None):
        super().__init__(cwd, variables, files, bodies)
        self.found = [] if found is None else found
        self.state = {"moved": False, "loops": 0} if state is None else state

    def nested(self, text, **variables):
        return Pushes(self.cwd, {**self.variables, **variables}, self.files, self.bodies, self.found, self.state).scan(text)

    def scan(self, text):
        return super().scan(re.sub(r"(?<=\s)\d(?=[<>])", "", text))  # o 2 de 2>&1 não é uma branch

    def simple(self, raw, redirects, bodies):
        words = iter(raw)
        first = next((w for w in words if w not in KEYWORDS - LOOPS), "")
        self.state["loops"] += (first in LOOPS) - (first == "done")
        return super().simple(raw, redirects, bodies)

    def expand(self, word):
        return SUBSTITUTION_MARK.sub(lambda m: self.known(int(m[1]), m[0]), super().expand(word))

    def known(self, number, mark):
        body = self.substitutions[number] if number < len(self.substitutions) else ""
        return "HEAD" if CURRENT_BRANCH.fullmatch(body) else self.cwd if CURRENT_FOLDER.fullmatch(body) else mark

    def is_guarded(self, word):
        return False

    def inline(self, program, args, heredocs):
        return super().inline(program, args, heredocs) if program in SHELLS else None

    def writes_to_game(self, program, args, piped):
        return None

    def removes_builds(self, program, args, piped):
        return None

    def confirms(self, program, args):
        """O nome é o do game_folder.py, que passa por aqui com cada programa do comando."""
        if program != "git":
            if program in READERS or "git" not in args:
                return
            args = args[args.index("git") + 1:]  # setsid git push, env -u X git push
        folder, args = self.cwd, list(args)
        while args and args[0].startswith("-"):
            option = args.pop(0)
            value = args.pop(0) if option in GIT_VALUES and args else ""
            if option == "-C":
                folder = os.path.normpath(os.path.join(folder, os.path.expanduser(value)))
        name, rest = (args[0], args[1:]) if args else ("", [])
        if name == "push":
            self.found += [Push(folder, source, target, self.why_unclear(folder, source)) for source, target in branches(rest)]
        elif name not in READS or (name in {"branch", "fetch"} and any(MOVES_BRANCH.fullmatch(a) for a in rest)):
            self.state["moved"] = True

    def why_unclear(self, folder, source):
        if self.state["moved"]:
            return "O mesmo comando pode mudar os commits antes do push, e só dá para conferir o que já existe."
        if self.state["loops"]:
            return "Ele está num laço ou num xargs, e só daria para conferir uma das branches."
        if unknown := next((text for text in (folder, source) if "$" in text), None):
            return f"Não dá para saber o que é {re.sub(r'[$]__substitution[0-9]+__', '$(…)', unknown)}."
        return SEVERAL if "*" in source else ""


def find(command, cwd):
    pushes = Pushes(cwd)
    pushes.scan(command)
    return pushes.found


def branches(args):
    """A origem e o destino de cada branch enviada, "*" para várias. Apagar uma, enviar uma tag e ensaiar não levam código a um PR."""
    args = args[:next((i for i, a in enumerate(args) if a.startswith("#")), None)]  # um comentário
    if {"-d", "--delete", "-n", "--dry-run"} & set(args):
        return []
    if {"--all", "--branches", "--mirror"} & set(args):
        return [("*", "")]
    words, rest = [], list(args)
    while rest:
        word = rest.pop(0)
        if word in PUSH_VALUES:
            rest = rest[1:]
        elif not word.startswith("-"):
            words.append(word)
    refs = words[1:]
    if not refs:
        return [] if "--tags" in args else [("HEAD", "")]
    found = []
    while refs:
        ref = refs.pop(0).lstrip("+")
        if ref == "tag":
            refs = refs[1:]
            continue
        source, _, target = ref.partition(":")
        if source.startswith("refs/tags/") or (not source and target):
            continue
        source = {"": "*", "@": "HEAD"}.get(source, source)  # ":" sozinho envia todas as que já existem lá
        target = (target or source).removeprefix("refs/heads/")
        found.append((source, "" if target in {"HEAD", "*"} else target))
    return found


def run(args, folder, timeout=10):
    """A saída de um comando. Um erro do git não pode parecer uma lista vazia."""
    r = subprocess.run(args, cwd=folder, capture_output=True, text=True, encoding="utf-8", errors="replace", timeout=timeout)
    if "fatal:" in r.stderr or (r.returncode and args[0] != "bash"):
        raise ValueError((r.stderr.strip() or f"{args[0]} terminou com {r.returncode}").splitlines()[0])
    return r.stdout.strip()


def succeeds(args, folder):
    return subprocess.run(args, cwd=folder, capture_output=True, timeout=10).returncode == 0


def commands(rubric, title):
    """Os comandos do primeiro bloco da seção, menos o git fetch: o hook não muda nada."""
    section = re.search(rf"^### {re.escape(title)}\n(.*?)(?=^##|\Z)", rubric, re.M | re.S)
    block = section and re.search(r"^```bash\n(.*?)^```", section[1], re.M | re.S)
    lines = [line for line in block[1].splitlines() if line.strip() and not line.startswith("git fetch")] if block else []
    if not lines:
        raise ValueError(f'a seção "{title}" da docs/RUBRIC.md não tem os comandos')
    return lines


def listed(lines, commit, root):
    """O que os comandos da rubrica listam para este commit, que pode não ser o atual."""
    lines = [re.sub(r"\bHEAD\b", commit, re.sub(r"origin/main\.\.\.(?=\s|$)", f"origin/main...{commit}", line)) for line in lines]
    return [found for line in lines for found in run(["bash", "-c", line], root).splitlines()]


def reviews(transcript):
    """(quando, commit, veredito) de cada resposta do revisor, da mais nova para a mais antiga."""
    found = []
    projects = os.path.dirname(os.path.dirname(os.path.expanduser(transcript)))  # uma worktree tem a pasta dela
    for meta in glob.glob(os.path.join(glob.escape(projects), "*", "*", "subagents", "*.meta.json")):
        try:
            with open(meta, encoding="utf-8") as file:
                if json.load(file).get("agentType") != "revisor":
                    continue
            with open(meta.removesuffix(".meta.json") + ".jsonl", encoding="utf-8", errors="replace") as file:
                lines = [json.loads(line) for line in file if "Commit revisto" in line]
        except (OSError, ValueError):
            continue
        for line in lines:
            if line.get("type") != "assistant":
                continue
            for block in line["message"]["content"]:
                text = (block["input"].get("message") if block.get("name") == "SubagentHandback" else block.get("text")) or ""
                if m := REVIEW.match(text):
                    found.append((line.get("timestamp", ""), m[1], text.strip().splitlines()[-1].strip("*_. ")))
    return sorted(found, reverse=True)


def review_missing(root, commit, transcript):
    """Por que a mudança ainda espera o revisor, ou None."""
    rubric = run(["git", "show", "origin/main:docs/RUBRIC.md"], root)
    if not (reasons := listed(commands(rubric, NEEDS_REVIEW), commit, root)):
        return None
    for _, reviewed, verdict in reviews(transcript):
        if not succeeds(["git", "merge-base", "--is-ancestor", reviewed, commit], root) or succeeds(
                ["git", "merge-base", "--is-ancestor", reviewed, "origin/main"], root):
            continue  # é de outra branch
        if verdict not in {"APROVADO", "APROVADO COM LACUNAS"}:
            return f"O revisor reprovou o commit {reviewed}, ou não deu o veredito na última linha. Corrija, faça o commit e peça outra rodada."
        unseen = listed([line.replace(REVIEWED, reviewed) for line in commands(rubric, UNSEEN)], commit, root)
        return f"O revisor aprovou o commit {reviewed}, mas depois mudou código que ele não viu: {short(unseen)}. Peça uma rodada desse trecho." if unseen else None
    return (f"Esta mudança passa pelo revisor, e ele ainda não respondeu sobre esta branch. Até lá, só commit. "
            f"O que os comandos da docs/RUBRIC.md listaram: {short(reasons)}.")


def short(lines):
    lines = [re.sub(r"\s+", " ", line).strip() for line in lines]
    return "; ".join(lines[:5]) + (f"; e mais {len(lines) - 5}" if len(lines) > 5 else "")


def project_of(folder):
    return os.path.realpath(run(["git", "rev-parse", "--path-format=absolute", "--git-common-dir"], folder))


def reason_to_refuse(push, call, notes):
    if "$" not in push.folder:
        if not os.path.isdir(push.folder):
            return f"Não achei a pasta {push.folder}. {APART}."
        if not succeeds(["git", "rev-parse"], push.folder) or project_of(push.folder) != project_of(os.path.dirname(os.path.abspath(__file__))):
            return None
    if push.unclear:
        return f"{push.unclear} {APART}."
    folder = push.folder
    if succeeds(["git", "show-ref", "--verify", "--quiet", f"refs/tags/{push.source}"], folder):
        return None
    root = run(["git", "rev-parse", "--show-toplevel"], folder)
    if reason := review_missing(root, run(["git", "rev-parse", "--verify", f"{push.source}^{{commit}}"], root), call.get("transcript_path") or ""):
        return reason
    branch = push.target or run(["git", "branch", "--show-current"], root)
    try:
        runs = json.loads(run(["gh", "run", "list", "--branch", branch, "--workflow", "testes.yml", "--limit", "10", "--json", "status,databaseId"], root))
    except (OSError, ValueError, subprocess.SubprocessError):
        # Aqui o prejuízo é só de testes repetidos: avisar basta
        notes.append(f"Não consegui ver se os testes do GitHub de {branch} ainda estão rodando, e o push seguiu. "
                     "Veja na página do PR se há duas rodadas ao mesmo tempo e, com `gh auth status`, se o acesso ao GitHub está em ordem.")
        return None
    if running := [str(r["databaseId"]) for r in runs if r["status"] != "completed"]:
        return (f"Os testes do GitHub de {branch} ainda estão rodando ({', '.join(running)}), e só vale o resultado do último commit. "
                "Espere terminarem e mande num push só tudo o que eles acusarem.")
    return None


def answer(call):
    command, notes = (call.get("tool_input") or {}).get("command") or "", []
    try:
        reasons = [reason_to_refuse(push, call, notes) for push in find(command, call.get("cwd"))]
    except Exception as e:  # o que não é um push não pode parar por um erro daqui
        if not re.search(r"\bgit\b[^\n;|&]*\spush\b", command):
            return None
        reasons = [f"Não consegui conferir este push ({str(e)[:200]}). {APART}, e, se continuar assim, conserte o .claude/hooks/push.py."]
    if reason := next(filter(None, reasons), None):
        return {"hookSpecificOutput": {
            "hookEventName": "PreToolUse", "permissionDecision": "deny",
            "permissionDecisionReason": f"{reason} Se o usuário quiser o push mesmo assim, é ele quem o faz, no terminal dele."}}
    return {"systemMessage": " ".join(notes)} if notes else None


if __name__ == "__main__":
    if result := answer(json.load(sys.stdin.buffer)):
        print(json.dumps(result))
