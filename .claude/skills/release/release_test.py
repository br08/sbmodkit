"""python3 .claude/skills/release/release_test.py"""
import contextlib
import io
import json
import sys
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest import mock

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).parent))
import zipar  # noqa: E402

COMMIT = "a1" * 20
# Números que nunca serão os de um release: a skill procura no repositório onde o da versão anterior aparece
OLD, NEW = "SBModKit-99.0.1-win-x64", "SBModKit-99.0.2-win-x64"
TOOLS = ["retoc.exe", "repak.exe", "oo2core_9_win64.dll", "StellarBlade.usmap"]
SYMBOLS = ["libSkiaSharp.pdb", "libHarfBuzzSharp.pdb"]
KEPT = ["SbModKit.Core.pdb", "SbModKit.dll", "SbModKit.exe", "knowledge/tables.yaml", "tools/versions.json"]


class Zipar(unittest.TestCase):
    def setUp(self):
        """Uma pasta como a que o publicar.py gera, e o zip da versão anterior."""
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.folder = Path(temp.name, NEW)
        self.zip = Path(temp.name, f"{NEW}.zip")
        for name in ["SbModKit.Core.pdb", "SbModKit.exe", "knowledge/tables.yaml", *SYMBOLS, *(f"tools/{t}" for t in TOOLS)]:
            self.put(name, f"conteúdo de {name}")
        self.put("SbModKit.dll", f"\0\1antes\0 99.0.2+{COMMIT}\0depois")
        self.put("tools/versions.json", json.dumps({"tools": {t: {"file": t} for t in TOOLS}}))
        self.previous = Path(temp.name, f"{OLD}.zip")
        with zipfile.ZipFile(self.previous, "w") as z:
            for name in KEPT:
                z.writestr(f"{OLD}/{name}", "de antes")

    def put(self, name, text):
        file = self.folder / name
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(text, encoding="utf-8")

    def build(self, commit=COMMIT):
        with contextlib.redirect_stdout(io.StringIO()) as out:
            return zipar.build(self.folder, commit, self.previous), out.getvalue()

    def refused(self, reason, **args):
        """Recusado, o zip não pode ficar para trás, nem pela metade: alguém o publicaria."""
        ok, text = self.build(**args)
        self.assertFalse(ok, text)
        self.assertIn(reason, text)
        self.assertEqual(sorted(p.name for p in self.folder.parent.iterdir()), [f"{OLD}.zip", NEW])

    def test_leva_tudo_menos_as_ferramentas_e_os_simbolos_do_skia(self):
        ok, text = self.build()
        self.assertTrue(ok, text)
        with zipfile.ZipFile(self.zip) as z:
            self.assertEqual(sorted(z.namelist()), [f"{NEW}/{name}" for name in KEPT])
            for name in KEPT:
                self.assertEqual(z.read(f"{NEW}/{name}"), (self.folder / name).read_bytes())
        self.assertEqual(text.count(": nada"), 2, text)

    def test_mostra_o_que_mudou_na_lista_desde_a_versao_anterior(self):
        self.put("Nova.dll", "")
        (self.folder / "SbModKit.Core.pdb").unlink()
        ok, text = self.build()
        self.assertTrue(ok, text)
        self.assertIn("A mais que na versão anterior: Nova.dll\n", text)
        self.assertIn("A menos que na versão anterior: SbModKit.Core.pdb\n", text)

    def test_recusa_o_que_e_de_terceiros_ou_do_jogo_em_qualquer_pasta(self):
        for name in ("Retoc.exe", "outra/repak.pdb", "oo2core_8_win64.dll", "tools/Outro.usmap", "knowledge/Tabela.uasset", "Mod_P.PAK"):
            with self.subTest(name):
                self.put(name, "")
                self.refused(name)
                (self.folder / name).unlink()

    def test_recusa_se_o_que_devia_ficar_de_fora_mudou_de_nome(self):
        """Senão, os símbolos do Skia entrariam com o nome novo, e o zip dobraria de tamanho."""
        for name in ("libSkiaSharp.pdb", "tools/retoc.exe"):
            with self.subTest(name):
                (self.folder / name).unlink()
                self.refused(name)
                self.put(name, "")

    def test_recusa_um_programa_de_outro_commit_ou_de_outra_versao(self):
        self.refused(f"99.0.2+{COMMIT}", commit="b2" * 20)
        self.put("SbModKit.dll", f"99.0.1+{COMMIT}")
        self.refused(f"99.0.1+{COMMIT}")
        self.put("SbModKit.dll", "sem versão")
        self.refused(f"99.0.2+{COMMIT}")

    def test_rele_o_zip_e_recusa_um_arquivo_diferente_ou_que_falta(self):
        write = zipfile.ZipFile.write

        def changed(z, file, name):
            z.writestr(name, "outro") if name.endswith("Core.pdb") else write(z, file, name)

        def missing(z, file, name):
            None if name.endswith("Core.pdb") else write(z, file, name)

        for broken in (changed, missing):
            with self.subTest(broken.__name__), mock.patch.object(zipfile.ZipFile, "write", broken):
                self.refused("SbModKit.Core.pdb")

    def test_recusa_uma_pasta_sem_o_nome_do_release(self):
        """O nome dela é o do zip e o da pasta que quem baixa extrai."""
        self.folder = self.folder.rename(self.folder.with_name("SBModKit-win-x64"))
        ok, text = self.build()
        self.assertFalse(ok)
        self.assertIn("SBModKit-X.Y.Z-win-x64", text)
        self.assertFalse(self.folder.with_name("SBModKit-win-x64.zip").exists())

    def test_nao_troca_um_zip_que_ja_existe(self):
        """Em out/, ele pode ser o que foi publicado."""
        self.zip.write_text("publicado", encoding="utf-8")
        ok, text = self.build()
        self.assertFalse(ok)
        self.assertIn("já existe", text)
        self.assertEqual(self.zip.read_text(encoding="utf-8"), "publicado")


if __name__ == "__main__":
    unittest.main()
