"""Roda a suíte em partes simultâneas. Juntas, são todos os testes.

    rodar.py sem-jogo <pasta>  os que não usam o jogo, em 3 processos; não dependem dos mods ligados
    rodar.py com-jogo <pasta>  os que usam, em 2 processos: mais que isso não cabe na memória do WSL

Cada parte deixa na pasta um .trx, para o conferir.py, e um .log. Sai com 0 só se todas saíram com 0.
"""
import subprocess
import sys
import time
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

TESTS = Path(__file__).resolve().parents[3] / "tests/SbModKit.Tests/bin/Debug/net10.0/SbModKit.Tests.dll"
GAME = "Categoria=Integração"
INTERFACE = "SbModKit.Tests.Interface"

# As duas listas só servem para as partes levarem o mesmo tempo. A outra parte é o filtro contrário, e uma classe nova cai nela.
INTERFACE_HALF = ["Interface.LooseModScreenTests", "Interface.ProfilesScreenTests", "Interface.ReinstallScreenTests", "Interface.ThemeTests", "Interface.ToggleScreenTests"]
# Fora a GroupingTests, são as que usam cache/testes/saida: num processo só, uma não lê o que a outra está gravando.
GAME_HALF = [
    "Interface.RealScreenTests", "Workspace.EditTests", "Workspace.FixedCellModTests", "Workspace.GroupingTests",
    "Workspace.MergeTests", "Workspace.MissingShowTests", "Workspace.RealDeleteTests", "Workspace.ShowModTests",
]


def classes(option, names):
    return [arg for name in names for arg in (option, f"SbModKit.Tests.{name}")]


PARTS = {
    "sem-jogo": {
        "interface-1": ["-trait-", GAME, *classes("-class", INTERFACE_HALF)],
        "interface-2": ["-trait-", GAME, "-namespace", INTERFACE, *classes("-class-", INTERFACE_HALF)],
        "resto": ["-trait-", GAME, "-namespace-", INTERFACE],
    },
    "com-jogo": {
        "1": ["-trait", GAME, *classes("-class", GAME_HALF)],
        "2": ["-trait", GAME, *classes("-class-", GAME_HALF)],
    },
}


def run(group, folder):
    folder.mkdir(parents=True, exist_ok=True)

    def part(position, name):
        file = folder / f"{group}-{name}.trx"
        # Se esta parte cair no meio, o resultado de uma rodada anterior não pode passar pelo dela.
        file.unlink(missing_ok=True)
        command = ["dotnet", str(TESTS), "-noColor", *PARTS[group][name], "-trx", str(file)]
        # Cada processo abre o StellarBlade.usmap só para si: no mesmo instante, um deles falha.
        time.sleep(3 * position)
        start = time.monotonic()
        with open(file.with_suffix(".log"), "wb") as log:
            code = subprocess.run(command, stdin=subprocess.DEVNULL, stdout=log, stderr=log).returncode
        print(f"{file.stem}: saída {code}, {time.monotonic() - start:.0f} s", flush=True)
        return code

    with ThreadPoolExecutor() as pool:
        codes = list(pool.map(part, range(len(PARTS[group])), PARTS[group]))
    # Uma parte morta por falta de memória sai com um número negativo.
    return 1 if any(codes) else 0


if __name__ == "__main__":
    sys.exit(run(sys.argv[1], Path(sys.argv[2])))
