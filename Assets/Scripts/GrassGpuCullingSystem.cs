using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Telemetria assíncrona retornada pela GPU via AsyncGPUReadback (0 stall síncrono na CPU).
/// Mantém instâncias efetivamente desenhadas estritamente separadas de instâncias residentes.
/// </summary>
public struct GrassGpuCullingTelemetry
{
    public bool HasValidSample;
    public int CandidateSlices;
    public int VisibleSlices;
    public int DistanceCulledSlices;
    public int FrustumCulledSlices;
    public int OcclusionCulledSlices;
    public int DrawnInstances;
    public int EstimatedBlades;
    public long DrawnTriangles;
    public int ActiveCommands;
    public int TotalCommandSlots;
    public int TelemetryAgeFrames;
    public int EmptyCommandSlots => Mathf.Max(0, TotalCommandSlots - ActiveCommands);
}

/// <summary>
/// Protótipo opcional de culling e compactação de comandos indiretos na GPU via Compute Shader (Sprint 08).
/// Evita qualquer leitura de volta (GetData) pela CPU a cada quadro e mantém fallback automático
/// para o caminho compatível em CPU quando compute shaders não são suportados ou o recurso está desativado.
/// </summary>
public sealed class GrassGpuCullingSystem : IDisposable
{
    public const string ComputeShaderResourcePath = "GrassGpuCulling";

    [StructLayout(LayoutKind.Sequential)]
    public struct GpuCandidateSlice
    {
        public Vector4 BoundsCenterAndUnused;
        public Vector4 BoundsExtentsAndLayer;
        public uint StartInstance;
        public uint InstanceCount;
        public uint SpeciesIndex;
        public uint ResidentLodBand;
        public Vector4 QuantOriginAndScaleMin;
        public Vector4 QuantExtentAndScaleRange;

        public const int StrideBytes = 16 * 5; // 80 bytes
    }

    public sealed class BlockGpuState : IDisposable
    {
        public GraphicsBuffer CandidateBuffer;
        public GraphicsBuffer BucketBaseOffsetsBuffer;
        public GraphicsBuffer BucketCapacitiesBuffer;
        public GraphicsBuffer BucketWriteCountersBuffer;
        public GraphicsBuffer MeshArgsBuffer;
        public GraphicsBuffer TelemetryBuffer;
        public bool TelemetryReadbackPending;
        public int LastTelemetryFrame;
        public GrassGpuCullingTelemetry LastTelemetry;

        public GpuCandidateSlice[] CandidateStaging;
        public uint[] BucketBaseOffsets;
        public uint[] BucketCapacities;
        public uint[] MeshArgsStaging; // uint4 packed as 4 uints per (species, band)

        public int CandidateCount;
        public int TotalCommandSlots;
        public int BucketCount;
        public bool IsDirty = true;

        public long TrackedGpuBytes
        {
            get
            {
                long sum = 0L;
                if (CandidateBuffer != null) sum += (long)CandidateBuffer.count * GpuCandidateSlice.StrideBytes;
                if (BucketBaseOffsetsBuffer != null) sum += (long)BucketBaseOffsetsBuffer.count * 4L;
                if (BucketCapacitiesBuffer != null) sum += (long)BucketCapacitiesBuffer.count * 4L;
                if (BucketWriteCountersBuffer != null) sum += (long)BucketWriteCountersBuffer.count * 4L;
                if (MeshArgsBuffer != null) sum += (long)MeshArgsBuffer.count * 16L;
                if (TelemetryBuffer != null) sum += (long)TelemetryBuffer.count * 4L;
                return sum;
            }
        }

        public void Dispose()
        {
            CandidateBuffer?.Release();
            CandidateBuffer = null;
            BucketBaseOffsetsBuffer?.Release();
            BucketBaseOffsetsBuffer = null;
            BucketCapacitiesBuffer?.Release();
            BucketCapacitiesBuffer = null;
            BucketWriteCountersBuffer?.Release();
            BucketWriteCountersBuffer = null;
            MeshArgsBuffer?.Release();
            MeshArgsBuffer = null;
            TelemetryBuffer?.Release();
            TelemetryBuffer = null;
            TelemetryReadbackPending = false;
            LastTelemetry = default;
            CandidateStaging = null;
            BucketBaseOffsets = null;
            BucketCapacities = null;
            MeshArgsStaging = null;
            CandidateCount = 0;
            TotalCommandSlots = 0;
            BucketCount = 0;
            IsDirty = true;
        }
    }

    private static readonly int _candidatesId = Shader.PropertyToID("_Candidates");
    private static readonly int _meshArgsId = Shader.PropertyToID("_MeshArgsBySpeciesBand");
    private static readonly int _bucketBaseOffsetsId = Shader.PropertyToID("_BucketBaseOffsets");
    private static readonly int _bucketCapacitiesId = Shader.PropertyToID("_BucketCapacities");
    private static readonly int _outputCommandsId = Shader.PropertyToID("_OutputCommands");
    private static readonly int _outputTransformsId = Shader.PropertyToID("_OutputTransforms");
    private static readonly int _outputChunkInteractorMasksId = Shader.PropertyToID("_OutputChunkInteractorMasks");
    private static readonly int _interactorCountId = Shader.PropertyToID("_InteractorCount");
    private static readonly int _interactionMaxDistSqrId = Shader.PropertyToID("_InteractionMaxDistSqr");
    private static readonly int _hasActiveTrailsId = Shader.PropertyToID("_HasActiveTrails");
    private static readonly int _activeTrailBoundsMinId = Shader.PropertyToID("_ActiveTrailBoundsMin");
    private static readonly int _activeTrailBoundsMaxId = Shader.PropertyToID("_ActiveTrailBoundsMax");
    private static readonly int _trailTileGridParamsId = Shader.PropertyToID("_TrailTileGridParams");
    private static readonly int _activeTrailTileMask0Id = Shader.PropertyToID("_ActiveTrailTileMask0");
    private static readonly int _activeTrailTileMask1Id = Shader.PropertyToID("_ActiveTrailTileMask1");
    private static readonly int _interactorPosRadiusId = Shader.PropertyToID("_InteractorPosRadius");
    private static readonly int _interactorShapeParamsId = Shader.PropertyToID("_InteractorShapeParams");
    private static readonly int _bucketWriteCountersId = Shader.PropertyToID("_BucketWriteCounters");
    private static readonly int _telemetryCountersId = Shader.PropertyToID("_TelemetryCounters");

    private static readonly int _candidateCountId = Shader.PropertyToID("_CandidateCount");
    private static readonly int _totalCommandSlotsId = Shader.PropertyToID("_TotalCommandSlots");
    private static readonly int _bucketCountId = Shader.PropertyToID("_BucketCount");
    private static readonly int _speciesCountId = Shader.PropertyToID("_SpeciesCount");
    private static readonly int _bandCountId = Shader.PropertyToID("_BandCount");
    private static readonly int _useDistanceCullingId = Shader.PropertyToID("_UseDistanceCulling");
    private static readonly int _useFrustumCullingId = Shader.PropertyToID("_UseFrustumCulling");
    private static readonly int _useHorizontalMetricId = Shader.PropertyToID("_UseHorizontalMetric");
    private static readonly int _useLodId = Shader.PropertyToID("_UseLod");
    private static readonly int _useSmoothLodId = Shader.PropertyToID("_UseSmoothLod");
    private static readonly int _useDynamicDensityPrefixId = Shader.PropertyToID("_UseDynamicDensityPrefix");
    private static readonly int _useTerrainHeightOcclusionId = Shader.PropertyToID("_UseTerrainHeightOcclusion");
    private static readonly int _maxRenderDistSqrId = Shader.PropertyToID("_MaxRenderDistSqr");
    private static readonly int _frustumPaddingId = Shader.PropertyToID("_FrustumPadding");
    private static readonly int _cameraPositionId = Shader.PropertyToID("_CameraPosition");
    private static readonly int _frustumPlanesId = Shader.PropertyToID("_FrustumPlanes");
    private static readonly int _lodBandMaxDistAndDensityId = Shader.PropertyToID("_LodBandMaxDistAndDensity");
    private static readonly int _terrainHeightmapTexId = Shader.PropertyToID("_TerrainHeightmapTex");
    private static readonly int _terrainWorldPosId = Shader.PropertyToID("_TerrainWorldPos");
    private static readonly int _terrainWorldSizeId = Shader.PropertyToID("_TerrainWorldSize");

    private ComputeShader _computeShader;
    private int _clearKernel = -1;
    private int _cullKernel = -1;
    private readonly List<BlockGpuState> _blockStates = new List<BlockGpuState>(16);
    private readonly Vector4[] _frustumPlanesVec = new Vector4[6];
    private readonly Vector4[] _lodBandParamsVec = new Vector4[GrassLodSettings.MaxSupportedBands];
    private readonly int[] _trailTileMask0 = new int[4];
    private readonly int[] _trailTileMask1 = new int[4];
    private Texture2D _terrainHeightTex;
    private Terrain _cachedOcclusionTerrain;
    private Vector3 _terrainWorldPos;
    private Vector3 _terrainWorldSize;
    private bool _isDisposed;

    /// <summary>
    /// Flag de teste para validar fallback automático em plataformas sem suporte a Compute Shaders.
    /// </summary>
    public static bool ForceUnsupportedForTesting { get; set; }

    public bool IsReady => _computeShader != null && _clearKernel >= 0 && _cullKernel >= 0 && IsPlatformSupported();
    public int LastDispatchCount { get; private set; }
    public bool UsedFallbackLastFrame { get; private set; }
    public bool EnableAsyncTelemetry { get; set; } = true;
    public int TelemetryReadbackIntervalFrames { get; set; } = 4;
    private int _frameCounter;

    /// <summary>
    /// Agrega a telemetria assíncrona mais recente de todos os blocos GPU (sem bloquear a CPU).
    /// </summary>
    public GrassGpuCullingTelemetry GetAggregatedTelemetry()
    {
        GrassGpuCullingTelemetry agg = default;
        int maxAge = 0;
        for (int i = 0; i < _blockStates.Count; i++)
        {
            BlockGpuState st = _blockStates[i];
            if (st == null || !st.LastTelemetry.HasValidSample)
                continue;
            agg.HasValidSample = true;
            agg.CandidateSlices += st.LastTelemetry.CandidateSlices;
            agg.VisibleSlices += st.LastTelemetry.VisibleSlices;
            agg.DistanceCulledSlices += st.LastTelemetry.DistanceCulledSlices;
            agg.FrustumCulledSlices += st.LastTelemetry.FrustumCulledSlices;
            agg.OcclusionCulledSlices += st.LastTelemetry.OcclusionCulledSlices;
            agg.DrawnInstances += st.LastTelemetry.DrawnInstances;
            agg.EstimatedBlades += st.LastTelemetry.EstimatedBlades;
            agg.DrawnTriangles += st.LastTelemetry.DrawnTriangles;
            agg.ActiveCommands += st.LastTelemetry.ActiveCommands;
            agg.TotalCommandSlots += st.LastTelemetry.TotalCommandSlots;
            int age = Mathf.Max(0, _frameCounter - st.LastTelemetryFrame);
            if (age > maxAge) maxAge = age;
        }
        agg.TelemetryAgeFrames = maxAge;
        return agg;
    }

    /// <summary>
    /// Leitura síncrona explícita EXCLUSIVA para ferramentas de validação/testes offline (nunca usada em runtime normal).
    /// </summary>
    public GrassGpuCullingTelemetry ReadTelemetryForValidationSync()
    {
        GrassGpuCullingTelemetry agg = default;
        uint[] tmp = new uint[9];
        for (int i = 0; i < _blockStates.Count; i++)
        {
            BlockGpuState st = _blockStates[i];
            if (st == null || st.TelemetryBuffer == null || st.CandidateCount <= 0)
                continue;
            st.TelemetryBuffer.GetData(tmp);
            agg.HasValidSample = true;
            agg.CandidateSlices += (int)tmp[0];
            agg.VisibleSlices += (int)tmp[1];
            agg.DistanceCulledSlices += (int)tmp[2];
            agg.FrustumCulledSlices += (int)tmp[3];
            agg.OcclusionCulledSlices += (int)tmp[4];
            agg.DrawnInstances += (int)tmp[5];
            agg.DrawnTriangles += tmp[6];
            agg.ActiveCommands += (int)tmp[7];
            agg.EstimatedBlades += (int)tmp[8];
            agg.TotalCommandSlots += st.TotalCommandSlots;
        }
        return agg;
    }

    public long TotalTrackedGpuBytes
    {
        get
        {
            long total = 0L;
            for (int i = 0; i < _blockStates.Count; i++)
            {
                if (_blockStates[i] != null)
                    total += _blockStates[i].TrackedGpuBytes;
            }
            return total;
        }
    }

    public static bool IsPlatformSupported()
    {
        if (ForceUnsupportedForTesting)
            return false;

        return SystemInfo.supportsComputeShaders &&
               SystemInfo.maxComputeWorkGroupSizeX >= 64 &&
               GrassIndirectRenderer.IsPlatformSupported();
    }

    public bool TryInitialize(ComputeShader overrideShader = null)
    {
        if (!IsPlatformSupported())
            return false;

        _computeShader = overrideShader != null
            ? overrideShader
            : Resources.Load<ComputeShader>(ComputeShaderResourcePath);

        if (_computeShader == null)
            return false;

        _clearKernel = _computeShader.FindKernel("CSClearCommands");
        _cullKernel = _computeShader.FindKernel("CSCullAndCompact");
        return _clearKernel >= 0 && _cullKernel >= 0;
    }

    public void UpdateTerrainOcclusionHeightmap(Terrain terrain, bool forceRebuild = false)
    {
        if (terrain == null || terrain.terrainData == null)
            return;

        if (!forceRebuild && _terrainHeightTex != null && _cachedOcclusionTerrain == terrain)
            return;

        _cachedOcclusionTerrain = terrain;
        TerrainData td = terrain.terrainData;
        _terrainWorldPos = terrain.GetPosition();
        _terrainWorldSize = td.size;

        int res = Mathf.Min(256, td.heightmapResolution);
        ReleaseHeightTexture();
        _terrainHeightTex = new Texture2D(res, res, TextureFormat.RFloat, mipChain: false, linear: true)
        {
            name = "GrassGpuOcclusionHeightmap",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.HideAndDontSave
        };

        float[,] heights = td.GetHeights(0, 0, td.heightmapResolution, td.heightmapResolution);
        Color[] pixels = new Color[res * res];
        int srcRes = td.heightmapResolution;
        for (int z = 0; z < res; z++)
        {
            int sz = Mathf.Clamp(Mathf.RoundToInt(z * (srcRes - 1f) / Mathf.Max(1, res - 1)), 0, srcRes - 1);
            for (int x = 0; x < res; x++)
            {
                int sx = Mathf.Clamp(Mathf.RoundToInt(x * (srcRes - 1f) / Mathf.Max(1, res - 1)), 0, srcRes - 1);
                float h = heights[sz, sx];
                pixels[z * res + x] = new Color(h, 0f, 0f, 1f);
            }
        }
        _terrainHeightTex.SetPixels(pixels);
        _terrainHeightTex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
    }

    public void MarkAllBlocksDirty()
    {
        for (int i = 0; i < _blockStates.Count; i++)
        {
            if (_blockStates[i] != null)
                _blockStates[i].IsDirty = true;
        }
    }

    public BlockGpuState GetOrCreateBlockState(int blockIndex)
    {
        while (_blockStates.Count <= blockIndex)
            _blockStates.Add(new BlockGpuState());
        if (_blockStates[blockIndex] == null)
            _blockStates[blockIndex] = new BlockGpuState();
        return _blockStates[blockIndex];
    }

    public void ReleaseBlockState(int blockIndex)
    {
        if (blockIndex >= 0 && blockIndex < _blockStates.Count && _blockStates[blockIndex] != null)
        {
            _blockStates[blockIndex].Dispose();
        }
    }

    public void SyncBlockMetadataIfDirty(
        int blockIndex,
        IReadOnlyList<GrassIndirectRenderer.ChunkAllocationHandle> handles,
        Mesh[,] speciesBandMeshes,
        int[] speciesBladesPerClump,
        int speciesCount,
        int bandCount)
    {
        BlockGpuState state = GetOrCreateBlockState(blockIndex);
        if (!state.IsDirty)
            return;

        int layerStride = speciesCount * bandCount;
        int bucketCount = layerStride * 2;
        state.BucketCount = bucketCount;

        if (state.BucketCapacities == null || state.BucketCapacities.Length != bucketCount)
            state.BucketCapacities = new uint[bucketCount];
        if (state.BucketBaseOffsets == null || state.BucketBaseOffsets.Length != bucketCount)
            state.BucketBaseOffsets = new uint[bucketCount];
        Array.Clear(state.BucketCapacities, 0, bucketCount);
        Array.Clear(state.BucketBaseOffsets, 0, bucketCount);

        // 1. Conta quantas fatias candidatas pertencem a este bloco e qual a capacidade conservadora por bucket
        int candCount = 0;
        for (int i = 0; i < handles.Count; i++)
        {
            var h = handles[i];
            if (!h.IsValid || h.BlockIndex != blockIndex)
                continue;
            candCount += h.SpeciesSliceCount;
        }

        state.CandidateCount = candCount;
        if (candCount == 0)
        {
            state.TotalCommandSlots = 0;
            state.IsDirty = false;
            return;
        }

        if (state.CandidateStaging == null || state.CandidateStaging.Length < candCount)
            state.CandidateStaging = new GpuCandidateSlice[Mathf.NextPowerOfTwo(Mathf.Max(64, candCount))];

        // Conta candidatos por (layer, species): um chunk base pode cair em qualquer faixa de LOD,
        // então reservamos capacidade para cada faixa igual ao total de chunks daquela (layer, species).
        int writeIdx = 0;
        for (int i = 0; i < handles.Count; i++)
        {
            var h = handles[i];
            if (!h.IsValid || h.BlockIndex != blockIndex)
                continue;

            int layerOffset = h.IsEnrichmentLayer ? layerStride : 0;
            int sliceCount = h.SpeciesSliceCount;
            for (int s = 0; s < sliceCount; s++)
            {
                int spIdx;
                int localOffset;
                int instCount;
                if (h.SpeciesSlices != null && h.SpeciesSlices.Length > 0)
                {
                    var sl = h.SpeciesSlices[s];
                    spIdx = Mathf.Clamp(sl.SpeciesIndex, 0, speciesCount - 1);
                    localOffset = sl.LocalStartOffset;
                    instCount = sl.InstanceCount;
                }
                else
                {
                    spIdx = 0;
                    localOffset = 0;
                    instCount = h.InstanceCount;
                }

                state.CandidateStaging[writeIdx++] = new GpuCandidateSlice
                {
                    BoundsCenterAndUnused = new Vector4(h.WorldBounds.center.x, h.WorldBounds.center.y, h.WorldBounds.center.z, 0f),
                    BoundsExtentsAndLayer = new Vector4(h.WorldBounds.extents.x, h.WorldBounds.extents.y, h.WorldBounds.extents.z, h.IsEnrichmentLayer ? 1f : 0f),
                    StartInstance = (uint)(h.StartIndex + localOffset),
                    InstanceCount = (uint)Mathf.Max(0, instCount),
                    SpeciesIndex = (uint)spIdx,
                    ResidentLodBand = (uint)Mathf.Clamp(h.ResidentLodBand, 0, bandCount - 1),
                    QuantOriginAndScaleMin = h.QuantizationTransform.OriginAndScaleMin,
                    QuantExtentAndScaleRange = h.QuantizationTransform.ExtentAndScaleRange
                };

                if (h.IsEnrichmentLayer)
                {
                    int bIdx = layerOffset + spIdx * bandCount + Mathf.Clamp(h.ResidentLodBand, 0, bandCount - 1);
                    state.BucketCapacities[bIdx]++;
                }
                else
                {
                    for (int l = 0; l < bandCount; l++)
                    {
                        state.BucketCapacities[spIdx * bandCount + l]++;
                    }
                }
            }
        }

        uint runningOffset = 0u;
        for (int b = 0; b < bucketCount; b++)
        {
            state.BucketBaseOffsets[b] = runningOffset;
            runningOffset += state.BucketCapacities[b];
        }
        state.TotalCommandSlots = (int)runningOffset;

        // 2. Preenche tabela de argumentos de malha (indexCount, startIndex, baseVertex, 0) por (species, band)
        int meshPairs = speciesCount * bandCount;
        if (state.MeshArgsStaging == null || state.MeshArgsStaging.Length != meshPairs * 4)
            state.MeshArgsStaging = new uint[meshPairs * 4];

        for (int sp = 0; sp < speciesCount; sp++)
        {
            for (int l = 0; l < bandCount; l++)
            {
                Mesh m = speciesBandMeshes[sp, l];
                int base4 = (sp * bandCount + l) * 4;
                state.MeshArgsStaging[base4 + 0] = m != null ? m.GetIndexCount(0) : 0u;
                state.MeshArgsStaging[base4 + 1] = m != null ? m.GetIndexStart(0) : 0u;
                state.MeshArgsStaging[base4 + 2] = m != null ? m.GetBaseVertex(0) : 0u;
                int bpc = (speciesBladesPerClump != null && sp < speciesBladesPerClump.Length) ? Mathf.Max(1, speciesBladesPerClump[sp]) : 1;
                state.MeshArgsStaging[base4 + 3] = (uint)bpc;
            }
        }

        // 3. Garante buffers GPU e faz upload único (apenas quando dirty)
        EnsureBuffer(ref state.CandidateBuffer, candCount, GpuCandidateSlice.StrideBytes);
        state.CandidateBuffer.SetData(state.CandidateStaging, 0, 0, candCount);

        EnsureBuffer(ref state.BucketBaseOffsetsBuffer, bucketCount, sizeof(uint));
        state.BucketBaseOffsetsBuffer.SetData(state.BucketBaseOffsets);

        EnsureBuffer(ref state.BucketCapacitiesBuffer, bucketCount, sizeof(uint));
        state.BucketCapacitiesBuffer.SetData(state.BucketCapacities);

        EnsureBuffer(ref state.BucketWriteCountersBuffer, bucketCount, sizeof(uint));
        EnsureBuffer(ref state.TelemetryBuffer, 9, sizeof(uint));

        EnsureBuffer(ref state.MeshArgsBuffer, meshPairs, sizeof(uint) * 4);
        state.MeshArgsBuffer.SetData(state.MeshArgsStaging);

        state.IsDirty = false;
    }

    public void DispatchCullForBlock(
        BlockGpuState state,
        GraphicsBuffer outputCommandBuffer,
        GraphicsBuffer outputTransformBuffer,
        Camera targetCamera,
        Plane[] frustumPlanes,
        bool useDistanceCulling,
        float maxRenderDistance,
        bool useFrustumCulling,
        float frustumPadding,
        GrassLodSettings lodSettings,
        bool useDynamicDensityPrefixLod,
        GrassDistanceMetric distanceMetric,
        int speciesCount,
        int bandCount,
        bool useTerrainOcclusion,
        GraphicsBuffer outputChunkMaskBuffer = null,
        int interactorCount = 0,
        Vector4[] interactorPosRadius = null,
        Vector4[] interactorShapeParams = null,
        float interactionMaxDistance = 110f,
        bool hasActiveTrails = false,
        Bounds activeTrailBounds = default,
        GrassTrailMapSystem trailMapSystem = null)
    {
        if (!IsReady || state == null || state.CandidateCount <= 0 || state.TotalCommandSlots <= 0)
            return;

        Vector3 camPos = targetCamera != null ? targetCamera.transform.position : Vector3.zero;
        for (int i = 0; i < 6; i++)
        {
            Plane p = frustumPlanes[i];
            _frustumPlanesVec[i] = new Vector4(p.normal.x, p.normal.y, p.normal.z, p.distance);
        }

        bool useLod = lodSettings != null && lodSettings.Enabled && targetCamera != null;
        bool useSmooth = useLod && lodSettings.SmoothLod.Enabled;
        int activeBands = lodSettings != null ? Mathf.Min(bandCount, lodSettings.ActiveBandCount) : bandCount;
        for (int i = 0; i < GrassLodSettings.MaxSupportedBands; i++)
        {
            if (lodSettings != null && i < activeBands)
            {
                GrassLodBand b = lodSettings.GetBand(i);
                float tEnd = b.MaxDistance;
                if (useSmooth && i < activeBands - 1)
                    lodSettings.ComputeSmoothTransitionWindow(i, out _, out tEnd);
                _lodBandParamsVec[i] = new Vector4(b.MaxDistance, b.SafeDrawDensityFraction, tEnd, 0f);
            }
            else
            {
                _lodBandParamsVec[i] = new Vector4(99999f, 1f, 99999f, 0f);
            }
        }

        _computeShader.SetInt(_candidateCountId, state.CandidateCount);
        _computeShader.SetInt(_totalCommandSlotsId, state.TotalCommandSlots);
        _computeShader.SetInt(_bucketCountId, state.BucketCount);
        _computeShader.SetInt(_speciesCountId, speciesCount);
        _computeShader.SetInt(_bandCountId, bandCount);
        _computeShader.SetInt(_useDistanceCullingId, useDistanceCulling ? 1 : 0);
        _computeShader.SetInt(_useFrustumCullingId, useFrustumCulling ? 1 : 0);
        _computeShader.SetInt(_useHorizontalMetricId, distanceMetric == GrassDistanceMetric.HorizontalXZ ? 1 : 0);
        _computeShader.SetInt(_useLodId, useLod ? 1 : 0);
        _computeShader.SetInt(_useSmoothLodId, useSmooth ? 1 : 0);
        _computeShader.SetInt(_useDynamicDensityPrefixId, useDynamicDensityPrefixLod ? 1 : 0);

        bool canOcclude = useTerrainOcclusion && _terrainHeightTex != null;
        _computeShader.SetInt(_useTerrainHeightOcclusionId, canOcclude ? 1 : 0);
        if (canOcclude)
        {
            _computeShader.SetTexture(_cullKernel, _terrainHeightmapTexId, _terrainHeightTex);
            _computeShader.SetVector(_terrainWorldPosId, _terrainWorldPos);
            _computeShader.SetVector(_terrainWorldSizeId, _terrainWorldSize);
        }
        else
        {
            _computeShader.SetTexture(_cullKernel, _terrainHeightmapTexId, Texture2D.blackTexture);
            _computeShader.SetVector(_terrainWorldPosId, Vector4.zero);
            _computeShader.SetVector(_terrainWorldSizeId, Vector4.one);
        }

        _computeShader.SetFloat(_maxRenderDistSqrId, Mathf.Max(0f, maxRenderDistance) * Mathf.Max(0f, maxRenderDistance));
        _computeShader.SetFloat(_frustumPaddingId, Mathf.Max(0f, frustumPadding));
        _computeShader.SetVector(_cameraPositionId, new Vector4(camPos.x, camPos.y, camPos.z, 1f));
        _computeShader.SetVectorArray(_frustumPlanesId, _frustumPlanesVec);
        _computeShader.SetVectorArray(_lodBandMaxDistAndDensityId, _lodBandParamsVec);

        int safeInterCount = (interactorPosRadius != null && interactorShapeParams != null) ? Mathf.Clamp(interactorCount, 0, 16) : 0;
        _computeShader.SetInt(_interactorCountId, safeInterCount);
        _computeShader.SetFloat(_interactionMaxDistSqrId, Mathf.Max(10f, interactionMaxDistance) * Mathf.Max(10f, interactionMaxDistance));
        _computeShader.SetInt(_hasActiveTrailsId, hasActiveTrails ? 1 : 0);
        _computeShader.SetVector(_activeTrailBoundsMinId, hasActiveTrails ? (Vector4)activeTrailBounds.min : Vector4.zero);
        _computeShader.SetVector(_activeTrailBoundsMaxId, hasActiveTrails ? (Vector4)activeTrailBounds.max : Vector4.zero);
        if (hasActiveTrails && trailMapSystem != null)
        {
            trailMapSystem.CopyActiveTileMaskForGpu(_trailTileMask0, _trailTileMask1, out Vector4 gridParams);
            _computeShader.SetVector(_trailTileGridParamsId, gridParams);
            _computeShader.SetInts(_activeTrailTileMask0Id, _trailTileMask0);
            _computeShader.SetInts(_activeTrailTileMask1Id, _trailTileMask1);
        }
        else
        {
            _computeShader.SetVector(_trailTileGridParamsId, Vector4.zero);
        }
        if (safeInterCount > 0)
        {
            _computeShader.SetVectorArray(_interactorPosRadiusId, interactorPosRadius);
            _computeShader.SetVectorArray(_interactorShapeParamsId, interactorShapeParams);
        }

        GraphicsBuffer maskBuf = outputChunkMaskBuffer != null ? outputChunkMaskBuffer : outputCommandBuffer;

        // Pass 1: zera contadores, telemetria e marca instanceCount = 0 em todos os slots
        _computeShader.SetBuffer(_clearKernel, _bucketWriteCountersId, state.BucketWriteCountersBuffer);
        _computeShader.SetBuffer(_clearKernel, _telemetryCountersId, state.TelemetryBuffer);
        _computeShader.SetBuffer(_clearKernel, _outputCommandsId, outputCommandBuffer);
        _computeShader.SetBuffer(_clearKernel, _outputChunkInteractorMasksId, maskBuf);
        int clearGroups = Mathf.CeilToInt(Mathf.Max(9, Mathf.Max(state.TotalCommandSlots, state.BucketCount)) / 64f);
        _computeShader.Dispatch(_clearKernel, Mathf.Max(1, clearGroups), 1, 1);

        // Pass 2: filtra bounds (distância + frustum + oclusão opcional) e compacta comandos na GPU sem readback
        _computeShader.SetBuffer(_cullKernel, _candidatesId, state.CandidateBuffer);
        _computeShader.SetBuffer(_cullKernel, _meshArgsId, state.MeshArgsBuffer);
        _computeShader.SetBuffer(_cullKernel, _bucketBaseOffsetsId, state.BucketBaseOffsetsBuffer);
        _computeShader.SetBuffer(_cullKernel, _bucketCapacitiesId, state.BucketCapacitiesBuffer);
        _computeShader.SetBuffer(_cullKernel, _bucketWriteCountersId, state.BucketWriteCountersBuffer);
        _computeShader.SetBuffer(_cullKernel, _telemetryCountersId, state.TelemetryBuffer);
        _computeShader.SetBuffer(_cullKernel, _outputCommandsId, outputCommandBuffer);
        _computeShader.SetBuffer(_cullKernel, _outputTransformsId, outputTransformBuffer != null ? outputTransformBuffer : outputCommandBuffer);
        _computeShader.SetBuffer(_cullKernel, _outputChunkInteractorMasksId, maskBuf);

        int cullGroups = Mathf.CeilToInt(state.CandidateCount / 64f);
        _computeShader.Dispatch(_cullKernel, Mathf.Max(1, cullGroups), 1, 1);
        LastDispatchCount++;

        // Telemetria assíncrona em frequência reduzida (sem stall síncrono na CPU)
        if (EnableAsyncTelemetry &&
            !state.TelemetryReadbackPending &&
            state.TelemetryBuffer != null &&
            (_frameCounter % Mathf.Max(1, TelemetryReadbackIntervalFrames) == 0))
        {
            state.TelemetryReadbackPending = true;
            int totalSlotsSnapshot = state.TotalCommandSlots;
            int reqFrame = _frameCounter;
            AsyncGPUReadback.Request(state.TelemetryBuffer, req =>
            {
                state.TelemetryReadbackPending = false;
                if (_isDisposed || req.hasError)
                    return;
                var data = req.GetData<uint>();
                if (data.Length < 9)
                    return;
                state.LastTelemetryFrame = reqFrame;
                state.LastTelemetry = new GrassGpuCullingTelemetry
                {
                    HasValidSample = true,
                    CandidateSlices = (int)data[0],
                    VisibleSlices = (int)data[1],
                    DistanceCulledSlices = (int)data[2],
                    FrustumCulledSlices = (int)data[3],
                    OcclusionCulledSlices = (int)data[4],
                    DrawnInstances = (int)data[5],
                    DrawnTriangles = data[6],
                    ActiveCommands = (int)data[7],
                    EstimatedBlades = (int)data[8],
                    TotalCommandSlots = totalSlotsSnapshot
                };
            });
        }
    }

    public void BeginFrame(bool fallbackActive)
    {
        _frameCounter++;
        LastDispatchCount = 0;
        UsedFallbackLastFrame = fallbackActive;
    }

    private static void EnsureBuffer(ref GraphicsBuffer buffer, int requiredCount, int stride)
    {
        int safeCount = Mathf.Max(1, requiredCount);
        if (buffer != null && buffer.count >= safeCount && buffer.stride == stride)
            return;

        buffer?.Release();
        buffer = new GraphicsBuffer(GraphicsBuffer.Target.Structured, safeCount, stride);
    }

    private void ReleaseHeightTexture()
    {
        if (_terrainHeightTex != null)
        {
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(_terrainHeightTex);
            else
                UnityEngine.Object.DestroyImmediate(_terrainHeightTex);
            _terrainHeightTex = null;
        }
    }

    public void Dispose()
    {
        if (_isDisposed) return;
        for (int i = 0; i < _blockStates.Count; i++)
            _blockStates[i]?.Dispose();
        _blockStates.Clear();
        ReleaseHeightTexture();
        _isDisposed = true;
    }
}
