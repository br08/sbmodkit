"""Confere o resultado da suíte e se os mods voltaram ao que eram.

    conferir.py testes a.trx b.trx [filtros]  a soma das partes: totais, falhas, o motivo de cada teste pulado e os métodos que não rodaram
    conferir.py mods antes.json depois.json   o que mudou entre dois `sbmod scan --json`

Os filtros são os do executor dos testes, para comparar só com uma parte dos métodos. Sai com 0 só se todos os testes
rodaram e passaram, sem nenhum pulado, ou se nada mudou.
"""
import collections
import json
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}
TESTS = Path(__file__).resolve().parents[3] / "tests/SbModKit.Tests/bin/Debug/net10.0/SbModKit.Tests.dll"


def tests(*args):
    files = [a for a in args if a.endswith(".trx")]
    # Da execução mais antiga para a mais nova: do método que rodou de novo, vale a última.
    latest = {}
    for run in sorted((ET.parse(f).getroot() for f in files), key=lambda r: r.find("t:Times", NS).get("start")):
        methods = {t.get("id"): t.find("t:TestMethod", NS) for t in run.iterfind(".//t:UnitTest", NS)}
        found = collections.defaultdict(list)
        for r in run.iterfind(".//t:UnitTestResult", NS):
            method = methods[r.get("testId")]
            found[f"{method.get('className')}.{method.get('name')}"].append(r)
        latest.update(found)
    results = [r for same in latest.values() for r in same]
    missing = listed(*(a for a in args if a not in files)) - latest.keys()

    count = collections.Counter(r.get("outcome") for r in results)
    failed = [r for r in results if r.get("outcome") not in {"Passed", "NotExecuted"}]
    print(f"Passaram {count['Passed']} de {len(results)}. Falhas: {len(failed)}. Pulados: {count['NotExecuted']}. Métodos que não rodaram: {len(missing)}.")
    for r in failed:
        print(f"\nFALHOU {r.get('testName')}\n  {text(r)[:600]}")
    reasons = collections.defaultdict(list)
    for r in results:
        if r.get("outcome") == "NotExecuted":
            reasons[text(r)].append(r.get("testName"))
    for reason, skipped in reasons.items():
        print(f"\nPULADOS ({len(skipped)}): {reason}")
        for name in skipped:
            print(f"  {name}")
    if missing:
        print("\nNÃO RODARAM, por classe:")
        for name, methods in sorted(collections.Counter(m.rpartition(".")[0] for m in missing).items()):
            print(f"  {name}: {methods}")
    return bool(results) and not missing and count["Passed"] == len(results)


def listed(*filters):
    """Os métodos de teste que o executor acha."""
    # Sem o -noColor, um código de cor vem depois do JSON.
    command = ["dotnet", str(TESTS), "-list", "methods/json", "-noColor", *filters]
    return set(json.loads(subprocess.run(command, stdin=subprocess.DEVNULL, capture_output=True, check=True).stdout))


def text(result):
    return (result.findtext(".//t:ErrorInfo/t:Message", None, NS) or result.findtext(".//t:StdOut", None, NS) or "sem motivo informado").strip()


def mods(before, after):
    old, new = (json.load(open(p, encoding="utf-8")) for p in (before, after))
    if old == new:
        print("Nada mudou: os mods estão como antes.")
        return True
    was, now = ({m["id"]: m for m in d["mods"]} for d in (old, new))
    for id in sorted(was.keys() | now.keys()):
        if id not in now or id not in was:
            print(f"{'sumiu' if id not in now else 'apareceu'}: {id}")
        elif changed := [k for k in was[id] if was[id][k] != now[id].get(k)]:
            print(f"mudou: {id} ({', '.join(changed)})")
    if others := [k for k in old if k != "mods" and old[k] != new.get(k)]:
        print(f"também mudou: {', '.join(others)}")
    return False


if __name__ == "__main__":
    check = {"testes": tests, "mods": mods}[sys.argv[1]]
    sys.exit(0 if check(*sys.argv[2:]) else 1)
