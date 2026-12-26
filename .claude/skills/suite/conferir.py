"""Confere o resultado da suíte e se os mods voltaram ao que eram.

    conferir.py testes suite.trx             totais, falhas e o motivo de cada teste pulado
    conferir.py mods antes.json depois.json  o que mudou entre dois `sbmod scan --json`

Sai com 0 só se todos os testes passaram, sem nenhum pulado, ou se nada mudou.
"""
import collections
import json
import sys
import xml.etree.ElementTree as ET

NS = {"t": "http://microsoft.com/schemas/VisualStudio/TeamTest/2010"}


def tests(path):
    results = list(ET.parse(path).getroot().iterfind(".//t:UnitTestResult", NS))
    count = collections.Counter(r.get("outcome") for r in results)
    failed = [r for r in results if r.get("outcome") not in {"Passed", "NotExecuted"}]
    print(f"Passaram {count['Passed']} de {len(results)}. Falhas: {len(failed)}. Pulados: {count['NotExecuted']}.")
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
    return bool(results) and count["Passed"] == len(results)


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
