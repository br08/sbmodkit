# Decisões e divergências em relação ao plano

Registro do que foi decidido durante a implementação e do que mudou em relação ao [PLANO.md](PLANO.md).

| # | Fase | Decisão | Motivo |
|---|---|---|---|
| 1 | F0 | **.NET 10** em vez de .NET 8 | O UAssetAPI só compila para `net10.0` desde maio de 2026, e o suporte ao .NET 8 terminou em novembro de 2026. A versão fixada do UAssetAPI também corrige a cópia profunda de arrays, da qual o merge depende. |
| 2 | F0 | Um projeto a mais, `SbModKit.Workspace` | A CLI e a interface usam a mesma orquestração. Sem ele, o código seria duplicado entre as duas. |
| 3 | F0 | Um comando a mais, `sbmod lab` | Gera os paks dos testes que dependem do jogo. Não instala nada. |
| 4 | F0 | Os testes no jogo não bloqueiam as fases | Decisão do usuário. As fases seguem com testes automatizados, e os paks e o [roteiro](TESTES-NO-JOGO.md) ficam prontos para conferência. |
| 5 | F8 | Interface em **Avalonia** | Decisão do usuário: roda no Windows e no Linux/Steam Deck. |
