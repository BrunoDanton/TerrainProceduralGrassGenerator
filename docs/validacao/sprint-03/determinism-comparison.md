# Comparativo Determinístico e de Máscara — Sprint 03

- Terreno de teste: `64 × 64 m`, seed fixa `1337`, 2 espécies (`Prado` e `Seca`), `WorldMeters` (`Perlin = 18 m`, `Voronoi = 10 m`).
- Total de tufos amostrados (`chunkSize = 16`): **`7.745`**

| Comparação | Divergências em `(CellX, CellZ, Attempt, Pos, Species, Yaw, Scale)` |
|---|---:|
| Geração normal (`16 m`) vs. ordem inversa (`16 m`) | **0** |
| Mudança de tamanho do chunk (`16 m` → `32 m`) | **0** |
| Mudança de tamanho do chunk (`16 m` → `8 m`) | **0** |
| Plantas dentro da clareira com máscara zero | **0** |

## Contagem por quartil na faixa de gradiente (`0 → 1`)
| Quartil X | Faixa da máscara | Tufos amostrados |
|---|---|---:|
| Q0 (0–25%) | `0,00 – 0,25` | 172 |
| Q1 (25–50%) | `0,25 – 0,50` | 539 |
| Q2 (50–75%) | `0,50 – 0,75` | 826 |
| Q3 (75–100%) | `0,75 – 1,00` | 1.100 |
