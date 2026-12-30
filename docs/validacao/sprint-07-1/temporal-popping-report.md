# Validação Temporal de Popping (6 Cenários) — Sprint 07.1

- Vento desligado (`_WindStrength = 0`), iluminação constante (`UnlitFinalColor`), `Compact16Bytes`, `SmoothLod ON`.

| Cenário | Quadros | Diferença média quadro-a-quadro | Diferença máx. | Quadros 0 folhas | Oscilações de LOD |
|---|---:|---:|---:|---:|---:|
| Câmera lenta (0,5 m/s) | 10 | `0,043%` | `0,068%` | `0` | `0` |
| Câmera caminhada/corrida (5 m/s) | 10 | `0,236%` | `0,259%` | `0` | `0` |
| Câmera veículo (30 m/s) | 10 | `0,280%` | `0,386%` | `0` | `3` |
| Câmera elevada (y + 28 m) | 8 | `0,034%` | `0,042%` | `0` | `0` |
| Ida e volta na fronteira | 12 | `0,497%` | `0,705%` | `0` | `3` |
| Parada na fronteira (45 m) | 10 | `0,000%` | `0,000%` | `0` | `0` |
