# Validação — Sprint 11.1: Integridade Geométrica e Flexão Física da Vegetação

> **Objetivo:** Substituir o deslocamento por vértice (que causava estiramento elástico e folhas triangulares gigantes sob colisão) por **flexão física por folha via arco circular de comprimento constante + rotação de Rodrigues**, e corrigir dois desvios arquiteturais no controlador (dependência residual de `playerTransform` e vazamento do fallback legado quando `GlobalInteractionEnabled == false`).

---

## 1. Correções Implementadas

### 1.1. Modelo físico por folha (`GrassIndirectURP.shader` + `GrassInteractionManager.cs`)
- **Referência comum por folha (`bladeRootWS`):** todos os vértices de uma mesma folha avaliam todos os interatores na mesma raiz mundial, eliminando a divergência entre vértices esquerdo e direito (causa raiz das folhas triangulares rasgadas).
- **Ângulo limitado com saturação assintótica $C^\infty$:** $\text{influence} = 1 - e^{-\|\sum \vec{w}_k\|}$ e $\theta = \theta_{\max} \cdot \text{influence} \cdot \text{stiffness} \cdot \text{windResponse}$, impedindo deslocamentos ilimitados mesmo com múltiplos interatores ou raios grandes (`0,5–12 m`).
- **Arco circular de comprimento constante:**
  $$x(t) = \frac{L}{\theta}(1 - \cos(\theta t)), \qquad y(t) = \frac{L}{\theta}\sin(\theta t)$$
  conservando o comprimento físico $L$ da folha e mantendo a raiz estritamente imóvel (`0 mm` em $t = 0$).
- **Rotação de Rodrigues da seção transversal e da normal:** o desvio natural de curvatura Bézier, o vetor lateral `lateralWS` e a normal `bladeNormalWS` são rotacionados em torno de $\vec{a} = \text{up} \times \vec{d}_{\text{bend}}$, preservando a largura da seção ($\le 1\%$) e a norma unitária da normal para iluminação coerente.
- **LOD adaptativo de interação:** loop multi-interator desativado automaticamente além de `110 m` da câmera.

### 1.2. Parâmetros separados no Controller e Inspector (`GrassGenerationController.cs` + `TerrainGrassGeneratorEditor.cs`)
- `_interactionRadius` (padrão `1,5 m`), `_interactionStrength` (`1,0`), `_interactionMaxBendAngle` (`75°`, faixa `10°–88°`), `_interactionFalloff` (`2,0`), `_interactionRootStiffness` (`0,8`) e `_interactionCompression` (`0,15`), sincronizados via `_InteractionBendParams`.

### 1.3. Correções arquiteturais (`GrassGenerationController.cs` + `GrassRuntimeControls.cs`)
1. **Desacoplamento de `playerTransform`:** `SetPlayerInteraction(null, true)` mantém `_canInteract = true`, permitindo interatores autônomos (NPCs, veículos, objetos) mesmo sem jogador atribuído ou caso o jogador seja destruído em runtime.
2. **Isolamento de `GlobalInteractionEnabled == false`:** zera explicitamente `ActiveInteractorCount`, `_GrassInteractorCount` e `_InteractionRadius = 0` (com `_InteractionPos = DisabledInteractionPos`), impedindo o disparo do fallback legado no shader.
3. **Eliminação de sombreamento em `MaterialPropertyBlock`:** propriedades dinâmicas por quadro (`_InteractionPos`, `_InteractionRadius`, `_GrassInteractorCount`) deixaram de ser gravadas nos `LodPropertyBlocks` indiretos, garantindo que atualizações em `IndirectMaterial` cheguem imediatamente à GPU.

---

## 2. Testes Automatizados (CI 100% Verde)

| Suíte | Executados | Aprovados | Falhas | Ignorados |
|---|---:|---:|---:|---:|
| EditMode (com GPU) | 86 | **86** | 0 | 0 |
| PlayMode | 19 | **19** | 0 | 0 |
| **Total** | **105** | **105** | **0** | **0** |

Novos testes adicionados na Sprint 11.1:
- `Sprint11_1_CircularArcBend_ConservesLengthWidthRootAndNormal_AndGlobalDisable` (`EditMode`): valida `16` combinações de raios (`0,5 / 1,5 / 4,0 / 12,0 m`) × contagens (`1 / 4 / 8 / 16` interatores simultâneos), comprovando desvio de raiz `0 mm`, variação de comprimento $\le 2\%$, variação de largura $\le 1\%$, normal unitária ($|N| = 1$) e anulação total com `GlobalInteractionEnabled = false`.
- `Sprint11_1_PlayMode_InteractorsWithoutPlayer_PlayerDestroyed_AndGlobalDisable` (`PlayMode`): valida interator autônomo sem jogador, destruição do jogador em runtime sem afetar demais interatores e silenciamento completo de `_GrassInteractorCount` e `_InteractionRadius` sob `GlobalInteractionEnabled = false`.

---

## 3. Evidência Visual e Benchmark Full HD (`1920 × 1080`)

### Capturas de integridade geométrica (`CampoMultibioma`, `Both9Bands`, `playerTransform = null`)
- Raio padrão (`1,8 m`, força `1,5`): [`physical-bending-standard-radius.png`](./physical-bending-standard-radius.png)
- Stress test raio grande (`6,0 m`, força `2,5`): [`physical-bending-large-radius-6m.png`](./physical-bending-large-radius-6m.png) — folhas conservam largura e comprimento físico sem estiramento elástico ou triângulos rasgados.

### Benchmark Development Build Full HD (`CampoMultibioma`, `Both9Bands`, `SmoothLod ON`, RTX 5060, D3D12)
Relatório completo: [`devbuild-fullhd/course-summary.md`](./devbuild-fullhd/course-summary.md)

| Métrica | Resultado Sprint 11.1 |
|---|---:|
| Resolução | `1920 × 1080` |
| Estabilização inicial | `332` quadros (fila inicial `0`) |
| CPU p50 / p95 | `10,57 / 15,44 ms` (`200/200` válidas) |
| GPU p50 / p95 | **`10,34 / 13,74 ms`** (`191/200` válidas) |
| Folhas desenhadas p50 | `560.251` (`0` quadros vazios) |
| Triângulos estimados p50 | `2.059.856` |
| Draw Calls p50 | `21` |
| Memória própria máxima | **`5,44 MiB`** (`0 B` extras) |
