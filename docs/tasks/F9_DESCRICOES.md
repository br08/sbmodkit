# F9: descrições escritas por um modelo de linguagem (descartado)

> **Descartado** por decisão do usuário, em 2026-12-25. Nada do que está aqui foi programado, e nada está pendente. O desenho fica só como registro.

O item 5 da §6 do [PLANO](PLANO.md) previa mandar um grupo de mudanças, com o contexto do grafo, a um modelo de linguagem, que escreve a descrição. As descrições ficam em cache e podem ser editadas. Este é o desenho, com o que foi medido em 2026-12-22.

**Aceite proposto:**

- `sbmod describe <mod>` e o botão **Descrever** da tela **Mods** escrevem, para cada grupo do mod, um resumo de uma ou duas frases, em português, com os nomes que o jogador vê.
- Cada frase aponta as linhas da explicação em que se apoia. Uma frase que não aponta nenhuma linha, ou que aponta uma linha de outro grupo, é descartada.
- Nada sai do computador sem o pedido do usuário. Com `--dry-run`, o programa mostra exatamente o que mandaria.
- Com o mesmo mod e o mesmo jogo, abrir de novo não chama o modelo. Se o que o grupo muda for outro, a descrição antiga aparece marcada como desatualizada.
- Uma descrição editada pelo usuário não é trocada por outra sem confirmação.
- A suíte roda sem rede e sem chave.
- **No uso:** você confere as descrições dos 19 grupos do All-in-One que não são tabela velha, e nenhuma afirma algo que as mudanças não dizem.

## O que se ganha

A explicação de hoje segue o grafo e é exata, mas fala a língua das tabelas. Do primeiro grupo do All-in-One, por exemplo:

> quando o próprio escudo chega a zero, dispara BlockShieldRegenWhenShieldZero_PC: duração em segundos: 4 → 0 … em seguida, dispara RestoreNanoSuit_Condition (nova): só com Escudo abaixo de 500 …

Para decidir se quer o grupo, quem joga precisa de algo como: "Quando o escudo zera, a EVE troca para o Traje de Pele e volta ao traje de antes quando o escudo se recupera." Fazer isso com regras exigiria uma frase pronta para cada combinação de tabelas. O modelo escreve a frase, e o programa confere se ela se apoia no que foi mandado.

## O que vai ao modelo, e o que não vai

Para cada grupo:

- o título, as etiquetas e as linhas da explicação, todas, numeradas;
- as mudanças: tabela, linha, coluna, valor do jogo e valor do mod;
- os nomes em português das linhas que o jogo traduz, como `BS_102` = Traje de Pele.

Uma vez por pedido, e sempre igual: as regras de escrita e o que se sabe de cada tabela e coluna, tirado do `knowledge/tables.yaml`.

**Não vai:** caminhos do disco, nomes de pastas do usuário, o save, a lista de mods instalados nem a tabela inteira. Só as linhas que o grupo muda, como pede a regra de trabalhar por linha.

Os grupos que parecem tabela velha não vão: a explicação deles já diz isso, e o modelo poderia descrever como intencional o que é só uma versão antiga.

## A solução

1. **Um pedido por mod**, com os grupos ainda sem descrição. No All-in-One, são 19 grupos num pedido. O modelo devolve, por saída estruturada, uma lista de grupos; em cada um, as frases e as linhas da explicação que cada frase usa, ou o motivo de não ter descrito o grupo.
2. **A conferência.** Cada frase precisa apontar pelo menos uma linha da explicação do próprio grupo. Uma que não aponta é descartada. Se não sobra nenhuma, o grupo fica "não deu para descrever", com o motivo. A conferência não prova que a frase está certa, mas impede a que não se apoia em nada. A sua revisão, no aceite, cobre o resto.
3. **O cache.** Uma tabela nova no `cache.db` guarda cada descrição pela impressão digital do que foi mandado: o grupo, a versão das regras de escrita e o modelo. O mesmo grupo num download e na instalação usa a mesma descrição. Num jogo atualizado, um grupo que muda outra coisa ganha uma impressão digital nova, e a descrição antiga aparece como desatualizada até ser gerada de novo.
4. **A edição.** Na tela, cada descrição tem **Editar** e **Escrever de novo**. O texto editado fica guardado à parte e vale até você pedir outro.
5. **Onde aparece.**
   - Tela **Mods**: no cartão de cada grupo, embaixo do título, com a marca "escrita por IA, a partir das linhas abaixo". As linhas usadas ficam destacadas ao passar o mouse.
   - `sbmod diff`: a descrição guardada aparece antes das linhas, sem chamar o modelo.
   - `sbmod describe <mod> [--group N] [--again] [--dry-run]`: gera, mostra e guarda.
6. **Só com pedido.** O programa nunca chama o modelo sozinho: nem ao abrir um mod, nem ao varrer a instalação. Na primeira vez, a janela explica o que é mandado, para onde e quanto custa, antes de mandar.
7. **Nada depende da descrição.** Grupos, edição, merge, dependências e a conferência do pacote continuam iguais. A descrição só é mostrada.

## Modelo, custo e conta

- **Modelo:** o Claude Opus 5.5 (`claude-opus-5-5`), da Anthropic, pelo SDK oficial para C# (pacote NuGet `Anthropic`, com a versão fixada no `Directory.Packages.props`). O modelo fica numa configuração, para quem quiser outro.
- **Custo estimado**, pelo tamanho dos textos: as 3.650 mudanças e as explicações dos 66 grupos somam cerca de 120 mil tokens de entrada. Com a resposta e o raciocínio do modelo, descrever tudo uma vez custa em torno de US$ 1,50 no Opus 5.5 (US$ 4 por milhão de tokens de entrada e US$ 20 por milhão de saída). Depois, só os mods novos ou mudados. O Haiku 5.5 custaria alguns centavos, mas escreve com menos cuidado; a troca é decisão sua.
- **Cache de prompt:** as regras e o catálogo de tabelas vêm primeiro, iguais em todos os pedidos, e ficam em cache na Anthropic por 5 minutos. Ao descrever vários mods em seguida, essa parte custa um vigésimo do preço normal.
- **Raciocínio:** com esforço `medium`, o padrão do Opus 5.5. Se as descrições saírem boas com `low`, o custo cai.
- **Recusa:** o programa confere se o modelo recusou antes de ler a resposta. O pedido já vai com o modelo de reserva da própria API, que responde no lugar dele numa recusa. Se os dois recusarem, os grupos do pedido ficam "não deu para descrever".
- **Conta:** o programa não guarda chave nenhuma. Ele usa o que o SDK encontra: o login feito com `ant auth login`, que é o jeito mais simples, ou a variável `ANTHROPIC_API_KEY`. Sem nenhum dos dois, o botão explica como entrar e não manda nada.

## O que foi descartado

- **Um modelo local**, rodando na máquina. Com a pouca memória do WSL, só caberia um modelo pequeno, que erraria mais justo no que importa, e o programa passaria a depender de um servidor instalado à parte.
- **Descrever sozinho, ao abrir o mod.** Custaria sem pedido e mandaria dados sem você ver.
- **Um pedido por grupo.** Num mod com 19 grupos, o modelo descreveria cada um sem ver os outros, e as regras iriam 19 vezes.

## O que fica de fora

- Descrever conflitos do merge, arquivos inteiros, como trajes, e scripts do UE4SS. O que eles fazem não está nas tabelas.
- Traduzir para outras línguas.

## Como foi medido

- Em 2026-12-22, com o `sbmod diff --json` dos 13 mods ligados que trazem tabelas ou shows, e do All-in-One, que está desligado: 66 grupos, 62 sem suspeita de tabela velha, 3.650 mudanças e 27 mil caracteres de explicação. O maior grupo, a troca de traje do ESE-Shield, tem 661 mudanças.
- Os preços são os da Anthropic na mesma data. Os tokens foram estimados pelo número de caracteres, sem chamar a API.
