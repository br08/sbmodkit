# F7: quando o jogo é atualizado

Um mod de tabela traz a tabela inteira. Se ele foi feito antes de uma atualização, instalá-lo desfaz o que ela mudou. Um pacote gerado pelo SBModKit tem o mesmo problema: foi feito sobre a versão antiga.

```text
sbmod rebase                            lista os pacotes e diz quais precisam ser refeitos
sbmod rebase 00_Merged_P --dry-run      mostra o que mudaria
sbmod rebase 00_Merged_P                refaz com as mesmas decisões
sbmod rebase 00_Merged_P --replace      também por cima de uma cópia guardada com esse nome
sbmod install 00_Merged_P               troca a versão instalada
```

## O que acontece quando o jogo muda

O programa reconhece a versão pelo conteúdo do executável e dos arquivos `pakchunk*.utoc`. Na primeira vez que vê uma versão nova, ele avisa e começa uma pasta nova no cache. A da antiga continua lá.

**Essa pasta antiga é o que permite saber o que é tabela velha.** Ela se completa sozinha no primeiro `sbmod diff`, ou com `sbmod vanilla build`. Não apague o cache entre uma atualização e outra.

## Como uma mudança vira suspeita

| Marca | Quando | Confiança |
|---|---|---|
| provável tabela velha | o mod deixa o valor como ele era numa versão anterior guardada no cache | alta |
| provável tabela velha | o jogo tem uma linha que o mod não tem | alta |
| talvez tabela velha | não há versão anterior guardada, o mod é mais antigo que o jogo e a linha foge do tema do mod | é um palpite |

O tema existe quando o mod muda pelo menos 20 linhas de uma tabela e 90% delas têm o mesmo começo de nome. Um exemplo real: o CombatOverhaul muda 420 golpes da EVE e 6 linhas das lutas contra a Scarlet e a Raven. O mod é de julho de 2025, e o jogo instalado, de setembro.

As suspeitas aparecem no diff como um grupo à parte, que dá para desligar na edição. Num merge, o conflito vem marcado e a sugestão é o outro mod.

Uma mudança também vira suspeita, com a marca **cita um show que não existe** (ou **um arquivo**), quando aponta para um asset que não existe no jogo nem no próprio mod. Não é tabela velha, e sim engano do autor: o jogo não acha o que a célula aponta. O [F6](F6_SHOWS.md#citações-de-shows-que-não-existem) explica como isso é conferido. No `rebase`, essas mudanças não saem sozinhas, porque não desfazem a atualização; como no merge, quem decide é o usuário.

## Refazer um pacote

`rebase` lê o `manifest.json` do pacote, acha os mods de que ele foi feito e repete as decisões sobre a versão atual do jogo.

- **Os mods** são procurados em `~mods`, em `~mods_disabled`, na pasta de saída e na de downloads, pelo conteúdo. Nos downloads, vale o zip, 7z ou rar de que o mod veio, mesmo que ele traga outros. Um mod que a instalação compactou, ou que você desativou compactando, também é achado: o programa abre os arquivos compactados de `~mods` e `~mods_disabled` com o nome dele (`Nome_P.zip` ou `Nome_P (2).zip`). Se um deles foi atualizado, o programa usa o novo e avisa.
- **As células malformadas** são consertadas ([F2](F2_DIFF.md#avisos)), também nos pacotes feitos antes de o programa fazer isso. Se o pacote foi gerado com `--keep-broken-json`, elas continuam como estão no mod; uma que estava desligada continua desligada.
- **As decisões** são reaproveitadas pelo endereço do valor. As que não têm mais a que se aplicar são listadas. Um conflito novo, que o manifesto não responde, é perguntado como num merge.
- **O que só desfaria a atualização fica de fora**, com a lista do que saiu. Para manter, use `--keep-reversions`.

Sem a versão antiga no cache, o programa não tem como saber que valores são dela. Nesse caso ele só deixa de fora as linhas que faltam nos mods, para não apagar o que o jogo ganhou.

Refazer um pacote sobre a mesma versão do jogo dá exatamente os mesmos arquivos.

## O que foi verificado

Não há uma versão antiga do jogo nesta máquina, então a atualização foi simulada: o jogo instalado faz o papel da versão nova, e a antiga é uma cópia da `CharacterLevelTable` com dois valores trocados e uma linha a menos. Um mod feito sobre ela, com uma mudança própria, teve as três reversões marcadas e a mudança própria preservada. Um merge feito "na versão antiga" foi refeito sem elas.
