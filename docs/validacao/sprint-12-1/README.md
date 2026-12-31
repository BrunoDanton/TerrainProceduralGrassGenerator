# Relatório de Validação — Sprint 12.1 · Consolidação Física e Benchmark A–H (`#19`)

## 1. Resumo das Correções da Sprint 12.1

| Item da revisão | Correção implementada | Meta | Resultado medido |
|---|---|---|---|
| Independência de FPS (30–240 FPS) | Integração analítica ODE de 1ª ordem + acumulador de passo fixo a `60 Hz` (`FixedSimulationStepSeconds = 1/60 s`) eliminando drift de quantização FP16 | ≤ 5% | **Passou** (`30, 60, 120, 144, 240 FPS`, `0 B` GC) |
| Simulação pausada (`dt == 0`) | Retorno imediato em `GrassTrailMapSystem.StepSimulation` + guarda `dt <= 1e-6` no compute shader | `0` alteração / `0` dispatch | **`0` alteração, `0` dispatches** |
| Contato vertical 3D com o terreno | Heightmap `RFloat` do terreno amostrado no compute shader; distância 3D exata (`Sphere`/`Capsule`/`Box`) ao segmento `[groundY, groundY + maxGrassHeight]` | `0` rastros suspensos | **`0` rastros** a `5 m` acima do solo |
| Trajetórias em alta velocidade | Varredura contínua `prevPos → currPos` (Capsule Sweep) com proteção contra teletransporte (`> 15 m`) | `0` descontinuidades | **Contínuo** a `120 m/s @ 30 FPS`, teletransporte limpo |
| Benchmark A–H com interatores ativos | Flag `-benchmarkInteractors`, `-trailsEnabled`, `-trailsRecoveryOnly`, 7 novas colunas de telemetria de rastros no CSV e validação automática | ≤ `0,50 ms` (1 interator + rastros) | **`+0,06 ms`** sobre colisão pura (`+0,21 ms` vs referência) |
| Resoluções múltiplas & expiração | Validado `256` (`1 MiB`), `512` (`4 MiB`) e `1024` (`16 MiB`) + reset de `ActiveTrailAreaM2` ao expirar | `4 MiB` padrão / `100%` recuperação | **Confirmado** |
| Testes automatizados | `+4` testes Edit Mode dedicados (`102` Edit Mode + `22` Play Mode) | 100% | **`124/124` aprovados** (`0` falhas, `0` ignorados) |

---

## 2. Matriz de Benchmark Full HD (`A–H`)

Executado na Development Build `Builds/DevBuild/TerrainGrassFullHD.exe` em `CampoMultibioma` (`1920 × 1080`, Direct3D 12, NVIDIA GeForce RTX 5060, câmera congelada, streaming Async Burst, `100` quadros medidos por cenário, `100%` amostras GPU válidas, `790.896` folhas idênticas, `2.665.769` triângulos idênticos, `30` draw calls, fila `0/0`):

| Cenário | Interatores | Rastros | `max_inter` | `trail_dispatches` | `GPU p50 / p95` | `CPU p50 / p95` | `Wall p95` | Delta GPU p50 vs A | Validação |
|---|---:|---|---:|---:|---:|---:|---:|---:|---|
| **A** ([CSV](A-0-trails-off/course-frames.csv)) | 0 | Desligados | `0` | `0/100` | `5,41 / 5,62 ms` | `5,42 / 5,66 ms` | `5,78 ms` | Referência | VÁLIDA |
| **B** ([CSV](B-0-trails-idle/course-frames.csv)) | 0 | Ligados (ocioso) | `0` | `0/100` | `5,42 / 5,62 ms` | `5,42 / 5,70 ms` | `5,83 ms` | **`+0,01 ms`** | VÁLIDA |
| **C** ([CSV](C-1-trails-off/course-frames.csv)) | 1 | Desligados | `1` | `0/100` | `5,56 / 5,79 ms` | `5,57 / 5,81 ms` | `5,82 ms` | `+0,15 ms` | VÁLIDA |
| **D** ([CSV](D-1-trails-on/course-frames.csv)) | 1 | Ligados | `1` | `34/100` | `5,62 / 5,86 ms` | `5,65 / 5,89 ms` | `5,97 ms` | **`+0,21 ms`** (`+0,06 ms` sobre C) | VÁLIDA |
| **E** ([CSV](E-4-trails-on/course-frames.csv)) | 4 | Ligados | `4` | `36/100` | `6,08 / 6,32 ms` | `6,10 / 6,33 ms` | `6,36 ms` | `+0,67 ms` | VÁLIDA |
| **F** ([CSV](F-8-trails-on/course-frames.csv)) | 8 | Ligados | `8` | `37/100` | `6,22 / 6,40 ms` | `6,25 / 6,44 ms` | `6,52 ms` | `+0,81 ms` | VÁLIDA |
| **G** ([CSV](G-16-trails-on/course-frames.csv)) | 16 | Ligados | `16` | `45/100` | `7,49 / 7,67 ms` | `7,53 / 7,75 ms` | `7,83 ms` | `+2,08 ms` | VÁLIDA |
| **H** ([CSV](H-0-recovery-only/course-frames.csv)) | 0 | Em recuperação (`99/100`) | `0` (após f0) | `33/100` | `5,57 / 5,84 ms` | `5,59 / 5,85 ms` | `5,94 ms` | **`+0,16 ms`** | VÁLIDA |

- **Memória do mapa padrão (`512 × 512`, `R16G16B16A16_SFloat` ping-pong):** `4,00 MiB` (`trail_map_memory_mib = 4.00` registrado nos CSVs).
- **Estabilidade de 60 FPS:** `0 / 800` quadros acima de `16,67 ms` (pior `Wall p95 = 7,83 ms` com 16 interatores simultâneos + rastros ativos).

---

## 3. Novos Testes Automatizados (`124/124` aprovados)

- `Sprint12_1_FpsIndependence_30To240FpsWithin5PercentAndPauseZeroChange`
- `Sprint12_1_VerticalTerrainContact_ElevatedSphereProducesZeroTrail`
- `Sprint12_1_HighSpeedSweep_ContinuousTrailWithoutGapsAndTeleportSafe`
- `Sprint12_1_MultiResolutionTrailMap_256_512_1024_AndExpiryBoundsReset`
