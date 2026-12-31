# Relatório Visual — Sprint 12 (Rastros Temporários e Recuperação Elástica)

- Cena: `CampoMultibioma.unity` · Resolução: `960 × 540` · Vento: `desligado` (isolamento puro de rastros)
- Mapa GPU: `R16G16B16A16_SFloat` `512 × 512` (128 m × 128 m, `4,00 MiB` ping-pong)

| Etapa | Arquivo | Pixels alterados vs Repouso inicial |
|---|---|---:|
| 1. Repouso inicial | `01-rest-before.png` | 0,000% |
| 2. Passagem da esfera (objeto retirado) | `02-ball-pass-trail.png` | 3,251% |
| 3. Impactos repetidos (4 passagens) | `03-repeated-impacts-trampled.png` | 3,688% |
| 4. Recuperação intermediária (+6,0 s) | `04-mid-recovery.png` | 1,798% |
| 5. Retorno ao repouso (+50,0 s) | `05-rest-recovered.png` | 0,0000% |

![Sequência Sprint 12](sprint12-trail-recovery-sequence.png)
