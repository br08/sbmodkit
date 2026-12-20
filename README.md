# SBModKit

Inspeciona, edita e junta mods do Stellar Blade (PC).

Dois mods que trazem a mesma tabela não funcionam juntos: o jogo usa a tabela de um e ignora a do outro. O SBModKit compara cada mod com o jogo, valor a valor, e gera um pacote novo com o que cada um muda. Um arquivo em comum não é conflito; conflito é quando dois mods deixam o **mesmo valor** de jeitos diferentes, e aí quem decide é você.

## O que ele faz

- **Inventário** dos mods instalados (paks, LogicMods, UE4SS, CPS) e dos arquivos que mais de um traz, inclusive os de LogicMods, com qual deles vale hoje em cada arquivo e quais mods não têm efeito nenhum.
- **Downloads:** o que há em cada zip, 7z e rar baixado, antes de instalar: os mods, se já estão instalados e com que mods disputariam arquivos. Dá para comparar, editar e juntar um mod direto de dentro do arquivo.
- **Diff explicado:** o que um mod muda, em grupos com uma explicação do efeito no jogo, como "quando o escudo zera, troca o traje da EVE".
- **Citações quebradas:** aponta as mudanças que citam shows ou outros arquivos que não existem no jogo nem no mod. No merge, `--ignore-suspect` ou a caixa Ignorar as deixa de fora.
- **Edição:** uma versão do mod sem alguns grupos, ou com valores trocados. O que depende do que foi desligado sai junto.
- **Merge** valor a valor de tabelas e shows de skill, com os conflitos para decidir.
- **Conserto de células malformadas:** em alguns mods, o autor fechou uma lista antes da hora, e o jogo descarta a célula inteira; um golpe perde até o dano que ela dava. Na edição e no merge, essas células saem consertadas, e o programa mostra cada uma antes de gerar o pacote.
- **Atualização do jogo:** aponta o que num mod é só tabela velha e refaz os pacotes com as mesmas decisões.
- **Instalação** com plano, confirmação e desfazer. Os mods que saem vão para `~mods_disabled`, ganham `.disabled` no nome ou viram um zip, como você escolher.
- **Perfis:** guarda quais mods estão ligados e troca de um conjunto para outro, com volta exata.

## Regras que o programa segue

- Só escreve na pasta do jogo depois de você ver o plano e confirmar, e nada se perde. Se você escolher o zip, os originais só saem depois que ele é relido e cada arquivo confere; nos outros métodos, nenhum arquivo é apagado. Se a pasta de um mod desativado fica vazia em `~mods`, ela sai também, e volta ao desfazer. Ao desfazer uma instalação, a cópia do pacote é apagada de `~mods`, e saem as pastas que ela criou e que ficaram vazias. Se aquela versão do pacote não existe em nenhum outro lugar, o programa avisa antes e oferece guardar uma cópia. Apagar o pacote também da pasta de saída é opcional.
- `~mods_disabled` é só para mods desativados. Os registros das instalações ficam na pasta de configurações do programa.
- Os mods originais não são alterados; edição e merge geram pacotes novos.
- Todo pacote gerado é conferido antes de ser gravado: relido, comparado com o que foi pedido e verificado com o `retoc`. Se a conferência falha, nada é gravado.
- Cada pacote tem um `manifest.json` com os hashes dos mods, a versão do jogo e as suas decisões. É com ele que o pacote pode ser refeito.
- Nada extraído do jogo vai para o git; o cache fica na sua máquina.

## Problemas conhecidos

- **Nem sempre o programa sabe qual mod vale.** Quando dois mods trazem o mesmo arquivo, o jogo usa o do mod que vem primeiro em ordem alfabética, pela pasta e pelo nome do arquivo. O teste no jogo que mostrou isso usou só letras e algarismos, em mods de `~mods` com o final `_P`. Nos outros casos, o programa diz que não dá para saber qual vale, e por quê: nomes que diferem num `_`, num acento ou em outro caractere especial; uma pasta cujo nome é o começo do de outra; paks com número antes do `_P`, sem o `_P` ou sem container; mods de `LogicMods`; e arquivos que ficam no `.pak`, fora do container. Para resolver, falta fazer o teste 11 do [roteiro](docs/TESTES-NO-JOGO.md), que mede esses casos no jogo. Os detalhes estão em [F0-FERRAMENTAS.md](docs/F0-FERRAMENTAS.md).
- **Câmera lenta na morte das VIP Guard.** No teste 3 do [roteiro](docs/TESTES-NO-JOGO.md), com o RemoveSlowMotion e o DeadEnemy juntos num pacote, as guerreiras que a EVE enfrenta depois dos créditos do final em que se une ao Adam morreram com câmera lenta pela espada, em pé, embora o pacote dê a essa morte o mesmo show sem câmera lenta que dá à dos outros inimigos. A causa ainda não se sabe; o teste será refeito quando o save chegar de novo a essa luta.

## Requisitos

- Windows, ou Linux/WSL com acesso à pasta do jogo.
- [.NET 10 SDK](https://dotnet.microsoft.com/download) para compilar.
- As ferramentas em `tools/`, nas versões e com os hashes de [tools/versions.json](tools/versions.json): `retoc.exe` 0.1.5, `repak.exe` 0.2.3, `oo2core_9_win64.dll` e `StellarBlade.usmap`. Todas vêm na pasta `tools` do StellarTool 0.6.10. Os binários não vão para o git.

## Compilar e testar

```text
git submodule update --init
dotnet build
dotnet test --filter "Categoria!=Integração"
dotnet test
```

O terceiro comando roda os testes que não precisam do jogo. O último roda todos; os de integração usam o jogo instalado e as ferramentas, com cache próprio em `cache/testes`, e só leem a pasta do jogo.

## Linha de comando

```text
dotnet run --project src/SbModKit.Cli -- <comando>
```

| Comando | O que faz |
|---|---|
| `scan` | Inventário dos mods, dos arquivos que mais de um traz e de qual deles vale hoje; aponta os mods sem efeito nenhum. |
| `downloads [arquivo]` | O que há nos arquivos baixados, com o motivo de cada um que não deu para ler; ou os mods de um deles, com os assets de cada um. |
| `diff <mod>` | O que um mod muda, em grupos explicados. Aqui e nos comandos seguintes, o mod pode ser o caminho de um zip, 7z, rar ou `.utoc` que não está instalado; de um arquivo com vários, `Cores.zip/Azul_P` escolhe um. |
| `conflicts [mods…]` | O que os mods disputam, qual vale hoje e o que um merge juntaria sozinho. Inclui os de LogicMods, que só são comparados pelo conteúdo. |
| `edit <mod> --off <grupo> --set <entrada=valor>` | Gera uma versão do mod sem alguns grupos ou com valores trocados. Sem nenhum dos dois, gera o mod só com as células malformadas consertadas. |
| `merge <mods…>` | Junta os mods num pacote, `00_Merged_P` se `--out` não der outro nome; os conflitos são decididos num `res.json` ou com `--prefer`; `--ignore-suspect <mod>` deixa de fora as mudanças suspeitas de um mod. Aqui e no `edit`, `--keep-broken-json` copia as células malformadas como estão. |
| `rebase [pacote]` | Lista os pacotes que precisam ser refeitos ou refaz um para a versão atual do jogo. |
| `install <pacote>` | Mostra o plano e, confirmado, instala. `--disable-method move\|rename\|zip` diz como os mods que saem deixam de valer (padrão: `move`). |
| `rollback [pacote]` | Lista as instalações feitas ou desfaz a mais recente de um pacote; também aceita o caminho do registro. |
| `profile` | Lista os perfis e o que cada troca faria. `save <nome>` guarda os mods ligados agora, `use <nome>` mostra o plano e, confirmado, troca, e `undo` desfaz a última troca; `rename` e `delete` só mexem no perfil. |
| `vanilla build` | Extrai as tabelas do jogo para o cache. |
| `lab prioridade` | Gera os paks do teste de prioridade. |
| `lab ordem` | Gera os paks e o script do teste de qual mod vale nos casos que o de prioridade não cobriu. |
| `lab copias` | Gera o pak do teste de qual cópia o jogo lê, a do `.ucas` ou a do `.pak`. |
| `lab dependencia` | Gera um mod que mostra, na tela Mods, o quadro **Isso também desfaz**. Não é para instalar. |

`sbmod <comando> --help` mostra as opções. A pasta do jogo é detectada; `--game`, `SBMODKIT_GAME` ou o `settings.json` a informam.

## Interface

```text
dotnet run --project src/SbModKit.App
```

Telas de mods, downloads, arquivos em comum, merge, pacotes e perfis, com a mesma confirmação antes de instalar. Veja [docs/F8-INTERFACE.md](docs/F8-INTERFACE.md).

## Documentação

| Documento | Assunto |
|---|---|
| [PLANO.md](docs/PLANO.md) | O plano: objetivo, fundamentos, arquitetura e fases |
| [DECISOES.md](docs/DECISOES.md) | O que foi decidido durante a implementação e o que mudou em relação ao plano |
| [F0-FERRAMENTAS.md](docs/F0-FERRAMENTAS.md) | Ferramentas, round-trip e o teste de prioridade |
| [F1-INVENTARIO.md](docs/F1-INVENTARIO.md) | Inventário e matriz de sobreposição |
| [F2-DIFF.md](docs/F2-DIFF.md) | Diff valor a valor |
| [F3-EXPLICACAO.md](docs/F3-EXPLICACAO.md) | Grupos e explicações |
| [F4-EDICAO.md](docs/F4-EDICAO.md) | Edição de um mod |
| [F5-MERGE.md](docs/F5-MERGE.md) | Merge e conflitos |
| [F6-SHOWS.md](docs/F6-SHOWS.md) | Shows de skill |
| [F7-ATUALIZACAO.md](docs/F7-ATUALIZACAO.md) | O que fazer quando o jogo é atualizado |
| [F8-INTERFACE.md](docs/F8-INTERFACE.md) | A interface |
| [F9-DOWNLOADS.md](docs/F9-DOWNLOADS.md) | O que há nos arquivos baixados, antes de instalar |
| [F9-PERFIS.md](docs/F9-PERFIS.md) | Perfis de mods: como usar e as regras da troca |
| [TESTES-NO-JOGO.md](docs/TESTES-NO-JOGO.md) | O que só dá para conferir com o jogo aberto |

## Estrutura

| Projeto | Papel |
|---|---|
| `SbModKit.Core` | Modelo de domínio: caminhos de valor, mudanças, manifesto |
| `SbModKit.Toolchain` | `retoc`, `repak` e UAssetAPI; nada de bytes de asset lidos à mão |
| `SbModKit.Scanner` | Inventário da instalação e dos arquivos baixados |
| `SbModKit.Cache` | Cache local em SQLite |
| `SbModKit.Diff` | Comparação valor a valor |
| `SbModKit.Knowledge` | Grupos, explicações e citações entre tabelas, a partir de [knowledge/](knowledge) |
| `SbModKit.Edit` | Aplicação das mudanças e conferência dos pacotes |
| `SbModKit.Merge` | Merge e conflitos |
| `SbModKit.Install` | Instalação, perfis e desfazer |
| `SbModKit.Workspace` | Junta tudo; é o que a CLI e a interface usam |
| `SbModKit.Cli`, `SbModKit.App` | Linha de comando e interface |

O UAssetAPI fica em `external/UAssetAPI`, como submódulo numa versão fixada.
