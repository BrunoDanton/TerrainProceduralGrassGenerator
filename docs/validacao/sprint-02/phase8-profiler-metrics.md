# Medições da Captura — Sprint 02 (Shader Graph `M_Grass`)

- Chunks gerados: `25` | Folhas: `76.312` | Vértices: `839.432`
- Resolução por painel: `640×360` | Fade: `50–90 m` (`±4 m`) | Cor: `30–90 m` | Normais: `60%` raiz / `100%` distância
- Pixels alterados por interação do jogador (sem vs. com esfera em `r=3,5 m`): **`3.895`**

| Cenário | Tempo `Camera.Render()` (ms) |
|---|---:|
| Fase 5 — Fade desligado (vento ativo) | 22,91 |
| Fase 5 — Fade ligado (`50–90 m`, vento ativo) | 1,79 |
| Fase 5 — Câmera elevada (`Y=+75 m`, `Distance3D`) | 2,66 |
| Fase 5 — Câmera elevada (`Y=+75 m`, `HorizontalXZ`) | 1,50 |
| Fase 6 — Lit normal (`DebugMode=0`) | 1,29 |
| Fase 6 — Diagnóstico Fade/Blend (`DebugMode=2`) | 1,57 |
| Fase 6 — Diagnóstico Normais (`DebugMode=3`) | 1,51 |
| Fase 7 — Vento puro | 1,32 |
| Fase 7 — Vento + Interação (`r=3,5 m`) | 8,28 |
