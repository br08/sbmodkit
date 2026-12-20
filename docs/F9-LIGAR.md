# F9: ligar e desligar mods (desenho)

Um botão na tela **Mods**, e um comando, para ligar e desligar cada mod sem mexer nos arquivos à mão.

**Aceite:** desligar e religar um mod pela tela deixa `~mods` igual ao que era, byte a byte, sempre com plano e confirmação.

| Etapa | O quê | Estado |
|---|---|---|
| 1 | Desenho, instalador e revisão | feita |
| 2 | Tela, comando e documentação de uso | a fazer |

## O que o botão faz

É uma troca de perfil ([F9-PERFIS.md](F9-PERFIS.md)) sem perfil: os mesmos movimentos, o mesmo registro e o mesmo **Desfazer**. Nenhum arquivo é apagado, copiado nem compactado.

- **Desligar:** o mod vai para `~mods_disabled`, na mesma subpasta, com `.disabled` no nome. Um pacote do SBModKit vai com o `manifest.json` dele.
- **Ligar:** ele volta para o lugar que tinha em `~mods`.
- As pastas que ficam vazias saem, e voltam com o mod.
- Vários mods podem mudar de uma vez, uns ligando e outros desligando.

Vale para os mods em pak de `~mods`. Os de LogicMods, do UE4SS e do CPS se ligam cada um de um jeito, e são recusados com o motivo. Um trio incompleto também, porque o jogo não o carrega.

## Casos que precisam de regra

| Caso | Regra |
|---|---|
| O lugar em `~mods_disabled` está ocupado, por outra versão do mod | Vai para a pasta `outra cópia 2`. Ao religar, volta para a pasta original. |
| O lugar em `~mods` está ocupado, por outra versão ligada | É recusado, com a explicação. Desligar uma e ligar a outra na mesma operação funciona. |
| O mod está em `~mods_disabled` sem `.disabled` no nome, e o jogo ainda o carrega | Desligar acrescenta o `.disabled`. Ligar o leva para `~mods`. |
| O mod está em `~mods` com `.disabled` no nome | Ligar tira o `.disabled`, ali mesmo. Desligado pelo programa, ele vai para `~mods_disabled`, como os outros. |
| Um pacote do SBModKit está desligado | Desfazer a instalação dele é recusado até ele ser ligado de novo, como nos perfis. |
| Um mod que uma instalação tirou é religado à parte | Ele fica ligado. Desfazer a instalação só tira o pacote. |
| Uma troca ou instalação parou pela metade | Nada muda até ela ser desfeita. Se quem parou foi o botão, **Desfazer** continua de onde ele parou. |
| Desfazer | Ligar, desligar e trocar de perfil entram na mesma fila, e só a última mudança pode ser desfeita. |

## Para a etapa 2

- `Installer.PlanToggle` faz o plano, e `Switch`, `PlanSwitchBack` e `SwitchBack` o executam e desfazem. `SwitchPlan.IsToggle` e `SwitchRecord.IsToggle` dizem que não há perfil.
- **Os textos que citam o perfil** precisam do caso sem perfil: a última troca e o desfazer, na tela **Perfis** e no `sbmod profile`.
- **O que avisar antes de confirmar:**
  - ao desligar, que mods ligados usam arquivos dele. Hoje, 56 trajes dependem da pele do `AA_SBPR_MANDATORY_P`;
  - ao ligar, com que mods ele disputa arquivos e qual vale;
  - ao ligar um mod que faz parte de um pacote ligado, que o pacote já traz o que ele muda.
- Na tela **Arquivos em comum**, a frase "desligue o …" pode virar um botão.
- Roteiro para o teste no jogo.

## O que foi verificado

- **Aceite**, num jogo falso com trios feitos pelo `retoc` e a varredura de verdade: um por um e todos de uma vez, `~mods` volta igual.
- **400 instalações sorteadas**, com cópias do mesmo mod, mods desativados no lugar e versões que disputam um caminho. Em cada uma: religar, desfazer, falhar num passo qualquer e parar num passo qualquer.
- **Os testes percebem erros:** três defeitos postos de propósito no código foram apontados.
- **Ensaio com a estrutura da instalação real copiada**, no Linux e como programa do Windows: os 124 mods ligados foram desligados e religados um por um e depois todos juntos, e `~mods` voltou igual. No Windows, cada mudança leva uns 30 ms, e todos de uma vez, 1 s. Em `~mods_disabled`, saíram três pastas que já estavam vazias.
- A pasta de mods de verdade só foi lida.
