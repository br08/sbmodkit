"""Pede a confirmação do usuário antes de uma chamada que gravaria na pasta do jogo (AGENTS.md) ou que
apagaria ou moveria as versões do jogo guardadas em cache/dev/builds (docs/tasks/F7_ATUALIZACAO.md).

Lê a chamada em JSON na entrada. No PreToolUse, responde "ask" nesses casos; ler continua livre. Se o usuário
autoriza, a chamada roda, e o PostToolUse (ou o PostToolUseFailure, se ela falha) grava a pasta em
.claude/pastas-seguras.txt, a lista do projeto em que não se pergunta mais. Recusada, a chamada não roda e nada é gravado.

O que ele vê é o texto do comando; um programa que grave por conta própria, sem --confirm e sem a pasta
nos argumentos, passa. Conferir depois de mudar: python3 .claude/hooks/game_folder_test.py
"""
import glob
import json
import os
import re
import shlex
import sys
import tempfile
import time
from typing import NamedTuple

GAME = "/mnt/d/Games/Stellar Blade"
SBMOD_FOLDERS = (f"{GAME}/SB/Content/Paks/~mods", f"{GAME}/SB/Content/Paks/~mods_disabled")  # onde o --confirm grava
MOD_FOLDERS = (*SBMOD_FOLDERS, f"{GAME}/SB/Content/Paks/LogicMods", f"{GAME}/SB/Binaries/Win64/ue4ss")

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
               "o rebase precisa dela (docs/tasks/F7_ATUALIZACAO.md).")

LIST_HEADER = """\
# Pastas do jogo em que o Claude grava sem perguntar, nem no chat (AGENTS.md): cada uma e tudo o que há dentro dela.
# O hook .claude/hooks/game_folder.py acrescenta uma quando você autoriza a primeira gravação nela. Para voltar a ser perguntado, apague a linha.
# Também dá para escrever à mão, uma por linha: D:\\Games\\... ou /mnt/d/Games/...
# Com ou sem a lista, ele pergunta antes de apagar ou mover uma destas pastas inteira e as versões de cache/dev/builds.
"""


class Ask(NamedTuple):
    reason: str
    folders: tuple = ()  # as que entram na lista se o usuário autorizar


class Command:
    """Percorre um comando do shell, guardando as variáveis e a pasta atual, até achar uma escrita na pasta do jogo."""

    def __init__(self, cwd, variables=None, files=None, bodies=None):
        self.cwd = self.previous = cwd or "/"
        self.pushed, self.outside = [], []  # as pastas a que um popd e o fim de um ( ) voltam
        self.variables = dict(os.environ if variables is None else variables)
        self.files = {} if files is None else files  # os que o próprio comando escreve antes de rodar
        self.bodies = [] if bodies is None else bodies  # os heredocs, também os de dentro de $( )
        self.substitutions = []
        self.cited = []  # os caminhos do jogo que o comando cita, fora os das pastas seguras
        self.mentions_builds = False

    def nested(self, text, **variables):
        return Command(self.cwd, {**self.variables, **variables}, self.files, self.bodies).scan(text)

    def scan(self, text):
        self.cited += self.cites(text)
        self.mentions_builds = self.mentions_builds or bool(BUILDS.search(text)) or bool(BUILDS.search(self.cwd))
        text = take_heredocs(text, self.bodies)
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
                if reason := self.simple(words, redirects, self.bodies):
                    return reason
                words, redirects, operator = [], [], ""
                for c in token:
                    if c == "(":
                        self.outside.append(self.cwd)
                    elif c == ")" and self.outside:
                        self.cwd = self.outside.pop()
        return None

    def simple(self, raw, redirects, bodies):
        for target in redirects:
            if self.is_guarded(target):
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
        if program in {"cd", "pushd", "popd"}:
            if program == "pushd":
                self.pushed.append(self.cwd)
            back = self.previous if "-" in args else None
            if program == "popd":
                back = self.pushed.pop() if self.pushed else self.cwd
            self.previous, self.cwd = self.cwd, back or self.path(next((a for a in args if not a.startswith("-")), "~"))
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
        return sbmod_writes()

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
            if "--confirm" in text and (ask := sbmod_writes()):
                return ask
            if (cited := self.cites(text)) and WINDOWS_WRITE.search(text):
                return Ask(f"O comando do Windows cita a pasta do jogo e pode gravar nela. {RULE}", folders_to_list(cited))
            if BUILDS.search(text) and WINDOWS_WRITE.search(text):
                return Ask(f"O comando do Windows pode apagar ou mover o que não tem volta: {BUILDS_RULE}")
        if script and (cited := self.cites(text, MENTION_LINUX)) and SCRIPT_WRITE.search(text):
            return Ask(f"O script usa a pasta do jogo e grava arquivos, talvez nela. {RULE}", folders_to_list(cited))
        if script and (REMOVES_CACHE.search(text) or (BUILDS.search(text) or BUILDS.search(self.cwd)) and SCRIPT_REMOVE.search(text)):
            return Ask(f"O script pode apagar ou mover o que não tem volta: {BUILDS_RULE}")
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
            if piped and self.cited:
                return Ask(f"{program} recebe os caminhos de outro comando, que cita a pasta do jogo. {RULE}", folders_to_list(self.cited))
            for target in operands[:-1] if program == "mv" else operands if program in REMOVERS else []:
                if linux(self.path(target)).lower() in SAFE:
                    return Ask(f"{program} apagaria ou moveria a pasta inteira: {self.path(target)}. {RULE}")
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
            if self.is_guarded(target):
                return writes(program, self.path(target))
            if target.startswith("$") and self.cited:
                return Ask(f"{program} grava em {SUBSTITUTION_MARK.sub('$(…)', target)}, que não dá para saber qual é, num comando que cita "
                           f"a pasta do jogo. {RULE}", folders_to_list(self.cited))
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
                return Ask(f"{program} recebe caminhos que não dá para saber quais são, e {BUILDS_RULE}")
        else:
            return None
        for target in targets:
            path = os.path.normpath(os.path.join(folder, os.path.expanduser(target)))
            if holds_builds(path):
                return Ask(f"{program} apagaria ou moveria {path}: {BUILDS_RULE}")
        return None

    def expand(self, word):
        return VARIABLE.sub(lambda m: self.variables.get(m[1] or m[2], m[0]), word)

    def path(self, word):
        if re.match(r"[A-Za-z]:", word):
            return word
        return os.path.normpath(os.path.join(self.cwd, os.path.expanduser(word)))

    def is_game(self, word):
        return in_game(self.path(word))

    def is_guarded(self, word):
        return self.is_game(word) or self.path(word) == LIST

    def cites(self, text, pattern=MENTION):
        return [*cited_paths(text, pattern), *([self.cwd] if in_game(self.cwd) else [])]


def project_folder():
    """A do repositório principal, também quando o hook roda numa worktree: a lista é uma só por projeto."""
    root = os.path.dirname(os.path.dirname(os.path.dirname(os.path.abspath(__file__))))
    try:
        with open(os.path.join(root, ".git"), encoding="utf-8") as file:  # numa worktree é um arquivo
            if m := re.match(r"gitdir: (.+)/\.git/worktrees/", file.read()):
                return m[1]
    except OSError:
        pass
    return root


def read_list():
    try:
        with open(LIST, encoding="utf-8-sig") as file:
            lines = [line.strip().strip("\"'") for line in file]
    except OSError:
        return set()
    return {folder for line in lines if line and line[0] != "#" and (folder := linux(line).lower()).startswith("/")}


def linux(path):
    """O caminho como o WSL o vê, sem barras repetidas nem "..", para comparar os dos dois sistemas."""
    path = re.sub(r"[\\/]+", "/", path)
    return os.path.normpath(re.sub(r"^([A-Za-z]):(?=/|$)", lambda m: f"/mnt/{m[1].lower()}", path))


def in_folder(path, folder):
    return f"{path}/".lower().startswith(f"{folder}/".lower())


def is_safe(path):
    return any(in_folder(linux(path), folder) for folder in SAFE)


def in_game(path):
    """Na pasta do jogo e fora das pastas seguras."""
    return (bool(INSIDE.match(path)) or path.lower().rstrip("/\\") in PARENTS) and not is_safe(path)


def cited_paths(text, pattern=MENTION):
    """Os caminhos do jogo que o texto cita, fora os das pastas seguras. Sem aspas em volta, vão até o primeiro espaço."""
    paths = []
    for m in pattern.finditer(text):
        before, rest = text[m.start() - 1:m.start()] or "\n", text[m.start():]
        if before in "'\"\n":
            path = rest.split(before, 1)[0]
        else:
            path = re.match(r"(?:\\[ ()&']|[^\s'\"();|&<>])+", rest)[0].replace("\\ ", " ")
        if not is_safe(path):
            paths.append(path)
    return paths


def folders_to_list(paths):
    """As pastas que entram na lista quando o usuário autoriza gravar nestes caminhos.

    Nenhuma, se algum deles é uma pasta do próprio jogo ou não dá para saber qual é: uma autorização não pode soltar o jogo inteiro."""
    folders = {}
    for path in map(linux, paths):
        folder = next((f for f in MOD_FOLDERS if in_folder(path, f)), None) or (path if os.path.isdir(path) else os.path.dirname(path))
        if not in_folder(folder, GAME) or re.search(r"[*?$\[{]", folder):
            return ()
        if folder not in MOD_FOLDERS and any(in_folder(f, folder) for f in MOD_FOLDERS):
            return ()
        folders[folder] = True
    return tuple(folders)


def sbmod_writes():
    if all(map(is_safe, SBMOD_FOLDERS)):
        return None
    return Ask(f"O --confirm faz o sbmod gravar na pasta do jogo. {RULE}", SBMOD_FOLDERS)


def holds_builds(path):
    """A pasta das versões guardadas, algo de dentro dela ou uma pasta que a contém. Apagar um link para ela não a apaga."""
    if BUILDS.search(path):
        return True
    found = glob.glob(path) if re.search(r"[*?\[]", path) else [path]
    inside = [f"{p}/{inner}" for p in found if not os.path.islink(p) for inner in ("builds", "dev/builds", "cache/dev/builds")]
    return any(BUILDS.search(p) and os.path.isdir(p) for p in inside)


def writes(who, path):
    if path == LIST:
        return Ask(f"{who} muda a lista de pastas em que não se pergunta: {path}. Quem decide o que entra nela é o usuário.")
    disabled = " A ~mods_disabled é só para mods desativados." if "~mods_disabled" in path else ""
    return Ask(f"{who} grava na pasta do jogo: {path}.{disabled} {RULE}", folders_to_list([path]))


def take_heredocs(text, bodies):
    """Troca cada heredoc por uma marca, para o conteúdo dele não ser lido como comando."""
    out, lines = [], text.replace("\\\n", " ").split("\n")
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
    return "\n".join(out)


def take_substitutions(text):
    """Troca cada $(…) ou `…` por uma variável sem valor: o que ele devolve não dá para saber, mas o comando dele é lido à parte."""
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
        if quote != "'" and c == "`" and (end := text.find("`", i + 1)) > 0:
            out.append(f"$__substitution{len(bodies)}__")
            bodies.append(text[i + 1:end])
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


def pending(call):
    """Onde ficam, entre a pergunta e a resposta, as pastas que ela cita."""
    folder = os.path.join(tempfile.gettempdir(), f"sbmodkit-hook-{os.getuid()}")
    os.makedirs(folder, mode=0o700, exist_ok=True)
    return os.path.join(folder, re.sub(r"\W", "", call.get("tool_use_id") or "") + ".json")


def question(call, ask):
    """O texto da pergunta. Guarda as pastas para o caso de o usuário autorizar."""
    # Nestes modos não é certo que alguém tenha respondido à pergunta
    if not ask.folders or not call.get("tool_use_id") or call.get("permission_mode") in {"bypassPermissions", "dontAsk"}:
        return f"{ask.reason} Autorizar vale só para esta vez."
    try:
        path = pending(call)
        for old in glob.glob(os.path.join(glob.escape(os.path.dirname(path)), "*.json")):  # as recusadas
            if time.time() - os.path.getmtime(old) > 86400:
                os.remove(old)
        with open(path, "w", encoding="utf-8") as file:
            json.dump(ask.folders, file)
    except OSError:
        return f"{ask.reason} Autorizar vale só para esta vez."
    return f"{ask.reason} Se você autorizar, não pergunto mais neste projeto por: {', '.join(ask.folders)}."


def authorized(call):
    """A chamada rodou. Se ela esperava uma resposta, o usuário autorizou: grava as pastas e devolve as novas."""
    try:
        path = pending(call)
        with open(path, encoding="utf-8") as file:
            folders = [f for f in json.load(file) if not is_safe(f)]
        os.remove(path)
    except (OSError, ValueError):
        return []
    if folders:
        with open(LIST, "a+", encoding="utf-8") as file:
            file.seek(0)
            text = file.read()
            file.write(("" if text.endswith("\n") else "\n" if text else LIST_HEADER) + "\n".join(folders) + "\n")
    return folders


def reason_to_ask(call):
    tool, data, cwd = call.get("tool_name"), call.get("tool_input") or {}, call.get("cwd") or "/"
    if tool in {"Edit", "Write", "NotebookEdit"}:
        path = Command(cwd).path(data.get("file_path") or data.get("notebook_path") or "")
        return next((writes(tool, p) for p in (path, os.path.realpath(path)) if in_game(p) or p == LIST), None)
    text = data.get("command") or ""
    try:
        return Command(cwd).scan(text)
    except Exception:
        # Não deu para entender o comando: na dúvida, pergunta se ele tem cara de gravar no jogo
        if BUILDS.search(text) and re.search(r"\b(?:" + "|".join(sorted(REMOVERS)) + r")\b|-delete\b", text):
            return Ask(f"Não deu para ler o comando inteiro, e {BUILDS_RULE}")
        if re.search(r"\s--confirm\b", text) or (MENTION.search(text) and SHELL_WRITE.search(re.sub(r"\d?>\s*(?:&\d|/dev/null)", "", text))):
            return Ask(f"Não deu para ler o comando inteiro, e ele pode gravar na pasta do jogo. {RULE}")
        return None


def answer(call):
    if call.get("hook_event_name") in {"PostToolUse", "PostToolUseFailure"}:
        folders = authorized(call)
        return {"systemMessage": f"Não pergunto mais por: {', '.join(folders)}. A lista está em {LIST}."} if folders else None
    if ask := reason_to_ask(call):
        return {"hookSpecificOutput": {
            "hookEventName": "PreToolUse", "permissionDecision": "ask", "permissionDecisionReason": question(call, ask)}}
    return None


LIST = os.path.join(project_folder(), ".claude", "pastas-seguras.txt")
SAFE = read_list()

if __name__ == "__main__":
    if result := answer(json.load(sys.stdin.buffer)):
        print(json.dumps(result))
