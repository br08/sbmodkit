# Critérios de aceite

Uma mudança está pronta quando nenhum item que se aplica a ela **reprova**. "Quase" e "deve passar" contam como "não", e todo "não" reprova, menos as [lacunas](#o-que-reprova-e-o-que-vira-lista) da camada 2. Item que não se aplica leva o motivo.

As camadas vão da mais barata à mais cara, e uma só começa quando a anterior passou inteira. O [AGENTS.md](../AGENTS.md#peso-do-processo) diz de quais cada mudança precisa.

## Camada 1: comandos

Quem fez a mudança roda, a cada tentativa.

| # | Item | Como conferir |
|---|---|---|
| 1.1 | A solução compila sem erros nem avisos | `dotnet build` (aviso conta como erro) |
| 1.2 | Os testes que não usam o jogo passam todos | `dotnet test --no-build --filter "Categoria!=Integração"` |
| 1.3 | Só mudaram os arquivos previstos, e nenhum é do jogo, de um mod ou binário de `tools/` | `git status --short` e `git diff --stat main` |
| 1.4 | Se `.claude/hooks/` ou a skill `suite` ou `release` mudou, os testes de lá passam | `python3 .claude/hooks/game_folder_test.py`, `python3 .claude/skills/suite/suite_test.py` ou `python3 .claude/skills/release/release_test.py` |

O 1.2 inclui o `DocumentationTests`, que confere os links, os nomes dos documentos e os testes citados na spec. Numa mudança só de documentação, basta ele: `dotnet test --filter "FullyQualifiedName~DocumentationTests"`.

## Camada 2: revisor

Quem responde é o agente [`revisor`](../.claude/agents/REVISOR.md), que não escreveu o código nem viu a conversa. Cada resposta cita o arquivo e a linha que a comprovam. Sem prova, a resposta é "não". A resposta dele vai para o PR, num comentário por rodada, com o commit revisto na primeira linha.

### O que reprova e o que vira lista

- **Defeito, reprova:** um "não" nos itens 2.1, 2.2, 2.4 e 2.6 a 2.16. Também reprova, seja qual for o item, o que o código faz de errado: o que contraria a spec, o pedido ou uma regra do [AGENTS.md](../AGENTS.md), ou que o usuário veria como erro.
- **Lacuna, não reprova:** um "não" nos itens 2.3, 2.5 e 2.17 em que o código está certo, e só falta um teste ou uma frase de documento.

O revisor lista de uma vez todas as lacunas que achou. Quem fez a mudança corrige cada uma ou diz por que não, uma vez só, e confere com a camada 1. Isso não pede outra revisão, a não ser que a correção mude o código fora de `tests/`: aí esse trecho passa por mais uma rodada.

### Da segunda rodada em diante

O revisor recebe o último commit revisto e os "não" que reprovaram. Ele responde se cada um foi resolvido e aplica os itens só ao que mudou desde aquele commit. O que já foi aprovado não volta à discussão. Um defeito visto de passagem fora desse trecho ainda reprova; uma lacuna, não. Numa fase em etapas vale o mesmo: a etapa nova começa no commit em que a anterior foi aprovada.

### Itens

**Toda mudança**

- 2.1 Cada cenário novo ou mudado da [spec](specs/SPEC.md) é coberto de fato pelo teste que ele cita.
- 2.2 Não há nada que a spec ou o pedido não mencionem.
- 2.3 Cada teste novo falharia sem a mudança.
- 2.4 Nenhum teste foi pulado, apagado ou afrouxado, e nenhum aviso foi silenciado.
- 2.5 O documento da parte descreve o comportamento novo, e o que diverge do plano está no [DECISOES.md](DECISOES.md).
- 2.6 Cada mensagem ao usuário diz o que aconteceu e o que fazer, sem citar "o programa" na terceira pessoa.

**Se lê, edita ou junta assets**

- 2.7 Toda leitura e escrita passa por UAssetAPI, retoc ou repak.
- 2.8 Os nomes novos entram no NameMap, e o arquivo salvo é relido.
- 2.9 O pacote só é gravado depois da invariante da [§5.1](tasks/PLANO.md#51-merge-por-valor-regra-central-do-projeto).
- 2.10 Os conflitos seguem a tabela da §5.1: arquivo ou linha em comum não é conflito.
- 2.11 Os arquivos do mod original não são alterados.

**Se grava na pasta do jogo**

- 2.12 Nada é gravado antes do plano e da confirmação, nem com o jogo aberto. Na janela, a chave de um mod sem aviso nem conflito já é a confirmação ([decisão 191](DECISOES.md)).
- 2.13 Um teste faz, desfaz e compara a pasta byte a byte com a de antes.
- 2.14 Um teste falha ou para no meio, e tudo volta ao lugar.
- 2.15 `~mods_disabled` só recebe mods desativados.
- 2.16 O usuário é avisado antes de perder um arquivo de que não há outra cópia.

**Se muda uma tela**

- 2.17 Um teste sem janela aciona o que mudou e confere o que aparece. O `LayoutPartsTests` já acusa o comando, o evento ou a marca de estado que nenhum teste diz acionar. Aqui se confere se o teste com `[Triggers]` lê mesmo o efeito do clique ou a aparência da marca.

## Camada 3: com o jogo

Uma vez, antes do merge na `main`. A suíte completa troca os mods ligados do usuário e leva minutos, e por isso não roda a cada tentativa.

| # | Item | Como conferir |
|---|---|---|
| 3.1 | A suíte completa passa, sem nenhum teste pulado, e os mods do usuário voltaram ao que eram | skill `suite` |
| 3.2 | O que só aparece no jogo tem um roteiro em [TESTES_NO_JOGO.md](TESTES_NO_JOGO.md) | skill `roteiro-de-teste` |
| 3.3 | O usuário fez o teste, e o resultado está anotado | o próprio roteiro |
| 3.4 | Os testes do GitHub passaram na branch, no Linux e no Windows, e nenhum código mudou depois | [os comandos abaixo](#testes-do-github), por último, depois do OK do usuário para o merge |
| 3.5 | O revisor viu todo o código que vai para a `main` | [o comando abaixo](#nenhum-código-sem-revisão) não lista nada |

Um "não" só no 3.3 não impede o merge ([decisão 4](DECISOES.md)). O teste que falta entra nas [pendências](tasks/PLANO.md#pendências).

O 3.4 não se aplica a uma mudança só de `docs/` e de `.md`. Ele é o único que fica para depois do OK: no pedido, diga que os testes do GitHub ainda vão rodar.

### Testes do GitHub

Uma rodada gasta uns 50 minutos da cota mensal, e por isso nada os dispara sozinho. Chame-os uma vez, só depois que o usuário autorizar o merge:

```bash
gh workflow run testes.yml --ref <branch> -f titulo="$(gh pr view <branch> --json title --jq .title)"
gh run list --commit "$(git rev-parse origin/<branch>)" --event workflow_dispatch --limit 1
```

O `titulo` é o nome da rodada na lista do Actions; sem ele, a chamada é recusada. A rodada leva alguns segundos para aparecer na lista e de 8 a 14 minutos para acabar: espere em segundo plano.

- **Passaram:** junte o PR, sem perguntar de novo.
- **Falharam:** não junte. Conte ao usuário, corrija e peça o OK outra vez, porque o código já não é o que ele autorizou. Os testes só voltam a rodar depois desse OK.
- **A `main` andou e trouxe código:** traga-a para a branch e chame-os de novo. O OK continua valendo.

Se nenhum job começou, e o `gh run view <número>` fala em *spending limit*, a cota acabou. Isso não conta como "passou": conte ao usuário, e ele decide entre esperar a cota voltar e juntar sem esses testes.

### Nenhum código sem revisão

Com o commit que o revisor pôs na última resposta:

```bash
git fetch origin
git log --oneline <commit revisto>..HEAD --not origin/main -- . ':!tests' ':!docs' ':!*.md'
```

O que aparecer é código que ele não viu, e a `main` trazida para a branch só aparece se trouxe código. Quem confere e resolve é o agente que fez a mudança, sem esperar o usuário:

1. Rode o comando antes da suíte completa e de novo antes de pedir o OK do merge.
2. Se ele listar algo, peça ao revisor uma rodada só desse trecho e rode-o outra vez. A rodada conta no limite de tentativas do [AGENTS.md](../AGENTS.md#protocolo-do-loop).
3. Só peça o OK quando ele não listar nada, e diga isso no pedido.

O 3.5 não se aplica a uma mudança que não passa pela camada 2.
