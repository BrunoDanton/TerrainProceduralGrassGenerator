# Validação Temporal de Popping (6 Cenários · Smooth OFF vs. Smooth ON) — Sprint 07.1

- Vento desligado (`_WindStrength = 0`), iluminação constante (`UnlitFinalColor`), `Compact16Bytes`.
- Indicadores separados: `BladeCountChanges` (mudanças legítimas de contagem), `LodTransitions` (trocas efetivas de faixa), `LodOscillations` (alternâncias repetidas `A -> B -> A`), `UnexpectedRootLoss` (quadros vazios ou quedas abruptas > 40% em 1 quadro) e `TemporalPixelDelta` (média/máx. quadro-a-quadro em Smooth OFF vs. Smooth ON).

| Cenário | Modo | Quadros | `TemporalPixelDelta` (méd. / máx.) | `BladeCountChanges` | `LodTransitions` | `LodOscillations` | `UnexpectedRootLoss` |
|---|---|---:|---:|---:|---:|---:|---:|
| Câmera lenta (0,5 m/s) | Smooth OFF | 10 | `0,044%` / `0,068%` | `0` | `0` | `0` | `0` |
| Câmera lenta (0,5 m/s) | Smooth ON | 10 | `0,043%` / `0,068%` | `0` | `0` | `0` | `0` |
| Câmera caminhada/corrida (5 m/s) | Smooth OFF | 10 | `0,236%` / `0,259%` | `0` | `0` | `0` | `0` |
| Câmera caminhada/corrida (5 m/s) | Smooth ON | 10 | `0,234%` / `0,259%` | `0` | `0` | `0` | `0` |
| Câmera veículo (30 m/s) | Smooth OFF | 10 | `0,282%` / `0,386%` | `4` | `1` | `0` | `0` |
| Câmera veículo (30 m/s) | Smooth ON | 10 | `0,280%` / `0,386%` | `3` | `0` | `0` | `0` |
| Câmera elevada (y + 28 m) | Smooth OFF | 8 | `0,044%` / `0,052%` | `0` | `0` | `0` | `0` |
| Câmera elevada (y + 28 m) | Smooth ON | 8 | `0,034%` / `0,042%` | `0` | `0` | `0` | `0` |
| Ida e volta na fronteira (±2 m) | Smooth OFF | 12 | `0,389%` / `0,518%` | `0` | `1` | `0` | `0` |
| Ida e volta na fronteira (±2 m) | Smooth ON | 12 | `0,389%` / `0,507%` | `0` | `0` | `0` | `0` |
| Parada na fronteira (45 m) | Smooth OFF | 10 | `0,000%` / `0,000%` | `0` | `0` | `0` | `0` |
| Parada na fronteira (45 m) | Smooth ON | 10 | `0,000%` / `0,000%` | `0` | `0` | `0` | `0` |
