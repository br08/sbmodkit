# F9: editar e juntar os mods de traje que hoje são recusados (desenho)

Em 2026-12-20, 78 dos 125 mods em pak instalados não podiam entrar num pacote novo: o programa dizia que eles dependem de arquivos de outro mod. Este é o desenho para aceitá-los, com o que foi medido nesse dia. O que já está no programa aparece em [Andamento](#andamento).

**Aceite proposto:** 75 dos 78 podem ser editados e juntados, com cada arquivo inteiro no pacote: os mesmos dados, byte a byte, e os mesmos nomes, imports e objetos. Os 3 que sobram continuam recusados, com o motivo. No jogo, um traje editado aparece como pedido.

## O que se ganha

- Todos os 78 são mods de arquivos inteiros, como malhas e texturas. Nenhum traz tabela nem show de skill.
- 60 deles têm um arquivo só. Para esses, editar não muda nada: desligar o arquivo é desligar o mod.
- **O ganho é dos outros 18**, que têm de 2 a 17 arquivos: passa a dar para tirar só uma parte. E dos merges que os incluem, como o ShorterBlackFullDress com o Herald of Goddess, que têm 13 arquivos em comum.

## Por que são recusados

Num container, um arquivo cita o outro só por um número, calculado a partir do nome. Para refazer o pacote, o retoc precisa do nome, e o programa só procura no jogo.

| O que falta | Mods | Exemplo |
|---|---|---|
| Está em outro mod instalado | 59 | 56 usam a pele do `AA_SBPR_MANDATORY_P`, do mesmo conjunto |
| O autor não incluiu: a física da malha, com o nome automático da Unreal | 16 | `CH_P_EVE_48_PhysicsAsset`, citado pelo `CH_P_EVE_48` |
| Não se descobriu o nome | 3 | os três do Universal Hair Remover, de um arquivo cada |

## A solução

1. **Vizinhos.** Ao extrair um mod, pôr ao lado dele os mods instalados que têm o que ele cita. Para um mod de um arquivo baixado, contam também os outros do mesmo arquivo.
2. **Nomes descobertos.** Para o que ninguém tem, experimentar os nomes automáticos da Unreal (`<malha>_PhysicsAsset` e `<malha>_Physics`), e os mesmos finais com o nome da pasta da malha. O nome só vale se o número que o retoc calcula para ele é o citado. O arquivo com esse nome serve só para a extração e nunca entra no pacote.
3. **A mesma conferência de hoje**, com os mesmos vizinhos ao lado na releitura. Ela também deixa de acusar diferença quando só muda a grafia de uma pasta, como `materials` e `Materials`, que o jogo não diferencia.
4. **Aviso.** O pacote continua precisando do outro mod ligado, como o original. O programa diz qual, ao gerar, ao instalar e se uma troca de perfil o desligar.

Nenhum byte é lido nem escrito à mão, e as ferramentas continuam as mesmas.

## O que foi descartado

- **Copiar os dados crus, sem conversão**, como estava no plano. O `pack-raw` do retoc não refaz o cabeçalho do container: tirado um arquivo de dois, ele continuou anunciando os dois. Corrigi-lo exigiria mexer nos bytes à mão, o que as regras do projeto proíbem.
- **Deixar o mod no lugar e cobrir só os arquivos desligados com os do jogo.** Funciona: os 120 arquivos testados saem inteiros. Mas o pacote passaria a depender do mod original ligado e de um nome que vença o dele, e a instalação teria duas formas de trabalhar. Fica como alternativa.

## Andamento

- **Feito em 2026-12-22: os vizinhos (item 1) e a releitura com eles (a primeira parte do item 3).** O programa acha os vizinhos pelos pacotes que o mod cita e o jogo não tem. Um vizinho que traz um arquivo do próprio mod com outro conteúdo fica de fora, por precaução: nada garante qual das duas cópias o retoc lê. Nos testes, ele leu sempre a do mod.
- **Medido no mesmo dia**, com os 97 mods em pak instalados: 22 passaram a sair com todos os imports com nome. Um merge de dois deles, o CakeUnveiledAlice_P com o doombie_2B_Base_OriginalProportions_P, foi gerado e conferido, com 21 arquivos inteiros. Dos 20 que continuam recusados, 19 não têm vizinho: os 3 do Universal Hair Remover e 16 que citam arquivos que nenhum mod tem. O outro é o AquaPearl_NoStockings_P, que usa a pele do vizinho e também um arquivo que ninguém tem. Esses ficam para os nomes descobertos (item 2).
- **Feito depois, no mesmo dia: os nomes descobertos (item 2).** A cópia com o nome descoberto é de uma física pequena do jogo, a `Drone_PhysicsAsset`, e só vai para a pasta da extração quando o ID dela é um dos que faltam. O nome da pasta conta por causa do BWings: a malha `CH_P_EVE_Fusion_NoAcc` usa a física `CH_P_EVE_Fusion_PhysicsAsset`.
- **Medido em seguida**, com os mesmos 97 mods: 55 não precisam de nada, 22 saem com os vizinhos e 15 com nomes descobertos. Para cada um dos 15, um pacote com todos os arquivos do mod foi gerado e passou pela conferência. Continuam recusados 5: os 3 do Universal Hair Remover, o CrimsonWingsOP_P e o doombie_2B_Materials_P. Nos cinco, a física da malha está no jogo; o que falta são de 1 a 3 arquivos de outro tipo, sem nome automático para tentar.
- **Feito depois, no mesmo dia: o aviso (item 4).** O manifesto do pacote guarda de que mods ele precisa e por quais pacotes, escolhendo o menor número deles: no merge do CakeUnveiledAlice_P com o doombie_2B_Base_OriginalProportions_P, são o doombie_2B_Materials_P e a pele BcaseHorsenSkin_P, e não os 5 addons do 2B, que repetem parte do que o primeiro traz. Ao gerar, o programa diz quais deixar ligados. Ao instalar, avisa se algum não vai estar ligado, inclusive quando é a própria instalação que o desliga; outro mod com os mesmos pacotes serve. Na troca de perfil, o aviso já existia: o programa compara os pacotes que cada mod usa, e o pacote gerado usa os mesmos que o original.
- **Feito depois, no mesmo dia: a grafia das pastas (o resto do item 3).** A conferência compara os imports sem diferenciar maiúsculas, como o jogo. O caso visto em 2026-12-20, em que o mod cita `CH_P_EVE_15/materials/CH_P_EVE_15_BB` e traz esse arquivo, e a releitura sem ele acha o `Materials` do jogo, deixa de recusar o pacote. Os nomes e os objetos continuam comparados como antes. Nenhum dos 97 mods instalados hoje traz um arquivo do jogo com outra grafia na pasta; o caso fica coberto por um teste com um mod feito para isso.
- **Conferido no jogo no mesmo dia**, pelo teste 13 de [TESTES_NO_JOGO.md](../TESTES_NO_JOGO.md). A edição do HighHeelsForPlanetDivingSuit3rdSeriesWithoutTail_p, com uma física de nome descoberto, tirou só o salto do Traje de Mergulho Planetário (3º), e o Protótipo continuou com ele. O merge do CakeUnveiledAlice_P com o SkinSuit_P, que usam a pele de dois vizinhos, deixou o Traje Resfriador e o Traje de Pele iguais aos originais.

## Como foi medido

- Com os vizinhos e os nomes descobertos, 75 mods foram extraídos, empacotados, relidos e comparados com o original: dados, nomes, imports, objetos e a lista de pacotes citados. Nenhuma diferença.
- Dos 28 números sem dono, 25 tiveram o nome descoberto.
- Nos 132 downloads, os 16 mods que mudam valores são todos aceitos hoje, e nenhum mistura valores com arquivos inteiros.
- A pasta do jogo só foi lida. O teste no jogo veio depois: é o teste 13.
