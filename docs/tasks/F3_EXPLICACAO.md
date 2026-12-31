# F3: grupos e explicação

`sbmod diff <mod>` junta as mudanças em grupos e diz o que cada um faz. O grupo é a unidade que se liga ou desliga na edição (F4).

```text
sbmod diff all-in-one                  grupos, com a explicação resumida
sbmod diff all-in-one --group 1        tudo sobre um grupo, pelo número
sbmod diff all-in-one --group traje    ou por um trecho do título
sbmod diff all-in-one --raw            uma linha por mudança, sem agrupar
sbmod diff all-in-one --json           para scripts; traz mudanças e grupos
```

Exemplo, abreviado:

```text
1 Troca de traje quando o escudo quebra  Traje, Combate
  9 linhas novas, 18 valores mudados em 5 linhas
    quando o próprio escudo chega a zero, dispara: BlockShieldRegenWhenShieldZero_PC
      no jogo, em: CharacterTable/Player (e mais 1)
      duração em segundos: 4 → 0
      em seguida, dispara:
        - ShieldRecover_PC
        + BreakFX
          toca: Common/Result_ChangeCloth_FX
          dura: 1.5 s
        + P_Eve_BrokenNanoSuit
          equipa: BS_102 (Traje de Pele)
```

A primeira linha da cadeia é algo que o próprio jogo aciona, mesmo que esteja numa tabela em que o mod não mexe. O que vem recuado é consequência dela.

A explicação é uma árvore (`OutlineNode`), e não um texto: cada nó tem uma chave, o valor antes e depois e o que está dentro dele. A CLI a escreve como acima, a janela a mostra com nós que abrem e fecham, e o `--json` a traz inteira. `+` é o que o mod acrescenta, e `-` o que ele tira.

Quando não há uma cadeia, os valores aparecem de um destes dois jeitos:

- **Poucas linhas com muitas colunas:** linha a linha, com as colunas de cada uma.
- **Muitas linhas com as mesmas colunas:** coluna a coluna. Cada troca diz em quantas linhas acontece, como `False → True (218 linhas)`, e dentro dela estão os nomes.

## Como as mudanças são agrupadas

1. **Dependência.** Se uma linha mudada cita outra linha mudada, as duas ficam juntas. Só verificar se um efeito está ativo não conta, a menos que a linha citada seja nova: nesse caso, desligar uma quebraria a outra.
2. **Mesmo elemento.** O mesmo item de array mexido em várias linhas, como `[Alias=BurstGauge]` em 17 golpes, forma o próprio grupo.
3. **Nome conhecido.** Mudanças reconhecidas por `knowledge/groups.yaml` ficam juntas e ganham um título próprio.
4. **Semelhança.** O resto é juntado pela mesma troca de texto, pelas mesmas colunas com os mesmos valores ou pela família do nome (`Gear_AttackSpeed_1`, `Gear_AttackSpeed_2`…).

Linhas que o jogo tem e o mod não tem vão para um grupo separado, no fim: quase sempre são tabela velha.

## De onde vêm os textos

Nada aqui veio de documentação do jogo. O que aparece na explicação foi deduzido dos nomes e dos valores das tabelas, e pode estar errado. Tudo fica em arquivos que dá para corrigir sem mexer no código. Os textos deles são em inglês, e a tradução está em `translations/` ([F10_IDIOMAS.md](F10_IDIOMAS.md)):

| Arquivo | O que diz |
|---|---|
| `knowledge/tables.yaml` | o que é cada tabela, cada coluna e alguns valores |
| `knowledge/references.yaml` | quais colunas citam linhas de quais tabelas |
| `knowledge/groups.yaml` | títulos para mudanças que já apareceram em mods reais |
| `knowledge/moves.yaml` | o nome, no jogo, do golpe de cada linha, que **Juntar Mods** mostra nos conflitos. Só entram nomes que estão nos textos do jogo |
| `knowledge/tags.yaml` | padrões de nome que viram etiquetas: Traje, Combate, SlowMo… |

Os nomes entre parênteses, como "Traje de Pele", são os que o jogo mostra no idioma escolhido. O programa os lê da instalação do usuário e os guarda no cache local. Se não conseguir, a explicação sai só com os nomes internos.

Quando um grupo aparecer com um título ruim, basta acrescentar uma entrada em `groups.yaml`, em inglês, e a tradução dela.

## Quem cita quem

O programa levanta as citações entre todas as tabelas do jogo e guarda o resultado no cache: 173 mil, na versão atual. Isso acontece uma vez por build, em `sbmod vanilla build` ou no primeiro `diff`, e leva cerca de 14 s usando 1,4 GB de memória. Depois disso, a explicação soma menos de meio segundo ao diff.

## Limites

- O que um efeito faz só é descrito para a `EffectTable`. Nas outras tabelas, uma linha nova aparece com os campos preenchidos, sem interpretação.
- A explicação diz o que está nas tabelas, e não o que o jogo faz com elas. Uma mecânica escrita em Blueprint ou no executável não aparece.
