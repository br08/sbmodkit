# Roteiro de testes no jogo

Só o jogo aberto responde a estas perguntas. Cada teste diz o que instalar, o que olhar e como anotar.

**Antes de começar:** faça uma cópia do seu save. Nada aqui altera saves de propósito, mas vale a precaução.

**Para desfazer:** os testes 2 a 4 usam `sbmod install`; desfaça cada um com o `sbmod rollback` que ele mostra no fim. No teste 1, feche o jogo e apague de `~mods` só as pastas que ele mandou copiar; todas começam com `SBModKit`.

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

### Confirmação sem instalar nada

Vale se `Eve-All-in-One-Mod_P` e `ESE-Shield_P` estiverem os dois em `~mods`. Ambos trazem a `EffectTable`, e só um deles tem efeito. O primeiro muda a duração da varredura do drone de 3,5 s para 30 s; o segundo mantém os 3,5 s.

Use a varredura e conte o tempo. Cerca de 30 s: vale o All-in-One. Cerca de 3,5 s: vale o ESE-Shield.

Resultado: `____________________`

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
| Defesa perfeita | `____` | `____` |
| Esquiva perfeita | `____` | `____` |
| Contra-ataque depois da defesa ou da esquiva perfeita | `____` | `____` |
| Execução de um inimigo comum | `____` | `____` |
| Execução de um chefe | `____` | `____` |
| Ataque pelas costas | `____` | `____` |
| Habilidades Beta, incluindo a sequência de estocadas | `____` | `____` |
| Habilidades Burst | `____` | `____` |
| Blink e Repulse | `____` | `____` |

