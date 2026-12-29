---
name: suite
description: Roda a suíte completa do SBModKit em partes, primeiro os testes que não usam o jogo e depois, com o perfil Testes ligado, os que usam. Diz que mod faltou se algo for pulado e devolve os mods do usuário. Use quando pedirem para rodar a suíte, a suíte completa, todos os testes ou só os que foram pulados.
---

# Suíte completa

Os testes que usam o jogo só rodam todos com os mods do perfil `Testes` ligados; os outros não dependem dos mods. Por isso a ordem é: sem o jogo, ida, com o jogo, volta. O trabalho termina quando todos os testes passaram, nenhum foi pulado e `~mods` voltou a ser o que era.

**As duas trocas de perfil gravam em `~mods` e `~mods_disabled`.** Se as duas pastas estão em `.claude/pastas-seguras.txt`, o usuário já autorizou: faça a ida, os testes e a volta sem perguntar. Se falta alguma, pedir a suíte não autoriza as trocas: cada uma só acontece depois que ele vê o plano e confirma no chat.

Se bastarem os testes que não usam o jogo, não troque nada: compile e faça só a seção **Sem o jogo**.

## Antes

1. Trabalhe na pasta principal do repositório. Numa worktree faltam `tools/` e o cache, e os testes do jogo seriam pulados.
2. Compile com `dotnet build`. Se falhar, pare aqui, antes de mexer nos mods.
3. Veja se o jogo está fechado: `tasklist.exe | grep -i SB-Win64-Shipping` não pode achar nada. Procure esse nome inteiro, porque `SB` sozinho também acha o `SbModKit.exe`. Se a janela do SBModKit estiver aberta, avise que ela mostra o conjunto antigo até ser recarregada.

Nos comandos abaixo, `sbmod` é `SBMODKIT_LANGUAGE=pt-BR dotnet src/SbModKit.Cli/bin/Debug/net10.0/sbmod.dll`, sempre com `</dev/null`, e `$T` é uma pasta vazia no scratchpad da sessão.

O `rodar.py` divide os testes em processos simultâneos. O `conferir.py` soma as partes e vê se algum método de teste ficou de fora. Com tudo certo, os dois saem com 0. Rode-os em segundo plano e, enquanto isso, não compile nada: a memória do WSL é pouca.

## Sem o jogo

Leva cerca de 1 minuto.

```bash
python3 .claude/skills/suite/rodar.py sem-jogo $T
python3 .claude/skills/suite/conferir.py testes $T/*.trx -trait- "Categoria=Integração"
```

Se algum falhar, mostre a mensagem e pare aqui, antes de mexer nos mods: com o código corrigido, a suíte inteira roda de novo.

## Ida

1. `sbmod profile` diz qual é o conjunto de agora. Guarde o nome, porque é para ele que se volta:
   - Se `Testes` já é o de agora, mesmo "com diferenças", os mods ligados já são os dele, e não há troca: vá para **Com o jogo**, e no fim não há volta.
   - Se outro perfil "é o de agora", sem "com diferenças", o nome é o dele.
   - Em qualquer outro caso, o conjunto não está guardado. Guarde-o com `sbmod profile save "Antes dos testes AAAA-MM-DD"`, que não mexe no jogo. Se o nome já existir, acrescente a hora; nunca use `--replace`.
   - Se não houver perfil `Testes`, pare e diga isso.
2. `sbmod scan --json > $T/antes.json`
3. `sbmod profile use Testes` mostra o plano e o código, sem trocar (a saída 2 é esperada). Diga ao usuário quantos saem e quantos entram, e que depois haverá a volta para o perfil anterior. Sem as pastas na lista, mostre os mods que saem e os que entram e espere a confirmação. Os mods que "não estão mais em ~mods" são esperados: nenhum teste os usa.
4. Repita com `--confirm <código>`. Se o código for recusado, os mods mudaram depois do plano: recomece a ida do passo 1.
5. `sbmod scan --json > $T/ida.json`, para a volta saber se alguém mexeu nos mods durante os testes.

## Com o jogo

Leva cerca de 5 minutos.

```bash
python3 .claude/skills/suite/rodar.py com-jogo $T
python3 .claude/skills/suite/conferir.py testes $T/*.trx
```

- **Pulados:** diga o nome do mod que falta e onde ele está (`~mods_disabled`, LogicMods ou um zip dos downloads), e não só a contagem. O `QuickSprintAnywhere` fica em LogicMods, fora dos perfis, e precisa estar ligado. Um mod de `~mods` que um teste exige deve entrar no perfil `Testes`; proponha isso ao usuário.
- **Falhas:** mostre a mensagem de cada uma. `Cannot allocate memory` é falta de memória no WSL, não erro do código: rode de novo só esses testes. Se investigar exigir os mods de teste, pergunte se pode deixar o perfil `Testes` ligado enquanto isso; se não, faça a volta primeiro.
- **Métodos que não rodaram:** a parte deles caiu antes de terminar. O motivo está no `.log` dela, em `$T`; se ela saiu com -9, o WSL ficou sem memória.
- **Só os que faltaram:** se a suíte já rodou neste mesmo código e só alguns testes foram pulados ou falharam, rode só esses, com a mesma ida e volta, e some com os `.trx` dela: de cada método, vale a última execução. Se o código mudou desde então, rode a suíte inteira.

```bash
dotnet tests/SbModKit.Tests/bin/Debug/net10.0/SbModKit.Tests.dll -method "SbModKit.Tests.Workspace.Classe.Teste" -method "SbModKit.Tests.Workspace.Outra.Teste" -trx $T/faltaram.trx > $T/faltaram.log 2>&1
python3 .claude/skills/suite/conferir.py testes $T/*.trx
```

## Volta

Faça a volta mesmo que a suíte tenha falhado ou sido interrompida.

1. Veja de novo se o jogo está fechado. Com ele aberto, o `sbmod` recusa a troca mesmo com o código certo: peça ao usuário para fechar e espere.
2. Veja se alguém mexeu nos mods durante os testes. Se algo mudou, mostre o que foi e pergunte, mesmo com as pastas na lista:

```bash
sbmod scan --json > $T/volta.json
python3 .claude/skills/suite/conferir.py mods $T/ida.json $T/volta.json
```

3. `sbmod profile use "<perfil anterior>"`, com o plano e o `--confirm`, como na ida. O aviso de que o conjunto de agora não está guardado é esperado. Não use `profile undo`: se o usuário ligou ou desligou um mod nesse meio-tempo, é essa mudança que ele desfaria.
4. Confira que tudo voltou:

```bash
sbmod scan --json > $T/depois.json
python3 .claude/skills/suite/conferir.py mods $T/antes.json $T/depois.json
```

## No fim

Diga quantos testes passaram de quantos, o que foi pulado e por quê, e que os mods voltaram ao perfil anterior ou, se não houve troca, que já eram os do `Testes` e continuam assim. Se a volta não aconteceu, comece por isso: o jogo está com os mods de teste.
