"""Recusa um git push do agente antes da hora (AGENTS.md, "Um push só").

Lê a chamada em JSON na entrada, no PreToolUse, e a recusa quando:
1. a mudança passa pelo revisor, e ele ainda não aprovou o que vai ser enviado. Se ela passa, quem diz são os comandos da
   docs/RUBRIC.md, lidos da origin/main, para a branch não afrouxar o próprio critério. A resposta dele é lida nas conversas
   dos subagentes, que o Claude Code guarda ao lado da conversa principal;
2. os testes do GitHub daquela branch ainda estão rodando;
3. o push não vem num comando só dele. Antes dele só cabem um cd, variáveis e o que apenas lê; depois, qualquer coisa. Com um
   commit, um laço ou outro programa antes, só dá para supor o que vai ser enviado, e ele não supõe.

Apagar uma branch e enviar uma tag continuam livres, e outro repositório não é da conta dele. O que ele vê é o texto do
comando: um push de dentro de um script, de outro programa ou de um apelido passa. Conferir depois de mudar:
python3 .claude/hooks/push_test.py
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
from game_folder import READERS, SHELLS, closing, take_heredocs  # noqa: E402

NEEDS_REVIEW = "Quando a camada 2 se aplica"  # as duas seções da rubrica
UNSEEN = "Nenhum código sem revisão"
REVIEWED = "<commit revisto>"
REVIEW = re.compile(r"\W*Commit revisto:\W*([0-9a-f]{7,40})\b")
ALONE = "Faça o `git push` num comando só dele, com a pasta e a branch por extenso"

OPERATOR = re.compile(r"&&|\|\||[;|&()\n]")
REDIRECT = re.compile(r"\d*(?:>>|>&|>\||>|<<<|<&|<)|&>>?")
ASSIGNMENT = re.compile(r"(\w+)=(.*)", re.S)
VARIABLE = re.compile(r"\$(?:(\w+)|\{(\w+)\})")
HEREDOC = re.compile(r"@@heredoc(\d+)")
GIT_PLACES = {"GIT_DIR", "GIT_WORK_TREE", "GIT_COMMON_DIR", "GIT_NAMESPACE"}
GIT_VALUES = {"-C", "-c", "--git-dir", "--work-tree", "--namespace", "--exec-path"}
PUSH_VALUES = {"-o", "--push-option", "--receive-pack", "--exec", "--repo"}
# O que pode vir antes do push: não muda de pasta nem mexe nas branches
HARMLESS = READERS - {"git", "gh", "awk", "read"} | {"true", "sleep", "set", "pwd", "which", "export", ""}
SHELL_WORDS = {"pushd", "popd", "source", ".", "eval", "exec", "builtin", "function", "{", "}", "!", "time", "if", "then", "elif", "else", "fi",
               "for", "while", "until", "select", "do", "done", "case", "esac"}  # depois deles, a pasta já pode ser outra
GIT_READS = {"status", "log", "diff", "show", "fetch", "tag", "add", "rev-parse", "rev-list", "ls-remote", "ls-files", "merge-base", "grep",
             "cat-file", "describe", "shortlog", "blame", "show-ref", "for-each-ref", "push", ""}
LISTS_BRANCHES = {"--show-current", "--list", "-l", "-a", "-r", "-v", "-vv"}
ANSWERS = {"git branch --show-current": ["git", "branch", "--show-current"], "git rev-parse --abbrev-ref HEAD": ["git", "branch", "--show-current"],
           "git rev-parse --show-toplevel": ["git", "rev-parse", "--show-toplevel"], "pwd": ["pwd"]}


class Simple(NamedTuple):
    """Um comando simples: o que o separa do anterior, as palavras sem as aspas e o que há dentro de cada $( ) ou `…`."""
    before: str
    words: list
    inside: list


class Push(NamedTuple):
    folders: tuple  # onde ele roda, ou todas as pastas possíveis quando não dá para saber
    source: str
    target: str     # "" é a branch atual
    unclear: str    # por que o comando não deixa conferir este push, ou ""


def simple_commands(text):
    """Separa um texto do shell, sem os heredocs, em comandos simples. Falha se algo não fecha."""
    found, words, inside, word, before, quote, target, i = [], [], [], None, "", "", False, 0

    def end_word():
        nonlocal word, target
        if word is not None:
            if not target:
                words.append(word)
            word, target = None, False

    while i < len(text):
        c, body = text[i], None
        if quote == "'":
            word, quote = (word, "") if c == "'" else (word + c, quote)
        elif c == "\\":
            word = (word or "") + text[i + 1:i + 2]
            i += 1
        elif text.startswith("$((", i) or text.startswith("${", i):
            close = "))" if text[i + 1] == "(" else "}"
            end = text.index(close, i) + len(close)
            word, i = (word or "") + text[i:end], end - 1
        elif text.startswith("$(", i) or c == "`":
            start = i + (1 if c == "`" else 2)
            end = text.index("`", start) if c == "`" else closing(text, start)
            if end is None:
                raise ValueError("um $( não fecha")
            body = text[start:end]
            inside.append(body)
            word, i = f"{word or ''}$({body})", end
        elif quote or c in "'\"":
            word, quote = (word or "", "" if quote else c) if c == quote or not quote else (word + c, quote)
        elif c == "#" and word is None:
            i = text.find("\n", i) - 1 if "\n" in text[i:] else len(text)
        elif (m := REDIRECT.match(text, i)) and (word is None or not c.isdigit()):
            end_word()
            target, i = True, m.end() - 1
        elif m := OPERATOR.match(text, i):
            end_word()
            if words or inside:
                found.append(Simple(before, words, inside))
                words, inside, before = [], [], ""
            before, target, i = before + m[0], False, m.end() - 1
        elif c.isspace():
            end_word()
        else:
            word = (word or "") + c
        i += 1
    if quote:
        raise ValueError("uma aspa não fecha")
    end_word()
    return [*found, Simple(before, words, inside)] if words or inside else found


def find(command, cwd):
    """Cada push que leva uma branch, e por que não dá para conferi-lo, se for o caso."""
    text, bodies = take_heredocs(command)
    return pushes(text, bodies, cwd or "/")


def pushes(text, bodies, folder):
    found, variables, visited = [], {"HOME": os.path.expanduser("~")}, [folder]
    lost = moved = previous = ""  # por que não se sabe mais a pasta, e por que não se sabe mais o commit

    def expand(word):
        for code, answer in ANSWERS.items():
            for question in (f"$({code})", f"$(command {code})"):
                if question in word and os.path.isdir(folder) and succeeds(answer, folder):
                    word = word.replace(question, run(answer, folder) or "HEAD")
        return word if "$(" in word else VARIABLE.sub(lambda m: variables.get(m[1] or m[2], m[0]), word)

    def add(sent, where, reason):
        for source, target in sent:
            unknown = next((w for w in (where, source, target) if "$" in w), "")
            reason = reason or lost or moved or (f"Não dá para saber o que é `{unknown}`." if unknown else "Ele envia várias branches." if source == "*" else "")
            found.append(Push(tuple(visited) if lost or "$" in where else (where,), source, target, reason))

    for before, raw, inside in simple_commands(text):
        if odd := re.search(r"[()]|\|\||(?<!&)&(?!&)", before) or ("|" in before and previous == "cd" and re.search(r"\|", before)):
            lost = lost or f"Antes dele há um `{odd[0]}`."
        words = []
        for word in raw:
            m = ASSIGNMENT.fullmatch(word)
            if m and (not words or words == ["export"]):
                variables[m[1]] = expand(m[2])
                lost = lost or (f"O {m[1]} muda o repositório." if m[1] in GIT_PLACES else "")
            elif word != "command" or words:
                words.append(expand(word))
        program, args = name_of(words[0]) if words else "", words[1:]
        name, rest, where = git_command(args, folder) if program == "git" else ("", [], folder)

        codes = [*inside, *(bodies[int(m[1])] if (m := HEREDOC.fullmatch(a)) else a for a in args if program in SHELLS)]
        for push in (p for code in codes for p in pushes(code, bodies, folder)):
            found.append(push._replace(folders=(*push.folders, *visited), unclear="Ele está dentro de outro comando."))
        if name == "push":
            add(branches(rest), where, "")
        elif program != "git" and program not in READERS and "git" in (names := [name_of(a) for a in args]):
            name, rest, where = git_command(args[names.index("git") + 1:], folder)
            add(branches(rest) if name == "push" else [], where, f"Quem o roda é o `{program}`.")

        shown = " ".join([program, *args])[:40]
        if program == "cd":
            goal = args[0] if len(args) == 1 and not args[0].startswith("-") else "$"
            lost = lost or (f"Não dá para saber a que pasta o `{shown}` leva." if "$" in goal else "")
            folder = os.path.normpath(os.path.join(folder, os.path.expanduser(goal)))
            visited.append(folder)
        elif program == "git":
            if name not in GIT_READS and not (name == "branch" and set(rest) <= LISTS_BRANCHES) or (name == "fetch" and any(":" in a for a in rest)):
                moved = moved or f"Antes dele, o mesmo comando roda `{shown}`, e não dá para saber se isso muda o que seria enviado."
        elif program in SHELL_WORDS:
            lost = lost or f"Antes dele há um `{program}`."
        elif program not in HARMLESS:
            moved = moved or f"Antes dele, o mesmo comando roda `{shown}`, e não dá para saber se isso muda o que seria enviado."
        previous = program
    return found


def name_of(word):
    return os.path.basename(word).removesuffix(".exe")


def git_command(args, folder):
    """O subcomando, os argumentos dele e a pasta, que um -C muda."""
    args = list(args)
    while args and args[0].startswith("-"):
        option = args.pop(0)
        value = args.pop(0) if option in GIT_VALUES and args else ""
        if option == "-C":
            folder = os.path.normpath(os.path.join(folder, os.path.expanduser(value)))
        elif option.startswith(("--git-dir", "--work-tree")):
            folder = "$" + option
    return (args[0], args[1:], folder) if args else ("", [], folder)


def branches(args):
    """A origem e o destino de cada branch enviada, "*" para várias. Apagar uma, enviar uma tag e ensaiar não levam código a um PR."""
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
        source = "*" if not source or "*" in source else "HEAD" if source == "@" else source  # ":" sozinho envia as que já existem lá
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


def is_ours(folder):
    """Se a pasta é deste repositório, em qualquer worktree. Uma que não dá para saber conta como se fosse."""
    return "$" in folder or not os.path.isdir(folder) or (
        succeeds(["git", "rev-parse"], folder) and project_of(folder) == project_of(os.path.dirname(os.path.abspath(__file__))))


def reason_to_refuse(push, call, notes):
    if not any(map(is_ours, push.folders)):
        return None
    if push.unclear:
        return f"{push.unclear} {ALONE}."
    folder = push.folders[0]
    if not os.path.isdir(folder):
        return f"Não achei a pasta {folder}. {ALONE}."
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
        reasons = [f"Não consegui conferir este push ({str(e)[:200]}). {ALONE}, e, se continuar assim, conserte o .claude/hooks/push.py."]
    if reason := next(filter(None, reasons), None):
        return {"hookSpecificOutput": {
            "hookEventName": "PreToolUse", "permissionDecision": "deny",
            "permissionDecisionReason": f"{reason} Se o usuário quiser o push mesmo assim, é ele quem o faz, no terminal dele."}}
    return {"systemMessage": " ".join(notes)} if notes else None


if __name__ == "__main__":
    if result := answer(json.load(sys.stdin.buffer)):
        print(json.dumps(result))
