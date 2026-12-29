using System.IO;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// Gera o Terrain Color Map (albedo puro composto na GPU sem iluminação nem sombras)
/// e opcionalmente o mapa de normais mundiais do terreno, sem exigir Read/Write nas texturas difusas.
/// </summary>
public static class TerrainColorMapGenerator
{
    public const string BakeShaderName = "Hidden/Grass/TerrainColorMapBake";
    public const string DefaultGeneratedFolder = "Assets/Textures/Generated";

    private static readonly int _controlId = Shader.PropertyToID("_Control");
    private static readonly int _layerMaskId = Shader.PropertyToID("_LayerMask");
    private static readonly int[] _splatTexIds =
    {
        Shader.PropertyToID("_Splat0"),
        Shader.PropertyToID("_Splat1"),
        Shader.PropertyToID("_Splat2"),
        Shader.PropertyToID("_Splat3")
    };
    private static readonly int[] _splatStIds =
    {
        Shader.PropertyToID("_Splat0_ST"),
        Shader.PropertyToID("_Splat1_ST"),
        Shader.PropertyToID("_Splat2_ST"),
        Shader.PropertyToID("_Splat3_ST")
    };
    private static readonly int[] _remapMinIds =
    {
        Shader.PropertyToID("_DiffuseRemapMin0"),
        Shader.PropertyToID("_DiffuseRemapMin1"),
        Shader.PropertyToID("_DiffuseRemapMin2"),
        Shader.PropertyToID("_DiffuseRemapMin3")
    };
    private static readonly int[] _remapMaxIds =
    {
        Shader.PropertyToID("_DiffuseRemapMax0"),
        Shader.PropertyToID("_DiffuseRemapMax1"),
        Shader.PropertyToID("_DiffuseRemapMax2"),
        Shader.PropertyToID("_DiffuseRemapMax3")
    };

    /// <summary>
    /// Compõe todas as camadas e pesos do terreno na GPU em uma Texture2D RGBA32 com mipmaps.
    /// Todos os recursos temporários (RenderTextures e Material) são liberados imediatamente.
    /// </summary>
    public static Texture2D BakeColorMap(Terrain terrain, int resolution, bool generateMipmaps = true)
    {
        if (terrain == null || terrain.terrainData == null)
        {
            Debug.LogError("TerrainColorMapGenerator: Terrain ou TerrainData inválido.");
            return null;
        }

        TerrainData terrainData = terrain.terrainData;
        Texture2D[] alphamapTextures = terrainData.alphamapTextures;
        TerrainLayer[] terrainLayers = terrainData.terrainLayers;

        if (alphamapTextures == null || alphamapTextures.Length == 0 || terrainLayers == null || terrainLayers.Length == 0)
        {
            Debug.LogWarning("TerrainColorMapGenerator: O terreno não possui camadas ou alphamaps configurados.");
            return null;
        }

        Shader bakeShader = Shader.Find(BakeShaderName);
        if (bakeShader == null)
        {
            Debug.LogError($"TerrainColorMapGenerator: Shader '{BakeShaderName}' não encontrado.");
            return null;
        }

        int safeResolution = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(64, resolution)), 64, 4096);
        bool isLinearProject = QualitySettings.activeColorSpace == ColorSpace.Linear;

        RenderTexture previousActive = RenderTexture.active;
        RenderTexture accumRT = null;
        RenderTexture finalRT = null;
        Material bakeMaterial = null;

        try
        {
            // RT linear em ponto flutuante para somar múltiplas passagens de 4 camadas sem perda de precisão
            accumRT = RenderTexture.GetTemporary(
                safeResolution,
                safeResolution,
                0,
                RenderTextureFormat.ARGBHalf,
                RenderTextureReadWrite.Linear
            );
            accumRT.wrapMode = TextureWrapMode.Clamp;
            accumRT.filterMode = FilterMode.Bilinear;

            // RT final no espaço sRGB (quando o projeto está em Linear) para gravação correta em RGBA32
            finalRT = RenderTexture.GetTemporary(
                safeResolution,
                safeResolution,
                0,
                RenderTextureFormat.ARGB32,
                isLinearProject ? RenderTextureReadWrite.sRGB : RenderTextureReadWrite.Default
            );
            finalRT.wrapMode = TextureWrapMode.Clamp;
            finalRT.filterMode = FilterMode.Bilinear;

            bakeMaterial = new Material(bakeShader)
            {
                hideFlags = HideFlags.HideAndDontSave
            };

            // Limpa o acumulador para (0, 0, 0, 0)
            RenderTexture.active = accumRT;
            GL.Clear(false, true, Color.clear);

            Vector3 terrainSize = terrainData.size;

            for (int passIndex = 0; passIndex < alphamapTextures.Length; passIndex++)
            {
                Texture2D controlTex = alphamapTextures[passIndex];
                if (controlTex == null)
                    continue;

                bakeMaterial.SetTexture(_controlId, controlTex);
                Vector4 layerMask = Vector4.zero;

                for (int channel = 0; channel < 4; channel++)
                {
                    int layerIdx = passIndex * 4 + channel;
                    if (layerIdx < terrainLayers.Length && terrainLayers[layerIdx] != null && terrainLayers[layerIdx].diffuseTexture != null)
                    {
                        TerrainLayer layer = terrainLayers[layerIdx];
                        float tileX = layer.tileSize.x > 0.0001f ? layer.tileSize.x : 1f;
                        float tileZ = layer.tileSize.y > 0.0001f ? layer.tileSize.y : 1f;

                        Vector4 splatSt = new Vector4(
                            terrainSize.x / tileX,
                            terrainSize.z / tileZ,
                            layer.tileOffset.x / tileX,
                            layer.tileOffset.y / tileZ
                        );

                        bakeMaterial.SetTexture(_splatTexIds[channel], layer.diffuseTexture);
                        bakeMaterial.SetVector(_splatStIds[channel], splatSt);
                        bakeMaterial.SetVector(_remapMinIds[channel], layer.diffuseRemapMin);
                        bakeMaterial.SetVector(_remapMaxIds[channel], layer.diffuseRemapMax);
                        layerMask[channel] = 1f;
                    }
                    else
                    {
                        bakeMaterial.SetTexture(_splatTexIds[channel], Texture2D.blackTexture);
                        bakeMaterial.SetVector(_splatStIds[channel], new Vector4(1f, 1f, 0f, 0f));
                        bakeMaterial.SetVector(_remapMinIds[channel], Vector4.zero);
                        bakeMaterial.SetVector(_remapMaxIds[channel], Vector4.one);
                        layerMask[channel] = 0f;
                    }
                }

                bakeMaterial.SetVector(_layerMaskId, layerMask);
                Graphics.Blit(null, accumRT, bakeMaterial, 0);
            }

            // Pass 1: normaliza pela soma de pesos e converte para o destino sRGB
            Graphics.Blit(accumRT, finalRT, bakeMaterial, 1);

            Texture2D resultTexture = new Texture2D(
                safeResolution,
                safeResolution,
                TextureFormat.RGBA32,
                generateMipmaps,
                linear: false
            )
            {
                name = $"{terrain.name}_TerrainColorMap",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };

            RenderTexture.active = finalRT;
            resultTexture.ReadPixels(new Rect(0, 0, safeResolution, safeResolution), 0, 0, recalculateMipMaps: false);
            resultTexture.Apply(updateMipmaps: generateMipmaps, makeNoLongerReadable: false);

            return resultTexture;
        }
        finally
        {
            RenderTexture.active = previousActive;

            if (accumRT != null)
                RenderTexture.ReleaseTemporary(accumRT);

            if (finalRT != null)
                RenderTexture.ReleaseTemporary(finalRT);

            if (bakeMaterial != null)
            {
                if (Application.isPlaying)
                    Object.Destroy(bakeMaterial);
                else
                    Object.DestroyImmediate(bakeMaterial);
            }
        }
    }

    /// <summary>
    /// Gera um mapa linear compacto das normais mundiais do terreno (codificadas em [0..1])
    /// para interpolação de iluminação em encostas sem acrescentar atributos extras na mesh.
    /// </summary>
    public static Texture2D BakeWorldNormalMap(Terrain terrain, int resolution = 512, bool generateMipmaps = true)
    {
        if (terrain == null || terrain.terrainData == null)
            return null;

        TerrainData terrainData = terrain.terrainData;
        int safeRes = Mathf.Clamp(Mathf.ClosestPowerOfTwo(Mathf.Max(64, resolution)), 64, 2048);

        Texture2D normalTex = new Texture2D(
            safeRes,
            safeRes,
            TextureFormat.RGBA32,
            generateMipmaps,
            linear: true
        )
        {
            name = $"{terrain.name}_TerrainNormalMap",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };

        Color32[] pixels = new Color32[safeRes * safeRes];
        float invDenom = safeRes > 1 ? 1f / (safeRes - 1) : 1f;

        for (int y = 0; y < safeRes; y++)
        {
            float v = y * invDenom;
            int rowOffset = y * safeRes;

            for (int x = 0; x < safeRes; x++)
            {
                float u = x * invDenom;
                Vector3 n = terrainData.GetInterpolatedNormal(u, v).normalized;
                pixels[rowOffset + x] = new Color32(
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(n.x * 0.5f + 0.5f) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(n.y * 0.5f + 0.5f) * 255f),
                    (byte)Mathf.RoundToInt(Mathf.Clamp01(n.z * 0.5f + 0.5f) * 255f),
                    255
                );
            }
        }

        normalTex.SetPixels32(pixels);
        normalTex.Apply(updateMipmaps: generateMipmaps, makeNoLongerReadable: false);
        return normalTex;
    }

    /// <summary>
    /// Retorna posição e tamanho mundiais do Terrain para envio ao shader.
    /// </summary>
    public static void GetTerrainWorldParams(Terrain terrain, out Vector4 worldPosition, out Vector4 worldSize)
    {
        if (terrain == null || terrain.terrainData == null)
        {
            worldPosition = Vector4.zero;
            worldSize = new Vector4(1f, 1f, 1f, 0f);
            return;
        }

        Vector3 pos = terrain.GetPosition();
        Vector3 size = terrain.terrainData.size;
        worldPosition = new Vector4(pos.x, pos.y, pos.z, 0f);
        worldSize = new Vector4(
            Mathf.Max(0.0001f, size.x),
            Mathf.Max(0.0001f, size.y),
            Mathf.Max(0.0001f, size.z),
            0f
        );
    }

    /// <summary>
    /// Estima a memória RGBA32 em bytes para uma resolução quadrada.
    /// </summary>
    public static long EstimateMemoryBytes(int resolution, bool includeMipmaps)
    {
        long baseBytes = (long)resolution * resolution * 4L;
        return includeMipmaps ? (long)(baseBytes * 1.3333334) : baseBytes;
    }

#if UNITY_EDITOR
    /// <summary>
    /// Gera o Terrain Color Map na GPU, salva como PNG no projeto, configura o TextureImporter
    /// (sRGB, mipmaps, Clamp, resolução exata) e retorna a referência persistente do asset.
    /// </summary>
    public static Texture2D BakeAndSaveColorMapAsset(Terrain terrain, int resolution, string assetPath = null)
    {
        Texture2D baked = BakeColorMap(terrain, resolution, generateMipmaps: true);
        if (baked == null)
            return null;

        try
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                string safeName = SanitizeFileName(terrain.name);
                assetPath = $"{DefaultGeneratedFolder}/{safeName}_TerrainColorMap.png";
            }

            return SaveTextureAsAsset(baked, assetPath, resolution, isSrgb: true);
        }
        finally
        {
            Object.DestroyImmediate(baked);
        }
    }

    /// <summary>
    /// Gera e salva o mapa linear de normais mundiais do terreno como asset PNG.
    /// </summary>
    public static Texture2D BakeAndSaveNormalMapAsset(Terrain terrain, int resolution = 512, string assetPath = null)
    {
        Texture2D baked = BakeWorldNormalMap(terrain, resolution, generateMipmaps: true);
        if (baked == null)
            return null;

        try
        {
            if (string.IsNullOrEmpty(assetPath))
            {
                string safeName = SanitizeFileName(terrain.name);
                assetPath = $"{DefaultGeneratedFolder}/{safeName}_TerrainNormalMap.png";
            }

            return SaveTextureAsAsset(baked, assetPath, resolution, isSrgb: false);
        }
        finally
        {
            Object.DestroyImmediate(baked);
        }
    }

    private static Texture2D SaveTextureAsAsset(Texture2D texture, string assetPath, int maxSize, bool isSrgb)
    {
        string directory = Path.GetDirectoryName(assetPath);
        if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        byte[] pngBytes = texture.EncodeToPNG();
        File.WriteAllBytes(assetPath, pngBytes);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.sRGBTexture = isSrgb;
            importer.mipmapEnabled = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = Mathf.Clamp(Mathf.ClosestPowerOfTwo(maxSize), 64, 4096);
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.isReadable = false;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    private static string SanitizeFileName(string name)
    {
        if (string.IsNullOrEmpty(name))
            return "Terrain";

        char[] invalidChars = Path.GetInvalidFileNameChars();
        string result = name;
        for (int i = 0; i < invalidChars.Length; i++)
        {
            result = result.Replace(invalidChars[i], '_');
        }
        return result.Replace(' ', '_');
    }
#endif
}
