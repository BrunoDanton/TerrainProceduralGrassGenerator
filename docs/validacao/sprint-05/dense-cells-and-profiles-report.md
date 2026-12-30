# Contagens em Células Densas, Limites de Vértices e Paridade de Perfis — Sprint 05

- Terreno de teste: `16 × 16 m` (`256 m²`), `TargetBladesPerSquareMeter = 60` (`~15.360` folhas potenciais), `chunkSize = 16`, `maxVerticesPerChunk = 12.000` (forçando divisão automática em múltiplas submalhas válidas).
- Verificação de índices: todo índice de triângulo validado como `0 <= idx < vertexCount` em cada submalha (incluindo UInt16 e UInt32).

| Perfil | Largura × Altura | Segs | Tri/folha (Chunk / Indirect LOD 0) | Folhas solicitadas | Folhas emitidas | Truncadas | Submalhas geradas | Máx. vértices/submalha | Índices inválidos |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Mínimo (0 seg · 1 tri) | `0,025 × 0,22 m` | 0 | `1 / 1` | 15.360 | 15.360 | **0** | 4 | 11.997 | **0** |
| Prado Largo (2 segs) | `0,085 × 0,56 m` | 2 | `5 / 5` | 15.360 | 15.360 | **0** | 15 | 11.946 | **0** |
| Capim Alto (3 segs) | `0,065 × 1,15 m` | 3 | `7 / 7` | 15.360 | 15.360 | **0** | 20 | 12.000 | **0** |
| Encosta Seca (2 segs fina) | `0,030 × 0,48 m` | 2 | `5 / 5` | 15.442 | 15.442 | **0** | 15 | 11.935 | **0** |
| Relva Alpina (1 seg curta) | `0,045 × 0,28 m` | 1 | `3 / 3` | 15.488 | 15.488 | **0** | 10 | 11.984 | **0** |
| Máximo (4 segs · 9 tri · 8 folhas/tufo) | `0,100 × 1,35 m` | 4 | `9 / 9` | 15.488 | 15.488 | **0** | 25 | 11.856 | **0** |
