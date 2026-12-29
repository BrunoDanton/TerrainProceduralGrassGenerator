using UnityEngine;
using System.Collections.Generic;

/// <summary>
/// Responsável pelo processamento, leitura e extração de dados matemáticos e texturas do componente Terrain.
/// Separa a validação de camadas autorizadas (CanGenerateGrass) da composição de cor do solo (SampleTerrainColor).
/// </summary>
public class TerrainDataProcessor
{
    private Terrain _targetTerrain;
    private TerrainData _terrainData;
    private TerrainLayer[] _terrainLayers;

    private Vector3 _terrainPosition;
    private Vector3 _terrainSize;
    private int _terrainWidth;
    private int _terrainHeight;
    private int _alphamapWidth;
    private int _alphamapHeight;
    private int _alphamapLayers;
    private float[,,] _alphamaps3DArray;

    // Índice pré-computado por camada para consulta O(1) sem alocações
    private bool[] _allowedLayerFlags;
    private float[] _weightScratchBuffer;
    private bool _hasLoggedNonReadableWarning;

    public Terrain TargetTerrain => _targetTerrain;
    public TerrainData TerrainData => _terrainData;
    public Vector3 TerrainPosition => _terrainPosition;
    public Vector3 TerrainSize => _terrainSize;
    public int TerrainWidth => _terrainWidth;
    public int TerrainHeight => _terrainHeight;
    public int AlphamapLayers => _alphamapLayers;

    /// <summary>
    /// Inicializa as referências e extrai as dimensões e mapas de mistura (alphamaps) do terreno alvo.
    /// </summary>
    public bool TryInitialize(Terrain terrain)
    {
        _targetTerrain = terrain;
        if (_targetTerrain == null) return false;

        _terrainData = _targetTerrain.terrainData;
        if (_terrainData == null) return false;

        _terrainPosition = _targetTerrain.GetPosition();
        _terrainSize = _terrainData.size;
        _terrainWidth = Mathf.RoundToInt(_terrainSize.x);
        _terrainHeight = Mathf.RoundToInt(_terrainSize.z);
        _alphamapWidth = _terrainData.alphamapWidth;
        _alphamapHeight = _terrainData.alphamapHeight;
        _alphamapLayers = _terrainData.alphamapLayers;
        _terrainLayers = _terrainData.terrainLayers;

        _alphamaps3DArray = _alphamapLayers > 0
            ? _terrainData.GetAlphamaps(0, 0, _alphamapWidth, _alphamapHeight)
            : null;

        _allowedLayerFlags = new bool[_alphamapLayers];
        _weightScratchBuffer = new float[_alphamapLayers];
        _hasLoggedNonReadableWarning = false;

        return true;
    }

    /// <summary>
    /// Atualiza apenas a sub-região afetada do cache de alphamaps após pintura dinâmica do terreno,
    /// incluindo margem de 1 texel para manter a interpolação bilinear consistente nas bordas.
    /// </summary>
    public bool RefreshAlphamapRegion(Bounds worldBounds)
    {
        if (_terrainData == null || _alphamaps3DArray == null || _alphamapLayers <= 0 || _alphamapWidth <= 0 || _alphamapHeight <= 0)
            return false;

        Vector2 minUV = WorldToNormalized(worldBounds.min);
        Vector2 maxUV = WorldToNormalized(worldBounds.max);

        int x0 = Mathf.Clamp(Mathf.FloorToInt(minUV.x * (_alphamapWidth - 1)) - 1, 0, _alphamapWidth - 1);
        int z0 = Mathf.Clamp(Mathf.FloorToInt(minUV.y * (_alphamapHeight - 1)) - 1, 0, _alphamapHeight - 1);
        int x1 = Mathf.Clamp(Mathf.CeilToInt(maxUV.x * (_alphamapWidth - 1)) + 1, 0, _alphamapWidth - 1);
        int z1 = Mathf.Clamp(Mathf.CeilToInt(maxUV.y * (_alphamapHeight - 1)) + 1, 0, _alphamapHeight - 1);

        int width = (x1 - x0) + 1;
        int height = (z1 - z0) + 1;
        if (width <= 0 || height <= 0)
            return false;

        float[,,] patch = _terrainData.GetAlphamaps(x0, z0, width, height);
        int layers = Mathf.Min(_alphamapLayers, patch.GetLength(2));

        for (int dz = 0; dz < height; dz++)
        {
            int dstZ = z0 + dz;
            for (int dx = 0; dx < width; dx++)
            {
                int dstX = x0 + dx;
                for (int l = 0; l < layers; l++)
                {
                    _alphamaps3DArray[dstZ, dstX, l] = patch[dz, dx, l];
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Constrói o índice de acesso O(1) das camadas autorizadas a gerar grama.
    /// </summary>
    public void ConfigureAllowedLayers(List<GrassLayerConfig> configuredLayersList)
    {
        if (_allowedLayerFlags == null || _allowedLayerFlags.Length != _alphamapLayers)
        {
            _allowedLayerFlags = new bool[_alphamapLayers];
        }

        for (int i = 0; i < _allowedLayerFlags.Length; i++)
        {
            _allowedLayerFlags[i] = false;
        }

        if (configuredLayersList == null)
            return;

        for (int i = 0; i < configuredLayersList.Count; i++)
        {
            GrassLayerConfig config = configuredLayersList[i];
            if (config == null || !config.CanGenerateGrass)
                continue;

            int idx = config.LayerIndex;
            if (idx >= 0 && idx < _allowedLayerFlags.Length)
            {
                _allowedLayerFlags[idx] = true;
            }
        }
    }

    /// <summary>
    /// Converte uma posição em espaço mundial para coordenadas locais (X, Z) do Terrain.
    /// </summary>
    public Vector2 WorldToTerrainLocalXZ(Vector3 worldPosition)
    {
        return new Vector2(
            worldPosition.x - _terrainPosition.x,
            worldPosition.z - _terrainPosition.z
        );
    }

    /// <summary>
    /// Converte uma posição em espaço mundial para coordenadas normalizadas (0..1) do Terrain.
    /// </summary>
    public Vector2 WorldToNormalized(Vector3 worldPosition)
    {
        float invX = _terrainSize.x > 0.0001f ? 1f / _terrainSize.x : 0f;
        float invZ = _terrainSize.z > 0.0001f ? 1f / _terrainSize.z : 0f;

        float normX = Mathf.Clamp01((worldPosition.x - _terrainPosition.x) * invX);
        float normZ = Mathf.Clamp01((worldPosition.z - _terrainPosition.z) * invZ);
        return new Vector2(normX, normZ);
    }

    /// <summary>
    /// Verifica se uma posição em espaço mundial está dentro dos limites XZ do Terrain.
    /// </summary>
    public bool IsInsideTerrainXZ(Vector3 worldPosition)
    {
        float localX = worldPosition.x - _terrainPosition.x;
        float localZ = worldPosition.z - _terrainPosition.z;
        return localX >= 0f && localX <= _terrainSize.x && localZ >= 0f && localZ <= _terrainSize.z;
    }

    /// <summary>
    /// Amostra a altura exata do terreno em espaço mundial (incluindo o deslocamento Y do Terrain).
    /// </summary>
    public float GetSampledHeight(Vector3 worldPosition)
    {
        return _targetTerrain.SampleHeight(worldPosition) + _terrainPosition.y;
    }

    /// <summary>
    /// Calcula e interpola o vetor normal do terreno com base nas coordenadas normalizadas (0 a 1).
    /// </summary>
    public Vector3 GetInterpolatedNormal(float normalizedX, float normalizedZ)
    {
        return _terrainData.GetInterpolatedNormal(Mathf.Clamp01(normalizedX), Mathf.Clamp01(normalizedZ));
    }

    /// <summary>
    /// Calcula e interpola o vetor normal do terreno a partir de uma posição em espaço mundial.
    /// </summary>
    public Vector3 GetInterpolatedNormalWorld(Vector3 worldPosition)
    {
        Vector2 uv = WorldToNormalized(worldPosition);
        return _terrainData.GetInterpolatedNormal(uv.x, uv.y);
    }

    /// <summary>
    /// Avalia se a posição mundial possui peso suficiente nas camadas autorizadas para gerar grama.
    /// Soma apenas os pesos das camadas autorizadas (preserva bordas de estradas/terra).
    /// </summary>
    public bool CanGenerateGrass(Vector3 worldPosition, float minimumTextureWeight)
    {
        if (!IsInsideTerrainXZ(worldPosition))
            return false;

        Vector2 uv = WorldToNormalized(worldPosition);
        return CanGenerateGrassNormalized(uv.x, uv.y, minimumTextureWeight);
    }

    /// <summary>
    /// Avalia se as coordenadas normalizadas (0..1) possuem peso suficiente nas camadas autorizadas.
    /// </summary>
    public bool CanGenerateGrassNormalized(float normalizedX, float normalizedZ, float minimumTextureWeight)
    {
        if (_alphamaps3DArray == null || _alphamapLayers == 0 || _allowedLayerFlags == null)
            return false;

        SampleAlphamapWeightsBilinear(normalizedX, normalizedZ, _weightScratchBuffer);

        float allowedWeightSum = 0f;
        for (int i = 0; i < _alphamapLayers; i++)
        {
            if (_allowedLayerFlags[i])
            {
                allowedWeightSum += _weightScratchBuffer[i];
            }
        }

        return allowedWeightSum >= minimumTextureWeight;
    }

    /// <summary>
    /// Amostra a cor composta de TODAS as camadas do terreno na posição mundial informada,
    /// usando interpolação bilinear dos pesos e respeitando tileSize e tileOffset de cada camada.
    /// Usado como fallback de CPU quando o Terrain Color Map não está disponível e para diagnóstico.
    /// </summary>
    public Color SampleTerrainColor(Vector3 worldPosition, Color fallbackColor)
    {
        Vector2 localXZ = WorldToTerrainLocalXZ(worldPosition);
        float invX = _terrainSize.x > 0.0001f ? 1f / _terrainSize.x : 0f;
        float invZ = _terrainSize.z > 0.0001f ? 1f / _terrainSize.z : 0f;

        float normX = Mathf.Clamp01(localXZ.x * invX);
        float normZ = Mathf.Clamp01(localXZ.y * invZ);

        return SampleTerrainColorAt(localXZ.x, localXZ.y, normX, normZ, fallbackColor);
    }

    /// <summary>
    /// Amostra a cor composta de TODAS as camadas do terreno na posição mundial informada.
    /// </summary>
    public Color SampleTerrainColor(Vector3 worldPosition)
    {
        return SampleTerrainColor(worldPosition, new Color(0.28f, 0.48f, 0.18f, 1f));
    }

    /// <summary>
    /// Interpola bilinearmente os pesos de todas as camadas do alphamap nas coordenadas normalizadas (0..1).
    /// </summary>
    public void SampleAlphamapWeightsBilinear(float normalizedX, float normalizedZ, float[] destinationWeights)
    {
        if (_alphamaps3DArray == null || destinationWeights == null)
            return;

        float u = Mathf.Clamp01(normalizedX) * (_alphamapWidth - 1);
        float v = Mathf.Clamp01(normalizedZ) * (_alphamapHeight - 1);

        int x0 = Mathf.FloorToInt(u);
        int z0 = Mathf.FloorToInt(v);
        int x1 = Mathf.Min(x0 + 1, _alphamapWidth - 1);
        int z1 = Mathf.Min(z0 + 1, _alphamapHeight - 1);

        float fx = u - x0;
        float fz = v - z0;

        int layerCount = Mathf.Min(_alphamapLayers, destinationWeights.Length);
        for (int i = 0; i < layerCount; i++)
        {
            float w00 = _alphamaps3DArray[z0, x0, i];
            float w10 = _alphamaps3DArray[z0, x1, i];
            float w01 = _alphamaps3DArray[z1, x0, i];
            float w11 = _alphamaps3DArray[z1, x1, i];

            float w0 = w00 + (w10 - w00) * fx;
            float w1 = w01 + (w11 - w01) * fx;
            destinationWeights[i] = w0 + (w1 - w0) * fz;
        }
    }

    private Color SampleTerrainColorAt(float localX, float localZ, float normalizedX, float normalizedZ, Color fallbackColor)
    {
        if (_alphamaps3DArray == null || _alphamapLayers == 0 || _terrainLayers == null)
            return fallbackColor;

        SampleAlphamapWeightsBilinear(normalizedX, normalizedZ, _weightScratchBuffer);

        Color accumulatedColor = Color.black;
        float totalWeight = 0f;

        int layerCount = Mathf.Min(_alphamapLayers, _terrainLayers.Length);
        for (int i = 0; i < layerCount; i++)
        {
            float weight = _weightScratchBuffer[i];
            if (weight <= 0.0001f)
                continue;

            TerrainLayer layer = _terrainLayers[i];
            if (layer == null || layer.diffuseTexture == null)
                continue;

            Texture2D diffuseTex = layer.diffuseTexture;
            if (!diffuseTex.isReadable)
            {
                if (!_hasLoggedNonReadableWarning)
                {
                    _hasLoggedNonReadableWarning = true;
                    Debug.LogWarning(
                        $"TerrainDataProcessor: A textura '{diffuseTex.name}' não tem Read/Write habilitado. " +
                        "Gere o Terrain Color Map na GPU para evitar leitura na CPU."
                    );
                }
                continue;
            }

            Vector2 tiledUv = ComputeLayerDiffuseUV(localX, localZ, layer);
            Color sample = diffuseTex.GetPixelBilinear(tiledUv.x, tiledUv.y);
            sample = ApplyDiffuseRemap(sample, layer);

            accumulatedColor += sample * weight;
            totalWeight += weight;
        }

        if (totalWeight <= 0.0001f)
            return fallbackColor;

        accumulatedColor /= totalWeight;
        accumulatedColor.a = 1f;
        return accumulatedColor;
    }

    /// <summary>
    /// Calcula a UV da textura difusa de uma TerrainLayer respeitando tileSize e tileOffset.
    /// </summary>
    public static Vector2 ComputeLayerDiffuseUV(float localX, float localZ, TerrainLayer layer)
    {
        float tileX = layer != null && layer.tileSize.x > 0.0001f ? layer.tileSize.x : 1f;
        float tileZ = layer != null && layer.tileSize.y > 0.0001f ? layer.tileSize.y : 1f;
        float offsetX = layer != null ? layer.tileOffset.x : 0f;
        float offsetZ = layer != null ? layer.tileOffset.y : 0f;

        return new Vector2(
            (localX + offsetX) / tileX,
            (localZ + offsetZ) / tileZ
        );
    }

    private static Color ApplyDiffuseRemap(Color sample, TerrainLayer layer)
    {
        Vector4 min = layer.diffuseRemapMin;
        Vector4 max = layer.diffuseRemapMax;
        return new Color(
            Mathf.Lerp(min.x, max.x, sample.r),
            Mathf.Lerp(min.y, max.y, sample.g),
            Mathf.Lerp(min.z, max.z, sample.b),
            1f
        );
    }
}
