# F10: idiomas

A janela e o `sbmod` falam inglês e português do Brasil. O inglês é o idioma de quem nunca escolheu. Outro idioma entra com um arquivo novo, sem mudar o código.

## Como escolher

| Onde | Como |
|---|---|
| Na janela | A lista ao lado do globo, no pé do menu lateral. Ela também está no cartão que aparece quando o jogo não é encontrado. Vale na hora. |
| No terminal | `sbmod language` mostra os idiomas que há, com um `*` no que está em uso. `sbmod language pt-BR` passa a ele. |
| Numa execução só | A variável `SBMODKIT_LANGUAGE`, com o código do idioma. Ela vem antes da escolha guardada. |

A escolha fica em `language`, no `settings.json`, e é a mesma para os dois. O idioma do sistema não é consultado.

Se o idioma pedido não está em `translations/`, ou se o arquivo dele não pode ser lido, tudo aparece em inglês, e o motivo é dito: na janela, num recado ao abrir, ou junto do erro quando o jogo não é encontrado; no terminal, por `sbmod language`. Um arquivo estragado não atrapalha os outros idiomas.

Se a escolha não pode ser guardada, como com um `settings.json` estragado, a janela muda de idioma mesmo assim, até fechar. Ela diz isso, a causa e o que fazer: resolver a causa e escolher o idioma de novo na próxima vez em que a janela for aberta. Antes de fechá-la não adianta, porque o idioma já está em uso, e clicar nele na lista não faz nada. Com o jogo encontrado, isso aparece no recado do alto; sem ele, no cartão, junto do motivo de o jogo não ter aberto. Se a releitura das telas é cancelada ou dá erro, o recado traz primeiro o que ela disse e, logo depois, a causa e o que fazer.

## Acrescentar um idioma

1. Copie `translations/pt-BR.json` para `translations/<código>.json`. O nome do arquivo é o código do idioma, como `es` ou `zh-Hans`.
2. Troque o cabeçalho:

| Campo | O que é |
|---|---|
| `name` | O nome do idioma escrito nele mesmo, como aparece na lista. É o único obrigatório: os outros, vazios ou ausentes, ficam como em inglês. |
| `gameTexts` | A pasta com os textos do jogo nesse idioma. O jogo traz `ar`, `da`, `de`, `en`, `en-GB`, `es`, `es-MX`, `fi`, `fr`, `it`, `ja`, `ko`, `nl`, `no`, `pl`, `pt`, `pt-BR`, `ru`, `sv`, `th`, `tr`, `zh-Hans` e `zh-Hant`. Sem ela, os nomes do jogo saem em inglês. |
| `shortDate` | A data curta, como `dd/MM/yyyy`. |
| `decimalSeparator` | O que separa as casas decimais. |

3. Traduza o lado direito de `texts`. O esquerdo é o texto em inglês e não muda.
   - `{0}`, `{1}`… são valores, como o nome de um mod. Todos precisam continuar no texto, em qualquer ordem.
   - `[bold]`, `[/]` e parecidos são as cores do terminal e também continuam. Outros colchetes não entram: ali, eles seriam lidos como uma cor.
   - Um par `one` e `other` traz o texto para a quantidade 1 e para as outras. Num idioma que não faz essa diferença, basta um texto só.
   - O que vem depois de `##` só explica ao tradutor o sentido do texto, e não entra na tradução.
4. Rode os testes `TranslationTests` e `LanguageScreenTests`. Os primeiros dizem o que falta, o que sobra e onde um valor se perdeu; os outros, que texto não coube na tela.

O texto que falta, ou que está vazio, aparece em inglês. Um com os números das chaves ou as cores errados também, porque ele derrubaria a tela ou o comando que o mostrasse, e o programa diz qual é ao abrir. Quem só tem o programa pronto pode pôr o arquivo na pasta `translations`, ao lado dele.

## Escrever um texto no código

O texto é escrito em inglês, no lugar em que é usado:

| Onde | Como |
|---|---|
| No código | `Tr("Merge Mods")` ou, com valores, `Tr($"{mod} is on.")` |
| Quando muda com a quantidade | `Plural(n, "{0} mod in {1}", "{0} mods in {1}", folder)`. A quantidade é o `{0}`, e a chave da tradução é o plural |
| Numa linha do terminal | `Say.Line($"[bold]{mod}[/] is on.")` e `Say.Plural(…)`: os valores saem como são, mesmo que pareçam uma cor |
| Num layout da janela | `{l:Tr 'Merge Mods'}` |
| No que fica guardado, no cache ou na memória | `Message.Of($"{file} is missing.")`, que só vira frase quando alguém a lê |
| Em `knowledge/*.yaml` | O texto em inglês, direto no arquivo |

Depois, ponha a tradução em cada arquivo de `translations/`. Se ela faltar, ou se uma frase ficar fora de um desses jeitos, o `TranslationTests` falha e diz o texto e onde ele está. Isso vale também para os erros que só um defeito do programa causa. Uma palavra sozinha, fora deles, é acusada na janela, pelo `LanguageScreenTests`, mas não no terminal.

O que costuma dar errado:

- **Um texto lido uma vez só.** `Tr` num campo estático fica para sempre no idioma do começo. Use uma propriedade (`=>`) ou uma `Message`. Um teste acusa.
- **Um valor constante no meio.** Se todos os valores de `$"…{x}…"` são `const`, o compilador junta tudo num texto só, e a chave passa a ter o valor. O teste acusa como tradução que falta.
- **Um singular com valores a mais.** O singular só pode usar os `{n}` que o plural tem. Se os dois precisam de valores diferentes, são dois textos.
- **Duas palavras iguais em inglês e diferentes em outro idioma.** `Tr("Off##filter")` e `Tr("{0} off##changes")` dizem o sentido. O que vem depois de `##` não aparece.
- **Um texto que não cabe.** A mesma frase pode ser bem mais comprida em outro idioma. Dê a ela a classe `wrap` no layout, para passar à linha de baixo, ou encurte a tradução. O `LanguageScreenTests` acusa, na largura em que a janela abre e na menor que ela aceita.
- **Uma frase montada de pedaços.** Em outro idioma, a ordem é outra. A frase inteira é um texto só, com os valores no meio.

## Como funciona

- **A chave é o texto em inglês.** Quem lê o código vê a frase, e um texto sem tradução continua legível. O preço: mudar uma palavra em inglês pede para mudar a chave em cada idioma, e o teste lembra disso.
- **O que se guarda não tem idioma.** Avisos da varredura, suspeitas e situações dos downloads são guardados como `Message`: o texto em inglês e os valores, separados. Por isso o cache serve a qualquer idioma, e duas mensagens iguais são iguais em todos eles.
- **Os nomes do jogo** saem do arquivo `.locres` do idioma, extraído da instalação do usuário na primeira vez. Se ele não existe ou não abre, vale o inglês.
- **A troca na janela.** Os textos dos layouts são lidos quando eles são criados, e por isso a troca cria de novo tudo o que está na janela (`ShellView`). Os dados continuam os mesmos. As telas são lidas de novo: a que está aberta, na hora; as outras, quando aparecem. Dos recados do alto, só o dado ao abrir volta, já no idioma novo, porque talvez ninguém o tenha lido ainda. Ele se soma ao que já foi dito, como um erro ao ler a primeira tela ou ao guardar a escolha, e não o cobre. O que guarda frases prontas é refeito e continua de onde estava (`ContinueFrom`): o mod aberto, com o que foi desligado, trocado e digitado; o download aberto, com os mods marcados; e a junção em revisão, com as decisões.
- **No terminal,** o idioma é escolhido antes de os comandos serem criados, porque cada um já nasce com a descrição. Os títulos da ajuda e os erros de digitação vêm do System.CommandLine, que tem os próprios arquivos de idioma.
- **A confirmação** no terminal espera a palavra `yes` no idioma escolhido, e a pergunta mostra a mesma palavra. Vazia na tradução, ela continua a ser `yes`: senão, o Enter de quem desiste confirmaria.
- **`--json`** traz as mensagens no idioma escolhido. Os nomes dos campos e os códigos, como o tipo de um asset, não mudam.

## O que não muda com o idioma

O que está gravado em disco continua com o nome que tinha, em português: as pastas `instalacoes` e `perfis`, `nomes.json`, `erros.log`, as pastas `outra cópia 2`, os pacotes do `sbmod lab` e o que entra na conta do código de confirmação. Traduzi-los faria o programa não achar o que já existe, e um registro feito num idioma não valeria no outro.

## O que fica de fora

- Descobrir o idioma do sistema.
- Traduzir o que não é do programa: nomes de mods e arquivos, comentários dos autores nos scripts, erros das ferramentas, do .NET e do Windows, e o README.
- Idiomas com mais de duas formas de plural, como russo e polonês. Hoje, só a quantidade 1 é diferente.
- Alguns textos do System.CommandLine que ele não traduz: `Description:`, `[command] [options]` e a sugestão para um comando digitado errado.
- Os nomes que o leitor de tela diz nas setas das barras de rolagem, que são fixos no tema da janela.
- Ao trocar de idioma, a posição da rolagem, os ramos abertos nas árvores e o campo aberto para mudar o nome de um perfil voltam ao começo.

## Como foi testado

- **Todas as telas e janelas de confirmação**, com cada tipo de mod e de download, num idioma inventado em que cada texto sai entre marcas. Uma palavra fora delas é um texto esquecido, ou que ficou no idioma anterior (`LanguageScreenTests`). A troca é feita com o mouse, na lista.
- **O inglês**, nas mesmas telas: nenhuma frase cabe numa tradução em português, e nenhuma tem acento.
- **Cada idioma**, nas mesmas telas e no cartão de quando o jogo não é encontrado, no tamanho em que a janela abre: nenhum texto sai cortado, salvo o que o layout deixa terminar em reticências.
- **O português** é o idioma do resto da suíte: os testes que já existiam conferem as frases de antes, uma a uma.
- **Os textos**, um a um, no programa já compilado (`TranslationTests`): todos têm tradução, nenhuma sobra, nenhuma frase fica de fora, e cada tradução traz os mesmos valores, cores e pontuação do fim.
- **O `sbmod`** de verdade, num processo à parte, nos dois idiomas (`LanguageCommandTests`), e a descrição de cada comando e opção.
- **O jogo:** os nomes de um mod real nos dois idiomas, "Skin Suit" e "Traje de Pele" (`GameTextLanguageTests`).
- **Os próprios testes:** 54 quebras de propósito, como uma tradução a menos, uma frase fora da tradução ou uma edição que se perde na troca. Os testes acusaram 53. A outra tirava uma proteção contra a lista mandar um idioma vazio, o que ela nunca faz.
