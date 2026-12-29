# Campo exuberante · densidade próxima

Abra [CampoExuberante](../../Assets/Scenes/CampoExuberante.unity) e pressione Play. A cena usa o TerrainData do projeto e gera os tufos por streaming. Aguarde a fila inicial esvaziar.

Escolhi **300%**. Em relação a 100%, a parcela amarela no primeiro plano caiu de 29,69% para 4,09% e o p95 da medição sincronizada subiu 0,51 ms. A 400%, a redução adicional foi de 2,75 pontos percentuais por mais 0,57 ms no p95.

![Campo a 300%](300.png)

| Densidade e captura | Amarelo | CPU p50 / p95 (ms) | Sincronizado p50 / p95 (ms) | Folhas p50 | Triângulos p50 | Pico MiB |
|---|---:|---:|---:|---:|---:|---:|
| [100%](100.png) | 29,69% | 0,16 / 2,89 | 7,20 / 9,38 | 668.515 | 1.905.102 | 4,94 |
| [160%](160.png) | 15,55% | 0,39 / 2,63 | 7,87 / 9,90 | 682.960 | 1.990.590 | 8,96 |
| [220%](220.png) | 9,69% | 0,39 / 2,63 | 8,02 / 9,63 | 697.500 | 2.076.955 | 8,96 |
| [300%](300.png) | 4,09% | 0,42 / 2,60 | 8,56 / 9,89 | 716.870 | 2.194.228 | 8,96 |
| [400%](400.png) | 1,34% | 0,39 / 2,56 | 8,94 / 10,46 | 741.075 | 2.338.684 | 8,96 |

## Método e limites

- Unity 6000.3.9f1, Editor, URP, Direct3D 12, RTX 5060, 1280 × 720. Preset exuberante de nove faixas, alcance de 205 m, 40 folhas/m² de base, blocos de 32 m, semente 1337 e preenchimento estendido desligado.
- [900 amostras](frames.csv) em três passagens de 60 quadros por densidade. Ordem crescente, decrescente e depois 220, 100, 400, 160 e 300%. Após a carga inicial e nove quadros de aquecimento, câmera em (256, 1,6, 64), inclinada 9° para baixo, avanço de 0,125 m por quadro em +Z. Percentis por posição inteira arredondada para cima nas 180 observações.
- CPU mede a chamada Update do controlador. O intervalo sincronizado inclui essa chamada, Camera.Render e leitura de um pixel. Não equivale ao tempo isolado da GPU nem ao frame completo de um jogo. Pico inclui apenas geometria e buffers contabilizados pelo controlador. Os triângulos são estimados. A fila de streaming chegou a 16 pedidos durante o movimento a 300%.
- Amarelo é a fração de pixels com R e G acima de 130 e B abaixo de 100 no terço inferior da captura do quadro 24 da primeira passagem. A métrica depende da paleta e da iluminação. Uma máscara de geometria seria necessária para medir a área real de solo visível.
- O ensaio cobre deslocamento curto no Editor. A validação em Development Build, com outros percursos e perfil de GPU, continua pendente.
