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
| 1.4 | Se `.claude/hooks/`, `scripts/` ou a skill `suite` ou `release` mudou, os testes de lá passam. No GitHub, eles rodam em todo PR de código | `python3 .claude/hooks/game_folder_test.py`, `python3 .claude/hooks/push_test.py`, `python3 scripts/publicar_test.py`, `python3 .claude/skills/suite/suite_test.py` ou `python3 .claude/skills/release/release_test.py` |

O 1.2 inclui o `DocumentationTests`, que confere os links, os nomes dos documentos e os testes citados na spec. Numa mudança só de documentação, basta ele: `dotnet test --filter "FullyQualifiedName~DocumentationTests"`.

## Camada 2: revisor

### Quando a camada 2 se aplica

Com a mudança já no commit, se um destes comandos lista algo, ela passa pelo revisor:

```bash
git fetch origin
git diff --stat -I'<Version>' origin/main... -- . ':!docs' ':!*.md' ':!tests' ':!scripts' ':!translations' ':!.claude/skills' ':!src/SbModKit.Core/Localization' ':!src/SbModKit.App' ':!src/SbModKit.Cli'
git diff --name-only origin/main... -- $(git grep -lE 'Confirmation|WriteGameAsync|HoldButton|Plan confirmed|IsGameRunning|(Installer|Deleter|Profiles)\.(Execute|Rollback|Install|Delete|Switch)|[Ww]orkspace\.Install\(' origin/main HEAD -- src/SbModKit.App src/SbModKit.Cli | cut -d: -f2- | sort -u)
git diff origin/main... -- docs/specs/SPEC.md | grep -E '^[+-](\*\*Cenário|- (Dado|Quando|Então)[ ,])'
```

O primeiro lista o repositório inteiro, menos os documentos, os testes, os scripts, as skills, as traduções, as telas, a linha de comando e o número da versão. Uma parte nova entra sem mexer aqui, e o que barra um erro sozinho também: os hooks, o `settings.json` e os testes do GitHub. O segundo lista, das telas e da linha de comando, os arquivos que citam uma confirmação, a gravação na pasta do jogo ou a conferência do jogo aberto. Ele procura na `main` e na branch, porque tirar uma confirmação também tira a palavra do arquivo. Quem cria um jeito novo de gravar ou de confirmar o acrescenta a essa busca. O terceiro, os cenários novos ou mudados. Diga no PR o que eles listaram. O hook do push roda estes comandos e o de [Nenhum código sem revisão](#nenhum-código-sem-revisão), como estão na `main`.

### Como ele responde

Quem responde é o agente [`revisor`](../.claude/agents/REVISOR.md), que não escreveu o código nem viu a conversa. Cada resposta cita o arquivo e a linha que a comprovam. Sem prova, a resposta é "não". O PR só é aberto depois que ele aprova, e recebe então todas as respostas, num comentário por rodada, com o commit revisto na primeira linha.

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
| 3.4 | O **Testes OK** do GitHub passou no último commit da branch | [o comando abaixo](#testes-do-github), antes de pedir o OK do merge |
| 3.5 | O revisor viu todo o código que vai para a `main` | [o comando abaixo](#nenhum-código-sem-revisão) não lista nada |

Um "não" só no 3.3 não impede o merge ([decisão 4](DECISOES.md)). O teste que falta entra nas [pendências](tasks/PLANO.md#pendências).

### Testes do GitHub

Rodam sozinhos quando o PR é aberto e a cada envio à branch, sobre o merge dela com a `main`. O **Testes OK** resume todos, e sem ele o GitHub recusa o merge. Numa mudança só de `docs/` e de `.md`, ele só depende do `DocumentationTests`, e sai em poucos minutos.

Para esperar por ele, em segundo plano, com a branch já enviada:

```bash
H=$(git rev-parse origin/<branch>)
for i in $(seq 90); do
  R=$(gh api "repos/{owner}/{repo}/commits/$H/check-runs?check_name=Testes%20OK" --jq '.check_runs[0].conclusion // empty')
  [ -n "$R" ] && break; sleep 20
done
echo "${R:-sem resultado}"
```

Os testes levam de 7 a 14 minutos. Não use `gh pr checks --watch`: entre um job e outro, ele pode achar que tudo acabou.

- **`success`:** o item 3.4 está cumprido.
- **`failure`:** veja o motivo com `gh run view <número> --log-failed`, corrija na branch e envie. Os testes rodam de novo sozinhos. Se o usuário já tinha autorizado o merge, peça o OK outra vez, porque o código já não é o que ele viu.
- **Sem resultado:** confira em `gh pr view <número>` se o PR tem conflito com a `main`. Com conflito, o GitHub não roda nada.
- **A `main` andou:** traga-a para a branch e envie. Um OK já dado continua valendo.

No merge, `--match-head-commit "$H"` garante que só entra o commit testado.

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
