# Benchmark de Custo Computacional dos Habitats (1, 4, 8 e 16 espécies)

- Área avaliada: `64 × 64 m` (`TargetBladesPerSquareMeter = 30`, `~24.576` candidatos/passada, `2` passadas de aquecimento + `8` passadas medidas em `SampleCellRangeProgressive`).
- Otimizações ativas no `GrassDistributionSampler`: regras pré-compiladas por espécie, rejeição de inclinação por comparação direta de cosseno (`normal.y ∈ [cos(max), cos(min)]`), curvas pré-amostradas em LUT de 65 pontos (`EvaluateLut65`, zero GC) e cálculo preguiçoso de `Mathf.Acos` somente quando existe curva de inclinação não-constante.

| Espécies | Modo | `Mathf.Acos` ativo? | Candidatos | Tempo médio / passada | ns / candidato | Sobrecarga vs. Neutro (1 sp) |
|---:|---|---:|---:|---:|---:|---:|
| 1 | Neutro (sem regras) | Não (0 chamadas) | 24.576 | 34,08 ms | 1387 ns | Baseline |
| 1 | Habitat compilado (cosseno + LUT) | Não (0 chamadas) | 24.576 | 37,02 ms | 1506 ns | +8,6% |
| 1 | Habitat compilado (curva inclinação) | Sim (preguiçoso) | 24.576 | 32,33 ms | 1315 ns | -5,1% |
| 4 | Neutro (sem regras) | Não (0 chamadas) | 24.576 | 34,49 ms | 1403 ns | +1,2% |
| 4 | Habitat compilado (cosseno + LUT) | Não (0 chamadas) | 24.576 | 37,16 ms | 1512 ns | +9,0% |
| 4 | Habitat compilado (curva inclinação) | Sim (preguiçoso) | 24.576 | 38,72 ms | 1575 ns | +13,6% |
| 8 | Neutro (sem regras) | Não (0 chamadas) | 24.576 | 36,83 ms | 1499 ns | +8,1% |
| 8 | Habitat compilado (cosseno + LUT) | Não (0 chamadas) | 24.576 | 42,61 ms | 1734 ns | +25,0% |
| 8 | Habitat compilado (curva inclinação) | Sim (preguiçoso) | 24.576 | 44,75 ms | 1821 ns | +31,3% |
| 16 | Neutro (sem regras) | Não (0 chamadas) | 24.576 | 40,64 ms | 1654 ns | +19,2% |
| 16 | Habitat compilado (cosseno + LUT) | Não (0 chamadas) | 24.576 | 50,64 ms | 2060 ns | +48,6% |
| 16 | Habitat compilado (curva inclinação) | Sim (preguiçoso) | 24.576 | 58,36 ms | 2375 ns | +71,2% |
