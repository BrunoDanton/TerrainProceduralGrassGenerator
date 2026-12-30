# Relatório Geométrico de Curvatura e Torção — Sprint 06

- Verificação analítica via `GrassBladeDeformationUtility.EvaluateSectionDeformation` (espelho exato de `GrassIndirectURP.shader`) + validação de malhas `LOD 0`, `LOD 1` e `LOD 2` (`BuildSharedLodReferenceMesh`).

| Espécie | Curvatura | Torção máx. | Rigidez | LOD | Desloc. Raiz (m) | Norma `|N|` | Máx. `|dot(N,T)|` | Inversões de face | UV/Grad. preservados | Expansão Bounds XZ |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Prado Largo (2 segs) | `0,30` | `15°` | `0,45` | LOD 0 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,168 m` |
| Prado Largo (2 segs) | `0,30` | `15°` | `0,45` | LOD 1 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,168 m` |
| Prado Largo (2 segs) | `0,30` | `15°` | `0,45` | LOD 2 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,000 m` |
| Capim Alto (3 segs) | `0,52` | `35°` | `0,20` | LOD 0 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,625 m` |
| Capim Alto (3 segs) | `0,52` | `35°` | `0,20` | LOD 1 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,625 m` |
| Capim Alto (3 segs) | `0,52` | `35°` | `0,20` | LOD 2 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,000 m` |
| Encosta Seca (2 segs fina) | `0,28` | `20°` | `0,50` | LOD 0 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,131 m` |
| Encosta Seca (2 segs fina) | `0,28` | `20°` | `0,50` | LOD 1 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,131 m` |
| Encosta Seca (2 segs fina) | `0,28` | `20°` | `0,50` | LOD 2 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,000 m` |
| Relva Alpina (1 seg curta) | `0,12` | `5°` | `0,80` | LOD 0 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,030 m` |
| Relva Alpina (1 seg curta) | `0,12` | `5°` | `0,80` | LOD 1 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,030 m` |
| Relva Alpina (1 seg curta) | `0,12` | `5°` | `0,80` | LOD 2 | `0,0000` | `1,0000` | `0,00000` | **0** | ✅ 100% | `+0,000 m` |
