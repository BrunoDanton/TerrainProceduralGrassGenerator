# Métricas de Deformação Multi-Interator — Sprint 11

- Cena: `CampoMultibioma.unity` (`Both9Bands`, `SmoothLod ON`, vento desligado).
- **Isolamento metodológico:** os 3 interatores (Esfera em movimento `9 m/s`, Cápsula vertical e Caixa) não possuem `MeshRenderer`, garantindo que `100%` dos pixels alterados correspondem exclusivamente à deformação da vegetação.

| Métrica | Resultado |
|---|---:|
| Interatores ativos simultâneos | `3` |
| Pixels exclusivos de vegetação deformados (`640 × 360`) | **`52.702`** (`22,87%` do quadro) |
