using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

/// <summary>
/// Tipo de alteração sobre os dados do terreno ou perfil de vegetação que determina quais regiões ficam desatualizadas.
/// </summary>
public enum TerrainInvalidationKind
{
    None = 0,
    AlphamapPaint = 1,
    HeightSculpt = 2,
    DensityMaskEdit = 3,
    GlobalProfileChange = 4
}

/// <summary>
/// Descreve a região mundial e a faixa de chunks desatualizados após pintura, escultura, edição de máscara ou alteração global.
/// </summary>
public struct TerrainInvalidationRegion
{
    public Bounds WorldBounds;
    public TerrainInvalidationKind Kind;
    public uint ResultingVersion;
    public bool IsGlobal;
    public int MinChunkX;
    public int MaxChunkX;
    public int MinChunkZ;
    public int MaxChunkZ;

    public int AffectedChunkCount =>
        (MaxChunkX >= MinChunkX && MaxChunkZ >= MinChunkZ)
            ? (MaxChunkX - MinChunkX + 1) * (MaxChunkZ - MinChunkZ + 1)
            : 0;
}

/// <summary>
/// Snapshot nativo versionado (NativeArray) extraído de TerrainDataProcessor na thread principal
/// para leitura segura e sem alocações GC em Jobs + Burst (Sprint 09).
/// Deve ser descartado via Dispose() apenas após a conclusão de todos os JobHandles que o referenciam.
/// </summary>
public sealed class TerrainNativeSnapshot : IDisposable
{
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
    public bool HasDensityMask;
    public bool HasNoisePassMask;

    public uint DataVersion;
    public uint HeightVersion;
    public uint AlphamapVersion;
    public uint DensityMaskVersion;
    public uint ProfileVersion;

    public NativeArray<float> Heights;
    public NativeArray<float3> Normals;
    public NativeArray<float> Alphamaps;
    public NativeArray<byte> AllowedLayerFlags;
    public NativeArray<byte> DensityMaskR;
    public NativeArray<byte> CellNoisePassMask;

    // Dependência explícita de todos os jobs leitores ativos (proteção contra escrita/descarte concorrente)
    private JobHandle _activeReadersHandle;
    public bool HasPendingReaders => !_activeReadersHandle.IsCompleted;

    /// <summary>
    /// Registra um JobHandle leitor que acessa os NativeArrays deste snapshot.
    /// Qualquer escrita regional, realocação ou Dispose aguardará sua conclusão automaticamente.
    /// </summary>
    public void RegisterReaderDependency(JobHandle readerHandle)
    {
        _activeReadersHandle = JobHandle.CombineDependencies(_activeReadersHandle, readerHandle);
    }

    /// <summary>
    /// Aguarda todos os jobs leitores ativos antes de mutar, realocar ou descartar o snapshot.
    /// </summary>
    public void CompleteActiveReaders()
    {
        _activeReadersHandle.Complete();
        _activeReadersHandle = default;
    }

    public bool IsCreated => Heights.IsCreated && Normals.IsCreated && AllowedLayerFlags.IsCreated;

    public long EstimatedNativeBytes
    {
        get
        {
            long total = 0L;
            if (Heights.IsCreated) total += (long)Heights.Length * sizeof(float);
            if (Normals.IsCreated) total += (long)Normals.Length * 12L;
            if (Alphamaps.IsCreated) total += (long)Alphamaps.Length * sizeof(float);
            if (AllowedLayerFlags.IsCreated) total += AllowedLayerFlags.Length;
            if (DensityMaskR.IsCreated) total += DensityMaskR.Length;
            if (CellNoisePassMask.IsCreated) total += CellNoisePassMask.Length;
            return total;
        }
    }

    public bool MatchesDimensions(
        int terrainW,
        int terrainH,
        int heightRes,
        int alphaW,
        int alphaH,
        int alphaLayers,
        int densityW,
        int densityH)
    {
        return IsCreated &&
               TerrainWidth == terrainW &&
               TerrainHeight == terrainH &&
               HeightmapResolution == heightRes &&
               AlphamapWidth == alphaW &&
               AlphamapHeight == alphaH &&
               AlphamapLayers == alphaLayers &&
               DensityMaskWidth == densityW &&
               DensityMaskHeight == densityH;
    }

    public void Allocate(
        int terrainW,
        int terrainH,
        int heightRes,
        int alphaW,
        int alphaH,
        int alphaLayers,
        int densityW,
        int densityH,
        bool allocateNoiseMask,
        Allocator allocator = Allocator.Persistent)
    {
        Dispose();

        TerrainWidth = Mathf.Max(0, terrainW);
        TerrainHeight = Mathf.Max(0, terrainH);
        HeightmapResolution = Mathf.Max(0, heightRes);
        AlphamapWidth = Mathf.Max(0, alphaW);
        AlphamapHeight = Mathf.Max(0, alphaH);
        AlphamapLayers = Mathf.Max(0, alphaLayers);
        DensityMaskWidth = Mathf.Max(0, densityW);
        DensityMaskHeight = Mathf.Max(0, densityH);
        HasDensityMask = DensityMaskWidth > 0 && DensityMaskHeight > 0;
        HasNoisePassMask = allocateNoiseMask && TerrainWidth > 0 && TerrainHeight > 0;

        int hLen = HeightmapResolution * HeightmapResolution;
        int aLen = AlphamapHeight * AlphamapWidth * AlphamapLayers;
        int dLen = HasDensityMask ? (DensityMaskWidth * DensityMaskHeight) : 0;
        int nLen = HasNoisePassMask ? (TerrainWidth * TerrainHeight) : 0;

        Heights = new NativeArray<float>(Mathf.Max(0, hLen), allocator, NativeArrayOptions.UninitializedMemory);
        Normals = new NativeArray<float3>(Mathf.Max(0, hLen), allocator, NativeArrayOptions.UninitializedMemory);
        Alphamaps = new NativeArray<float>(Mathf.Max(0, aLen), allocator, NativeArrayOptions.UninitializedMemory);
        AllowedLayerFlags = new NativeArray<byte>(Mathf.Max(0, AlphamapLayers), allocator, NativeArrayOptions.ClearMemory);
        DensityMaskR = new NativeArray<byte>(Mathf.Max(0, dLen), allocator, NativeArrayOptions.UninitializedMemory);
        CellNoisePassMask = new NativeArray<byte>(Mathf.Max(0, nLen), allocator, NativeArrayOptions.UninitializedMemory);
    }

    public void Dispose()
    {
        CompleteActiveReaders();
        if (Heights.IsCreated) Heights.Dispose();
        if (Normals.IsCreated) Normals.Dispose();
        if (Alphamaps.IsCreated) Alphamaps.Dispose();
        if (AllowedLayerFlags.IsCreated) AllowedLayerFlags.Dispose();
        if (DensityMaskR.IsCreated) DensityMaskR.Dispose();
        if (CellNoisePassMask.IsCreated) CellNoisePassMask.Dispose();
    }
}
