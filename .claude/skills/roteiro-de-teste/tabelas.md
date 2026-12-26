# Onde está cada coisa

Para o que `golpe` e `inimigo` não respondem. Tudo daqui se consulta com `linhas <Tabela> <texto…> --so <colunas>` e `texto <chave>`.

## Do comando ao efeito

```text
SkillCommandTable      Command, PressCheckCommand, InputType, HoldDuration, NextComboCommandArray
  → SkillTable         SkillAlias → FirstSkillActiveAlias; TargetDeadType; AcquisitionSkillAlias
  → SkillActiveStepTable   NextStepAlias…; SkillAttackDamageRate; SkillResultAlias
      ou ProjectileTable   SkillResultAliasWhenProjectileHit; TargetDeadType
  → SkillResultTable   os efeitos do golpe, em listas
  → EffectTable        o que cada efeito faz
```

Uma skill pode citar um passo que não existe com aquele nome, como `P_Eve_Sword_Normal_LightAttack1_1_Cast1`. O jogo completa o nome com um sufixo (`_Lfront`, `_Rfront`, `_1`, `_2`), escolhido pelo pé, pelo golpe anterior ou pela contagem de usos: são as colunas `Branch…` da `SkillTable`. O `golpe` segue todas as variantes.

`InputType`, conferido com as descrições das habilidades:

| Tipo             | O que o jogador faz                          |
| ---------------- | -------------------------------------------- |
| `Press`          | toque                                        |
| `HoldAndRelease` | toque: vale se soltar antes do tempo         |
| `Hold`           | segurar por esse tempo; com 0,03 s ou menos, um toque |
| `HoldKeep`       | manter apertado                              |
| `Release`        | soltar                                       |

A `AcquisitionSkillTable` liga a skill à árvore de habilidades: `AcqSkill_<nó>_Name`, `_Desc` e `_Command_PC` são os textos, e `TrainingRoom` é o treinamento. Os nomes das ações estão em `UI_KeyBind_*`.

## Mortes

O golpe que mata escolhe o tipo de morte, e a linha do inimigo na `CharacterDeadTable` diz que show toca para esse tipo (`Step1DeadShow`, `Custom6DeadShow`…).

- O tipo vem de `TargetDeadType`, na `SkillTable`, na `ProjectileTable` ou na `EffectTable`. Para quem explode ao morrer, vem de `CharacterStanceTable.DeadSkillSelfDeadType`.
- A linha vem de `CharacterTable.DeadAlias`, e não do nome do inimigo: a variante D do Rastejador usa a do Rastejador Mutante.

## Inimigos e lugares

- **Nome no Códex:** `AlbumTable` (`Name`, `AchievementUnlocked`) ← `AchievementTable`, na linha `Kill_Character_<alias>`. Nem toda variante tem uma.
- **Onde aparece:** `EventSpawnTable` (`CharacterAlias`, `Zone`), e `EventNewGamePlusSpawnTable` para o que só existe no Novo Jogo+. Um inimigo de evento ou missão está na tabela, mas só surge naquele momento.
- **Nome do lugar:** `ZoneEnvSpawnTable` (`ZoneList`, `TargetCamp`) → `ZoneCampTable` (`CampName`, `RegionName`). A `Description` da `ZoneEnvSpawnTable` está em coreano. Os nomes das áreas do mapa são `AreaName_*_Desc`.
- **Prefixos:** `WLA` = Terras Áridas, `WLB` = Grande Deserto, `DED` = Eidos 7, `DEDA` e `Zone_DED40` = Eidos 9, `ME` e `UME` = Matriz 11, `SE` = Pináculo 4, `ATL` = Altess Levoire, `AYL` = Abismo Levoire.

## O que o usuário fez no jogo

Para saber a que zonas o save chega, ou conferir um resultado estranho. Só leia: copie para o scratchpad antes de abrir e apague as cópias no fim.

- **Mapas visitados:** `SB/Binaries/Win64/CPS/CPS.log`, na pasta do jogo (a última sessão), e `CPS.log.old` (a anterior), nas linhas `Player pawn`, em UTC. `F02` = Eidos 7, `B07` = Pináculo 4, `E03` = Terras Áridas, `E04` = Xion, `E05` = Grande Deserto, `G03` = Descida Estelar, a praia do começo.
- **Inimigos já mortos:** o save, em `AppData/Local/SB/Saved/SaveGames/<id>/`, tem uma marca `Kill_Character_<alias>` por tipo, gravada na primeira morte. O UE4SS copia o save a cada abertura para `ue4ss/SaveBackup`. O usuário às vezes volta a um save antigo, então a falta de uma marca não prova nada.
- **Aberturas e travamentos:** `AppData/Local/SB/Saved/Logs/NGX` ganha uma pasta por abertura, e `Saved/Crashes`, uma por travamento.
- **Instalações:** os registros ficam em `~/.config/SbModKit/instalacoes` (feitas no WSL) e `%APPDATA%\SbModKit\instalacoes` (feitas na janela).
