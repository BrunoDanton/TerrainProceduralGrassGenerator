# Comparativo Experimental — `CampoExuberante` (`NormalizedLegacy` vs. `WorldMeters`)

- Região avaliada: `128 × 128 m` (`X: 192–320 m`, `Z: 64–192 m`) à frente da `Main Camera`, seed `1337`, `Terrain` `1000 × 1000 m` (cena aberta em modo somente-leitura, não modificada).
- Configuração experimental `WorldMeters`: `PerlinWorldScaleMeters = 28 m`, `ClumpingWorldScaleMeters = 12 m`, mesmo limiar de ruído (`0,16`).

| Métrica | `NormalizedLegacy` (atual) | `WorldMeters` (experimental 28 m / 12 m) |
|---|---:|---:|
| Área acima do limiar de ruído | 100,0% | 94,8% |
| Clareiras naturais | 0,0% | 5,2% |
| Tufos amostrados (`128 × 128 m`) | 131.072 | 124.320 |
| Densidade média (tufos/m²) | 8,00 | 7,59 |
| Variabilidade orgânica entre 16 subtiles (desvio padrão) | 126,7 | 464,8 |
