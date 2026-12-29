using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Descritor de layout ativo de instância na GPU (16 bytes compacto vs 32 bytes completo).
/// Substitui cálculos fixos de stride em todo o pool, reserva, upload, cancelamento e telemetria.
/// </summary>
public struct GrassInstanceLayoutInfo
{
    public GrassInstanceFormat Format;
    public int StrideBytes;
    public int ChunkTransformStrideBytes;
    public string SelectionReason;

    public bool IsCompact16 => Format == GrassInstanceFormat.Compact16Bytes;

    public static GrassInstanceLayoutInfo Create(GrassInstanceFormat requestedFormat, bool requiresPerInstanceBakedColor)
    {
        if (requestedFormat == GrassInstanceFormat.Compact16Bytes && !requiresPerInstanceBakedColor)
        {
            return new GrassInstanceLayoutInfo
            {
                Format = GrassInstanceFormat.Compact16Bytes,
                StrideBytes = GrassCompactInstanceData.StrideBytes,
                ChunkTransformStrideBytes = GrassChunkQuantizationTransform.StrideBytes,
                SelectionReason = "Compacto (16 B/instância): posição quantizada em 16 bits por chunk + perfil/paleta."
            };
        }

        string reason = requestedFormat == GrassInstanceFormat.Compact16Bytes && requiresPerInstanceBakedColor
            ? "Alternado para 32 B/instância porque o modo Legado sem Color Map requer RGBA por instância."
            : "Completo (32 B/instância): referência sem quantização com RGBA por instância.";

        return new GrassInstanceLayoutInfo
        {
            Format = GrassInstanceFormat.Full32Bytes,
            StrideBytes = GrassInstanceData.StrideBytes,
            ChunkTransformStrideBytes = 0,
            SelectionReason = reason
        };
    }
}

/// <summary>
/// Transformação de quantização por chunk (32 bytes) enviada à GPU no modo compacto de 16 bytes.
/// Trata extensão vertical zero com segurança.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 32)]
public struct GrassChunkQuantizationTransform
{
    public const int StrideBytes = 32;

    // xyz = origem mínima do chunk relativa à origem do terreno; w = minScale
    public Vector4 OriginAndScaleMin;

    // xyz = extensão (max - min) do chunk; w = maxScale - minScale
    public Vector4 ExtentAndScaleRange;

    public static GrassChunkQuantizationTransform FromWorldBounds(
        Bounds worldBounds,
        Vector3 terrainWorldOrigin,
        float minScale,
        float maxScale)
    {
        Vector3 relMin = worldBounds.min - terrainWorldOrigin;
        Vector3 size = worldBounds.size;
        float safeX = Mathf.Max(1e-4f, size.x);
        float safeY = Mathf.Max(1e-4f, size.y);
        float safeZ = Mathf.Max(1e-4f, size.z);
        float safeScaleMin = Mathf.Max(0.01f, minScale);
        float safeScaleRange = Mathf.Max(1e-4f, maxScale - safeScaleMin);

        return new GrassChunkQuantizationTransform
        {
            OriginAndScaleMin = new Vector4(relMin.x, relMin.y, relMin.z, safeScaleMin),
            ExtentAndScaleRange = new Vector4(safeX, safeY, safeZ, safeScaleRange)
        };
    }
}

/// <summary>
/// Registro compacto de instância de tufo/folha com exatamente 16 bytes (4 palavras uint32) idêntico em C# e HLSL.
/// 2 milhões de tufos (equivalente a 10 milhões de folhas com 5 folhas/tufo) ocupam 30,52 MiB teóricos.
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 16)]
public struct GrassCompactInstanceData
{
    public const int StrideBytes = 16;

    // Palavra 0: X e Z locais quantizados em 16 bits cada [0..65535]
    public uint Word0;

    // Palavra 1: Y local e rotação yaw em 16 bits cada [0..65535]
    public uint Word1;

    // Palavra 2: escala (8 bits), variação (8 bits), perfil (8 bits) e flags/normalBlend (8 bits)
    public uint Word2;

    // Palavra 3: normal do terreno em codificação octaédrica 2 × 16 bits
    public uint Word3;

    public static GrassCompactInstanceData Pack(
        in GrassBladeSample sample,
        Vector3 terrainWorldOrigin,
        in GrassChunkQuantizationTransform chunkTransform,
        float terrainNormalBlend)
    {
        Vector3 rel = sample.RootWorldPosition - terrainWorldOrigin;
        Vector3 origin = new Vector3(chunkTransform.OriginAndScaleMin.x, chunkTransform.OriginAndScaleMin.y, chunkTransform.OriginAndScaleMin.z);
        Vector3 extent = new Vector3(chunkTransform.ExtentAndScaleRange.x, chunkTransform.ExtentAndScaleRange.y, chunkTransform.ExtentAndScaleRange.z);

        float nx = Mathf.Clamp01((rel.x - origin.x) / Mathf.Max(1e-4f, extent.x));
        float ny = Mathf.Clamp01((rel.y - origin.y) / Mathf.Max(1e-4f, extent.y));
        float nz = Mathf.Clamp01((rel.z - origin.z) / Mathf.Max(1e-4f, extent.z));

        uint qx = (uint)Mathf.RoundToInt(nx * 65535f) & 0xFFFFu;
        uint qz = (uint)Mathf.RoundToInt(nz * 65535f) & 0xFFFFu;
        uint qy = (uint)Mathf.RoundToInt(ny * 65535f) & 0xFFFFu;

        const float InvTwoPi = 1f / (Mathf.PI * 2f);
        uint qYaw = (uint)Mathf.RoundToInt(Mathf.Repeat(sample.YawRadians * InvTwoPi, 1f) * 65535f) & 0xFFFFu;

        float scaleNorm = Mathf.Clamp01((sample.Scale - chunkTransform.OriginAndScaleMin.w) / Mathf.Max(1e-4f, chunkTransform.ExtentAndScaleRange.w));
        uint scale8 = (uint)Mathf.RoundToInt(scaleNorm * 255f) & 0xFFu;
        uint var8 = (uint)Mathf.RoundToInt(Mathf.Clamp01(sample.BladeRandom01) * 255f) & 0xFFu;
        uint profile8 = (uint)Mathf.Clamp(sample.BladeTypeIndex, 0, 255) & 0xFFu;
        // NormalBlend quantizado em 8 bits (flags8)
        uint normalBlend8 = (uint)Mathf.RoundToInt(Mathf.Clamp01(terrainNormalBlend) * 255f) & 0xFFu;

        return new GrassCompactInstanceData
        {
            Word0 = qx | (qz << 16),
            Word1 = qy | (qYaw << 16),
            Word2 = scale8 | (var8 << 8) | (profile8 << 16) | (normalBlend8 << 24),
            Word3 = GrassInstanceData.PackNormalOctahedral(sample.TerrainNormal)
        };
    }

    /// <summary>
    /// Decodificação espelhada bit-a-bit do HLSL (GrassIndirectURP.shader) para testes de precisão.
    /// </summary>
    public static void Unpack(
        in GrassCompactInstanceData packed,
        Vector3 terrainWorldOrigin,
        in GrassChunkQuantizationTransform chunkTransform,
        out Vector3 rootWorldPosition,
        out float yawRadians,
        out float scale,
        out float variation01,
        out int profileIndex,
        out float terrainNormalBlend,
        out Vector3 terrainNormal)
    {
        float nx = (packed.Word0 & 0xFFFFu) / 65535f;
        float nz = ((packed.Word0 >> 16) & 0xFFFFu) / 65535f;
        float ny = (packed.Word1 & 0xFFFFu) / 65535f;

        rootWorldPosition = terrainWorldOrigin + new Vector3(
            chunkTransform.OriginAndScaleMin.x + nx * chunkTransform.ExtentAndScaleRange.x,
            chunkTransform.OriginAndScaleMin.y + ny * chunkTransform.ExtentAndScaleRange.y,
            chunkTransform.OriginAndScaleMin.z + nz * chunkTransform.ExtentAndScaleRange.z
        );

        yawRadians = ((packed.Word1 >> 16) & 0xFFFFu) / 65535f * (Mathf.PI * 2f);
        scale = chunkTransform.OriginAndScaleMin.w + (packed.Word2 & 0xFFu) / 255f * chunkTransform.ExtentAndScaleRange.w;
        variation01 = ((packed.Word2 >> 8) & 0xFFu) / 255f;
        profileIndex = (int)((packed.Word2 >> 16) & 0xFFu);
        terrainNormalBlend = ((packed.Word2 >> 24) & 0xFFu) / 255f;
        terrainNormal = GrassInstanceData.UnpackNormalOctahedral(packed.Word3);
    }
}
