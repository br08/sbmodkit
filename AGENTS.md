# Regras para agentes (e para quem contribui)

As seções citadas com § são do plano, [docs/tasks/PLANO.md](docs/tasks/PLANO.md).

## Sempre

- Siga PLANO.md. Trabalhe fase a fase; não avance sem os critérios de aceite da fase atual.
- Merge é por VALOR (caminho Asset/Export/RowName/FieldPath), nunca por arquivo. Arquivo ou linha em comum não é conflito. Siga a tabela da §5.1.
- Todo merge/edição termina com a invariante anti-corrupção da §5.1; se falhar, não grave nem instale nada.
- Toda escrita de asset: adicionar FNames novos ao NameMap, salvar, verificar que o arquivo existe, recarregar, rodar `retoc verify` no pak final.
- Round-trip sem mudanças deve ser byte a byte idêntico (teste obrigatório).
- Depois de cada mudança no código, rode `dotnet build` e `dotnet test --no-build --filter "Categoria!=Integração"`.
- Se o comportamento mudou, atualize na mesma tarefa o documento da parte, em `docs/tasks/`, e, se ele diverge do plano, o [docs/DECISOES.md](docs/DECISOES.md). O README.md é em inglês e só para quem usa o programa: sem documentos internos, nem problemas do jogo ou de outros mods. O resto é em português.
- Texto que o usuário lê é escrito em inglês dentro de `Tr`, `Plural`, `Say`, `Message.Of` ou `{l:Tr}`, com a tradução em cada arquivo de `translations/`. Como escolher entre eles e as armadilhas: [docs/tasks/F10_IDIOMAS.md](docs/tasks/F10_IDIOMAS.md). O `TranslationTests` confere.
- Nome de documento `.md` em CAIXA_ALTA, com underscore entre as palavras. O `DocumentationTests` confere.
- Rascunhos e scripts de uso único ficam em `scratch/`, fora do git.
- Para ler código, ache o trecho com `grep -n` e leia só ele. Arquivo inteiro, só se for mudar boa parte dele. No `git diff`, comece por `--stat`. Isso não vale para a saída dos testes, nem para o `revisor`, que lê a mudança toda.

## Perguntar antes

- Nunca escreva, mova ou apague nada em `D:\Games\Stellar Blade` sem confirmação explícita do usuário no chat, salvo nas pastas de `.claude/pastas-seguras.txt`: essas ele já autorizou. Nelas, faça sem perguntar o que a tarefa exige, sem apagar mods (§4.2 do plano), e diga o que mudou. A lista é dele: só cresce quando ele autoriza a pergunta do hook ou a edita.
- Ferramentas em tools/ com versões fixadas em tools/versions.json; não atualize sem pedir. O mesmo vale para acrescentar um pacote NuGet.
- Merge na `main`, push direto nela, tag, push forçado e qualquer ação sem volta. O push de uma branch e o PR dela não precisam de OK, nem a [limpeza](#fluxo-de-trabalho-no-git) de depois do merge.

## Nunca

- `~mods_disabled` é exclusivamente para mods desativados. Nada mais vai para lá: nem cópias de pacotes desinstalados, nem a versão anterior de um pacote reinstalado (reinstalar não é desativar), nem cópias de segurança, nem registros. Regra imutável do usuário.
- Nunca parseie bytes de .uasset/.uexp/.ucas manualmente; use UAssetAPI, retoc ou repak.
- Não serialize EffectTable inteira para JSON; trabalhe por linha sobre o modelo de objetos.
- Arquivos extraídos do jogo nunca vão para o git.
- Não pule, apague nem afrouxe um teste, nem silencie um aviso, para a conferência passar. Corrija a causa.

## Fluxo de trabalho no git

- Uma branch por fase: `feat/f<N>-<assunto>`. Fora de uma fase, uma por alteração. Toda branch sai da `main`, nunca de outra.
- Um commit por mudança relevante, em [Conventional Commits](https://www.conventionalcommits.org/pt-br/).
- Ao concluir a fase, merge na `main` antes de começar a próxima.
- Toda branch chega à `main` por um PR, também a de documentação e a da skill `release`. Ele usa o [modelo](.github/PULL_REQUEST_TEMPLATE.md) e recebe as respostas do revisor. O push e o PR não pedem OK. O merge pede, com a camada 3 pronta, também os [testes do GitHub](docs/RUBRIC.md#testes-do-github). Antes de pedir o OK, confira você mesmo se algum código ficou [sem revisão](docs/RUBRIC.md#nenhum-código-sem-revisão) e, se ficou, chame o `revisor` de novo: o usuário não precisa abrir o PR para descobrir isso.
- Todo merge na `main` é um *squash and merge*, feito no PR: `gh pr merge <número> --squash`, com `--subject` em Conventional Commits, terminado em `(#<número>)`, e `--body` com o que mudou. Nunca `git merge` na `main`. Se ela andou, traga-a antes para a branch: o envio roda os testes do GitHub de novo. Depois, `git diff <branch> origin/main` não mostra nada, e a branch acabou: o trabalho seguinte sai da `main`.
- Um push só: ele e o PR vêm quando a mudança está pronta, depois que o `revisor` aprova ou, se a camada 2 não se aplica, depois da camada 1. Até lá, só commit: o revisor lê o que está aqui. Cada push roda todos os testes do GitHub de novo, e só vale o resultado do último commit. O que eles acusarem é corrigido de uma vez, também num push só. O hook [push.py](.claude/hooks/push.py) recusa o push antes da hora, e o que não vem num comando só dele: não o contorne.
- Os testes do GitHub rodam sozinhos em cada PR, a cada envio, e terminam num resultado só, o **Testes OK**. A regra da `main` no GitHub recusa o merge sem ele: não a contorne com `--admin` nem a afrouxe. Não interrompa uma rodada. Numa mudança só de `docs/` e de `.md`, o **Testes OK** só depende do `DocumentationTests`.
- Depois do merge, apague sem perguntar:
  - a branch, aqui (`git branch -D`) e no GitHub, quando o PR dela consta como `MERGED`, nenhum commit ficou de fora e todos os testes passaram, também os do GitHub;
  - a pasta de trabalho em `scratch/` que não serve para mais nada. Olhe antes o que há nela: se é de outra conversa, ou se tem algo que só existe ali, pergunte. Uma worktree sai com `git worktree remove`.
- Depois de um merge que mudou código, sugira ao usuário o número da próxima versão e diga por quê: o que quem usa o programa vai notar desde a última publicada, e não só neste merge. Com novidades, sobe o Y; só com correções, o Z. Se ele não notaria nada, como numa mudança só nos testes, diga isso em vez de sugerir um número. Não vale para o merge da própria versão. Quem decide lançar é ele, e só então entra a skill `release`.

## Onde está cada coisa

| Arquivo | Para quê |
|---|---|
| [docs/specs/SPEC.md](docs/specs/SPEC.md) | O que construir e por quê, com os cenários de aceite e o teste de cada um |
| [docs/tasks/PLANO.md](docs/tasks/PLANO.md) | Como construir, em fases. Ao lado dele, um documento por parte, de `F0_…` a `F11_…` |
| [docs/RUBRIC.md](docs/RUBRIC.md) | Critérios de aceite, em sim ou não |
| [docs/FALHAS.md](docs/FALHAS.md) | Tentativas em aberto e o que nenhum teste acusa |
| [docs/FALHAS_TRATADAS.md](docs/FALHAS_TRATADAS.md) | O que falhou e já foi resolvido, por parte |
| [docs/DECISOES.md](docs/DECISOES.md) | O que foi decidido e o que mudou em relação ao plano |
| [docs/TESTES_NO_JOGO.md](docs/TESTES_NO_JOGO.md) | O que só dá para conferir com o jogo aberto |

## Peso do processo

| Mudança | Como reconhecer | Onde fica o plano | Camadas da [rubrica](docs/RUBRIC.md) |
|---|---|---|---|
| Documentação | Só muda `docs/` e `.md`, e nenhum cenário da SPEC.md | Na conversa | 1, só com o `DocumentationTests` |
| Ajuste | Nenhum cenário novo ou mudado, e nada do que é de risco | Na conversa | 1 e 3 |
| De risco | Mexe no que lê, junta, confirma ou grava os mods, ou no que barra um erro sozinho: um hook, o `settings.json` ou os testes do GitHub | Na conversa | 1, 2 e 3 |
| Feature | Cria ou muda um cenário da SPEC.md | SPEC.md, e PLANO.md se tem mais de uma fase | 1, 2 e 3 |

Quem decide são [os comandos da rubrica](docs/RUBRIC.md#quando-a-camada-2-se-aplica), e não o tamanho da mudança nem o `feat` ou `fix` do commit.

## Protocolo do loop

Vale para toda mudança no código. Num ajuste sem fase, o pedido do usuário faz o papel dela.

**Antes de editar**

- Leia a fase, o [docs/FALHAS.md](docs/FALHAS.md) e, no [docs/FALHAS_TRATADAS.md](docs/FALHAS_TRATADAS.md), só a seção da parte que vai mudar.
- Numa feature, escreva primeiro os cenários na SPEC.md e procure neles o que falta: casos de borda, erros, jogo aberto, queda no meio. Pergunte ao usuário o que mudaria o plano, uma pergunta por vez.
- Escreva em uma frase o objetivo da tentativa.

**Ao editar**

- Comece por um teste que falha pelo motivo certo.
- Faça a menor mudança que resolve, uma por tentativa.

**Para avaliar**

- Rode a camada 1 da rubrica. Se ela falhar, não siga para a 2.
- Faça o commit na branch, sem push, e entregue a camada 2 ao agente `revisor`, que não viu a implementação. Da 2ª rodada em diante, passe também o último commit revisto e os "não" que reprovaram: ele só olha isso e o que mudou.
- Só um defeito reprova. As lacunas são corrigidas uma vez e conferidas pela camada 1, sem outra revisão, a não ser que a correção mude o código fora de `tests/`: aí esse trecho volta ao `revisor`. A [rubrica](docs/RUBRIC.md#o-que-reprova-e-o-que-vira-lista) separa uma coisa da outra.
- A camada 3 roda uma vez, no fim da fase.

**Se falhar**

- Registre em docs/FALHAS.md e tente de novo, sem pedir permissão. Erro de compilação ou de digitação corrigido na hora não conta como tentativa.
- Numa feature, da 2ª tentativa em diante, use um subagente novo, que recebe só a fase, os arquivos e a última falha. Um por vez: a memória do WSL não comporta dois builds.

**Pare e chame o usuário se**

- a rubrica não melhorar em 3 tentativas, ou chegar a 5 no total;
- a spec for ambígua ou se contradisser;
- o próximo passo não tiver volta, ou a resposta depender do jogo aberto.

No chat, um resumo de até 250 palavras: o que mudou, por quê e o que ainda falha. O código fica nos arquivos.

## Cada erro vira uma trava

Corrigir o agente na conversa resolve só naquele dia. Descubra primeiro onde está a falha:

- **Fez outra coisa, parou cedo ou repetiu a mesma tentativa:** mude o objetivo, a rubrica ou o registro em docs/FALHAS.md.
- **O comando não rodou, faltou permissão ou o tempo acabou:** conserte a ferramenta ou a configuração. Insistir no pedido não adianta.

Depois, ponha a trava no primeiro destes lugares em que ela couber:

1. um teste;
2. um hook em `.claude/hooks/`;
3. um item na RUBRIC.md;
4. uma regra neste arquivo.

Um procedimento que se repete vira uma skill em `.claude/skills/`, como a `suite` e a `roteiro-de-teste`.
