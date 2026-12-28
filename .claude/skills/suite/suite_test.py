"""python3 .claude/skills/suite/suite_test.py, com os testes do projeto já compilados"""
import contextlib
import io
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).parent))
import conferir  # noqa: E402
import rodar  # noqa: E402

LISTED = {"T.A.um", "T.A.dois", "T.B.tres"}


class Conferir(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.folder = Path(folder.name)

    def part(self, name, minute, *results):
        """Um .trx como o do executor. De cada teste, o método, o nome com os argumentos e o resultado."""
        tests, outcomes = "", ""
        for i, (method, shown, outcome) in enumerate(results):
            owner, _, short = method.rpartition(".")
            tests += f'<UnitTest id="{i}"><TestMethod className="{owner}" name="{short}" /></UnitTest>'
            outcomes += f'<UnitTestResult testId="{i}" testName="{shown}" outcome="{outcome}"><Output><StdOut>motivo de {shown}</StdOut></Output></UnitTestResult>'
        file = self.folder / f"{name}.trx"
        file.write_text(f'<TestRun xmlns="{conferir.NS["t"]}"><Times start="2026-12-28T14:{minute:02}:00.0000000-03:00" />'
                        f"<Results>{outcomes}</Results><TestDefinitions>{tests}</TestDefinitions></TestRun>", encoding="utf-8")
        return str(file)

    def check(self, *args):
        with mock.patch.object(conferir, "listed", lambda *filters: LISTED - set(filters)), contextlib.redirect_stdout(io.StringIO()) as out:
            return conferir.tests(*args), out.getvalue()

    def test_soma_as_partes(self):
        a = self.part("a", 0, ("T.A.um", "T.A.um", "Passed"), ("T.A.dois", "T.A.dois(x: 1)", "Passed"), ("T.A.dois", "T.A.dois(x: 2)", "Passed"))
        b = self.part("b", 0, ("T.B.tres", "T.B.tres", "Passed"))
        ok, text = self.check(a, b)
        self.assertTrue(ok, text)
        self.assertIn("Passaram 4 de 4.", text)

    def test_aponta_o_metodo_que_ficou_de_fora(self):
        a = self.part("a", 0, ("T.A.um", "T.A.um", "Passed"), ("T.A.dois", "T.A.dois", "Passed"))
        ok, text = self.check(a)
        self.assertFalse(ok)
        self.assertIn("T.B: 1", text)
        # Só com a parte sem o jogo, os outros são tirados da lista pelo filtro do executor.
        self.assertTrue(self.check(a, "T.B.tres")[0])

    def test_um_pulado_ou_uma_falha_reprova_com_o_motivo(self):
        for outcome in ("NotExecuted", "Failed"):
            a = self.part("a", 0, ("T.A.um", "T.A.um", "Passed"), ("T.A.dois", "T.A.dois", outcome), ("T.B.tres", "T.B.tres", "Passed"))
            ok, text = self.check(a)
            self.assertFalse(ok)
            self.assertIn("motivo de T.A.dois", text)

    def test_do_metodo_que_rodou_de_novo_vale_a_ultima_execucao(self):
        """Mesmo que os argumentos tenham mudado, como numa lista de mods."""
        a = self.part("z", 0, ("T.A.um", "T.A.um", "Passed"), ("T.A.dois", "T.A.dois", "NotExecuted"), ("T.B.tres", "T.B.tres", "Passed"))
        again = self.part("a", 9, ("T.A.dois", "T.A.dois(mod: 1)", "Passed"), ("T.A.dois", "T.A.dois(mod: 2)", "Passed"))
        for order in ((a, again), (again, a)):
            ok, text = self.check(*order)
            self.assertTrue(ok, text)
            self.assertIn("Passaram 4 de 4.", text)


class Rodar(unittest.TestCase):
    def test_as_partes_juntas_sao_todos_os_metodos_uma_vez_cada(self):
        parts = [conferir.listed(*filters) for group in rodar.PARTS.values() for filters in group.values()]
        self.assertTrue(all(parts))
        self.assertEqual(sorted(method for part in parts for method in part), sorted(conferir.listed()))

    def test_uma_parte_morta_reprova_o_grupo_e_nao_deixa_o_resultado_de_antes(self):
        """Sem memória, o Linux mata o processo, e a saída é -9."""
        with tempfile.TemporaryDirectory() as folder:
            before = Path(folder, "com-jogo-1.trx")
            before.touch()
            self.assertEqual(self.run_without_processes("com-jogo", folder, -9, 0)[0], 1)
            self.assertFalse(before.exists())

    def test_as_partes_comecam_a_3_segundos_uma_da_outra(self):
        with tempfile.TemporaryDirectory() as folder:
            self.assertEqual(self.run_without_processes("sem-jogo", folder, 0, 0, 0), (0, [0, 3, 6]))

    def run_without_processes(self, group, folder, *codes):
        """A saída do grupo, se as partes saíssem com estes códigos, e quanto cada uma esperou para começar."""
        codes = iter(codes)
        with (mock.patch.object(rodar.time, "sleep") as sleep, contextlib.redirect_stdout(io.StringIO()),
              mock.patch.object(rodar.subprocess, "run", lambda *_, **__: mock.Mock(returncode=next(codes)))):
            code = rodar.run(group, Path(folder))
        return code, sorted(call.args[0] for call in sleep.call_args_list)


if __name__ == "__main__":
    unittest.main()
