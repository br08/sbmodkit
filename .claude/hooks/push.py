"""Recusa um git push do agente antes da hora (AGENTS.md, "Um push só").

Lê a chamada em JSON na entrada, no PreToolUse, e a recusa quando:
1. a mudança passa pelo revisor, e ele ainda não aprovou o que vai ser enviado. Se ela passa, quem diz são os comandos da
   docs/RUBRIC.md, lidos da origin/main, para a branch não afrouxar o próprio critério. A resposta dele é lida nas conversas
   dos subagentes, que o Claude Code guarda ao lado da conversa principal;
2. os testes do GitHub daquela branch ainda estão rodando.

Apagar uma branch e enviar uma tag continuam livres, e outro repositório não é da conta dele. O que ele vê é o texto do
comando: um push feito por dentro de um programa passa. Conferir depois de mudar: python3 .claude/hooks/push_test.py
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
from game_folder import SHELLS, Command  # noqa: E402

NEEDS_REVIEW = "Quando a camada 2 se aplica"  # as duas seções da rubrica
UNSEEN = "Nenhum código sem revisão"
REVIEWED = "<commit revisto>"
REVIEW = re.compile(r"\W*Commit revisto:\W*([0-9a-f]{7,40})\b")

GIT_VALUES = {"-C", "-c", "--git-dir", "--work-tree", "--namespace", "--exec-path"}
PUSH_VALUES = {"-o", "--push-option", "--receive-pack", "--exec", "--repo"}
MOVES_HEAD = {"commit", "merge", "rebase", "cherry-pick", "revert", "reset", "pull", "am", "switch", "checkout"}
APART = "Faça o `git push` num comando à parte"


class Push(NamedTuple):
    folder: str
    source: str
    target: str   # "" é a branch atual
    moved: bool   # o mesmo comando muda o commit atual antes do push


class Pushes(Command):
    """Percorre um comando do shell como o game_folder.py e guarda cada git push, com a pasta em que ele roda."""

    def __init__(self, cwd, variables=None, files=None, found=None, moved=None):
        super().__init__(cwd, variables, files)
        self.found = [] if found is None else found
        self.moved = set() if moved is None else moved  # as pastas em que o commit atual muda

    def scan(self, text):
        return super().scan(re.sub(r"(?<=\s)\d(?=[<>])", "", text))  # o 2 de 2>&1 não é uma branch

    def nested(self, text, **variables):
        return Pushes(self.cwd, {**self.variables, **variables}, self.files, self.found, self.moved).scan(text)

    def is_guarded(self, word):
        return False

    def inline(self, program, args, heredocs):
        return super().inline(program, args, heredocs) if program in SHELLS else None

    def writes_to_game(self, program, args, piped):
        return None

    def removes_builds(self, program, args, piped):
        return None

    def confirms(self, program, args):
        if program != "git":
            return
        folder, args = self.cwd, list(args)
        while args and args[0].startswith("-"):
            option = args.pop(0)
            value = args.pop(0) if option in GIT_VALUES and args else ""
            if option == "-C":
                folder = os.path.normpath(os.path.join(folder, os.path.expanduser(value)))
        if args and args[0] in MOVES_HEAD:
            self.moved.add(folder)
        elif args and args[0] == "push":
            self.found += [Push(folder, source, target, folder in self.moved) for source, target in branches(args[1:])]


def find(command, cwd):
    pushes = Pushes(cwd)
    pushes.scan(command)
    return pushes.found


def branches(args):
    """A origem e o destino de cada branch enviada. Apagar uma, enviar uma tag e ensaiar não levam código a um PR."""
    if {"-d", "--delete", "-n", "--dry-run"} & set(args):
        return []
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
        if not source or "$" in source or source == "@":
            source = "HEAD"
        target = (target or source).removeprefix("refs/heads/")
        found.append((source, "" if "$" in target or target == "HEAD" else target))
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
    folder = (call.get("cwd") or "/") if "$" in push.folder else push.folder
    if not os.path.isdir(folder):
        return f"Não achei a pasta {folder}. {APART}, com ela já criada."
    if not succeeds(["git", "rev-parse"], folder) or project_of(folder) != project_of(os.path.dirname(os.path.abspath(__file__))):
        return None
    if push.moved:
        return f"O mesmo comando muda o commit antes do push, e eu só consigo conferir o que já existe. {APART}."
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
        notes.append(f"Não consegui ver se os testes do GitHub de {branch} ainda estão rodando.")
        return None
    if running := [str(r["databaseId"]) for r in runs if r["status"] != "completed"]:
        return (f"Os testes do GitHub de {branch} ainda estão rodando ({', '.join(running)}), e só vale o resultado do último commit. "
                "Espere terminarem e mande num push só tudo o que eles acusarem.")
    return None


def answer(call):
    command, notes = (call.get("tool_input") or {}).get("command") or "", []
    try:
        reasons = [reason_to_refuse(push, call, notes) for push in find(command, call.get("cwd"))]
    except (OSError, ValueError, LookupError, TypeError, subprocess.SubprocessError) as e:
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
