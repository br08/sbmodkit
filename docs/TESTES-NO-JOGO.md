# Roteiro de testes no jogo

Só o jogo aberto responde a estas perguntas. Cada teste diz o que instalar, o que olhar e como anotar.

**Antes de começar:** faça uma cópia do seu save. Nada aqui altera saves de propósito, mas vale a precaução.

**Para desfazer:** os testes 2 a 4 usam `sbmod install`; desfaça cada um com o `sbmod rollback` que ele mostra no fim. O teste 5 desfaz pela própria interface. Nos testes 1 e 8, feche o jogo e apague de `~mods` só as pastas que eles mandaram copiar; todas começam com `SBModKit`.

## 1. Qual mod vence quando dois trazem o mesmo arquivo (F0)

Este teste também confirma que o jogo carrega os paks gerados pelo SBModKit.

1. Gere os paks: `sbmod lab prioridade`. Eles saem em `out/testes-no-jogo/prioridade/`.
2. Copie as quatro pastas (`SBModKit_A`, `SBModKit_K1`, `SBModKit_K2`, `SBModKit_Z`) para `D:\Games\Stellar Blade\SB\Content\Paks\~mods\`.
3. Abra o jogo, carregue um save e leia a dica na tela de carregamento. Use uma viagem rápida para ver a tela de novo.

Todas as dicas do jogo viram uma só. A que aparecer diz qual regra vale:

| A dica fala de… | Texto | Regra |
|---|---|---|
| **Peixe** | Cada peixe tem um local e uma isca preferidos. | vence a primeira pasta em ordem alfabética |
| **Telefone** | Use o Telefone para viajar rapidamente para outros locais. | vence a última pasta |
| **Rabo de cavalo** | Você pode ajustar o comprimento do rabo de cavalo da EVE… | vence o primeiro nome de arquivo |
| **Mapa** | Abra o Mapa para ver os pedidos disponíveis nas proximidades. | vence o último nome de arquivo |
| Dicas variadas | as de sempre | o jogo não carregou os paks |

Resultado: `____________________`

### Confirmação com os seus mods, sem instalar nada

Vale enquanto `Eve-All-in-One-Mod_P`, `ESE-Shield_P` e `Modified Execution Damage_P` estiverem os três em `~mods`, como estão hoje. Eles disputam duas tabelas, e em cada uma só um deles tem efeito:

- **EffectTable**, entre o ESE-Shield e o All-in-One. O All-in-One muda a varredura do drone de 3,5 s para 30 s; o ESE-Shield mantém os 3,5 s.
- **SkillResultTable**, entre o All-in-One e o Modified Execution Damage, que estão na mesma pasta. O Bloqueio Perfeito com a espada, fora do Modo Tachy, tira do inimigo 1 ponto de Equilíbrio no jogo original, 2 com o All-in-One e 6 com o Modified Execution Damage.

1. Use a varredura do drone e conte o tempo.
2. Faça bloqueios perfeitos com a espada num inimigo comum e veja quanto o Equilíbrio dele cai em cada um. Se for difícil contar os pontos, conte quantos bloqueios são precisos para quebrá-lo: com 6 por bloqueio, bem menos que com 2.

| Varredura | Equilíbrio por bloqueio | Quer dizer |
|---|---|---|
| 3,5 s | 2 | vence o primeiro em ordem alfabética: o ESE-Shield na EffectTable e o All-in-One na SkillResultTable |
| 30 s | 6 | vence o último: o All-in-One na EffectTable e o Modified Execution Damage na SkillResultTable |
| outra combinação | | a ordem não é a alfabética; anote o que viu |

O resultado deve concordar com o da dica da tela de carregamento. Ele também mostra o que está valendo hoje: em cada tabela, o que o mod perdedor muda não tem efeito, inclusive a troca de traje do mod que perde a EffectTable. Para ter os três, junte-os na tela **Juntar mods** da interface ou com `sbmod merge`.

Varredura: `________`  Equilíbrio por bloqueio: `________`

## 2. All-in-One sem a troca de traje e com o dano de execução (F4)

1. Gere o pacote, se ele ainda não estiver em `out/Eve-All-in-One-Mod_edited_P/`:
   `sbmod edit all-in-one --off "troca de traje" --off "tabela velha"`
2. Instale, tirando também os outros mods que trazem as mesmas tabelas:
   `sbmod install Eve-All-in-One-Mod_edited_P --disable "Modified Execution Damage_P" ESE-Shield_P`
   Se algum deles não estiver instalado, tire-o do comando. O próprio programa avisa se sobrar um mod que atrapalhe o teste.
3. No jogo, confira:

| O que fazer | O que deve acontecer | Resultado |
|---|---|---|
| Deixar o escudo da EVE chegar a zero | A roupa não muda | `________` |
| Executar um inimigo comum atordoado | Tira bem mais vida que sem o mod | `________` |
| Executar um chefe atordoado | Tira bem mais vida que sem o mod | `________` |
| Usar a varredura do drone | Dura cerca de 30 s (no jogo original, 3,5 s) | `________` |

A varredura do drone serve para saber se o pacote foi carregado: se ela durar 3,5 s, o problema é de instalação, e não da edição.

## 3. Dois mods da mesma tabela funcionando juntos (F5)

1. Gere o pacote, se ele ainda não estiver em `out/ZZ_Merged_P/`:
   `sbmod merge RemoveSlowMotion DeadEnemy --out ZZ_Merged_P`
2. Instale: `sbmod install ZZ_Merged_P`
3. No jogo, confira:

| O que fazer | O que deve acontecer | Resultado |
|---|---|---|
| Matar inimigos com a arma de fogo | Nenhuma câmera lenta na morte (os dois mods fazem isto) | `________` |
| Matar inimigos com a espada, em pé, caídos e no ar | Nenhuma câmera lenta na morte (só o Smooth Combat faz isto) | `________` |
| Jogar alguns minutos, com viagem rápida e troca de área | Nenhum travamento | `________` |

Os inimigos do teste 7 podem morrer de um jeito estranho com este pacote. Se acontecer, a causa é o DeadEnemy, e não o merge.

O único efeito que só o RemoveSlowMotion traz é difícil de achar: o inimigo que o jogo chama de `M_VipGuard`, morto com a arma de fogo, passa a soltar a recompensa 5 s depois. Se você o encontrar, anote: `________`

4. Desfaça com o `sbmod rollback` que a instalação mostrou e confira que os dois mods voltaram a aparecer em `sbmod scan --all`.

Resultado do `rollback`: `____________________`

## 4. Golpes sem câmera lenta, refeitos a partir do jogo (F6)

Junta os sete mods do Smooth Combat e o RemoveSlowMotion num pacote só: 60 shows de skill e uma tabela.

1. Gere o pacote, se ele ainda não estiver em `out/ZZ_SemCameraLenta_P/`:
   `sbmod merge BetaBurst BlinkRepulse CounterAttacks PerfectDodge PerfectParry Retributions DeadEnemy RemoveSlowMotion --out ZZ_SemCameraLenta`
2. Se o pacote do teste 3 estiver instalado, desfaça-o antes. Instale: `sbmod install ZZ_SemCameraLenta_P`
3. No jogo, confira cada golpe. O que pode dar errado aqui é a linha do tempo quebrar: animação que não toca, som ou efeito que some, golpe que trava a personagem.

| O que fazer | Sem câmera lenta? | Animação, som e efeitos normais? |
|---|---|---|
| Bloqueio Perfeito | `____` | `____` |
| Esquiva Perfeita | `____` | `____` |
| Contra-ataque depois do Bloqueio Perfeito ou da Esquiva Perfeita | `____` | `____` |
| Execução de um inimigo comum | `____` | `____` |
| Execução de um chefe | `____` | `____` |
| Ataque pelas costas | `____` | `____` |
| Habilidades Beta, incluindo a sequência de estocadas | `____` | `____` |
| Habilidades Burst | `____` | `____` |
| Blink e Repulse | `____` | `____` |

A sequência de estocadas aprimorada merece atenção: o show dela no BetaBurst tem um byte a mais num trecho que o jogo já desativa, e o pacote o leva exatamente como veio no mod. Os inimigos do teste 7 também podem morrer de um jeito estranho com este pacote, por causa do DeadEnemy.

## 5. A interface no Windows (F8)

A interface foi testada sem janela, no Linux. Este teste confere a janela de verdade.

1. Gere a pasta do programa: `dotnet publish src/SbModKit.App -c Release -r win-x64 --self-contained -o out/SBModKit-win-x64` e copie `tools/` para dentro dela. Se a pasta já existir em `out/`, use-a.
2. Copie `SBModKit-win-x64` para uma pasta do Windows **fora da pasta do jogo**, por exemplo `D:\Modding\SBModKit`, e abra `SbModKit.exe`. A primeira abertura demora alguns minutos.
3. Na tela **Mods**, escolha o All-in-One e confira se os grupos aparecem, se a chave de um grupo liga e desliga e se **Isso também desfaz** aparece quando cabe.
4. Use **Abrir arquivo…** com um zip da pasta de downloads e veja se o mod aparece na lista.
5. Na tela **Arquivos em comum**, use **Juntar estes mods** no cartão do RemoveSlowMotion com o DeadEnemy e gere o pacote. Na confirmação, confira a lista do que sai e do que entra, marque **O jogo está fechado** e instale.
6. Abra o jogo e repita a conferência do teste 3.
7. Feche o jogo e, na tela **Pacotes**, use **Desfazer…** na instalação. Confira se os dois mods voltaram para `~mods`.

| Conferência | Resultado |
|---|---|
| A janela abriu, com o texto legível no tema do Windows | `____` |
| Escolher arquivo e **Abrir a pasta** funcionaram | `____` |
| O pacote gerado pela interface funcionou no jogo | `____` |
| **Desfazer** devolveu os mods | `____` |

## 6. Contra-ataques com JSON malformado (All-in-One e Modified Execution Damage)

Os dois mods trazem as mesmas 4 células malformadas na `SkillResultTable`. Em todas, o autor quis acrescentar um efeito ao golpe, mas fechou a lista antes dele. No ataque depois da Esquiva Perfeita, por exemplo, o jogo tem `[{"Alias":"SkillDamage_Eve"}]`, e os mods trazem:

```text
[{"Alias":"SkillDamage_Eve"}],[{"Alias":"P_Eve_SkillTree_JustParry_StaminaDamage", "CalculationValue":-10}]
```

O começo é igual ao do jogo; o resto, que tiraria Equilíbrio do inimigo, fica fora da lista. Só o jogo diz o que ele faz com isso. Os golpes afetados são os dois ataques depois da Esquiva Perfeita (segurando o ataque fraco ou o forte), um projétil da aura de espada Beta e o quinto golpe de um ataque Burst.

Com o All-in-One ou o Modified Execution Damage valendo na `SkillResultTable` (veja o teste 1), faça uma Esquiva Perfeita e segure o ataque fraco; depois, repita segurando o forte:

| O inimigo… | Quer dizer |
|---|---|
| perde vida, e o Equilíbrio cai como sem o mod | o jogo lê só o começo da célula: o efeito que o autor quis acrescentar nunca funcionou, mas nada quebra |
| perde vida e muito Equilíbrio | o jogo junta as partes: o golpe funciona como o autor quis |
| não perde vida | o jogo descarta a célula: o mod deixa esses golpes sem dano |

Resultado: `____________________`

Hoje o SBModKit copia essas células como estão. Com o resultado, dá para decidir se vale oferecer um conserto, que junta as partes numa lista só.

## 7. Mortes que o DeadEnemy aponta para shows que não existem

O DeadEnemy acrescenta `NoTimeScale` ao nome do show de morte de cada inimigo, para tirar a câmera lenta. Em 39 casos, o jogo atual já usa a versão `NoTimeScale`, e o mod a repete: `Dead_Monster_AnimalRankNoTimeScale` vira `Dead_Monster_AnimalRankNoTimeScaleNoTimeScale`, que não existe no jogo. Isso atinge quatro inimigos:

| Inimigo | No jogo | Casos |
|---|---|---|
| `M_DollHead` | Kokeshi | 14 |
| `M_Beholder_Beach` | Observador, versão da praia | 13 |
| `M_ThornHead_Beach` | Espinhudo, versão da praia | 11 |
| `M_ClriketA` | Grilo Vomitador | 1 |

Esses inimigos já morrem sem câmera lenta no jogo original. Com o DeadEnemy, a morte deles cita um show que não existe.

1. Com o DeadEnemy instalado, ou um dos pacotes dos testes 3 e 4, mate alguns desses inimigos, de preferência Kokeshis e Grilos Vomitadores, que explodem ao morrer.
2. Confira a animação, a explosão e o som da morte, e se o jogo trava ou fecha.

| Inimigo | A morte foi normal? |
|---|---|
| Kokeshi | `____` |
| Grilo Vomitador | `____` |
| Observador ou Espinhudo da praia | `____` |

Se a morte deles sair errada, a solução é tirar essas 39 mudanças do DeadEnemy, e o SBModKit pode passar a apontar referências a shows que não existem.


## 8. Qual cópia o jogo lê: a do .ucas ou a do .pak (F0)

Os mods do Smooth Combat trazem cada arquivo duas vezes: uma no container (`.ucas`) e outra, em formato antigo, no `.pak`. O SBModKit lê só a do `.ucas`, supondo que é a que o jogo usa. Este teste confere essa suposição. Com os seus mods, ela só pesa num caso: no BetaBurst, as duas cópias do show da sequência de estocadas aprimorada são diferentes (veja o teste 4).

O pak do teste traz a tabela de dicas da tela de carregamento duas vezes, uma em cada lugar, e cada cópia troca todas as dicas por uma só, diferente. Nenhum mod instalado mexe nessa tabela, e nada da jogabilidade muda. Não faça este teste junto com o 1: os dois mexem nas dicas, e só um deles apareceria.

1. Gere o pak: `sbmod lab copias`. Ele sai em `out/testes-no-jogo/copias/`.
2. Copie a pasta `SBModKit_Copias` para `D:\Games\Stellar Blade\SB\Content\Paks\~mods\`.
3. Abra o jogo, carregue um save e leia a dica na tela de carregamento. Use uma viagem rápida para ver a tela de novo.

| A dica fala de… | Texto | Quer dizer |
|---|---|---|
| **Modo de Fotografia** | Encontre suas melhores fotos e edite-as como você quiser no Modo de Fotografia. | o jogo lê a cópia do `.ucas`, como o SBModKit supõe |
| **Clyde** | Se você perdeu itens no Elevador Orbital, fale com o Clyde. | o jogo lê a cópia do `.pak`: nos mods que trazem as duas, o SBModKit está olhando a cópia errada |
| Dicas variadas | as de sempre | o jogo não carregou o pak |

Se aparecerem as dicas de sempre e o teste 1 tiver funcionado, o problema está no `.pak` com arquivos dentro, já que no teste 1 ele vai vazio. Vale anotar: os pacotes gerados pelo SBModKit também levam arquivos no `.pak` quando um mod traz algum que não é asset.

4. Feche o jogo e apague a pasta `SBModKit_Copias` de `~mods`.

Resultado: `____________________`
