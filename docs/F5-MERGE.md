# F5: juntar mods e instalar

`sbmod conflicts` mostra o que os mods ligados disputam. `sbmod merge` junta vários num pacote só, valor a valor. `sbmod install` põe o pacote no jogo e tira os mods que ele substitui.

```text
sbmod conflicts                                      todos os mods ligados
sbmod conflicts RemoveSlowMotion DeadEnemy           só entre estes
sbmod merge RemoveSlowMotion DeadEnemy --out ZZ_Merged_P
sbmod merge A B C --dry-run                          só o relatório
sbmod merge A B C --resolutions res.json             com as decisões num arquivo
sbmod merge A B C --prefer B                         nos conflitos, vale o B
sbmod merge A B C --ignore-suspect A                 ignora o que em A parece ser só tabela velha
sbmod install ZZ_Merged_P                            mostra o plano e pede confirmação
sbmod install ZZ_Merged_P --disable OutroMod
sbmod rollback                                       lista as instalações feitas
sbmod rollback "…/~mods_disabled/2026-12-14 20-15-03 ZZ_Merged_P.sbmodkit.json"
```

## O que é conflito

Dois mods mudarem o mesmo arquivo, ou a mesma linha, não é conflito. Conflito é os dois quererem deixar **a mesma entrada** de jeitos diferentes. O merge parte da tabela do jogo e aplica as mudanças de todos.

| Mod A | Mod B | Resultado |
|---|---|---|
| muda um valor | muda outro, na mesma linha ou não | junta sozinho |
| muda um valor para 2 | muda o mesmo para 2 | junta sozinho |
| muda um valor para 2 | muda o mesmo para 3 | conflito só nesse valor |
| cria uma linha | cria a mesma, igual | junta sozinho |
| cria uma linha | cria a mesma, diferente | junta campo a campo; conflito só nos campos que divergem |
| tira uma linha | mexe nela | conflito na linha |
| mexe num item de um array com chave | mexe em outro item | junta sozinho |
| mexe num array sem chave | mexe no mesmo array | conflito no array inteiro |
| mexe num campo de um JSON | mexe em outro campo do mesmo JSON | junta sozinho |
| troca uma textura | troca a mesma por outra | conflito no arquivo |
| troca uma textura | troca pela mesma textura | junta sozinho |

Num array em que a mesma chave aparece duas vezes, o que distingue os repetidos é a posição. Se os mods não concordam sobre quais entram, saem ou mudam de lugar, o conflito é nessa parte da lista.

## Decidir os conflitos

Em cada conflito dá para escolher a versão de um dos mods, manter o que está no jogo ou digitar um valor. Num terminal, o programa pergunta um por um, com a opção de decidir todos os que faltam de uma vez.

Sem terminal, ele não gera nada: escreve um `res.json` com os conflitos e as opções e sai com o código 2. Preencha `choice` com o nome de um mod ou `vanilla`, ou escreva o valor em `value`, e rode de novo com `--resolutions`. Cada conflito é identificado pelo `id`, o mesmo código que aparece em `sbmod diff --raw`; o arquivo continua valendo se a ordem mudar.

Quando um dos lados parece ser só tabela velha, o conflito vem marcado e a sugestão é o outro lado.

Depois das decisões, o programa verifica se alguma mudança aceita cita uma linha que não vai existir. Se citar, ela também sai, com o motivo.

## O que vai no pacote

Tabelas são refeitas a partir das do jogo. Arquivos inteiros que só um mod traz são copiados como estão, inclusive ini. Antes de gravar, o pacote pronto é relido e comparado com o jogo, como na [edição](F4-EDICAO.md): se algo faltar ou sobrar, ele é descartado.

Um mod que traz arquivos dependentes de outro mod, como quase todo traje, não pode entrar num merge. Deixe-o instalado à parte; ele não disputa tabelas.

## Instalar e desfazer

`install` e `rollback` são os únicos comandos que escrevem na pasta do jogo.

1. O programa mostra o plano: que arquivos se movem, de onde e para onde.
2. Você digita `sim`. Sem terminal, é preciso repetir o comando com `--confirm` e o código do plano; se algo mudar no meio, o código deixa de valer.
3. O pacote é copiado para `~mods/<nome>/`. Os mods que ele junta, e os de `--disable`, vão para `Paks/~mods_disabled/`.

**Nada é apagado nem sobrescrito.** Se algum passo falhar, por exemplo porque o jogo está aberto, o que já foi feito é desfeito na hora.

Os arquivos desativados ganham `.disabled` no nome. A Unreal procura arquivos `.pak` em todas as subpastas de `Paks`, e é por isso que os mods funcionam em qualquer pasta dentro de `~mods`. Um mod só mudado de pasta provavelmente continuaria sendo carregado.

Cada instalação deixa um registro em `~mods_disabled`. Com ele, `rollback` devolve a pasta de mods ao que era; o pacote desinstalado também vai para `~mods_disabled`.

## O par do plano

`RemoveSlowMotion_P` e `DeadEnemy_NoSlowMo_P` trazem a mesma `CharacterDeadTable`, e sem merge só um deles funciona. Juntos, são 1 157 mudanças: 1 088 que só um faz, 69 que os dois fazem igual e **nenhum conflito**. O merge leva menos de 4 s.

## Limites

- **Juntar valores não é juntar intenções.** Se um mod dobra o dano e outro dobra a vida do inimigo, os dois entram, e o efeito combinado pode não ser o que você quer.
- **Tabela velha dentro das linhas.** Por enquanto só linhas que faltam são reconhecidas como tabela velha. Valores antigos dentro das linhas dependem de um snapshot da versão anterior do jogo e ficam para a F7.
- **Arquivos inteiros.** Dois mods que trocam a mesma malha ou textura exigem escolher um.
