# Roteiro de testes no jogo

Só o jogo aberto responde a estas perguntas. Cada teste diz o que instalar, o que olhar e como anotar.

**Antes de começar:** faça uma cópia do seu save. Nada aqui altera saves de propósito, mas vale a precaução.

**Para desfazer qualquer teste:** feche o jogo e apague de `~mods` só as pastas que o teste mandou copiar. Todas começam com `SBModKit`.

## 1. Qual mod vence quando dois trazem o mesmo arquivo (F0)

Este teste também confirma que o jogo carrega os paks gerados pelo SBModKit.

1. Gere os paks: `sbmod lab prioridade`. Eles saem em `out/testes-no-jogo/prioridade/`.
2. Copie as quatro pastas (`SBModKit_A`, `SBModKit_K1`, `SBModKit_K2`, `SBModKit_Z`) para `D:\Games\Stellar Blade\SB\Content\Paks\~mods\`.
3. Abra o jogo, carregue um save e leia a dica na tela de carregamento. Use uma viagem rápida para ver a tela de novo.

Todas as dicas do jogo viram uma só. A que aparecer diz qual regra vale:

| A dica fala de… | Texto | Regra |
|---|---|---|
| **Peixe** | Cada peixe tem um local e uma isca preferidos. | vence a primeira pasta em ordem alfabética |
| **Telefone** | Use o Telefone para viajar rapidamente para outros locais. | vence a última pasta |
| **Rabo de cavalo** | Você pode ajustar o comprimento do rabo de cavalo da EVE… | vence o primeiro nome de arquivo |
| **Mapa** | Abra o Mapa para ver os pedidos disponíveis nas proximidades. | vence o último nome de arquivo |
| Dicas variadas | as de sempre | o jogo não carregou os paks |

Resultado: `____________________`

### Confirmação sem instalar nada

`Eve-All-in-One-Mod_P` e `ESE-Shield_P` trazem a `EffectTable`, e só um deles está valendo hoje. O primeiro muda a duração da varredura do drone de 3,5 s para 30 s; o segundo mantém os 3,5 s.

Use a varredura e conte o tempo. Cerca de 30 s: vale o All-in-One. Cerca de 3,5 s: vale o ESE-Shield.

Resultado: `____________________`
