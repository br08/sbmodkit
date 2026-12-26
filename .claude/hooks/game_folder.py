"""Pede a confirmação do usuário antes de uma chamada que gravaria na pasta do jogo (AGENTS.md) ou que
apagaria ou moveria as versões do jogo guardadas em cache/dev/builds (docs/F7-ATUALIZACAO.md).

Hook PreToolUse: lê a chamada em JSON na entrada e, nesses casos, responde "ask". Ler continua livre.
O que ele vê é o texto do comando; um programa que grave por conta própria, sem --confirm e sem a pasta
nos argumentos, passa. Conferir depois de mudar: python3 .claude/hooks/game_folder_test.py
"""
import glob
import json
import os
import re
import shlex
import sys

INSIDE = re.compile(r"^(?:/mnt/d|d:)[\\/]+games[\\/]+stellar(?: blade|[*?])", re.I)
PARENTS = {"/mnt/d", "/mnt/d/games", "d:", "d:\\games", "d:/games"}
MENTION = re.compile(r"(?:/mnt/d|\bd:)[\\/]+games[\\/]+[\"']?stellar[\\ *?]", re.I)
MENTION_LINUX = re.compile(r"/mnt/d/games/stellar[\\ *?]", re.I)

# Gravam em qualquer argumento; os do segundo grupo, só no destino.
WRITERS = {"rm", "rmdir", "unlink", "shred", "mkdir", "touch", "truncate", "chmod", "chown", "tee", "mv", "rename", "patch"}
COPIERS = {"cp", "install", "ln", "rsync"}
READERS = {"[", "[[", "test", "ls", "cat", "head", "tail", "less", "stat", "file", "du", "wc", "grep", "egrep", "rg", "ugrep", "awk",
           "echo", "printf", "diff", "cmp", "md5sum", "sha256sum", "cut", "tr", "sort", "uniq", "read", "git", "gh"}
TARGET_OPTIONS = {"-d", "-C", "-o", "-O", "-P", "-t", "--output", "--directory", "--target-directory", "--output-dir"}
# Extraem para a pasta atual quando não se diz outra; e as ferramentas do projeto, cujo destino vem por último.
ARCHIVERS = {"unzip", "zip", "tar", "bsdtar", "7z", "7za", "7zz", "7zr", "unrar"}
LISTS_ARCHIVE = re.compile(r"^(?:-[a-zA-Z]*[lptvZ][a-zA-Z]*|--list|[lt]|t[a-z]*f)$")
PACKERS = {"to-zen", "to-legacy", "pack", "pack-raw", "unpack", "unpack-raw"}

# As versões guardadas do jogo: gravar nelas é o trabalho do programa; o que não tem volta é apagar ou mover.
REMOVERS = {"rm", "rmdir", "unlink", "shred", "truncate", "mv", "rename"}
BUILDS = re.compile(r"cache[\\/]+dev[\\/]+builds(?![\w-])", re.I)
SCRIPT_REMOVE = re.compile(r"shutil\.(?:rmtree|move)|os\.(?:remove|unlink|rename|replace|rmdir)|\.(?:unlink|rename|rmdir)\("
                           r"|\b(?:rmSync|unlinkSync|renameSync)")
REMOVES_CACHE = re.compile(r"(?:rmtree|move|rename|rmSync|renameSync)\(\s*['\"](?:[^'\"]*/)?cache(?:/dev)?/?['\"]")

SHELLS = {"bash", "sh", "zsh", "dash", "eval"}
WINDOWS = {"cmd", "cmd.exe", "powershell", "powershell.exe", "pwsh", "pwsh.exe"}
SCRIPTS = re.compile(r"^(?:python[\d.]*|node|perl|ruby)$")
KEYWORDS = {"if", "then", "elif", "else", "while", "until", "do", "!", "{", "}", "time", "sudo", "nohup", "env", "command", "exec",
            "nice", "stdbuf", "xargs", "timeout", "flock"}

WINDOWS_WRITE = re.compile(r">|\b(?:del|erase|copy|xcopy|robocopy|move|ren|rename|rd|rmdir|md|mkdir|mklink"
                           r"|(?:remove|copy|move|new|rename|set|clear)-item|(?:set|add|clear)-content|out-file|expand-archive)\b", re.I)
SCRIPT_WRITE = re.compile(r"shutil\.(?:copy\w*|move|rmtree)|os\.(?:remove|unlink|rename|replace|rmdir|mkdir|makedirs|link|symlink)"
                          r"|\.(?:unlink|rename|rmdir|mkdir|touch|write_text|write_bytes|extractall|symlink_to)\("
                          r"|open\([^)\n]*['\"][rwax]?b?[wax+]b?\+?['\"]|\b(?:writeFile|appendFile|copyFile|rmSync|unlinkSync|renameSync|mkdirSync)")
SHELL_WRITE = re.compile(r">|\b(?:" + "|".join(sorted(WRITERS | COPIERS)) + r"|sed\s+-i)\b")

ASSIGNMENT = re.compile(r"^(\w+)=(.*)$", re.S)
VARIABLE = re.compile(r"\$(?:(\w+)|\{(\w+)[^}]*\})")
HEREDOC = re.compile(r"(?<!<)<<-?\s*(['\"]?)([A-Za-z_]\w*)\1")
HEREDOC_MARK = re.compile(r"^@@heredoc(\d+)$")
SUBSTITUTION_MARK = re.compile(r"\$__substitution(\d+)__")
RULE = "Só com a confirmação do usuário (AGENTS.md)."
BUILDS_RULE = ("em cache/dev/builds ficam as versões do jogo, e a antiga não pode ser extraída de novo depois de uma atualização; "
               "o rebase precisa dela (docs/F7-ATUALIZACAO.md).")


class Command:
    """Percorre um comando do shell, guardando as variáveis e a pasta atual, até achar uma escrita na pasta do jogo."""

    def __init__(self, cwd, variables=None, files=None):
        self.cwd = cwd or "/"
        self.variables = dict(os.environ if variables is None else variables)
        self.files = {} if files is None else files  # os que o próprio comando escreve antes de rodar
        self.substitutions = []
        self.mentions = False
        self.mentions_builds = False

    def nested(self, text, **variables):
        return Command(self.cwd, {**self.variables, **variables}, self.files).scan(text)

    def scan(self, text):
        self.mentions = self.mentions or bool(MENTION.search(text)) or in_game(self.cwd)
        self.mentions_builds = self.mentions_builds or bool(BUILDS.search(text)) or bool(BUILDS.search(self.cwd))
        text, bodies = take_heredocs(text)
        text, self.substitutions = take_substitutions(text)
        words, redirects, operator = [], [], ""
        for token, is_operator in [*tokens(text), ("\n", True)]:
            if not is_operator:
                if operator == ">&" and re.fullmatch(r"\d+|-", token):
                    pass  # 2>&1 não é um arquivo
                elif operator.startswith(">"):
                    redirects.append(self.expand(token))
                elif operator != "<":
                    words.append(token)
                operator = ""
                continue
            if ">" in token and "(" not in token:
                operator = ">&" if token.endswith("&") else ">"
            elif "<" in token and "(" not in token:
                operator = "<"
            else:
                if reason := self.simple(words, redirects, bodies):
                    return reason
                words, redirects, operator = [], [], ""
        return None

    def simple(self, raw, redirects, bodies):
        for target in redirects:
            if self.is_game(target):
                return writes("O redirecionamento", self.path(target))
        for number in SUBSTITUTION_MARK.findall(" ".join(raw)):
            if reason := self.nested(self.substitutions[int(number)]):
                return reason

        heredocs = [bodies[int(m[1])] for w in raw if (m := HEREDOC_MARK.match(w))]
        self.files.update((self.path(target), "\n".join(heredocs)) for target in redirects if heredocs)
        words = [self.expand(w) for w in raw if not HEREDOC_MARK.match(w)]
        piped = False
        while words:
            if m := ASSIGNMENT.match(words[0]):
                self.variables[m[1]] = m[2]
            elif words[0] in KEYWORDS:
                piped = piped or words[0] == "xargs"
                if words[0] == "flock":
                    words = words[1:]
            elif not (words[0].startswith("-") or re.fullmatch(r"[\d.]+[smhd]?", words[0])):
                break
            words = words[1:]
        if not words:
            return None

        program, args = os.path.basename(words[0].replace("\\", "/")), words[1:]
        if program == "for" and len(args) > 2 and args[1] == "in":
            self.variables[args[0]] = next((a for a in args[2:] if self.is_game(a)), args[2])
            return None
        if program in {"export", "local", "declare", "readonly"}:
            self.variables.update(m.groups() for a in args if (m := ASSIGNMENT.match(a)))
            return None
        if program in {"cd", "pushd"}:
            self.cwd = self.path(next((a for a in args if not a.startswith("-")), "~"))
            return None
        return (self.confirms(program, args) or self.inline(program, args, heredocs)
                or self.writes_to_game(program, args, piped) or self.removes_builds(program, args, piped))

    def confirms(self, program, args):
        """O sbmod grava sem citar a pasta: ele mesmo a acha. Com --game em outra pasta, é um teste."""
        if program in READERS or not any(re.match(r"--confirm(?:[=:]|$)", a) for a in args):
            return None
        for i, arg in enumerate(args):
            if m := re.match(r"--game(?:[=:](.+)|$)", arg):
                game = m[1] or next(iter(args[i + 1:]), "")
                if game and "$" not in game and not self.is_game(game):
                    return None
        return f"O --confirm faz o sbmod gravar na pasta do jogo. {RULE}"

    def inline(self, program, args, heredocs):
        """Código que o comando roda: bash -c, cmd.exe /c, python3 - <<EOF ou um arquivo de script."""
        shell, script = program in SHELLS, SCRIPTS.match(program)
        if shell or script:
            name = next((i for i, a in enumerate(args) if not a.startswith("-")), None)
            if name is not None and not {"-c", "-e"} & set(args[:name]) and (body := self.read(args[name])):
                heredocs = [*heredocs, body]
        if shell:
            positional = {str(i): a for i, a in enumerate(args[name + 1:], 1)} if name is not None else {}
            for code in [*heredocs, *(a for a in args if " " in a)]:
                if reason := self.nested(code, **positional):
                    return reason
        text = "\n".join([*args, *heredocs])
        if program in WINDOWS:
            if "--confirm" in text:
                return f"O --confirm faz o sbmod gravar na pasta do jogo. {RULE}"
            if (MENTION.search(text) or in_game(self.cwd)) and WINDOWS_WRITE.search(text):
                return f"O comando do Windows cita a pasta do jogo e pode gravar nela. {RULE}"
            if BUILDS.search(text) and WINDOWS_WRITE.search(text):
                return f"O comando do Windows pode apagar ou mover o que não tem volta: {BUILDS_RULE}"
        if script and (MENTION_LINUX.search(text) or in_game(self.cwd)) and SCRIPT_WRITE.search(text):
            return f"O script usa a pasta do jogo e grava arquivos, talvez nela. {RULE}"
        if script and (REMOVES_CACHE.search(text) or (BUILDS.search(text) or BUILDS.search(self.cwd)) and SCRIPT_REMOVE.search(text)):
            return f"O script pode apagar ou mover o que não tem volta: {BUILDS_RULE}"
        return None

    def read(self, name):
        path = self.path(name)
        if path in self.files:
            return self.files[path]
        try:
            with open(path, encoding="utf-8", errors="replace") as file:
                return file.read(1_000_000)
        except OSError:
            return ""

    def writes_to_game(self, program, args, piped):
        operands = [a for a in args if not a.startswith("-")]
        if program == "find":
            action = next((args[i + 1] for i, a in enumerate(args[:-1]) if a in {"-exec", "-execdir", "-ok", "-okdir"}), "")
            targets = operands if "-delete" in args or os.path.basename(action) in WRITERS else []
            if os.path.basename(action) in COPIERS | SHELLS:
                targets = [a for a in operands[1:] if self.is_game(a)]
        elif program in COPIERS:
            named = [a for i, a in enumerate(args) if i and args[i - 1] in {"-t", "--target-directory"}]
            named += [a.split("=", 1)[1] for a in args if a.startswith("--target-directory=")]
            targets = named or operands[-1:]
        elif program in WRITERS or (program in {"sed", "perl"} and any(re.match(r"-[a-z]*i|--in-place", a) for a in args)):
            targets = operands
            if piped and self.mentions:
                return f"{program} recebe os caminhos de outro comando, que cita a pasta do jogo. {RULE}"
        elif program == "dd":
            targets = [a[3:] for a in args if a.startswith("of=")]
        elif program in READERS:
            targets = []
        else:
            named = [a for i, a in enumerate(args) if i and args[i - 1] in TARGET_OPTIONS]
            named += [a[2:] for a in args if re.match(r"-[doCOP][/\w]", a)]
            named += [a.split("=", 1)[1] for a in args if a.split("=", 1)[0] in TARGET_OPTIONS and "=" in a]
            if program in ARCHIVERS:
                creates = program == "zip" or args[:1] == ["a"] or (program in {"tar", "bsdtar"} and re.match(r"-?[a-z]*c", "".join(args[:1])))
                if creates:
                    # A origem também está nos argumentos; o arquivo novo é o primeiro com extensão
                    targets = [a for a in operands if re.search(r"\.\w+$", a)][:1]
                else:
                    targets = [] if any(LISTS_ARCHIVE.match(a) for a in args[:2]) else named or ["."]
            elif operands and PACKERS & set(operands) and re.match(r"(?:retoc|repak)(?:\.exe)?$", program):
                targets = named or operands[-1:]
            else:
                targets = [a for a in named if in_game(a)]

        for target in targets:
            if self.is_game(target):
                return writes(program, self.path(target))
            if target.startswith("$") and self.mentions:
                return f"{program} grava em {SUBSTITUTION_MARK.sub('$(…)', target)}, que não dá para saber qual é, num comando que cita a pasta do jogo. {RULE}"
        return None

    def removes_builds(self, program, args, piped):
        operands, folder = [a for a in args if not a.startswith("-")], self.cwd
        if program == "git" and "clean" in operands:
            # Só com -x ou -X ele apaga o que o .gitignore ignora, como o cache
            options = args[args.index("clean") + 1:]
            if not any(re.match(r"-[a-zA-Z]*[xX]", a) for a in options) or any(re.match(r"-[a-zA-Z]*n|--dry-run", a) for a in options):
                return None
            if "-C" in args[:args.index("clean")]:
                folder = self.path(args[args.index("-C") + 1])
            targets = [a for a in options if not a.startswith("-")] or ["."]
        elif program == "find":
            action = next((args[i + 1] for i, a in enumerate(args[:-1]) if a in {"-exec", "-execdir", "-ok", "-okdir"}), "")
            if "-delete" not in args and os.path.basename(action) not in REMOVERS | SHELLS:
                return None
            targets = args[:next((i for i, a in enumerate(args) if a[:1] in {"-", "(", "!"}), len(args))] or ["."]
        elif program in REMOVERS:
            targets = operands
            if self.mentions_builds and (piped or any(t.startswith("$") for t in targets)):
                return f"{program} recebe caminhos que não dá para saber quais são, e {BUILDS_RULE}"
        else:
            return None
        for target in targets:
            path = os.path.normpath(os.path.join(folder, os.path.expanduser(target)))
            if holds_builds(path):
                return f"{program} apagaria ou moveria {path}: {BUILDS_RULE}"
        return None

    def expand(self, word):
        return VARIABLE.sub(lambda m: self.variables.get(m[1] or m[2], m[0]), word)

    def path(self, word):
        if re.match(r"[A-Za-z]:", word):
            return word
        return os.path.normpath(os.path.join(self.cwd, os.path.expanduser(word)))

    def is_game(self, word):
        return in_game(self.path(word))


def in_game(path):
    return bool(INSIDE.match(path)) or path.lower().rstrip("/\\") in PARENTS


def holds_builds(path):
    """A pasta das versões guardadas, algo de dentro dela ou uma pasta que a contém. Apagar um link para ela não a apaga."""
    if BUILDS.search(path):
        return True
    found = glob.glob(path) if re.search(r"[*?\[]", path) else [path]
    inside = [f"{p}/{inner}" for p in found if not os.path.islink(p) for inner in ("builds", "dev/builds", "cache/dev/builds")]
    return any(BUILDS.search(p) and os.path.isdir(p) for p in inside)


def writes(who, path):
    disabled = " A ~mods_disabled é só para mods desativados." if "~mods_disabled" in path else ""
    return f"{who} grava na pasta do jogo: {path}.{disabled} {RULE}"


def take_heredocs(text):
    """Troca cada heredoc por uma marca, para o conteúdo dele não ser lido como comando."""
    bodies, out, lines = [], [], text.replace("\\\n", " ").split("\n")
    while lines:
        line = lines.pop(0)
        for m in list(HEREDOC.finditer(line)):
            end = next((i for i, l in enumerate(lines) if l.strip() == m[2]), None)
            if end is None:
                continue
            line = line.replace(m[0], f" @@heredoc{len(bodies)} ", 1)
            bodies.append("\n".join(lines[:end]))
            lines = lines[end + 1:]
        out.append(line)
    return "\n".join(out), bodies


def take_substitutions(text):
    """Troca cada $(…) por uma variável sem valor: o que ele devolve não dá para saber, mas o comando dele é lido à parte."""
    bodies, out, quote, i = [], [], "", 0
    while i < len(text):
        c = text[i]
        if c == "\\" and quote != "'":
            out.append(text[i:i + 2])
            i += 2
            continue
        if quote != "'" and text.startswith("$(", i) and not text.startswith("$((", i) and (end := closing(text, i + 2)):
            out.append(f"$__substitution{len(bodies)}__")
            bodies.append(text[i + 2:end])
            i = end + 1
            continue
        quote = next_quote(quote, c)
        out.append(c)
        i += 1
    return "".join(out), bodies


def closing(text, i):
    """Onde fecha o parêntese aberto antes de i, ou None."""
    quote = ""
    while i < len(text):
        c = text[i]
        if c == "\\" and quote != "'":
            i += 1
        elif c == "(" and (not quote or quote == '"' and text[i - 1] == "$"):
            if (i := closing(text, i + 1)) is None:
                return None
        elif c == ")" and not quote:
            return i
        else:
            quote = next_quote(quote, c)
        i += 1
    return None


def next_quote(quote, c):
    if c == quote:
        return ""
    return c if not quote and c in "'\"" else quote


def tokens(text):
    """As palavras do comando, sem as aspas, e os operadores. Falha se as aspas não fecham."""
    operators = "();<>|&\n"
    text = re.sub(r"(?m)^\s*#.*$", "", text)
    # \( e \; são palavras, não operadores: passam pelo shlex disfarçados
    text = re.sub(r"\\([();<>|&])", lambda m: chr(0xE000 + ord(m[1])), text)
    for attempt in (text, re.sub(r"(?m)\s#\s.*$", "", text)):
        lexer = shlex.shlex(attempt, posix=True, punctuation_chars=operators)
        lexer.whitespace, lexer.whitespace_split, lexer.commenters = " \t\r", True, ""
        try:
            return [(re.sub("[\uE000-\uE07F]", lambda m: chr(ord(m[0]) - 0xE000), t), bool(t) and all(c in operators for c in t)) for t in lexer]
        except ValueError as e:
            error = e
    raise error


def reason_to_ask(call):
    tool, data, cwd = call.get("tool_name"), call.get("tool_input") or {}, call.get("cwd") or "/"
    if tool in {"Edit", "Write", "NotebookEdit"}:
        path = Command(cwd).path(data.get("file_path") or data.get("notebook_path") or "")
        return next((writes(tool, p) for p in (path, os.path.realpath(path)) if in_game(p)), None)
    text = data.get("command") or ""
    try:
        return Command(cwd).scan(text)
    except Exception:
        # Não deu para entender o comando: na dúvida, pergunta se ele tem cara de gravar no jogo
        if BUILDS.search(text) and re.search(r"\b(?:" + "|".join(sorted(REMOVERS)) + r")\b|-delete\b", text):
            return f"Não deu para ler o comando inteiro, e {BUILDS_RULE}"
        if re.search(r"\s--confirm\b", text) or (MENTION.search(text) and SHELL_WRITE.search(re.sub(r"\d?>\s*(?:&\d|/dev/null)", "", text))):
            return f"Não deu para ler o comando inteiro, e ele pode gravar na pasta do jogo. {RULE}"
        return None


if __name__ == "__main__":
    if reason := reason_to_ask(json.load(sys.stdin.buffer)):
        print(json.dumps({"hookSpecificOutput": {
            "hookEventName": "PreToolUse", "permissionDecision": "ask", "permissionDecisionReason": reason}}))
