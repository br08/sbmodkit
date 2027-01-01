# Falhas em aberto

Leia antes de escolher uma abordagem. O que já foi resolvido está no [FALHAS_TRATADAS.md](FALHAS_TRATADAS.md), dividido por partes: leia lá a seção da parte que vai mudar.

## Tentativas em andamento

### Hook do push, tentativa 1: FALHOU
- Mudança: o `push.py` acha o `git push` com o leitor do `game_folder.py` e confere a branch que ele envia
- Resultado: o revisor reprovou o pedido e o item 2.6. Passavam sem revisão o `--all`, o commit numa pasta com o push em outra e o segundo valor de um `for`. Eram recusados o heredoc dentro de `$( )` e o comentário no fim da linha
- Causa: o hook supunha uma resposta (a branch atual, o primeiro valor) quando não sabia qual era
- Não repetir: completar por conta própria o que o comando não diz
- Próxima ideia: recusar o que não dá para saber, com o que fazer, e passar o `push.find` por todos os pushes das conversas guardadas

### Hook do push, tentativa 2: FALHOU
- Mudança: o `push.py` recusa o incerto, e o leitor do `game_folder.py` passou a entender heredoc em `$( )`, crases, `( )`, `popd` e `cd -`
- Resultado: o revisor achou mais cinco defeitos. Um `case` dentro de `( )` e uma crase num comentário tiravam uma pergunta do hook da pasta do jogo; um destino desconhecido, um `git branch` refeito e a branch atual de outra worktree passavam; um `xargs` e um `git --version` antes do push o recusavam com um motivo falso
- Causa: interpretar o shell inteiro. Cada forma nova traz outra, e mexer no leitor comum põe em risco o hook que já funcionava
- Não repetir: mudar o `game_folder.py` por causa do push, ou ensinar mais uma forma ao `push.py`
- Próxima ideia: um leitor pequeno, só do `push.py`, que aceita uma forma simples e recusa o resto com o motivo

### Hook do push, tentativa 3: FALHOU
- Mudança: o `push.py` ganhou um leitor próprio, que só aceita antes do push um `cd`, variáveis e o que apenas lê
- Resultado: o revisor achou três formas de passar sem revisão. Um commit dentro de `$( )`, como em `OUT=$(git commit …); git push`; um `cd` ou uma variável depois de um `&&` que falha; e um comentário terminado em `\`, que escondia a linha seguinte
- Causa: o que "apenas lê" ainda é uma lista a interpretar, e o que vem antes do push ainda pode falhar ou mudar algo
- Não repetir: aceitar outros comandos antes do push, mesmo os que parecem só ler
- Próxima ideia: antes do push, só um `cd` e variáveis com o valor por extenso, como o usuário escolheu, e comparar o hook com o bash em comandos gerados

### Hook do push, tentativa 4: FALHOU
- Mudança: antes do push só cabem um `cd` e variáveis, com um leitor de uma passada só e o teste `AgainstBash`
- Resultado: o revisor achou duas formas de passar sem revisão. Um commit no destino de um redirecionamento, como em `> "$(git commit …)"; git push`; e, só no bash, uma variável com espaços e sem aspas, como em `A="-u origin outra"; git push $A`
- Causa: o `$( )` de um redirecionamento não contava como outro comando, e o hook não separa em palavras o valor de uma variável
- Não repetir: confiar num gerador sem um pedaço para cada lugar em que cabe um `$( )` ou uma variável
- Próxima ideia: recusar qualquer `$( )` antes do push e qualquer valor com espaço, e pôr os dois pedaços no `AgainstBash`

### Hook do push, tentativa 5: FALHOU
- Mudança: um `$( )`, um redirecionamento ou uma variável com espaços antes do push o recusam, e mais uns dez casos da mesma família
- Resultado: o revisor achou três defeitos numa linha só, a que passou a aceitar `$g push` como git. Com uma variável desconhecida antes do `git`, como em `timeout $T git push`, o push passa sem revisão, e isso antes era recusado. `docker compose -f $F push` é recusado sem ser um push do git. E `A="git push"; $A` passa, só no bash
- Causa: um caso raro, que ninguém pediu, foi fechado junto dos dois pedidos, e a busca pelo git parou na primeira palavra com `$`
- Não repetir: fechar casos além dos que reprovaram na mesma tentativa
- Próxima ideia: procurar primeiro o `git` por extenso, e só olhar o `$` quando ele é o programa. Chegou ao limite de 5 tentativas: o usuário decide

### Hook do push, tentativa 6, autorizada pelo usuário: FALHOU
- Mudança: o `push.py` procura primeiro o `git` por extenso, e só olha o `$` quando ele é o programa e o comando cita um push
- Resultado: os três defeitos da tentativa 5 saíram, e o revisor achou dois. Depois de uma palavra do shell, o `$g` não é visto, como em `if true; then $g push …; fi` e `command $g push …`, e isso antes era recusado. E uma variável mudada por `+=` ou `export` fica com o valor antigo, como em `G=ls; export G=git; $G push …`, o que já acontecia
- Causa: o hook toma `then`, `do` e `command` pelo programa. Os dois só aparecem com o `git` escondido numa variável
- Não repetir: corrigir o que trata de variáveis sem um caso com `then`, `do`, `command`, `time` e `{` no `AgainstBash`
- Próxima ideia: o usuário decide entre corrigir os dois ou aceitá-los como limite, escrito na decisão 200

Pelo [protocolo do loop](../AGENTS.md#protocolo-do-loop), cada tentativa que falha entra aqui na hora, em poucas linhas:

```markdown
### F10, etapa 1, tentativa 2: FALHOU
- Mudança: o que foi alterado, e em que arquivo
- Resultado: o teste ou o item da rubrica que reprovou, com a mensagem
- Causa: por que falhou
- Não repetir: o que a próxima tentativa não deve fazer
- Próxima ideia: o que tentar em seguida
```

Ao fechar a etapa, apague o que já virou teste e leve o resto para o [FALHAS_TRATADAS.md](FALHAS_TRATADAS.md), em uma linha. O `DocumentationTests` acusa a tentativa de uma etapa pronta que ficar aqui. O que deu certo de primeira vai para o [DECISOES.md](DECISOES.md).

## O que nenhum teste acusa

São os erros que o revisor mais achou. Confira cada um antes de chamá-lo; o que aconteceu está na seção [Testes](FALHAS_TRATADAS.md#testes).

- Um "todo" ou "cada" num documento, sem procurar a exceção.
- Um cenário que diz mais do que o teste dele confere. Releia o "Então" ao lado do teste, e quebre de propósito o que cada parte diz.
- Um teste de tela que lê o modelo, e não o que saiu desenhado.
- Uma frase da tela pensada só para o caso mais comum.
- Uma lacuna apontada e corrigida só no lugar em que apareceu, sem procurar as iguais.

## Ainda sem explicação

- **As VIP Guard morrem em câmera lenta** mesmo com o pacote que a tira dos outros inimigos. O show da morte em pé é o mesmo que funciona nos outros, então a causa deve estar na luta ou no golpe. Falta refazer o teste 3 quando o save chegar lá. ([TESTES_NO_JOGO.md](TESTES_NO_JOGO.md))

## Descartado sem tentar

Não proponha de novo sem um motivo novo.

- **Descrições escritas por um LLM.** Trabalho demais para um extra desnecessário: o objetivo é juntar mods. Decisão do usuário, em 2026-12-25. ([F9](tasks/F9_DESCRICOES.md))
- **Rodar os scripts do UE4SS num interpretador de Lua fechado para ler as configurações.** Seria executar código de um download só para listá-lo. (decisão 107)
