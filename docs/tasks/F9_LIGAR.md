# F9: ligar e desligar mods

Uma chave na tela **Mods**, e um comando, para ligar e desligar cada mod sem mexer nos arquivos à mão.

**Aceite:** desligar e religar um mod pela tela deixa `~mods` igual ao que era, byte a byte. Se a mudança mexe com outros mods, só depois do plano e da confirmação.

## Como usar

Na janela, tela **Mods**:

1. Escolha o mod e mude a chave **Ligado**/**Desligado**, ao lado do nome dele. O filtro **Desligados** mostra só os que estão desligados.
2. Se o mod não tem conflito com outro que o jogo carrega nem nada a avisar, ele muda na hora. Senão, a confirmação diz o que muda em outros mods e mostra cada arquivo. Com o jogo aberto, a janela avisa e nada muda. Se você desistir, ou se não der certo, a chave volta para onde estava.
3. Para voltar atrás, mude a chave de novo, ou **Desfazer…** em **Última mudança**, na tela **Perfis**.

Na tela **Arquivos em Comum**, quando a frase sobre um conjunto diz qual mod desligar, há um botão que faz isso, menos para um que o programa não desliga, como os de `LogicMods`.

Na linha de comando:

```text
sbmod toggle --off "Azul_P"                  mostra o plano e, confirmado, desliga
sbmod toggle --on "Azul_P"                   liga de novo
sbmod toggle --off "Azul_P" --on "Verde_P"   troca um pelo outro, na mesma mudança
sbmod unmerge "Combate_P"                    desfaz uma junção: desliga o pacote e liga os mods de que ele foi feito
sbmod profile undo                           desfaz a última mudança
```

`--on` e `--off` aceitam vários mods, cada um pelo nome, por um trecho dele ou pelo caminho do `.pak`. Com o jogo aberto, o comando também avisa e não muda nada.

## O que acontece com os arquivos

É uma troca de perfil ([F9_PERFIS.md](F9_PERFIS.md)) sem perfil: os mesmos movimentos, o mesmo registro e o mesmo **Desfazer**. Nenhum arquivo é apagado, copiado nem compactado.

- **Desligar:** o mod vai para `~mods_disabled`, na mesma subpasta, com `.disabled` no nome. Um pacote do SBModKit vai com o `manifest.json` dele.
- **Ligar:** ele volta para o lugar que tinha em `~mods`.
- As pastas que ficam vazias saem, e voltam com o mod.

Vale para os mods em pak de `~mods`. Os de LogicMods, do UE4SS e do CPS se ligam cada um de um jeito, e são recusados com o motivo. Um trio incompleto também, porque o jogo não o carrega.

## Desfazer uma junção

**Desfazer a junção…**, no cartão de um resultado de junção na tela **Mods**, e o `sbmod unmerge` fazem uma mudança só: o pacote é desligado, e os mods de que ele foi feito são ligados. Nada é apagado, e a mudança se desfaz como as outras, em **Última mudança**.

- **De que mods ele foi feito:** quem diz é o `manifest.json` que anda com o pacote. Cada mod é procurado pelo conteúdo, em `~mods` e em `~mods_disabled`, então ele é achado mesmo que tenha mudado de pasta ou de nome.
- **Um mod atualizado depois da junção** é achado pelo nome do arquivo, se só um o tem. A confirmação diz que vale o de agora.
- **Um mod que não está mais no jogo** não volta, e a confirmação diz qual. Se há uma cópia compactada na pasta dele, na pasta dos pacotes ou na dos downloads, ela diz onde. Se não sobrou nenhum dos originais, o pedido é recusado.
- **Uma junção dentro de outra** volta inteira, como um mod. Para separá-la também, desfaça a dela em seguida.
- **Um original já ligado** fica como está.

Não é o mesmo que **Desfazer…**, na tela **Pacotes**, que volta ao que havia antes de uma instalação e apaga a cópia do pacote de `~mods`. Se o pacote foi reinstalado, o que volta ali é a versão anterior dele, e não os mods originais.

## Quando a confirmação aparece

Na janela, ela só aparece ao ligar ou desligar se há um dos [avisos abaixo](#os-avisos-antes-de-confirmar) ou um conflito: outro mod que o jogo carrega traz o mesmo arquivo com outro conteúdo. Conta também o que está em `~mods_disabled` sem `.disabled` no nome. Ao ligar, o conflito com um mod ligado já é um aviso. Nos outros casos, a confirmação aparece só com o plano. Sem nenhum dos dois, o plano é feito e conferido do mesmo jeito e executado em seguida, com o mesmo registro e o mesmo **Desfazer**.

Medido no Windows, com a instalação real e sem mudar nada: 61 dos 88 mods ligados são desligados sem confirmação. O plano leva de 0,1 a 0,4 s, e a releitura da pasta, uns 0,1 s. O andamento só aparece se a mudança passar de meio segundo. A contagem do topo, que compara os mods com cada perfil e leva mais de 1 s, é lida depois, com a tela já livre.

Desfazer uma mudança, desfazer uma junção, trocar de perfil e o `sbmod toggle` pedem sempre a confirmação.

## Os avisos antes de confirmar

| Ao | O que o programa diz |
|---|---|
| Desligar | Que mods continuam ligados e usam um arquivo que só ele tem. Hoje, 58 trajes dependem da pele do `AA_SBPR_MANDATORY_P`. |
| Ligar | De que mod desligado ele precisa. |
| Ligar | Em que arquivos ele passa a valer no lugar de outro mod, em quais continua valendo o outro, e se ele não vai ter efeito nenhum. Arquivos iguais nos dois não contam. |
| Ligar um pacote, ou um mod de que ele foi feito | Que as mudanças não se somam com os dois ligados. |
| Desligar um pacote | Que mods, desligados, só valem por meio dele. |
| Ligar ou desligar um mod que não pôde ser lido | Que não dá para saber que outros mudam com ele, e por quê. |

Os avisos não impedem nada. No [teste 12](../TESTES_NO_JOGO.md), um traje sem a pele de que depende apareceu com a pele cinza, e voltou ao normal com o mod ligado de novo.

Os arquivos que um mod usa vêm da lista do `retoc` (`list --store`) e ficam no cache. A primeira vez que um aviso precisa deles leva uns 3 s com 124 mods. O que fica de fora:

- **O que um mod cita por nome**, dentro de uma tabela ou de um Blueprint, não está nessa lista. Um show de skill que só existe em outro mod aparece ao abrir o mod que o cita.
- **Uma dependência que ninguém tem** não é avisada. Vários trajes citam uma física que o autor não incluiu, e é assim que eles sempre funcionaram.
- **A troca de perfil e a instalação** não dão esses avisos.

## Casos que precisam de regra

| Caso | Regra |
|---|---|
| O lugar em `~mods_disabled` está ocupado, por outra versão do mod | Vai para a pasta `outra cópia 2`. Ao religar, volta para a pasta original. |
| O lugar em `~mods` está ocupado, por outra versão ligada | É recusado, com a explicação. Desligar uma e ligar a outra no mesmo `sbmod toggle` funciona; na janela, desligue a que está lá antes. |
| O mod está em `~mods_disabled` sem `.disabled` no nome, e o jogo ainda o carrega | Desligar acrescenta o `.disabled`. Ligar o leva para `~mods`. Na tela, a chave aparece em **Desligado**, e ao lado dela fica **Desligar de vez…**. |
| O mod está em `~mods` com `.disabled` no nome | Ligar tira o `.disabled`, ali mesmo. Desligado pelo programa, ele vai para `~mods_disabled`, como os outros. |
| Um pacote do SBModKit está desligado | Desfazer a instalação dele é recusado até ele ser ligado de novo, como nos perfis. |
| Um mod que uma instalação tirou é religado à parte | Ele fica ligado. Desfazer a instalação só tira o pacote. |
| Uma troca ou instalação parou pela metade | Nada muda até ela ser desfeita. Se quem parou foi a chave, **Desfazer** continua de onde ele parou. |
| Desfazer | Ligar, desligar, desfazer uma junção, trocar de perfil e mudar o nome das pastas entram na mesma fila, e só a última mudança pode ser desfeita. |

## O que foi verificado

- **Aceite, pela janela**, com o mouse e o instalador de verdade num jogo falso: três mods desligados e religados, e `~mods` igual depois de cada um. Só o que tem aviso pede confirmação, e antes dela nada muda. No Linux e no Windows.
- **O instalador**, num jogo falso com trios feitos pelo `retoc`: um por um e todos de uma vez. E 400 instalações sorteadas, com cópias do mesmo mod, mods desativados no lugar e versões que disputam um caminho: religar, desfazer, falhar num passo qualquer e parar num passo qualquer.
- **Os testes percebem erros:** onze defeitos postos de propósito no código foram apontados.
- **Com a estrutura da instalação real copiada**, no Linux e como programa do Windows: os 124 mods ligados foram desligados e religados um por um e depois todos juntos. No Windows, cada mudança leva uns 30 ms, e todos de uma vez, 1 s. Em `~mods_disabled`, saíram três pastas que já estavam vazias.
- **O comando**, numa cópia completa dos mods: oito mudanças e dois desfazer, com `~mods` igual nas quatro conferências, pelo conteúdo, pelo nome e pela data de cada arquivo.
- **Desfazer uma junção**, pela janela e com o instalador de verdade num jogo falso: os originais voltam, inclusive um que é ele próprio uma junção, e desfazer a mudança religa o pacote. Também com um original que falta, com nenhum e com o lugar ocupado. Na instalação real, só o plano do `sbmod unmerge` foi conferido, em três pacotes, sem confirmar.
- **O aviso dos 58 trajes** foi conferido por outro caminho, com a saída crua do `retoc`.
- **No jogo**, com a instalação de verdade, no Windows: os dois mods desligados na tela deixaram de valer, e religados voltaram a valer, com `~mods` como no perfil guardado antes ([teste 12 do roteiro](../TESTES_NO_JOGO.md)).
