using System;
using System.Collections.Generic;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

/// <summary>
/// Peso de afinidade de camada de terreno em formato blittable para Jobs + Burst.
/// </summary>
public struct NativeSpeciesLayerWeight
{
    public int LayerIndex;
    public float Weight;
}

/// <summary>
/// Regra compilada de espécie e habitat em formato blittable para leitura sem GC em Jobs + Burst.
/// </summary>
public struct NativeSpeciesSamplingRule
{
    public byte Valid;
    public float BaseWeight;
    public float DensityMultiplier;
    public int BladesPerClump;
    public float ClumpRadius;
    public float DominantDirectionRad;
    public float AngularDispersion;
    public float MaxSlopeForFullRadius;

    public byte HasLayerRules;
    public int LayerRuleStart;
    public int LayerRuleCount;

    public byte UseAltitude;
    public float MinAlt;
    public float MaxAlt;
    public float InvAltSpan;
    public byte HasNonConstantAltCurve;
    public float AltConstantValue;
    public int AltLutOffset;

    public byte UseSlope;
    public float CosMaxSlope;
    public float CosMinSlope;
    public float MinSlopeDeg;
    public float InvSlopeSpan;
    public byte HasNonConstantSlopeCurve;
    public float SlopeConstantValue;
    public int SlopeLutOffset;
}

/// <summary>
/// Registro blittable de amostra gerada por Burst/Jobs (equivalente campo a campo a GrassBladeSample).
/// </summary>
public struct NativeGrassBladeSample : IComparable<NativeGrassBladeSample>
{
    public float3 RootWorldPosition;
    public float3 TerrainNormal;
    public quaternion FinalRotation;
    public float YawRadians;
    public float Scale;
    public float BladeRandom01;
    public float LodPriority01;
    public float4 BaseColor;
    public int BladeTypeIndex;
    public int ClumpBladeCount;
    public float EffectiveClumpRadius;
    public int SourceCellX;
    public int SourceCellZ;
    public int SourceAttemptIndex;

    public int CompareTo(NativeGrassBladeSample other)
    {
        int cmp = SourceCellX.CompareTo(other.SourceCellX);
        if (cmp != 0) return cmp;
        cmp = SourceCellZ.CompareTo(other.SourceCellZ);
        if (cmp != 0) return cmp;
        return SourceAttemptIndex.CompareTo(other.SourceAttemptIndex);
    }

    public GrassBladeSample ToManagedSample()
    {
        return new GrassBladeSample
        {
            RootWorldPosition = new Vector3(RootWorldPosition.x, RootWorldPosition.y, RootWorldPosition.z),
            TerrainNormal = new Vector3(TerrainNormal.x, TerrainNormal.y, TerrainNormal.z),
            FinalRotation = new Quaternion(FinalRotation.value.x, FinalRotation.value.y, FinalRotation.value.z, FinalRotation.value.w),
            YawRadians = YawRadians,
            Scale = Scale,
            BladeRandom01 = BladeRandom01,
            LodPriority01 = LodPriority01,
            BaseColor = new Color(BaseColor.x, BaseColor.y, BaseColor.z, BaseColor.w),
            BladeTypeIndex = BladeTypeIndex,
            ClumpBladeCount = ClumpBladeCount,
            EffectiveClumpRadius = EffectiveClumpRadius,
            SourceCellX = SourceCellX,
            SourceCellZ = SourceCellZ,
            SourceAttemptIndex = SourceAttemptIndex
        };
    }
}

/// <summary>
/// Job paralelo compilado com Burst que amostra células [xStart..xEnd) × [zStart..zEnd) de forma determinística
/// a partir de um TerrainNativeSnapshot versionado (zero acesso a objetos Unity, zero GC).
/// </summary>
[BurstCompile(FloatPrecision.Standard, FloatMode.Default)]
public struct GrassCellSampleParallelJob : IJobParallelFor
{
    private const uint AttrPlantRoll = 1u;
    private const uint AttrOffsetX = 2u;
    private const uint AttrOffsetZ = 3u;
    private const uint AttrYaw = 4u;
    private const uint AttrScale = 5u;
    private const uint AttrBladeRandom = 6u;
    private const uint AttrProfileRoll = 7u;
    private const uint AttrLodPriority = 8u;
    private const uint AttrClumpFraction = 9u;
    private const int HabitatCurveLutSize = 65;

    // Região de células
    public int XStart;
    public int ZStart;
    public int ZCount;

    // Parâmetros do terreno
    public float3 TerrainPosition;
    public float3 TerrainSize;
    public int TerrainWidth;
    public int TerrainHeight;
    public int HeightmapResolution;
    public int AlphamapWidth;
    public int AlphamapHeight;
    public int AlphamapLayers;
    public int DensityMaskWidth;
    public int DensityMaskHeight;
    public byte HasDensityMask;
    public byte HasNoisePassMask;

    // Parâmetros de distribuição
    public uint SeedUInt;
    public byte UseWorldCellCoords;
    public byte IsClumpMode;
    public byte HasAnyHabitatRules;
    public byte AnySpeciesUsesLayerRules;
    public byte ComputeFullRotation;
    public byte HasTerrainColorMap;
    public float BaseClumpsPerCell;
    public float MinMultiplier;
    public float MaxMultiplier;
    public float LeafDispersion;
    public float MinTextureWeight;
    public float TerrainNormalBlend;
    public float MinScaleMultiplier;
    public float MaxScaleMultiplier;
    public float TotalSpeciesWeight;
    public float DefaultPlantChance;

    // Buffers nativos de leitura (snapshot versionado + regras compiladas)
    [ReadOnly] public NativeArray<float> Heights;
    [ReadOnly] public NativeArray<float> Alphamaps;
    [ReadOnly] public NativeArray<byte> AllowedLayerFlags;
    [ReadOnly] public NativeArray<byte> DensityMaskR;
    [ReadOnly] public NativeArray<byte> CellNoisePassMask;
    [ReadOnly] public NativeArray<NativeSpeciesSamplingRule> SpeciesRules;
    [ReadOnly] public NativeArray<NativeSpeciesLayerWeight> SpeciesLayerWeights;
    [ReadOnly] public NativeArray<float> CurveLuts;

    // Saída paralela (ordenada deterministicamente ao final por GrassSortSamplesJob)
    public NativeList<NativeGrassBladeSample>.ParallelWriter Output;

    public void Execute(int cellIndex)
    {
        int localX = cellIndex / ZCount;
        int localZ = cellIndex - localX * ZCount;
        int x = XStart + localX;
        int z = ZStart + localZ;

        if (x < 0 || x >= TerrainWidth || z < 0 || z >= TerrainHeight)
            return;

        if (HasNoisePassMask != 0 && CellNoisePassMask[x * TerrainHeight + z] == 0)
            return;

        float invWidth = 1f / TerrainWidth;
        float invHeight = 1f / TerrainHeight;
        float cellStepX = math.max(0.0001f, TerrainSize.x * invWidth);
        float cellStepZ = math.max(0.0001f, TerrainSize.z * invHeight);

        float normalizedX = (UseWorldCellCoords != 0 ? (x + 0.5f) : x) * invWidth;
        float normalizedZ = (UseWorldCellCoords != 0 ? (z + 0.5f) : z) * invHeight;
        float baseWorldX = TerrainPosition.x + normalizedX * TerrainSize.x;
        float baseWorldZ = TerrainPosition.z + normalizedZ * TerrainSize.z;

        if (!CanGenerateGrassNormalized(normalizedX, normalizedZ))
            return;

        float densityMask = SampleDensityMaskNormalized(normalizedX, normalizedZ);
        if (densityMask <= 0.0001f)
            return;

        int hashCellX = UseWorldCellCoords != 0 ? (int)math.floor(baseWorldX / cellStepX) : x;
        int hashCellZ = UseWorldCellCoords != 0 ? (int)math.floor(baseWorldZ / cellStepZ) : z;
        float effectiveBaseRate = BaseClumpsPerCell * densityMask;

        float u = DeterministicHash01(SeedUInt, hashCellX, hashCellZ, 0, AttrClumpFraction);
        int startIdx = MinMultiplier <= 0f ? 0 : math.max(0, (int)math.floor(effectiveBaseRate * MinMultiplier + u));
        int endIdx = math.max(startIdx, (int)math.floor(effectiveBaseRate * MaxMultiplier + u));
        if (endIdx <= startIdx)
            return;

        float invSizeX = TerrainSize.x > 0.0001f ? (1f / TerrainSize.x) : 0f;
        float invSizeZ = TerrainSize.z > 0.0001f ? (1f / TerrainSize.z) : 0f;
        int speciesCount = SpeciesRules.Length;

        for (int candidateIdx = startIdx; candidateIdx < endIdx; candidateIdx++)
        {
            float offsetX = (DeterministicHash01(SeedUInt, hashCellX, hashCellZ, candidateIdx, AttrOffsetX) * 2f - 1f) * LeafDispersion;
            float offsetZ = (DeterministicHash01(SeedUInt, hashCellX, hashCellZ, candidateIdx, AttrOffsetZ) * 2f - 1f) * LeafDispersion;

            float worldX = baseWorldX + offsetX;
            float worldZ = baseWorldZ + offsetZ;
            float localPosX = worldX - TerrainPosition.x;
            float localPosZ = worldZ - TerrainPosition.z;
            if (localPosX < 0f || localPosX > TerrainSize.x || localPosZ < 0f || localPosZ > TerrainSize.z)
                continue;

            float rootU = math.saturate(localPosX * invSizeX);
            float rootV = math.saturate(localPosZ * invSizeZ);

            if (!CanGenerateGrassNormalized(rootU, rootV))
                continue;

            float worldY = SampleCachedHeightNormalized(rootU, rootV) + TerrainPosition.y;
            float3 terrainNormal = SampleCachedNormalNormalized(rootU, rootV);

            int bladeTypeIndex = HasAnyHabitatRules != 0
                ? SelectSpeciesIndexForHabitat(hashCellX, hashCellZ, candidateIdx, rootU, rootV, worldY, terrainNormal)
                : SelectSpeciesIndexWeighted(hashCellX, hashCellZ, candidateIdx);

            if (bladeTypeIndex < 0 || bladeTypeIndex >= speciesCount)
                continue;

            NativeSpeciesSamplingRule spRule = SpeciesRules[bladeTypeIndex];

            if (IsClumpMode == 0)
            {
                float plantChance = speciesCount > 1 ? math.saturate(spRule.DensityMultiplier * 0.2f) : DefaultPlantChance;
                float plantRoll = DeterministicHash01(SeedUInt, hashCellX, hashCellZ, candidateIdx, AttrPlantRoll);
                if (plantRoll > plantChance)
                    continue;
            }

            float yawRadians = ComputeDeterministicYawRadians(hashCellX, hashCellZ, candidateIdx, in spRule);

            quaternion finalRotation = quaternion.identity;
            if (ComputeFullRotation != 0)
            {
                quaternion slopeRot = FromToRotationUp(terrainNormal);
                quaternion blended = math.slerp(quaternion.identity, slopeRot, TerrainNormalBlend);
                quaternion yawRot = quaternion.RotateY(yawRadians);
                finalRotation = math.mul(blended, yawRot);
            }

            float scaleRoll = DeterministicHash01(SeedUInt, hashCellX, hashCellZ, candidateIdx, AttrScale);
            float scale = math.lerp(MinScaleMultiplier, MaxScaleMultiplier, scaleRoll);
            float stableRandom = DeterministicHash01(SeedUInt, hashCellX, hashCellZ, candidateIdx, AttrBladeRandom);
            float lodPriority = DeterministicHash01(SeedUInt, hashCellX, hashCellZ, candidateIdx, AttrLodPriority);

            float effectiveRadius = 0f;
            int clumpBlades = 1;
            if (IsClumpMode != 0)
            {
                clumpBlades = spRule.BladesPerClump;
                if (ComputeFullRotation != 0)
                {
                    float slopeDeg = math.degrees(math.acos(math.clamp(terrainNormal.y, -1f, 1f)));
                    float slopeFactor = slopeDeg <= spRule.MaxSlopeForFullRadius
                        ? 1f
                        : math.saturate(1f - (slopeDeg - spRule.MaxSlopeForFullRadius) / 35f);
                    effectiveRadius = spRule.ClumpRadius * math.lerp(0.35f, 1f, slopeFactor);
                }
                else
                {
                    effectiveRadius = spRule.ClumpRadius;
                }
            }

            float tint = math.lerp(0.86f, 1.0f, stableRandom);
            float4 baseColor = HasTerrainColorMap != 0
                ? new float4(tint, tint, tint, 1f)
                : new float4(0.28f, 0.48f, 0.18f, 1f);

            Output.AddNoResize(new NativeGrassBladeSample
            {
                RootWorldPosition = new float3(worldX, worldY, worldZ),
                TerrainNormal = terrainNormal,
                FinalRotation = finalRotation,
                YawRadians = yawRadians,
                Scale = scale,
                BladeRandom01 = stableRandom,
                LodPriority01 = lodPriority,
                BaseColor = baseColor,
                BladeTypeIndex = bladeTypeIndex,
                ClumpBladeCount = clumpBlades,
                EffectiveClumpRadius = effectiveRadius,
                SourceCellX = x,
                SourceCellZ = z,
                SourceAttemptIndex = candidateIdx
            });
        }
    }

    private float SampleCachedHeightNormalized(float normX, float normZ)
    {
        if (HeightmapResolution <= 1 || Heights.Length == 0)
            return 0f;

        int maxIdx = HeightmapResolution - 1;
        float fx = normX * maxIdx;
        float fz = normZ * maxIdx;
        int x0 = (int)fx;
        int z0 = (int)fz;
        if (x0 >= maxIdx) x0 = maxIdx - 1;
        if (z0 >= maxIdx) z0 = maxIdx - 1;
        int x1 = x0 + 1;
        int z1 = z0 + 1;
        float tx = fx - x0;
        float tz = fz - z0;

        float h00 = Heights[z0 * HeightmapResolution + x0];
        float h11 = Heights[z1 * HeightmapResolution + x1];
        float h;
        if (tx >= tz)
        {
            float h10 = Heights[z0 * HeightmapResolution + x1];
            h = h00 + (h10 - h00) * tx + (h11 - h10) * tz;
        }
        else
        {
            float h01 = Heights[z1 * HeightmapResolution + x0];
            h = h00 + (h01 - h00) * tz + (h11 - h01) * tx;
        }
        return h * TerrainSize.y;
    }

    private float3 SampleCachedNormalNormalized(float normX, float normZ)
    {
        if (HeightmapResolution <= 1 || Heights.Length == 0)
            return new float3(0f, 1f, 0f);

        int maxIdx = HeightmapResolution - 1;
        float stepU = 1f / maxIdx;
        float uL = math.max(0f, normX - stepU);
        float uR = math.min(1f, normX + stepU);
        float vD = math.max(0f, normZ - stepU);
        float vU = math.min(1f, normZ + stepU);

        float dxWorld = math.max(1e-4f, (uR - uL) * TerrainSize.x);
        float dzWorld = math.max(1e-4f, (vU - vD) * TerrainSize.z);

        float hL = SampleCachedHeightNormalized(uL, normZ);
        float hR = SampleCachedHeightNormalized(uR, normZ);
        float hD = SampleCachedHeightNormalized(normX, vD);
        float hU = SampleCachedHeightNormalized(normX, vU);

        float dhdx = (hR - hL) / dxWorld;
        float dhdz = (hU - hD) / dzWorld;
        return math.normalize(new float3(-dhdx, 1f, -dhdz));
    }

    private float SampleAlphamapLayerBilinear(float normX, float normZ, int layerIndex)
    {
        float u = math.saturate(normX) * (AlphamapWidth - 1);
        float v = math.saturate(normZ) * (AlphamapHeight - 1);
        int x0 = (int)math.floor(u);
        int z0 = (int)math.floor(v);
        int x1 = math.min(x0 + 1, AlphamapWidth - 1);
        int z1 = math.min(z0 + 1, AlphamapHeight - 1);
        float fx = u - x0;
        float fz = v - z0;

        float w00 = Alphamaps[(z0 * AlphamapWidth + x0) * AlphamapLayers + layerIndex];
        float w10 = Alphamaps[(z0 * AlphamapWidth + x1) * AlphamapLayers + layerIndex];
        float w01 = Alphamaps[(z1 * AlphamapWidth + x0) * AlphamapLayers + layerIndex];
        float w11 = Alphamaps[(z1 * AlphamapWidth + x1) * AlphamapLayers + layerIndex];

        float w0 = w00 + (w10 - w00) * fx;
        float w1 = w01 + (w11 - w01) * fx;
        return w0 + (w1 - w0) * fz;
    }

    private bool CanGenerateGrassNormalized(float normX, float normZ)
    {
        if (AlphamapLayers <= 0 || Alphamaps.Length == 0)
            return false;

        float allowedSum = 0f;
        for (int i = 0; i < AlphamapLayers; i++)
        {
            if (AllowedLayerFlags[i] != 0)
                allowedSum += SampleAlphamapLayerBilinear(normX, normZ, i);
        }
        return allowedSum >= MinTextureWeight;
    }

    private float SampleDensityMaskNormalized(float normX, float normZ)
    {
        if (HasDensityMask == 0 || DensityMaskWidth <= 0 || DensityMaskHeight <= 0 || DensityMaskR.Length == 0)
            return 1f;

        float fx = math.saturate(normX) * (DensityMaskWidth - 1);
        float fz = math.saturate(normZ) * (DensityMaskHeight - 1);
        int x0 = (int)math.floor(fx);
        int z0 = (int)math.floor(fz);
        int x1 = math.min(x0 + 1, DensityMaskWidth - 1);
        int z1 = math.min(z0 + 1, DensityMaskHeight - 1);
        float tx = fx - x0;
        float tz = fz - z0;

        float c00 = DensityMaskR[z0 * DensityMaskWidth + x0] * (1f / 255f);
        float c10 = DensityMaskR[z0 * DensityMaskWidth + x1] * (1f / 255f);
        float c01 = DensityMaskR[z1 * DensityMaskWidth + x0] * (1f / 255f);
        float c11 = DensityMaskR[z1 * DensityMaskWidth + x1] * (1f / 255f);

        return math.lerp(math.lerp(c00, c10, tx), math.lerp(c01, c11, tx), tz);
    }

    private float EvaluateLut65(int lutOffset, float t)
    {
        if (lutOffset < 0 || lutOffset + HabitatCurveLutSize > CurveLuts.Length)
            return 1f;

        float scaled = math.saturate(t) * (HabitatCurveLutSize - 1);
        int idx = (int)scaled;
        if (idx >= HabitatCurveLutSize - 1)
            return CurveLuts[lutOffset + HabitatCurveLutSize - 1];

        float frac = scaled - idx;
        float a = CurveLuts[lutOffset + idx];
        float b = CurveLuts[lutOffset + idx + 1];
        return a + (b - a) * frac;
    }

    private int SelectSpeciesIndexWeighted(int x, int z, int attempt)
    {
        int n = SpeciesRules.Length;
        if (n <= 1) return 0;

        float roll = DeterministicHash01(SeedUInt, x, z, attempt, AttrProfileRoll) * TotalSpeciesWeight;
        float accum = 0f;
        for (int i = 0; i < n; i++)
        {
            if (SpeciesRules[i].Valid == 0) continue;
            accum += SpeciesRules[i].BaseWeight;
            if (roll <= accum)
                return i;
        }
        return n - 1;
    }

    private int SelectSpeciesIndexForHabitat(int x, int z, int attempt, float normX, float normZ, float altMeters, float3 terrainNormal)
    {
        int n = SpeciesRules.Length;
        float clampedNormalY = math.clamp(terrainNormal.y, -1f, 1f);
        bool slopeComputed = false;
        float slopeDeg = 0f;
        float totalEligible = 0f;

        // 1ª passagem: soma de pesos elegíveis (zero alocação em pilha)
        for (int i = 0; i < n; i++)
        {
            totalEligible += EvaluateSingleSpeciesHabitatWeight(i, normX, normZ, altMeters, clampedNormalY, ref slopeComputed, ref slopeDeg);
        }

        if (totalEligible <= 1e-6f)
            return -1;

        float roll = DeterministicHash01(SeedUInt, x, z, attempt, AttrProfileRoll) * totalEligible;
        float accum = 0f;
        int lastEligible = -1;
        for (int i = 0; i < n; i++)
        {
            float w = EvaluateSingleSpeciesHabitatWeight(i, normX, normZ, altMeters, clampedNormalY, ref slopeComputed, ref slopeDeg);
            if (w <= 1e-6f) continue;
            lastEligible = i;
            accum += w;
            if (roll <= accum)
                return i;
        }
        return lastEligible;
    }

    private float EvaluateSingleSpeciesHabitatWeight(
        int i, float normX, float normZ, float altMeters, float clampedNormalY, ref bool slopeComputed, ref float slopeDeg)
    {
        NativeSpeciesSamplingRule rule = SpeciesRules[i];
        if (rule.Valid == 0) return 0f;

        float factor = 1f;
        if (rule.HasLayerRules != 0)
        {
            if (rule.LayerRuleCount <= 0) return 0f;
            float affinity = 0f;
            int end = rule.LayerRuleStart + rule.LayerRuleCount;
            for (int k = rule.LayerRuleStart; k < end; k++)
            {
                NativeSpeciesLayerWeight lw = SpeciesLayerWeights[k];
                affinity += SampleAlphamapLayerBilinear(normX, normZ, lw.LayerIndex) * lw.Weight;
            }
            if (affinity <= 1e-6f) return 0f;
            factor *= affinity >= 1f ? 1f : affinity;
        }

        if (rule.UseAltitude != 0)
        {
            if (altMeters < rule.MinAlt || altMeters > rule.MaxAlt) return 0f;
            float altMult = rule.HasNonConstantAltCurve != 0
                ? EvaluateLut65(rule.AltLutOffset, rule.InvAltSpan > 0f ? (altMeters - rule.MinAlt) * rule.InvAltSpan : 0.5f)
                : rule.AltConstantValue;
            factor *= altMult;
            if (factor <= 1e-6f) return 0f;
        }

        if (rule.UseSlope != 0)
        {
            if (clampedNormalY < rule.CosMaxSlope - 1e-6f || clampedNormalY > rule.CosMinSlope + 1e-6f) return 0f;
            float slopeMult;
            if (rule.HasNonConstantSlopeCurve != 0)
            {
                if (!slopeComputed)
                {
                    slopeDeg = math.degrees(math.acos(clampedNormalY));
                    slopeComputed = true;
                }
                float t = rule.InvSlopeSpan > 0f ? (slopeDeg - rule.MinSlopeDeg) * rule.InvSlopeSpan : 0.5f;
                slopeMult = EvaluateLut65(rule.SlopeLutOffset, t);
            }
            else
            {
                slopeMult = rule.SlopeConstantValue;
            }
            factor *= slopeMult;
            if (factor <= 1e-6f) return 0f;
        }

        return rule.BaseWeight * factor;
    }

    private float ComputeDeterministicYawRadians(int x, int z, int attempt, in NativeSpeciesSamplingRule sp)
    {
        float yawRoll = DeterministicHash01(SeedUInt, x, z, attempt, AttrYaw);
        float twoPi = math.PI * 2f;
        if (IsClumpMode != 0 && sp.AngularDispersion < 0.999f)
        {
            float halfSpread = sp.AngularDispersion * math.PI;
            float v = sp.DominantDirectionRad + (yawRoll * 2f - 1f) * halfSpread;
            return v - math.floor(v / twoPi) * twoPi;
        }
        return yawRoll * twoPi;
    }

    private static quaternion FromToRotationUp(float3 toNormal)
    {
        float3 n = math.normalizesafe(toNormal, new float3(0f, 1f, 0f));
        float d = n.y;
        if (d > 0.999999f) return quaternion.identity;
        if (d < -0.999999f) return quaternion.AxisAngle(new float3(1f, 0f, 0f), math.PI);
        float3 axis = new float3(n.z, 0f, -n.x);
        float s = math.sqrt((1f + d) * 2f);
        float invS = 1f / s;
        return math.normalize(new quaternion(axis.x * invS, 0f, axis.z * invS, s * 0.5f));
    }

    private static float DeterministicHash01(uint seed, int cellX, int cellZ, int attempt, uint attributeId)
    {
        uint h = seed ^ 0x9E3779B9u;
        h ^= unchecked((uint)cellX) * 0x85EBCA6Bu;
        h = (h ^ (h >> 13)) * 0xC2B2AE35u;
        h ^= unchecked((uint)cellZ) * 0x27D4EB2Du;
        h = (h ^ (h >> 15)) * 0x165667B1u;
        h ^= unchecked((uint)attempt) * 0x9E3779B1u;
        h = (h ^ (h >> 13)) * 0x85EBCA77u;
        h ^= attributeId * 0xC2B2AE3Du;
        h ^= h >> 16;
        h *= 0x7FEB352Du;
        h ^= h >> 15;
        h *= 0x846CA68Bu;
        h ^= h >> 16;

        return (h & 0x00FFFFFFu) * (1f / 16777216f);
    }
}

/// <summary>
/// Ordena canonicamente a saída do job paralelo em Burst por (SourceCellX, SourceCellZ, SourceAttemptIndex),
/// eliminando qualquer dependência da ordem de execução das worker threads.
/// </summary>
[BurstCompile]
public struct GrassSortNativeSamplesJob : IJob
{
    public NativeList<NativeGrassBladeSample> Samples;

    public void Execute()
    {
        if (Samples.Length > 1)
            Samples.Sort();
    }
}

/// <summary>
/// Comparador Burst por (BladeTypeIndex, LodPriority01, SourceCellX, SourceCellZ, BladeRandom01),
/// eliminando a ordenação na thread principal durante o streaming assíncrono (Sprint 10.1).
/// </summary>
public struct NativeSpeciesAndLodComparer : IComparer<NativeGrassBladeSample>
{
    public int Compare(NativeGrassBladeSample a, NativeGrassBladeSample b)
    {
        int cmp = a.BladeTypeIndex.CompareTo(b.BladeTypeIndex);
        if (cmp != 0) return cmp;
        cmp = a.LodPriority01.CompareTo(b.LodPriority01);
        if (cmp != 0) return cmp;
        cmp = a.SourceCellX.CompareTo(b.SourceCellX);
        if (cmp != 0) return cmp;
        cmp = a.SourceCellZ.CompareTo(b.SourceCellZ);
        if (cmp != 0) return cmp;
        return a.BladeRandom01.CompareTo(b.BladeRandom01);
    }
}

[BurstCompile]
public struct GrassSortBySpeciesAndLodJob : IJob
{
    public NativeList<NativeGrassBladeSample> Samples;

    public void Execute()
    {
        if (Samples.Length > 1)
            Samples.Sort(new NativeSpeciesAndLodComparer());
    }
}

/// <summary>
/// Alça de requisição assíncrona de amostragem paralela de um chunk/região (pronta para integração com streaming).
/// Libera seus buffers nativos estritamente após JobHandle.Complete().
/// </summary>
public readonly struct GrassAsyncSampleRequest : IDisposable
{
    internal sealed class Slot
    {
        internal ulong Revision;
        internal GrassParallelSampler Owner;
        internal NativeList<NativeGrassBladeSample> Output;
    }

    internal readonly Slot State;
    private readonly ulong _revision;
    public JobHandle Handle { get; }
    public uint SnapshotVersion { get; }
    public uint ProfileVersion { get; }
    public int GenerationToken { get; }
    public bool SortedBySpeciesAndLod { get; }
    public bool IsDisposed => State == null || State.Revision != _revision || State.Owner == null;
    public bool IsCompleted => IsDisposed || Handle.IsCompleted;

    internal GrassAsyncSampleRequest(Slot slot, GrassParallelSampler owner, JobHandle handle,
        NativeList<NativeGrassBladeSample> output, uint snapshotVersion, uint profileVersion, int generationToken, bool sortedBySpeciesAndLod)
    {
        State = slot;
        _revision = ++slot.Revision;
        slot.Owner = owner;
        slot.Output = output;
        Handle = handle;
        SnapshotVersion = snapshotVersion;
        ProfileVersion = profileVersion;
        GenerationToken = generationToken;
        SortedBySpeciesAndLod = sortedBySpeciesAndLod;
    }

    public void CompleteAndDispose()
    {
        if (!IsDisposed) State.Owner.CancelRequestSafely(this);
    }

    public void Dispose() => CompleteAndDispose();
}

/// <summary>
/// Coordenador de amostragem paralela com Unity Jobs + Burst (Sprint 09):
/// compila regras de espécie/habitat em NativeArrays persistentes, agenda jobs paralelos por célula
/// sobre um TerrainNativeSnapshot versionado e preserva fallback síncrono automático.
/// </summary>
public sealed class GrassParallelSampler : IDisposable
{
    public const float DocumentedMaxPositionToleranceMeters = 0.005f; // 5 mm (tolerância documentada antes dos testes)

    private readonly GrassDistributionSampler _syncFallback;
    private readonly GrassDistributionSettings _settings;
    private readonly uint _seedUInt;
    private readonly float _totalSpeciesWeight;
    private readonly float _defaultPlantChance;
    private readonly float _weightedAverageBladesPerClump;
    private readonly bool _hasAnyHabitatRules;
    private readonly bool _anySpeciesUsesLayerRules;

    private NativeArray<NativeSpeciesSamplingRule> _speciesRules;
    private NativeArray<NativeSpeciesLayerWeight> _layerWeights;
    private NativeArray<float> _curveLuts;
    private readonly List<GrassAsyncSampleRequest> _inFlight = new List<GrassAsyncSampleRequest>(16);
    private readonly Stack<GrassAsyncSampleRequest.Slot> _requestPool = new Stack<GrassAsyncSampleRequest.Slot>(16);
    private readonly Stack<NativeList<NativeGrassBladeSample>> _outputBufferPool = new Stack<NativeList<NativeGrassBladeSample>>(8);
    private const int MaxPooledOutputBuffers = 8;
    private long _pooledNativeCapacityBytes;
    private long _activeNativeCapacityBytes;
    private long _peakTotalNativeBytes;

    private static long SampleStrideBytes => Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<NativeGrassBladeSample>();

    private NativeList<NativeGrassBladeSample> AcquireOutputBuffer(int minCapacity)
    {
        long stride = SampleStrideBytes;
        NativeList<NativeGrassBladeSample> buf;
        if (_outputBufferPool.Count > 0)
        {
            buf = _outputBufferPool.Pop();
            _pooledNativeCapacityBytes = Math.Max(0L, _pooledNativeCapacityBytes - (long)buf.Capacity * stride);
            buf.Clear();
            if (buf.Capacity < minCapacity)
                buf.SetCapacity(minCapacity);
        }
        else
        {
            buf = new NativeList<NativeGrassBladeSample>(minCapacity, Allocator.Persistent);
        }

        _activeNativeCapacityBytes += (long)buf.Capacity * stride;
        long total = _pooledNativeCapacityBytes + _activeNativeCapacityBytes;
        if (total > _peakTotalNativeBytes)
            _peakTotalNativeBytes = total;
        return buf;
    }

    private void ReleaseOutputBuffer(NativeList<NativeGrassBladeSample> buf)
    {
        if (!buf.IsCreated) return;
        long capBytes = (long)buf.Capacity * SampleStrideBytes;
        _activeNativeCapacityBytes = Math.Max(0L, _activeNativeCapacityBytes - capBytes);
        // Reutiliza buffers de até ~32k amostras no pool persistente (evita TempJob 4-frame limit e malloc/free)
        if (!IsDisposed && _outputBufferPool.Count < MaxPooledOutputBuffers && buf.Capacity <= 32768)
        {
            buf.Clear();
            _outputBufferPool.Push(buf);
            _pooledNativeCapacityBytes += capBytes;
            long total = _pooledNativeCapacityBytes + _activeNativeCapacityBytes;
            if (total > _peakTotalNativeBytes)
                _peakTotalNativeBytes = total;
        }
        else
        {
            buf.Dispose();
        }
    }

    public bool UseBurstParallel { get; set; } = true;
    public bool IsDisposed { get; private set; }
    public int InFlightJobCount => _inFlight.Count;
    public int PooledNativeBufferCount => _outputBufferPool.Count;
    public long PooledNativeCapacityBytes => _pooledNativeCapacityBytes;
    public long ActiveNativeCapacityBytes => _activeNativeCapacityBytes;
    public long PeakTotalNativeBytes => _peakTotalNativeBytes;

    public GrassParallelSampler(
        GrassDistributionSampler syncFallback,
        List<BladeType> bladeTypes,
        int alphamapLayerCount)
    {
        _syncFallback = syncFallback;
        _settings = syncFallback != null ? syncFallback.Settings : default;
        _seedUInt = unchecked((uint)_settings.Seed);
        _weightedAverageBladesPerClump = syncFallback != null ? syncFallback.WeightedAverageBladesPerClump : 1f;
        _hasAnyHabitatRules = syncFallback != null && syncFallback.HasAnyHabitatRules;

        int speciesCount = bladeTypes != null ? bladeTypes.Count : 0;
        List<NativeSpeciesLayerWeight> flatLayerWeights = new List<NativeSpeciesLayerWeight>(16);
        List<float> flatLuts = new List<float>(256);

        _speciesRules = new NativeArray<NativeSpeciesSamplingRule>(Mathf.Max(1, speciesCount), Allocator.Persistent, NativeArrayOptions.ClearMemory);
        float wSum = 0f;
        bool anyLayers = false;

        for (int i = 0; i < speciesCount; i++)
        {
            BladeType bt = bladeTypes[i];
            if (bt == null) continue;

            float baseW = Mathf.Max(0.05f, bt.SpeciesWeight);
            wSum += baseW;
            GrassClumpSettings cs = bt.ClumpSettings;
            var hab = bt.HabitatSettings;

            NativeSpeciesSamplingRule rule = new NativeSpeciesSamplingRule
            {
                Valid = 1,
                BaseWeight = baseW,
                DensityMultiplier = bt.DensityMultiplier,
                BladesPerClump = Mathf.Max(1, cs.BladesPerClump),
                ClumpRadius = cs.ClumpRadius,
                DominantDirectionRad = cs.DominantDirectionDegrees * Mathf.Deg2Rad,
                AngularDispersion = cs.AngularDispersion,
                MaxSlopeForFullRadius = cs.MaxSlopeForFullRadius,
                AltLutOffset = -1,
                SlopeLutOffset = -1,
                AltConstantValue = 1f,
                SlopeConstantValue = 1f
            };

            if (hab != null && hab.LayerWeights != null && hab.LayerWeights.Count > 0)
            {
                rule.HasLayerRules = 1;
                rule.LayerRuleStart = flatLayerWeights.Count;
                var lw = hab.LayerWeights;
                int added = 0;
                for (int k = 0; k < lw.Count; k++)
                {
                    if (lw[k].LayerIndex >= 0 && lw[k].LayerIndex < alphamapLayerCount && lw[k].Weight > 0f)
                    {
                        flatLayerWeights.Add(new NativeSpeciesLayerWeight { LayerIndex = lw[k].LayerIndex, Weight = lw[k].Weight });
                        added++;
                    }
                }
                rule.LayerRuleCount = added;
                if (added > 0) anyLayers = true;
            }

            if (hab != null && hab.UseAltitudeFilter)
            {
                rule.UseAltitude = 1;
                rule.MinAlt = Mathf.Min(hab.MinAltitudeMeters, hab.MaxAltitudeMeters);
                rule.MaxAlt = Mathf.Max(hab.MinAltitudeMeters, hab.MaxAltitudeMeters);
                float span = rule.MaxAlt - rule.MinAlt;
                rule.InvAltSpan = span > 1e-4f ? (1f / span) : 0f;
                CompileLutIntoFlat(hab.AltitudeCurve, flatLuts, out byte nonConst, out float constVal, out int offset);
                rule.HasNonConstantAltCurve = nonConst;
                rule.AltConstantValue = constVal;
                rule.AltLutOffset = offset;
            }

            if (hab != null && hab.UseSlopeFilter)
            {
                rule.UseSlope = 1;
                float minS = Mathf.Min(hab.MinSlopeDegrees, hab.MaxSlopeDegrees);
                float maxS = Mathf.Max(hab.MinSlopeDegrees, hab.MaxSlopeDegrees);
                rule.CosMinSlope = Mathf.Cos(minS * Mathf.Deg2Rad);
                rule.CosMaxSlope = Mathf.Cos(maxS * Mathf.Deg2Rad);
                rule.MinSlopeDeg = minS;
                float span = maxS - minS;
                rule.InvSlopeSpan = span > 1e-4f ? (1f / span) : 0f;
                CompileLutIntoFlat(hab.SlopeCurve, flatLuts, out byte nonConst, out float constVal, out int offset);
                rule.HasNonConstantSlopeCurve = nonConst;
                rule.SlopeConstantValue = constVal;
                rule.SlopeLutOffset = offset;
            }

            _speciesRules[i] = rule;
        }

        _totalSpeciesWeight = Mathf.Max(0.05f, wSum);
        _defaultPlantChance = (speciesCount > 0 && bladeTypes[0] != null) ? Mathf.Clamp01(bladeTypes[0].DensityMultiplier / 5f) : 1f;
        _anySpeciesUsesLayerRules = anyLayers;

        _layerWeights = new NativeArray<NativeSpeciesLayerWeight>(Mathf.Max(1, flatLayerWeights.Count), Allocator.Persistent);
        for (int i = 0; i < flatLayerWeights.Count; i++) _layerWeights[i] = flatLayerWeights[i];

        _curveLuts = new NativeArray<float>(Mathf.Max(1, flatLuts.Count), Allocator.Persistent);
        for (int i = 0; i < flatLuts.Count; i++) _curveLuts[i] = flatLuts[i];
    }

    private static void CompileLutIntoFlat(AnimationCurve curve, List<float> flatLuts, out byte isNonConstant, out float constantValue, out int offset)
    {
        if (curve == null || curve.length == 0)
        {
            isNonConstant = 0;
            constantValue = 1f;
            offset = -1;
            return;
        }

        const int lutSize = 65;
        float invMax = 1f / (lutSize - 1);
        float minV = float.MaxValue;
        float maxV = float.MinValue;
        int start = flatLuts.Count;

        for (int i = 0; i < lutSize; i++)
        {
            float v = Mathf.Clamp01(curve.Evaluate(i * invMax));
            flatLuts.Add(v);
            if (v < minV) minV = v;
            if (v > maxV) maxV = v;
        }

        if (maxV - minV <= 1e-4f)
        {
            flatLuts.RemoveRange(start, lutSize);
            isNonConstant = 0;
            constantValue = (minV + maxV) * 0.5f;
            offset = -1;
            return;
        }

        isNonConstant = 1;
        constantValue = 1f;
        offset = start;
    }

    /// <summary>
    /// Agenda a amostragem paralela em Burst para uma região de células [xStart..xEnd) × [zStart..zEnd).
    /// Retorna uma requisi??o inativa (IsDisposed) se fallback síncrono for necessário.
    /// </summary>
    public GrassAsyncSampleRequest ScheduleRegionSamplingAsync(
        TerrainNativeSnapshot snapshot,
        int xStart,
        int xEnd,
        int zStart,
        int zEnd,
        float minMultiplier = 0f,
        float maxMultiplier = 1f,
        bool computeFullRotation = true,
        int generationToken = 0,
        bool sortBySpeciesAndLod = false)
    {
        if (IsDisposed || !UseBurstParallel || snapshot == null || !snapshot.IsCreated)
            return default;

        int x0 = Mathf.Clamp(xStart, 0, snapshot.TerrainWidth);
        int x1 = Mathf.Clamp(xEnd, x0, snapshot.TerrainWidth);
        int z0 = Mathf.Clamp(zStart, 0, snapshot.TerrainHeight);
        int z1 = Mathf.Clamp(zEnd, z0, snapshot.TerrainHeight);
        int xCount = x1 - x0;
        int zCount = z1 - z0;
        int cellCount = xCount * zCount;
        if (cellCount <= 0)
            return default;

        float invW = 1f / Mathf.Max(1, snapshot.TerrainWidth);
        float invH = 1f / Mathf.Max(1, snapshot.TerrainHeight);
        float cellAreaM2 = Mathf.Max(0.0001f, snapshot.TerrainSize.x * invW) * Mathf.Max(0.0001f, snapshot.TerrainSize.z * invH);
        bool isClumpMode = _settings.DistributionMode == GrassDistributionMode.Clumps;
        float baseClumpsPerCell = isClumpMode
            ? Mathf.Max(0f, _settings.TargetBladesPerSquareMeter) * cellAreaM2 / Mathf.Max(1f, _weightedAverageBladesPerClump)
            : Mathf.Max(1, _settings.GrassDensity);

        float clampedMin = Mathf.Max(0f, minMultiplier);
        float clampedMax = Mathf.Max(clampedMin, maxMultiplier);
        int maxPerCell = Mathf.CeilToInt(baseClumpsPerCell * clampedMax) + 2;
        int capacity = Mathf.Max(64, cellCount * maxPerCell);

        NativeList<NativeGrassBladeSample> nativeOut = AcquireOutputBuffer(capacity);

        GrassCellSampleParallelJob sampleJob = new GrassCellSampleParallelJob
        {
            XStart = x0,
            ZStart = z0,
            ZCount = zCount,
            TerrainPosition = snapshot.TerrainPosition,
            TerrainSize = snapshot.TerrainSize,
            TerrainWidth = snapshot.TerrainWidth,
            TerrainHeight = snapshot.TerrainHeight,
            HeightmapResolution = snapshot.HeightmapResolution,
            AlphamapWidth = snapshot.AlphamapWidth,
            AlphamapHeight = snapshot.AlphamapHeight,
            AlphamapLayers = snapshot.AlphamapLayers,
            DensityMaskWidth = snapshot.DensityMaskWidth,
            DensityMaskHeight = snapshot.DensityMaskHeight,
            HasDensityMask = snapshot.HasDensityMask ? (byte)1 : (byte)0,
            HasNoisePassMask = snapshot.HasNoisePassMask ? (byte)1 : (byte)0,
            SeedUInt = _seedUInt,
            UseWorldCellCoords = _settings.NoiseSpaceMode == GrassNoiseSpaceMode.WorldMeters ? (byte)1 : (byte)0,
            IsClumpMode = isClumpMode ? (byte)1 : (byte)0,
            HasAnyHabitatRules = _hasAnyHabitatRules ? (byte)1 : (byte)0,
            AnySpeciesUsesLayerRules = _anySpeciesUsesLayerRules ? (byte)1 : (byte)0,
            ComputeFullRotation = computeFullRotation ? (byte)1 : (byte)0,
            HasTerrainColorMap = _settings.HasTerrainColorMap ? (byte)1 : (byte)0,
            BaseClumpsPerCell = baseClumpsPerCell,
            MinMultiplier = clampedMin,
            MaxMultiplier = clampedMax,
            LeafDispersion = Mathf.Max(0f, _settings.LeafDispersion),
            MinTextureWeight = _settings.MinTextureWeight,
            TerrainNormalBlend = _settings.TerrainNormalBlend,
            MinScaleMultiplier = _settings.MinScaleMultiplier,
            MaxScaleMultiplier = _settings.MaxScaleMultiplier,
            TotalSpeciesWeight = _totalSpeciesWeight,
            DefaultPlantChance = _defaultPlantChance,
            Heights = snapshot.Heights,
            Alphamaps = snapshot.Alphamaps,
            AllowedLayerFlags = snapshot.AllowedLayerFlags,
            DensityMaskR = snapshot.DensityMaskR,
            CellNoisePassMask = snapshot.CellNoisePassMask,
            SpeciesRules = _speciesRules,
            SpeciesLayerWeights = _layerWeights,
            CurveLuts = _curveLuts,
            Output = nativeOut.AsParallelWriter()
        };

        int innerBatch = Mathf.Clamp(cellCount / 16, 16, 128);
        JobHandle sampleHandle = sampleJob.Schedule(cellCount, innerBatch);
        // Apenas sampleJob lê os NativeArrays do snapshot; sortHandle opera exclusivamente sobre nativeOut
        snapshot.RegisterReaderDependency(sampleHandle);
        JobHandle sortHandle = sortBySpeciesAndLod
            ? new GrassSortBySpeciesAndLodJob { Samples = nativeOut }.Schedule(sampleHandle)
            : new GrassSortNativeSamplesJob { Samples = nativeOut }.Schedule(sampleHandle);
        JobHandle.ScheduleBatchedJobs();

        var slot = _requestPool.Count > 0 ? _requestPool.Pop() : new GrassAsyncSampleRequest.Slot();
        var req = new GrassAsyncSampleRequest(slot, this, sortHandle, nativeOut, snapshot.DataVersion, snapshot.ProfileVersion, generationToken, sortBySpeciesAndLod);
        _inFlight.Add(req);
        return req;
    }

    /// <summary>
    /// Completa uma requisição assíncrona, copia os resultados para a thread principal e libera o NativeList com segurança.
    /// </summary>
    public int CompleteAndCopyToBatch(
        GrassAsyncSampleRequest request,
        List<GrassBladeSample> outputBatch,
        ref bool hasAnySample,
        ref Vector3 minPos,
        ref Vector3 maxPos)
    {
        if (request.IsDisposed || request.State.Owner != this)
            return 0;

        request.Handle.Complete();

        int count = request.State.Output.IsCreated ? request.State.Output.Length : 0;
        if (outputBatch != null && count > 0)
        {
            if (outputBatch.Capacity < outputBatch.Count + count)
                outputBatch.Capacity = outputBatch.Count + count;

            for (int i = 0; i < count; i++)
            {
                GrassBladeSample s = request.State.Output[i].ToManagedSample();
                outputBatch.Add(s);
                if (!hasAnySample)
                {
                    minPos = s.RootWorldPosition;
                    maxPos = s.RootWorldPosition;
                    hasAnySample = true;
                }
                else
                {
                    minPos = Vector3.Min(minPos, s.RootWorldPosition);
                    maxPos = Vector3.Max(maxPos, s.RootWorldPosition);
                }
            }
        }

        ReleaseRequest(request);
        return count;
    }

    /// <summary>
    /// Cancela com segurança uma requisição em andamento: aguarda Handle.Complete() antes de liberar o NativeList (zero vazamento).
    /// </summary>
    public void CancelRequestSafely(GrassAsyncSampleRequest request)
    {
        if (request.IsDisposed || request.State.Owner != this) return;
        request.Handle.Complete();
        ReleaseRequest(request);
    }

    private void ReleaseRequest(GrassAsyncSampleRequest request)
    {
        // A c?pia antiga conserva a revis?o original mesmo quando o slot ? reutilizado.
        var slot = request.State;
        int index = _inFlight.Count - 1;
        while (index >= 0 && _inFlight[index].State != slot) index--;
        if (index < 0) return;
        _inFlight.RemoveAt(index);
        ReleaseOutputBuffer(slot.Output);
        slot.Output = default;
        slot.Owner = null;
        if (_requestPool.Count < 32)
            _requestPool.Push(slot);
    }

    /// <summary>
    /// Amostra uma região usando Jobs + Burst (com fallback síncrono automático se indisponível ou desativado).
    /// </summary>
    public int SampleRegionWithFallback(
        TerrainNativeSnapshot snapshot,
        int xStart,
        int xEnd,
        int zStart,
        int zEnd,
        float minMultiplier,
        float maxMultiplier,
        bool computeFullRotation,
        List<GrassBladeSample> outputBatch,
        ref bool hasAnySample,
        ref Vector3 minPos,
        ref Vector3 maxPos,
        out bool usedParallelBurst)
    {
        if (UseBurstParallel && !IsDisposed && snapshot != null && snapshot.IsCreated)
        {
            try
            {
                GrassAsyncSampleRequest req = ScheduleRegionSamplingAsync(snapshot, xStart, xEnd, zStart, zEnd, minMultiplier, maxMultiplier, computeFullRotation);
                if (!req.IsDisposed)
                {
                    usedParallelBurst = true;
                    return CompleteAndCopyToBatch(req, outputBatch, ref hasAnySample, ref minPos, ref maxPos);
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[GrassParallelSampler] Falha no caminho Jobs+Burst; acionando fallback síncrono: {ex.Message}");
            }
        }

        usedParallelBurst = false;
        if (_syncFallback == null) return 0;
        long dummyCandidates = 0L;
        return _syncFallback.AppendCellRangeProgressive(
            xStart, xEnd, zStart, zEnd, minMultiplier, maxMultiplier,
            outputBatch, ref hasAnySample, ref minPos, ref maxPos, ref dummyCandidates, computeFullRotation);
    }

    public void CompleteAllInFlight()
    {
        for (int i = _inFlight.Count - 1; i >= 0; i--)
        {
            CancelRequestSafely(_inFlight[i]);
        }
        _inFlight.Clear();
    }

    public void Dispose()
    {
        if (IsDisposed) return;
        IsDisposed = true;
        CompleteAllInFlight();
        while (_outputBufferPool.Count > 0)
        {
            var buf = _outputBufferPool.Pop();
            if (buf.IsCreated) buf.Dispose();
        }
        _pooledNativeCapacityBytes = 0L;
        _activeNativeCapacityBytes = 0L;
        if (_speciesRules.IsCreated) _speciesRules.Dispose();
        if (_layerWeights.IsCreated) _layerWeights.Dispose();
        if (_curveLuts.IsCreated) _curveLuts.Dispose();
    }
}
