using System.Runtime.InteropServices;
using UnityEngine;

/// <summary>
/// Estrutura compacta de 32 bytes por instância de grama compartilhada entre C# e HLSL.
/// 10 milhões de instâncias ocupam exatamente 320.000.000 bytes (~305,18 MiB).
/// </summary>
[StructLayout(LayoutKind.Sequential, Size = 32)]
public struct GrassInstanceData
{
    public const int StrideBytes = 32;
    public const uint FlagHasBakedTerrainColor = 1u << 16;

    // Offset 0..11 (12 bytes): raiz relativa à origem do terreno
    public float RootX;
    public float RootY;
    public float RootZ;

    // Offset 12..15 (4 bytes): low16 = yaw [0..2PI], high16 = random01 [0..1]
    public uint YawAndRandomPacked;

    // Offset 16..19 (4 bytes): escala uniforme da folha
    public float Scale;

    // Offset 20..23 (4 bytes): cor RGBA8
    public uint ColorRGBA8;

    // Offset 24..27 (4 bytes): normal do terreno em codificação octaédrica 2x uint16
    public uint NormalOct16x2;

    // Offset 28..31 (4 bytes): bits 0..7 = profileIndex, bits 8..15 = terrainNormalBlend8, bits 16..31 = flags
    public uint ProfileAndFlags;

    /// <summary>
    /// Empacota uma folha amostrada em exatos 32 bytes para envio à GPU.
    /// </summary>
    public static GrassInstanceData Pack(
        in GrassBladeSample sample,
        Vector3 terrainWorldOrigin,
        float terrainNormalBlend,
        bool hasBakedTerrainColor)
    {
        Vector3 rel = sample.RootWorldPosition - terrainWorldOrigin;

        return new GrassInstanceData
        {
            RootX = rel.x,
            RootY = rel.y,
            RootZ = rel.z,
            YawAndRandomPacked = PackYawAndRandom(sample.YawRadians, sample.BladeRandom01),
            Scale = sample.Scale,
            ColorRGBA8 = PackColorRGBA8(sample.BaseColor),
            NormalOct16x2 = PackNormalOctahedral(sample.TerrainNormal),
            ProfileAndFlags = PackProfileAndFlags(sample.BladeTypeIndex, terrainNormalBlend, hasBakedTerrainColor)
        };
    }

    public static uint PackYawAndRandom(float yawRadians, float random01)
    {
        const float InvTwoPi = 1f / (Mathf.PI * 2f);
        float yawNorm = Mathf.Repeat(yawRadians * InvTwoPi, 1f);
        uint yaw16 = (uint)Mathf.RoundToInt(yawNorm * 65535f) & 0xFFFFu;
        uint rand16 = (uint)Mathf.RoundToInt(Mathf.Clamp01(random01) * 65535f) & 0xFFFFu;
        return yaw16 | (rand16 << 16);
    }

    public static void UnpackYawAndRandom(uint packed, out float yawRadians, out float random01)
    {
        yawRadians = (packed & 0xFFFFu) / 65535f * (Mathf.PI * 2f);
        random01 = ((packed >> 16) & 0xFFFFu) / 65535f;
    }

    public static uint PackColorRGBA8(Color color)
    {
        uint r = (uint)Mathf.RoundToInt(Mathf.Clamp01(color.r) * 255f) & 0xFFu;
        uint g = (uint)Mathf.RoundToInt(Mathf.Clamp01(color.g) * 255f) & 0xFFu;
        uint b = (uint)Mathf.RoundToInt(Mathf.Clamp01(color.b) * 255f) & 0xFFu;
        uint a = (uint)Mathf.RoundToInt(Mathf.Clamp01(color.a) * 255f) & 0xFFu;
        return r | (g << 8) | (b << 16) | (a << 24);
    }

    public static Color UnpackColorRGBA8(uint packed)
    {
        return new Color(
            (packed & 0xFFu) / 255f,
            ((packed >> 8) & 0xFFu) / 255f,
            ((packed >> 16) & 0xFFu) / 255f,
            ((packed >> 24) & 0xFFu) / 255f
        );
    }

    /// <summary>
    /// Codifica uma normal unitária 3D (Y = cima) em 2 componentes de 16 bits via projeção octaédrica.
    /// </summary>
    public static uint PackNormalOctahedral(Vector3 normal)
    {
        Vector3 n = normal.sqrMagnitude > 1e-8f ? normal.normalized : Vector3.up;
        float invL1 = 1f / (Mathf.Abs(n.x) + Mathf.Abs(n.y) + Mathf.Abs(n.z));
        float ox = n.x * invL1;
        float oz = n.z * invL1;

        if (n.y < 0f)
        {
            float foldedX = (1f - Mathf.Abs(oz)) * (ox >= 0f ? 1f : -1f);
            float foldedZ = (1f - Mathf.Abs(ox)) * (oz >= 0f ? 1f : -1f);
            ox = foldedX;
            oz = foldedZ;
        }

        uint ux = (uint)Mathf.RoundToInt(Mathf.Clamp01(ox * 0.5f + 0.5f) * 65535f) & 0xFFFFu;
        uint uz = (uint)Mathf.RoundToInt(Mathf.Clamp01(oz * 0.5f + 0.5f) * 65535f) & 0xFFFFu;
        return ux | (uz << 16);
    }

    /// <summary>
    /// Decodificação espelhada exatamente do HLSL (GrassIndirectURP.shader) para validação em testes.
    /// </summary>
    public static Vector3 UnpackNormalOctahedral(uint packed)
    {
        float ox = (packed & 0xFFFFu) / 65535f * 2f - 1f;
        float oz = ((packed >> 16) & 0xFFFFu) / 65535f * 2f - 1f;
        float oy = 1f - Mathf.Abs(ox) - Mathf.Abs(oz);

        if (oy < 0f)
        {
            float foldedX = (1f - Mathf.Abs(oz)) * (ox >= 0f ? 1f : -1f);
            float foldedZ = (1f - Mathf.Abs(ox)) * (oz >= 0f ? 1f : -1f);
            ox = foldedX;
            oz = foldedZ;
        }

        return new Vector3(ox, oy, oz).normalized;
    }

    public static uint PackProfileAndFlags(int profileIndex, float terrainNormalBlend, bool hasBakedTerrainColor)
    {
        uint profile = (uint)Mathf.Clamp(profileIndex, 0, 255) & 0xFFu;
        uint normalBlend8 = (uint)Mathf.RoundToInt(Mathf.Clamp01(terrainNormalBlend) * 255f) & 0xFFu;
        uint flags = hasBakedTerrainColor ? FlagHasBakedTerrainColor : 0u;
        return profile | (normalBlend8 << 8) | flags;
    }

    public static void UnpackProfileAndFlags(uint packed, out int profileIndex, out float terrainNormalBlend, out bool hasBakedTerrainColor)
    {
        profileIndex = (int)(packed & 0xFFu);
        terrainNormalBlend = ((packed >> 8) & 0xFFu) / 255f;
        hasBakedTerrainColor = (packed & FlagHasBakedTerrainColor) != 0u;
    }
}
