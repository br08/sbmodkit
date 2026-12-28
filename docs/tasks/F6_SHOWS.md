# F6: shows de skill e outros arquivos que não são tabelas

Um show de skill (`SBShowData`) é a linha do tempo de um golpe: animação, sons, efeitos, tremor de câmera, câmera lenta. Cada momento é um objeto dentro do arquivo, como `SBShowTimeScaleKey_0`. É neles que os mods "No Slow Motion" mexem.

`diff`, `edit`, `merge` e `conflicts` passam a tratar esses arquivos por dentro, propriedade a propriedade, com os mesmos comandos das tabelas:

```text
sbmod diff PerfectDodge
sbmod edit PerfectDodge --off "câmera nos golpes"
sbmod edit PerfectParry --set "FX_Parry_Just/SBShowTimeScaleKey_0/TimeScale=0,5"
sbmod merge BetaBurst PerfectDodge PerfectParry DeadEnemy --out 00_SemCameraLenta_P
```

Exemplo:

```text
1 Câmera lenta dos golpes  SlowMo
  2 valores mudados em 2 objetos
    ligada: (padrão da classe) → False
    No arquivo P_Eve_Sword_Normal_JustEvade1
```

"(padrão da classe)" quer dizer que o arquivo do jogo não grava aquele valor, e vale o que está no código do jogo. Nessas chaves, o padrão é ligada.

## O que é comparado por dentro

Só as classes de dados criadas para este jogo, cujo nome começa com `SB`. Malhas, texturas, materiais, sons e Blueprints continuam contando como arquivo inteiro: se dois mods trocam o mesmo, é preciso escolher um. Se os dois trazem exatamente o mesmo conteúdo, não há conflito.

Mesmo um show conta como arquivo inteiro quando refazê-lo não seria seguro. O diff diz por quê:

| Aviso | O que houve |
|---|---|
| "o mod acrescenta…" ou "tira…" | o mod põe ou tira momentos da linha do tempo, e não só muda valores |
| "o mod passa a usar…" | um valor aponta para um arquivo que o show original não usa |
| "tem dados que não sei comparar por dentro" | há bytes fora das propriedades, e eles diferem |
| "o UAssetAPI não entendeu…" | um objeto do mod está malformado |

Nos 60 shows dos mods testados, só um caiu nisso: `P_Eve_Sword_Beta_ChainStabCombo1_Ex`, do BetaBurst. Uma das chaves dele tem um byte a mais. O programa copia o arquivo como está.

## Ligações entre arquivos do jogo

Dos 3 069 shows do jogo, 180 são usados por outros arquivos, às vezes por objetos internos. Ao empacotar, o retoc só registra os objetos públicos, e essas ligações se perderiam. Por isso, nos arquivos que alguém usa, o programa marca todos os objetos como públicos. O conteúdo não muda. Nenhum dos shows em que os mods testados mexem está nesse caso.

## Citações de shows que não existem

Muitas tabelas citam shows e outros assets pelo caminho: a `CharacterDeadTable` diz que show toca em cada tipo de morte, a `SkillResultTable` diz que show toca em quem leva o golpe. Um mod pode apontar uma dessas células para algo que não existe. O programa confere cada citação que um mod põe numa tabela:

- [`knowledge/assets.yaml`](../../knowledge/assets.yaml) diz que colunas citam assets e a partir de que pasta. São 185 colunas de 47 tabelas (88 de shows, 97 de outros assets), levantadas dos dados do jogo: em cada uma, quase todos os valores são pacotes que existem. Um teste confere que as colunas existem nas tabelas do jogo.
- A citação vale se o pacote existe no jogo ou no próprio mod. Se ele só existe em outro mod instalado, é dependência: o diff ganha um aviso dizendo de que mod, e a mudança não fica suspeita.
- Se não existe em lugar nenhum, a mudança fica suspeita (`MissingAsset`) e vai para um grupo próprio, como "CharacterDeadTable: shows que não existem". Quando o jogo também cita algo que não existe no mesmo lugar, o detalhe diz isso.

Nos 123 mods ligados desta instalação, só o DeadEnemy cita shows que não existem, e são 291 mudanças. Para tirar a câmera lenta, ele acrescenta `NoTimeScale` ao show de morte de cada inimigo, mas o jogo só tem a versão `NoTimeScale` de 10 dos 38 shows de morte:

| Show citado | Mudanças | Por quê |
|---|---|---|
| `Dead_Monster_EffectType_ZoneEffectNoTimeScale` | 89 | o jogo não tem versão `NoTimeScale` deste show |
| `Dead_Monster_SkillType_Range1_NikkeNoTimeScale` | 80 | idem |
| `Dead_Monster_SkillType_Laser1NoTimeScale` | 69 | idem |
| `Dead_Monster_SkillType_DeathKeepNoTimeScale` | 13 | idem |
| `Dead_Monster_StandCommonNoRagdollNoTimeScale` | 1 | idem |
| nomes com `NoTimeScaleNoTimeScale` | 39 | o jogo já usa a versão `NoTimeScale`, e o mod repete o sufixo |

As outras 865 mudanças do DeadEnemy apontam para shows que existem. No merge, ignorar as suspeitas do DeadEnemy tira as 291 e mantém as 865.

O jogo aceita a falta de um show de morte: no teste 7 do [roteiro](../TESTES_NO_JOGO.md), os inimigos morreram normalmente, sem travar o jogo. Ele deve usar o show padrão do inimigo, da coluna `DefaultDeadShowArray`. Mesmo assim, é melhor ignorar as 291: com elas o jogo não toca o show certo, e em 132 ele nem tinha câmera lenta para tirar. Das outras 159, 158 são mortes por fogo ou laser do cenário, com uma câmera lenta de até 0,3 s.

## Estado

O plano marca esta fase como experimental. O que foi verificado sem o jogo:

- Refazer o show de um mod real a partir do original dá o mesmo arquivo, byte a byte.
- Um pacote com 60 shows e uma tabela, vindos de 8 mods, passa na conferência final. Dos 60 shows, 57 saem idênticos byte a byte aos dos mods. Nos outros 3, do Retributions, o mod grava por extenso o `False` de uma chave que o jogo já deixa desligada, e o jogo só o marca como zero; o pacote segue o jogo, e o valor é o mesmo.

No jogo, o teste 4 do [roteiro](../TESTES_NO_JOGO.md) conferiu esse pacote golpe a golpe: nenhum golpe teve câmera lenta, e nenhum perdeu animação, som ou efeito.
