using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Sistema dedicado de Distance Culling (baseado em Bounds.SqrDistance) e Frustum Culling
/// sem alocações por frame, com recuperação de chunks baseada em metadados de atributos (compatível com UploadMeshData(true)).
/// </summary>
public class GrassCullingSystem
{
    private readonly Plane[] _frustumPlanes = new Plane[6];
    private GrassCullingStats _lastStats;

    public GrassCullingStats LastStats => _lastStats;

    /// <summary>
    /// Executa o culling por distância (usando Bounds.SqrDistance) e por frustum (com margem configurável).
    /// Atualiza renderer.enabled apenas quando o estado de visibilidade muda.
    /// </summary>
    public void UpdateCulling(
        List<GrassChunk> chunks,
        Camera targetCamera,
        bool useDistanceCulling,
        float maxRenderDistance,
        bool useFrustumCulling,
        float frustumPadding,
        GrassDistanceMetric distanceMetric = GrassDistanceMetric.Distance3D)
    {
        _lastStats = default;

        if (chunks == null || chunks.Count == 0)
            return;

        _lastStats.TotalChunks = chunks.Count;
        _lastStats.ResidentChunks = chunks.Count;

        if (!useDistanceCulling && !useFrustumCulling)
        {
            RestoreAllVisibility(chunks);
            return;
        }

        if (targetCamera == null)
        {
            RestoreAllVisibility(chunks);
            return;
        }

        Vector3 cameraPosition = targetCamera.transform.position;
        float clampedMaxDistance = Mathf.Max(0f, maxRenderDistance);
        float maxDistanceSqr = clampedMaxDistance * clampedMaxDistance;
        float paddingExpandSize = Mathf.Max(0f, frustumPadding) * 2f;

        if (useFrustumCulling)
        {
            GeometryUtility.CalculateFrustumPlanes(targetCamera, _frustumPlanes);
        }

        float nearestDistSqr = float.MaxValue;
        float farthestVisibleDistSqr = 0f;

        for (int i = 0; i < chunks.Count; i++)
        {
            GrassChunk chunk = chunks[i];
            if (chunk == null || chunk.ChunkRenderer == null)
                continue;

            Bounds chunkBounds = chunk.ChunkBounds;
            float sqrDistance = GrassDistanceMetricUtility.ComputeBoundsSqrDistance(in chunkBounds, cameraPosition, distanceMetric);
            chunk.SqrDistanceToCamera = sqrDistance;

            if (sqrDistance < nearestDistSqr)
            {
                nearestDistSqr = sqrDistance;
            }

            bool isVisible = true;

            if (useDistanceCulling && sqrDistance > maxDistanceSqr)
            {
                isVisible = false;
                _lastStats.DistanceCulledChunks++;
            }
            else if (useFrustumCulling)
            {
                Bounds paddedBounds = chunkBounds;
                if (paddingExpandSize > 0f)
                {
                    paddedBounds.Expand(paddingExpandSize);
                }

                if (!GeometryUtility.TestPlanesAABB(_frustumPlanes, paddedBounds))
                {
                    isVisible = false;
                    _lastStats.FrustumCulledChunks++;
                }
            }

            if (isVisible)
            {
                _lastStats.VisibleChunks++;
                if (sqrDistance > farthestVisibleDistSqr)
                {
                    farthestVisibleDistSqr = sqrDistance;
                }
            }

            chunk.IsVisible = isVisible;

            if (chunk.ChunkRenderer.enabled != isVisible)
            {
                chunk.ChunkRenderer.enabled = isVisible;
            }
        }

        _lastStats.NearestChunkDistance = nearestDistSqr < float.MaxValue ? Mathf.Sqrt(nearestDistSqr) : 0f;
        _lastStats.FarthestVisibleChunkDistance = Mathf.Sqrt(farthestVisibleDistSqr);
    }

    /// <summary>
    /// Restaura a visibilidade de todos os chunks (ex.: quando o culling é desligado).
    /// </summary>
    public void RestoreAllVisibility(List<GrassChunk> chunks)
    {
        if (chunks == null)
            return;

        int visibleCount = 0;
        for (int i = 0; i < chunks.Count; i++)
        {
            GrassChunk chunk = chunks[i];
            if (chunk == null || chunk.ChunkRenderer == null)
                continue;

            if (!chunk.ChunkRenderer.enabled)
            {
                chunk.ChunkRenderer.enabled = true;
            }

            chunk.IsVisible = true;
            visibleCount++;
        }

        _lastStats.TotalChunks = chunks.Count;
        _lastStats.ResidentChunks = chunks.Count;
        _lastStats.VisibleChunks = visibleCount;
        _lastStats.DistanceCulledChunks = 0;
        _lastStats.FrustumCulledChunks = 0;
    }

    /// <summary>
    /// Verifica se uma mesh possui canal UV1 de 4 componentes (localRoot.xyz + random01)
    /// consultando apenas o descritor de atributos da mesh — zero alocação e compatível com UploadMeshData(true).
    /// </summary>
    public static bool HasValidRootUV1Layout(Mesh mesh)
    {
        if (mesh == null || mesh.vertexCount <= 0)
            return false;

        return mesh.HasVertexAttribute(VertexAttribute.TexCoord1) &&
               mesh.GetVertexAttributeDimension(VertexAttribute.TexCoord1) == 4;
    }

    /// <summary>
    /// Calcula os limites mundiais (AABB) diretamente da mesh + matriz localToWorld do chunk.
    /// Imune ao estado renderer.enabled (Unity retorna Bounds zerados quando MeshRenderer está desabilitado).
    /// </summary>
    public static Bounds ComputeWorldBoundsFromMesh(Transform chunkTransform, Mesh mesh)
    {
        if (chunkTransform == null || mesh == null)
            return default;

        Bounds local = mesh.bounds;
        Matrix4x4 m = chunkTransform.localToWorldMatrix;
        Vector3 worldCenter = m.MultiplyPoint3x4(local.center);
        Vector3 ext = local.extents;

        Vector3 axisX = m.GetColumn(0);
        Vector3 axisY = m.GetColumn(1);
        Vector3 axisZ = m.GetColumn(2);

        Vector3 worldExtents = new Vector3(
            Mathf.Abs(axisX.x) * ext.x + Mathf.Abs(axisY.x) * ext.y + Mathf.Abs(axisZ.x) * ext.z,
            Mathf.Abs(axisX.y) * ext.x + Mathf.Abs(axisY.y) * ext.y + Mathf.Abs(axisZ.y) * ext.z,
            Mathf.Abs(axisX.z) * ext.x + Mathf.Abs(axisY.z) * ext.y + Mathf.Abs(axisZ.z) * ext.z
        );

        return new Bounds(worldCenter, worldExtents * 2f);
    }

    /// <summary>
    /// Recupera chunks já gerados sob um container (ex.: GrassContainer salvo na cena do Editor)
    /// ao iniciar Play Mode ou recarregar scripts, sem ler buffers de vértices na CPU.
    /// Calcula Bounds mundiais a partir da mesh para permanecer exato mesmo se MeshRenderer.enabled == false.
    /// </summary>
    public int RecoverChunksFromContainer(Transform container, List<GrassChunk> outputChunks, out bool hasLegacyMeshesWithoutUV1)
    {
        hasLegacyMeshesWithoutUV1 = false;

        if (outputChunks == null)
            return 0;

        outputChunks.Clear();

        if (container == null)
            return 0;

        int childCount = container.childCount;
        for (int i = 0; i < childCount; i++)
        {
            Transform child = container.GetChild(i);
            MeshRenderer renderer = child.GetComponent<MeshRenderer>();
            if (renderer == null)
                continue;

            MeshFilter meshFilter = child.GetComponent<MeshFilter>();
            Mesh sharedMesh = meshFilter != null ? meshFilter.sharedMesh : null;
            GrassChunkOwnedMeshTag ownershipTag = child.GetComponent<GrassChunkOwnedMeshTag>();

            int vertexCount = sharedMesh != null ? sharedMesh.vertexCount : 0;
            bool hasUV1 = HasValidRootUV1Layout(sharedMesh);
            int layoutVersion = ownershipTag != null ? ownershipTag.LayoutVersion : (hasUV1 ? GrassChunkOwnedMeshTag.CurrentLayoutVersion : 1);
            int bladeCount = ownershipTag != null ? ownershipTag.BladeCount : 0;

            if (sharedMesh != null && vertexCount > 0 && !hasUV1)
            {
                hasLegacyMeshesWithoutUV1 = true;
            }

            Bounds worldBounds = (sharedMesh != null && vertexCount > 0)
                ? ComputeWorldBoundsFromMesh(child, sharedMesh)
                : renderer.bounds;

            GrassChunk recoveredChunk = new GrassChunk(
                child.gameObject,
                renderer,
                worldBounds,
                child.position,
                meshFilter,
                vertexCount,
                hasUV1,
                bladeCount,
                layoutVersion,
                ownershipTag
            );

            outputChunks.Add(recoveredChunk);
        }

        return outputChunks.Count;
    }

    /// <summary>
    /// Expande os bounds locais de cada mesh para acomodar deformações máximas de vento e interação.
    /// </summary>
    public static void ApplyDeformationBoundsMargin(Mesh mesh, float deformationMargin)
    {
        if (mesh == null || deformationMargin <= 0f)
            return;

        Bounds localBounds = mesh.bounds;
        localBounds.Expand(deformationMargin * 2f);
        mesh.bounds = localBounds;
    }
}
