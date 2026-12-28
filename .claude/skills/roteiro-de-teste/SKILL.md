---
name: roteiro-de-teste
description: Escreve, refaz e confere roteiros de teste no jogo (docs/TESTES_NO_JOGO.md), seguindo nas tabelas do Stellar Blade que comando aciona a linha testada, em que zona o inimigo aparece e como cada coisa se chama em português. Use antes de escrever qualquer passo do tipo "faça tal golpe" ou "mate tal inimigo", quando pedirem um teste no jogo para um pacote ou mod, e quando o usuário contar o que viu num teste.
---

# Roteiro de teste no jogo

Quem joga é o usuário, e cada teste custa a ele uma sessão. Um passo só entra no roteiro depois de conferido nas tabelas: **o nome da linha engana**.

- Teste 6: o roteiro mandava segurar o ataque depois da Esquiva Perfeita (`JustEvade_LightAttack1_1`). As células testadas eram da continuação (`JustEvade_LightAttackCombo1_1`), que sai com outro comando.
- Teste 7: os inimigos citados só existiam na praia do começo do jogo.
- Teste 14: o Grilo Mutilador não aparece no Grande Deserto.

## O leitor de tabelas

Só lê o cache. Da raiz do projeto, compile uma vez por sessão e depois consulte com `--no-build`:

```text
T=.claude/skills/roteiro-de-teste/tabelas.cs
dotnet build $T -v q -nologo
dotnet run --no-build $T -- golpe <linha>
dotnet run --no-build $T -- inimigo <nome no Códex ou alias>
dotnet run --no-build $T -- linhas <Tabela> <texto…> [--so Coluna,Coluna]
dotnet run --no-build $T -- texto <texto…>
```

Rode no máximo duas consultas por vez: cada uma leva uns 5 s e usa perto de 750 MB. Sem o `--no-build`, duas ao mesmo tempo compilam juntas e uma falha.

`golpe` e `inimigo` mostram a tabela do **jogo**, não a do mod. O que o mod muda está em `sbmod diff <mod>`. O que esses dois não respondem está em [TABELAS.md](TABELAS.md).

## Antes de escrever

1. **O que o teste decide.** Diga a pergunta e que resultado levaria a cada resposta. Se todos os resultados levam à mesma conclusão, o teste não serve.
2. **Que linhas mudam**, pelo `sbmod diff` do pacote ou do mod.
3. **O comando de cada golpe**, com `golpe <linha>`. Leia o `COMANDO` e o `depois de`: a continuação de um golpe tem comando próprio. Veja também a `parte do dano`; se for pequena, o jogador não nota a diferença.
4. **Os inimigos**, com `inimigo <nome>`:
   - a zona tem de ser uma a que o save do usuário chega (veja os registros das sessões em [TABELAS.md](TABELAS.md));
   - variantes com o mesmo nome podem usar linhas diferentes da `CharacterDeadTable`;
   - `Equilíbrio não tem` quer dizer que não dá para medir Equilíbrio nesse inimigo.
5. **O save tem o que o teste usa**: habilidade, equipamento, traje e ponto da história. O usuário ainda não chegou ao Novo Jogo+ (em 25/12/2026): nada de Componentes Mk2 nem de inimigos que só existem nele.
6. **O efeito citado existe** na `EffectTable`: `linhas EffectTable <alias>`. Um alias que não existe não faz nada, com ou sem o mod.
7. **Uma comparação** em que a diferença tem de aparecer, como o mesmo golpe sem o pacote. "Nada aconteceu" só vale ao lado de um caso em que algo deveria acontecer.
8. **Os passos no programa**, na janela ou no `sbmod`: simule antes, sem `--confirm`, com os mods de agora, e escreva o que deve aparecer, no idioma que o usuário usa (`sbmod language` diz qual). Se algo depende de uma condição, diga o mod e o grupo exatos. O teste 8 mandava ver se um quadro aparecia "quando cabe", e ele não aparecia com nenhum mod do usuário.

Se uma dessas conferências falhar, mude o teste em vez de escrever o passo assim mesmo.

## Como escrever

Escreva no fim de `docs/TESTES_NO_JOGO.md`, com o próximo número: `## N. Assunto (F<fase>)`. Nesta ordem, só com o que o teste precisa:

- **O que o teste confere** e com que pacote, em um ou dois parágrafos.
- **Por que os passos são esses**: a tabela com golpe, linha e valor, e os inimigos, com aparência e zona pelos nomes dos acampamentos.
- **Os passos**, numerados, em blocos `Sem o pacote` e `Com o pacote`. Diga quando fechar o jogo; só se troca mod com ele fechado.
- **A tabela de respostas**, com o esperado já preenchido e uma coluna `Visto` vazia para cada condição. Embaixo dela, uma linha `Observações:` para o que ele notar fora da tabela.
- **O que cada resultado quer dizer**, inclusive o inesperado, e o que anotar nesse caso.
- **Depois do teste**: como voltar ao estado de antes (`profile use`, `rollback`) e como conferir.

Regras de texto:

- Ações pelo nome do jogo em português: Ataque Rápido, Ataque Pesado, Comando Especial, Esquiva Perfeita. O usuário joga no PC: nada de ícone de PlayStation, botão de Xbox ou tecla.
- Inimigos, habilidades e lugares pelo nome em pt-BR, com o alias entre parênteses na primeira vez. Se não achar o nome com `texto`, diga que não achou; não traduza por conta própria.
- Diga o que olhar e o que **não** contar. No teste 1, a contagem saiu errada porque o roteiro não dizia para ignorar a onda da varredura.
- Nada de "travamento" sozinho, que se confunde com engasgo: escreva "o jogo fecha ou congela" e diga que engasgo curto não conta.
- Medidas que dá para fazer a olho: pontos de Equilíbrio, colunas do escudo, presença de câmera lenta. Diferenças de décimos de segundo, não.
- O treinamento de habilidades tem energia infinita e um inimigo fixo. Quando `golpe` mostrar um `treino`, prefira-o.

O roteiro não instala nada. Trocar de perfil ou instalar um pacote mexe na pasta do jogo: siga a regra do `AGENTS.md` para ela.

## Quando o usuário contar o resultado

1. Preencha `Visto` com as palavras dele, sem arredondar para o esperado.
2. Se não bater, desconfie primeiro do roteiro: refaça as conferências acima e veja nos registros das sessões por onde ele passou.
3. Escreva o **Resultado**: a conclusão, o que ficou sem testar e a data. Se o erro era do roteiro, diga isso no próprio teste e corrija os passos.
   Se uma parte ficou para depois, anote no teste o pacote que deve continuar instalado, os mods que não devem ser religados e o preparo, como copiar o save.
4. Se a resposta muda uma decisão do projeto, registre em `docs/DECISOES.md`.
