"""python3 scripts/publicar_test.py

Compila o programa de verdade, e por isso leva uns 20 segundos. Não precisa de tools/ nem do jogo.
"""
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path
from unittest import mock

sys.dont_write_bytecode = True
sys.path.insert(0, str(Path(__file__).parent))
import publicar  # noqa: E402

# Entra no dotnet publish pela variável CustomAfterMicrosoftCommonTargets e roda entre o restore dele e a compilação.
# O restore de dentro não pode herdar a variável, ou chamaria a si mesmo sem fim.
RESTORE_IN_THE_MIDDLE = """<Project>
  <Target Name="RestoreDeOutroPrograma" AfterTargets="Restore">
    <Exec Command="dotnet restore &quot;{app}&quot;" EnvironmentVariables="CustomAfterMicrosoftCommonTargets=" StandardOutputImportance="low" />
    <Touch Files="{ran}" AlwaysCreate="true" />
  </Target>
</Project>
"""


class Publicar(unittest.TestCase):
    def test_um_restore_sem_o_win_x64_no_meio_nao_atrapalha(self):
        """É o que a extensão de C# do VS Code faz quando o Directory.Build.props muda, como numa troca de branch."""
        with tempfile.TemporaryDirectory() as temp:
            targets, ran, new = (Path(temp, name) for name in ("meio.targets", "rodou", "novo"))
            targets.write_text(RESTORE_IN_THE_MIDDLE.format(app=publicar.APP, ran=ran), encoding="utf-8")
            with mock.patch.dict(os.environ, CustomAfterMicrosoftCommonTargets=str(targets)):
                publicar.build(new)
            self.assertTrue((new / publicar.EXE).is_file())
            # Sem isto, o teste passaria também se o restore do meio não tivesse rodado, ou se tivesse o win-x64
            self.assertTrue(ran.is_file())
            assets = json.loads((publicar.APP / "obj" / "project.assets.json").read_text(encoding="utf-8"))
            self.assertEqual(["net10.0"], list(assets["targets"]))


if __name__ == "__main__":
    unittest.main()
