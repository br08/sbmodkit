---
name: suite
description: Roda a suíte completa do SBModKit, com os testes que usam o jogo. Troca para o perfil Testes, roda tudo, diz que mod faltou se algo for pulado e devolve os mods do usuário. Use quando pedirem para rodar a suíte, a suíte completa, todos os testes ou só os que foram pulados.
---

# Suíte completa

A suíte só roda inteira com os mods do perfil `Testes` ligados. O trabalho termina quando todos os testes passaram, nenhum foi pulado e `~mods` voltou a ser o que era.

**As duas trocas de perfil gravam em `~mods` e `~mods_disabled`.** Se as duas pastas estão em `.claude/pastas-seguras.txt`, o usuário já autorizou: faça a ida, os testes e a volta sem perguntar. Se falta alguma, pedir a suíte não autoriza as trocas: cada uma só acontece depois que ele vê o plano e confirma no chat.

Se bastarem os testes que não usam o jogo, não troque nada: `dotnet test --filter "Categoria!=Integração"`.

## Antes

1. Trabalhe na pasta principal do repositório. Numa worktree faltam `tools/` e o cache, e os testes do jogo seriam pulados.
2. Compile com `dotnet build`. Se falhar, pare aqui, antes de mexer nos mods.
3. Veja se o jogo está fechado: `tasklist.exe | grep -i SB-Win64-Shipping` não pode achar nada. Procure esse nome inteiro, porque `SB` sozinho também acha o `SbModKit.exe`. Se a janela do SBModKit estiver aberta, avise que ela mostra o conjunto antigo até ser recarregada.

Nos comandos abaixo, `sbmod` é `dotnet src/SbModKit.Cli/bin/Debug/net10.0/sbmod.dll`, sempre com `</dev/null`, e `$T` é uma pasta no scratchpad da sessão.

## Ida

1. `sbmod profile` diz qual é o conjunto de agora. Guarde o nome, porque é para ele que se volta:
   - Se `Testes` já é o de agora, não há troca: vá para os testes, e no fim não há volta.
   - Se outro perfil "é o de agora", sem "com diferenças", o nome é o dele.
   - Em qualquer outro caso, o conjunto não está guardado. Guarde-o com `sbmod profile save "Antes dos testes AAAA-MM-DD"`, que não mexe no jogo. Se o nome já existir, acrescente a hora; nunca use `--replace`.
   - Se não houver perfil `Testes`, pare e diga isso.
2. `sbmod scan --json > $T/antes.json`
3. `sbmod profile use Testes` mostra o plano e o código, sem trocar (a saída 2 é esperada). Diga ao usuário quantos saem e quantos entram, e que depois haverá a volta para o perfil anterior. Sem as pastas na lista, mostre os mods que saem e os que entram e espere a confirmação. Os mods que "não estão mais em ~mods" são esperados: nenhum teste os usa.
4. Repita com `--confirm <código>`. Se o código for recusado, os mods mudaram depois do plano: recomece a ida do passo 1.

## Testes

Rode em segundo plano, numa vez só. Leva uns 6 minutos, e dividir em partes não encurta. Enquanto isso, não compile nada: a memória do WSL é pouca.

```bash
dotnet test --no-build --logger "trx;LogFileName=suite.trx" --results-directory $T > $T/suite.log 2>&1
python3 .claude/skills/suite/conferir.py testes $T/suite.trx
```

- **Pulados:** diga o nome do mod que falta e onde ele está (`~mods_disabled`, LogicMods ou um zip dos downloads), e não só a contagem. O `QuickSprintAnywhere` fica em LogicMods, fora dos perfis, e precisa estar ligado. Um mod de `~mods` que um teste exige deve entrar no perfil `Testes`; proponha isso ao usuário.
- **Falhas:** mostre a mensagem de cada uma. Se investigar exigir os mods de teste, pergunte se pode deixar o perfil `Testes` ligado enquanto isso; se não, faça a volta primeiro.
- **Só os que faltaram:** se a suíte já rodou neste mesmo código e só alguns testes foram pulados ou falharam, rode só esses, com a mesma ida e volta, e some os resultados. Se o código mudou desde então, rode a suíte inteira.

```bash
dotnet test --no-build --filter "FullyQualifiedName~Classe.Teste|FullyQualifiedName~Outra.Teste" --logger "trx;LogFileName=faltaram.trx" --results-directory $T > $T/faltaram.log 2>&1
python3 .claude/skills/suite/conferir.py testes $T/faltaram.trx
```

## Volta

Faça a volta mesmo que a suíte tenha falhado ou sido interrompida.

1. Veja de novo se o jogo está fechado. Com ele aberto, o `sbmod` recusa a troca mesmo com o código certo: peça ao usuário para fechar e espere.
2. `sbmod profile use "<perfil anterior>"`, com o plano e o `--confirm`, como na ida. O plano deve ser o inverso do da ida; se não for, alguém mexeu nos mods durante os testes: mostre a diferença e pergunte, mesmo com as pastas na lista. Não use `profile undo`: se o usuário ligou ou desligou um mod nesse meio-tempo, é essa mudança que ele desfaria.
3. Confira que tudo voltou:

```bash
sbmod scan --json > $T/depois.json
python3 .claude/skills/suite/conferir.py mods $T/antes.json $T/depois.json
```

## No fim

Diga quantos testes passaram de quantos, o que foi pulado e por quê, e que os mods voltaram ao perfil anterior. Se a volta não aconteceu, comece por isso: o jogo está com os mods de teste.
