"""Recusa um git push do agente antes da hora (AGENTS.md, "Um push só").

Lê a chamada em JSON na entrada, no PreToolUse, e a recusa quando:
1. a mudança passa pelo revisor, e ele ainda não aprovou o que vai ser enviado. Se ela passa, quem diz são os comandos da
   docs/RUBRIC.md, lidos da origin/main, para a branch não afrouxar o próprio critério. A resposta dele é lida nas conversas
   dos subagentes, que o Claude Code guarda ao lado da conversa principal;
2. os testes do GitHub daquela branch ainda estão rodando;
3. o push não vem num comando só dele. Antes dele só cabem um cd e variáveis, com o valor por extenso; depois, qualquer coisa.
   Com outro comando antes, mesmo um que parece só ler, não há como saber o que vai ser enviado, e ele não supõe. Pelo mesmo
   motivo, quando o texto cita um push, ele recusa um comando que roda o que está numa variável, como $X teste, em qualquer lugar.

Apagar uma branch e enviar uma tag continuam livres, e outro repositório não é da conta dele. O que ele vê é o texto do
comando: passa um push de dentro de um script, de outro programa ou de um apelido, ou com o git numa variável que outro
programa roda (env $G push é igual, por escrito, a docker -H $H push). Conferir depois de mudar:
python3 .claude/hooks/push_test.py
"""
import glob
import json
import os
import re
import subprocess
import sys
from typing import NamedTuple

NEEDS_REVIEW = "Quando a camada 2 se aplica"  # as duas seções da rubrica
UNSEEN = "Nenhum código sem revisão"
REVIEWED = "<commit revisto>"
REVIEW = re.compile(r"\W*Commit revisto:\W*([0-9a-f]{7,40})\b")
ALONE = "Faça o `git push` num comando só dele: antes, só um `cd` e variáveis, com a pasta e a branch por extenso"

OPERATOR = re.compile(r"&&|\|\||[;|&()\n]")
REDIRECT = re.compile(r"\d*(?:>>|>&|>\||>|<<<|<<-|<<|<&|<)|&>>?")
ASSIGNMENT = re.compile(r"([A-Za-z_]\w*)=(.*)", re.S | re.A)
VARIABLE = re.compile(r"\$(?:(\w+)|\{(\w+)\})", re.A)
UNKNOWN = re.compile(r"^\^|[$*?[{]")  # o shell ou o git ainda trocariam isto por outra coisa
SETTINGS = re.compile(r"GIT_\w+|PATH|CDPATH|HOME|PWD|IFS|XDG_CONFIG_HOME")  # as variáveis que mudam o que o shell ou o git fazem
GIT_VALUES = {"-C", "-c", "--git-dir", "--work-tree", "--namespace", "--exec-path"}
PUSH_VALUES = {"-o", "--push-option", "--receive-pack", "--exec", "--repo"}
SHELLS = {"bash", "sh", "zsh", "dash", "eval"}
PRINTERS = {"echo", "printf", "grep", "egrep", "rg", "git", "gh", "which", "type", "man"}  # "git" e "push" nos argumentos deles são só texto
FILTERS = {"tail", "head", "cat", "grep", "tee", "sed", "wc", "sort", "cut", "tr"}  # depois de um |, só mexem na saída do push
# O programa vem logo depois destas palavras do shell
PREFIXES = {"command", "exec", "builtin", "coproc", "noglob", "nocorrect", "{", "!", "time", "if", "then", "elif", "else", "while", "until", "do"}
# Depois destas, a pasta já pode ser outra
SHELL_WORDS = PREFIXES | {"pushd", "popd", "source", ".", "eval", "function", "}", "fi", "for", "select", "done", "case", "esac"}


class Simple(NamedTuple):
    """Um comando simples do shell."""
    before: str   # o que o separa do anterior
    words: list   # sem as aspas
    inside: list  # os comandos de cada $( ) e `…`
    texts: list   # os heredocs
    redirects: list


class Push(NamedTuple):
    folders: tuple  # onde ele roda, ou todas as pastas possíveis quando não dá para saber
    source: str
    target: str     # "" é a branch atual
    unclear: str    # por que o comando não deixa conferir este push, ou ""


class Reader:
    """Lê um comando do shell uma vez, da esquerda para a direita, para um comentário, uma aspa ou um heredoc não esconder nada."""

    def __init__(self, text):
        self.text, self.i = text, 0

    def until(self, mark):
        end = self.text.find(mark, self.i)
        if end < 0:
            raise ValueError(f"falta o {mark} que fecha")
        found, self.i = self.text[self.i:end], end + len(mark)
        return found

    def commands(self, closing=False):
        """Os comandos simples até o fim, ou até o parêntese que fecha um $( )."""
        found, words, inside, texts, redirects, heredocs = [], [], [], [], [], []
        word, before, target, start, depth = None, "", "", 0, 0

        def end_word():
            nonlocal word, target
            if word is not None:
                if target.startswith("<<") and target != "<<<":
                    heredocs.append((word, target == "<<-", not re.search(r"[\"'\\]", self.text[start:self.i]), texts, inside))
                else:
                    (redirects if target else words).append(word)
                word, target = None, ""

        while self.i < len(self.text):
            c = self.text[self.i]
            redirect = REDIRECT.match(self.text, self.i) if word is None or not c.isdigit() else None
            operator = None if redirect else OPERATOR.match(self.text, self.i)
            if c in " \t" or redirect or operator:
                end_word()
            elif word is None:
                start = self.i
            if redirect:
                target, self.i = redirect[0].lstrip("0123456789"), redirect.end()
            elif operator:
                self.i = operator.end()
                if c == ")" and closing and not depth:
                    if "case" in [w for s in found for w in s.words] + words:
                        raise ValueError("há um case dentro de um $( )")
                    break
                depth += (c == "(") - (c == ")" and depth > 0)
                if c == "\n":
                    self.read_heredocs(heredocs)
                if words or inside or redirects:
                    found.append(Simple(before, words, inside, texts, redirects))
                    words, inside, texts, redirects, before = [], [], [], [], ""
                before, target = before + operator[0], ""
            elif c == "#" and word is None:
                end = self.text.find("\n", self.i)
                self.i = len(self.text) if end < 0 else end
            elif self.text.startswith("\\\n", self.i):
                self.i += 2  # a linha continua na outra
            else:
                self.i += 1
                if c not in " \t":
                    word = (word or "") + self.piece(c, inside)
        else:
            end_word()
            if closing:
                raise ValueError("falta o ) que fecha")
        return [*found, Simple(before, words, inside, texts, redirects)] if words or inside or redirects else found

    def piece(self, c, inside):
        """O que um caractere começa: uma aspa, uma substituição ou só ele mesmo."""
        if c == "'":
            return self.until("'")
        if c == '"':
            return self.quoted(inside, '"')
        if c == "\\":
            self.i += 1
            return self.text[self.i - 1:self.i]
        if c == "$" and self.text.startswith("'", self.i):
            m = re.compile(r"'((?:[^'\\]|\\.)*)'", re.S).match(self.text, self.i)
            if not m:
                raise ValueError("falta o ' que fecha")
            self.i = m.end()
            return m[1]
        return self.expansion(c, inside)

    def expansion(self, c, inside):
        if c == "`":
            m = re.compile(r"((?:[^`\\]|\\.)*)`", re.S).match(self.text, self.i)
            if not m:
                raise ValueError("falta a crase que fecha")
            self.i = m.end()
            inside.append(Reader(re.sub(r"\\([`$\\])", r"\1", m[1])).commands())
            return "$(…)"
        if c == "$" and self.text.startswith("((", self.i):
            inside.append([])  # a conta pode ter um $( ) ou mudar uma variável
            Reader(self.until("))")).quoted(inside, "")
            return "$((…))"
        if c == "$" and self.text.startswith("(", self.i):
            self.i += 1
            inside.append(self.commands(closing=True))
            return "$(…)"
        return c

    def quoted(self, inside, end):
        """Um texto em que o shell ainda faz as substituições: entre aspas duplas, ou um heredoc, que vai até o fim."""
        out = ""
        while self.i < len(self.text):
            c = self.text[self.i]
            self.i += 1
            if c == end:
                return out
            if c == "\\":
                c = self.text[self.i:self.i + 1]
                self.i += 1
                out += "" if c == "\n" else c if c in '"\\$`' else "\\" + c
            else:
                out += self.expansion(c, inside)
        if end:
            raise ValueError(f"falta o {end} que fecha")
        return out

    def read_heredocs(self, heredocs):
        for mark, tabs, expands, texts, inside in heredocs:
            lines = []
            while self.i < len(self.text):
                end = self.text.find("\n", self.i)
                line, self.i = (self.text[self.i:], len(self.text)) if end < 0 else (self.text[self.i:end], end + 1)
                if (line.lstrip("\t") if tabs else line) == mark:
                    break
                lines.append(line)
            texts.append("\n".join(lines))
            if expands:
                Reader(texts[-1]).quoted(inside, "")
        heredocs.clear()


def find(command, cwd):
    """Cada push que leva uma branch, e por que não dá para conferi-lo, se for o caso."""
    return pushes(Reader(command).commands(), cwd or "/", bool(re.search(r"\bpush\b", command)))


def pushes(commands, folder, cited):
    """O cited diz se o texto do comando cita um push: só então um programa desconhecido importa."""
    found, variables, visited = [], {}, [folder]
    lost = moved = ""  # por que não se sabe mais a pasta, e por que não se sabe mais o que seria enviado

    def expand(word):
        return VARIABLE.sub(lambda m: variables.get(m[1] or m[2], m[0]), word)

    def add(sent, where, reason):
        for source, target in sent:
            unknown = where if "$" in where else next((w for w in (source, target) if UNKNOWN.search(w)), "")
            unclear = reason or lost or moved or ("Ele envia várias branches." if source == "*" else f"Não dá para saber o que é `{unknown}`." if unknown else "")
            found.append(Push(tuple(visited) if lost or "$" in where else (where,), source, target, unclear))

    for i, (before, raw, inside, texts, redirects) in enumerate(commands):
        if odd := re.search(r"[()]|\|\|?|(?<!&)&(?!&)", before):
            lost = lost or f"Antes dele há um `{odd[0]}`."
        size = next((n for n, word in enumerate(raw) if not ASSIGNMENT.fullmatch(word)), len(raw))
        for name, value in (ASSIGNMENT.fullmatch(word).groups() for word in raw[:size]):
            if SETTINGS.fullmatch(name):
                lost = lost or f"O `{name}` muda o que o shell ou o git fazem."
            elif re.search(r"[$\s]", value := expand(value)):
                moved = moved or f"O valor de `{name}` não está por extenso, ou tem espaços."
                variables.pop(name, None)  # o valor antigo não vale mais
            elif size == len(raw):  # em "B=x git push $B", o $B ainda é o de antes
                # Depois de um && ou dentro de um if, a atribuição pode não rodar; e, vazio, o shell some com a palavra inteira
                variables[name] = f"${name}" if lost or moved and "&&" in before or not value else value
        words = [expand(word) for word in raw[size:]]
        if words[:1] == ["command"] and [name_of(w) for w in words[1:2]] == ["git"]:
            words = words[1:]
        program, args = name_of(words[0]) if words else "", words[1:]

        shell = None if program in PRINTERS else next((n for n, w in enumerate(words) if name_of(w) in SHELLS), None)  # timeout 60 bash -c "…"
        codes = [*inside, *(Reader(code).commands() for code in (code_of(words[shell:], raw[size + shell:]), *texts))] if shell is not None else inside
        for push in (p for code in codes for p in pushes(code, folder, cited)):
            found.append(push._replace(folders=(*push.folders, *visited), unclear="Ele está dentro de outro comando."))
        shown = " ".join([program, *args])[:40]
        # O git por extenso, como programa ou como argumento de outro (env git push)
        starts = [0] if program == "git" else [] if program in PRINTERS else [n for n, w in enumerate(words) if name_of(w) == "git"]
        calls = [git_command(words[n + 1:], folder) for n in starts]
        if call := next((c for c in calls if c[0] == "push"), None):
            reason = f"Quem o roda é o `{program}`." if program != "git" else "Ele mesmo tem um `$( )`." if inside else at_once(commands[i + 1:])
            add(branches(call[1]), call[2], reason)
        elif cited and "$" in called(raw[size:]):  # nem com um valor conhecido: ele pode ter mudado
            add([("HEAD", "")], folder, f"O `{' '.join(raw[size:])[:40]}` roda o que está numa variável, e o comando cita um push.")

        if program == "cd":
            goal = args[0] if len(args) == 1 and not args[0].startswith(("-", "~")) else "$"
            folder = os.path.normpath(os.path.join(folder, goal))
            visited.append(folder)
            lost = lost or (f"O `{shown}` vem depois de outro comando, e pode não rodar." if moved else f"Não dá para saber a que pasta o `{shown}` leva."
                            if "$" in goal else "" if os.path.isdir(folder) else f"Não achei a pasta {folder}.")
        elif program in SHELL_WORDS:
            lost = lost or f"Antes dele há um `{program}`."
        elif program:
            moved = moved or f"Antes dele, o mesmo comando roda `{shown}`."
        if program != "cd":  # um export G=…, um G+=… ou um for G in … muda o valor, e todos citam o nome
            cites = set(re.findall(r"\w+", " ".join(VARIABLE.sub(" ", word) for word in raw[size:])))
            variables = {name: value for name, value in variables.items() if name not in cites}
        if inside or redirects:
            moved = moved or f"Antes dele há um {'`$( )`' if inside else 'redirecionamento'}."
    return found


def at_once(rest):
    """Por que o que vem depois do push pode mudar os commits enquanto ele ainda envia, ou ""."""
    piped = True
    for before, words, inside, *_ in rest:
        piped = piped and re.match(r"\|(?!\|)", before)
        filters = before.strip("\n") == "|" and not inside and words and name_of(words[0]) in FILTERS
        if (odd := re.search(r"(?<!&)&(?!&)|^\(", before)) or piped and not filters:  # o ( colado numa palavra é o de >( )
            return f"O que vem depois do `{odd[0] if odd else '|'}` roda ao mesmo tempo que ele."
    return ""


def code_of(words, raw):
    """O código que um eval ou um bash -c recebe, com as variáveis por trocar: dentro dele, o valor pode ser outro."""
    if name_of(words[0]) == "eval":
        return " ".join(raw[1:])
    option = next((n for n, word in enumerate(words) if re.fullmatch(r"-\w*c\w*", word)), len(words))
    return next((word for word in raw[option + 1:] if not word.startswith(("-", "+"))), "")


def called(words):
    """O programa, sem as palavras do shell que vêm antes dele, como then e command. Num git, o subcomando."""
    words = words[max((n for n, word in enumerate(words) if word == "{"), default=0):]  # function f { $g push
    start = next((n for n, word in enumerate(words) if word not in PREFIXES and not (n and (word.startswith("-") or ASSIGNMENT.fullmatch(word)))), len(words))
    name = name_of("".join(words[start:start + 1]))
    return git_command(words[start + 1:], "")[0] if name == "git" else name


def name_of(word):
    return os.path.basename(word).removesuffix(".exe").removeprefix("=")  # no zsh, =git é o caminho do git


def git_command(args, folder):
    """O subcomando, os argumentos dele e a pasta, que um -C muda."""
    args = list(args)
    while args and args[0].startswith("-"):
        option = args.pop(0)
        value = args.pop(0) if option in GIT_VALUES and args else ""
        if option == "-C":
            folder = os.path.join(folder, value)
        elif option.startswith(("--git-dir", "--work-tree", "--namespace", "--config-env", "--exec-path")) or re.match(r"(?i)(?:push|remote|branch|url|alias)\.", value):
            folder = f"${option} {value}".strip()  # muda o repositório, ou o que um push sem branch envia
    return (args[0], args[1:], folder) if args else ("", [], folder)


def branches(args):
    """A origem e o destino de cada branch enviada, "*" para várias. Apagar uma, enviar uma tag e ensaiar não levam código a um PR."""
    words, options, rest = [], [], list(args)
    while rest:
        word = rest.pop(0)
        (options if word.startswith("-") else words).append(word)
        if word in PUSH_VALUES and rest:
            options.append("=" + rest.pop(0))
    if {"-d", "--delete", "-n", "--dry-run"} & set(options) and not any(o.startswith("--no-d") for o in options):
        return []
    if any(o.startswith(("--al", "--b", "--m")) for o in options):  # --all, --branches e --mirror, também abreviados
        return [("*", "")]
    if unknown := next((w for w in (*options, *words[:1]) if UNKNOWN.search(w)), ""):
        return [(unknown, "")]
    refs, found = words[1:], []
    if not refs:
        return [] if "--tags" in options else [("HEAD", "")]
    while refs:
        ref = refs.pop(0).lstrip("+")
        if ref == "tag":
            refs = refs[1:]
            continue
        source, _, target = ref.partition(":")
        if (source.startswith("refs/tags/") and (not target or target.startswith("refs/tags/"))) or (not source and target):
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
    if push.source == push.target and succeeds(["git", "show-ref", "--verify", "--quiet", f"refs/tags/{push.source}"], folder):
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
        plain = re.sub(r"\\\n|[\"'\\]", "", command)
        if not (re.search(r"\bgit\b", plain) and re.search(r"\bpush\b", plain)):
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
