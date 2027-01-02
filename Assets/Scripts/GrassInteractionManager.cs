using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gerenciador central de múltiplos interatores dinâmicos com a vegetação (Sprint 11).
/// Coleta até MaxGpuInteractors (16) interatores ativos priorizados por proximidade à câmera,
/// empacota arrays fixos com 0 B de alocação GC por frame e fornece função de referência CPU
/// idêntica ao shader HLSL para validação automatizada.
/// </summary>
public static class GrassInteractionManager
{
    public const int MaxGpuInteractors = 16;
    public const int MaxComputeInteractors = 128;

    private static readonly List<GrassInteractor> _registered = new List<GrassInteractor>(128);
    private static readonly GrassInteractor[] _selectedScratch = new GrassInteractor[MaxComputeInteractors];
    private static readonly float[] _selectedDistSqrScratch = new float[MaxComputeInteractors];

    public static bool GlobalInteractionEnabled { get; set; } = true;
    public static int RegisteredCount => _registered.Count;

    public static void Register(GrassInteractor interactor)
    {
        if (interactor == null) return;
        if (!_registered.Contains(interactor))
            _registered.Add(interactor);
    }

    public static void Unregister(GrassInteractor interactor)
    {
        if (interactor == null) return;
        _registered.Remove(interactor);
    }

    public static void ClearAllForTesting()
    {
        _registered.Clear();
    }

    /// <summary>
    /// Seleciona até 16 interatores ativos mais próximos da referência (câmera) e preenche os 3 arrays fixos
    /// enviados à GPU, com 0 bytes de alocação GC.
    /// </summary>
    public static int FillGpuInteractorBuffers(
        Vector3 referencePos,
        Vector4[] posRadiusDest,
        Vector4[] velStrengthDest,
        Vector4[] shapeParamsDest,
        Transform legacyFallbackTransform = null,
        bool legacyEnabled = false,
        float legacyRadius = 0f,
        float legacyStrength = 0f,
        Vector4[] prevPosDest = null,
        GrassInteractor[] selectedInteractorsDest = null)
    {
        return FillInteractorBuffersInternal(
            referencePos, MaxGpuInteractors,
            posRadiusDest, velStrengthDest, shapeParamsDest,
            legacyFallbackTransform, legacyEnabled, legacyRadius, legacyStrength,
            prevPosDest, selectedInteractorsDest);
    }

    /// <summary>
    /// Seleciona até 128 interatores ativos mais próximos da referência para o pipeline particionado em Compute Shader (Sprint 13, 0 B GC/frame).
    /// </summary>
    public static int FillComputeInteractorBuffers(
        Vector3 referencePos,
        Vector4[] posRadiusDest,
        Vector4[] velStrengthDest,
        Vector4[] shapeParamsDest,
        Transform legacyFallbackTransform = null,
        bool legacyEnabled = false,
        float legacyRadius = 0f,
        float legacyStrength = 0f,
        Vector4[] prevPosDest = null,
        GrassInteractor[] selectedInteractorsDest = null)
    {
        return FillInteractorBuffersInternal(
            referencePos, MaxComputeInteractors,
            posRadiusDest, velStrengthDest, shapeParamsDest,
            legacyFallbackTransform, legacyEnabled, legacyRadius, legacyStrength,
            prevPosDest, selectedInteractorsDest);
    }

    private static int FillInteractorBuffersInternal(
        Vector3 referencePos,
        int maxCapacity,
        Vector4[] posRadiusDest,
        Vector4[] velStrengthDest,
        Vector4[] shapeParamsDest,
        Transform legacyFallbackTransform,
        bool legacyEnabled,
        float legacyRadius,
        float legacyStrength,
        Vector4[] prevPosDest,
        GrassInteractor[] selectedInteractorsDest)
    {
        int cap = Mathf.Min(maxCapacity, posRadiusDest != null ? posRadiusDest.Length : 0);
        if (cap <= 0) return 0;
        int count = 0;

        if (GlobalInteractionEnabled && _registered.Count > 0)
        {
            // Remove referências destruídas de forma segura sem alocar
            for (int i = _registered.Count - 1; i >= 0; i--)
            {
                if (_registered[i] == null)
                    _registered.RemoveAt(i);
            }

            // Seleção top-K (K <= cap) por menor distância ao quadrado à câmera (0 alocações)
            for (int i = 0; i < _registered.Count; i++)
            {
                GrassInteractor inter = _registered[i];
                if (!inter.InteractionActive || inter.Strength <= 0.0001f || inter.Radius <= 0.0001f)
                    continue;

                Vector3 center = inter.WorldCenter;
                float sqrDist = (center - referencePos).sqrMagnitude;

                if (count < cap)
                {
                    _selectedScratch[count] = inter;
                    _selectedDistSqrScratch[count] = sqrDist;
                    count++;
                }
                else
                {
                    int worstIdx = 0;
                    float worstDist = _selectedDistSqrScratch[0];
                    for (int k = 1; k < cap; k++)
                    {
                        if (_selectedDistSqrScratch[k] > worstDist)
                        {
                            worstDist = _selectedDistSqrScratch[k];
                            worstIdx = k;
                        }
                    }
                    if (sqrDist < worstDist)
                    {
                        _selectedScratch[worstIdx] = inter;
                        _selectedDistSqrScratch[worstIdx] = sqrDist;
                    }
                }
            }

            for (int i = 0; i < count; i++)
            {
                GrassInteractor inter = _selectedScratch[i];
                Vector3 c = inter.WorldCenter;
                float effRadius = inter.Radius;
                Vector3 vel = inter.CurrentVelocity;
                float speed = vel.magnitude;
                float speedNorm = Mathf.Clamp01(speed / inter.MaxSpeedReference);
                Vector3 velPush = speed > 1e-4f
                    ? (vel / speed) * (speedNorm * inter.VelocityInfluence)
                    : Vector3.zero;
                float effStrength = inter.Strength * (1f + speedNorm * inter.VelocityInfluence * 0.65f);

                posRadiusDest[i] = new Vector4(c.x, c.y, c.z, effRadius);
                velStrengthDest[i] = new Vector4(velPush.x, velPush.y, velPush.z, effStrength);
                if (prevPosDest != null && i < prevPosDest.Length)
                {
                    Vector3 prev = inter.LastTrailSimulatedWorldCenter;
                    prevPosDest[i] = new Vector4(prev.x, prev.y, prev.z, inter.HasLastTrailSimulatedPos ? 1f : 0f);
                }
                if (selectedInteractorsDest != null && i < selectedInteractorsDest.Length)
                {
                    selectedInteractorsDest[i] = inter;
                }

                if (inter.Shape == GrassInteractorShape.Capsule)
                {
                    shapeParamsDest[i] = new Vector4((float)GrassInteractorShape.Capsule, inter.CapsuleHalfHeight, 0f, 0f);
                }
                else if (inter.Shape == GrassInteractorShape.Box)
                {
                    Vector3 ext = inter.BoxHalfExtents;
                    shapeParamsDest[i] = new Vector4((float)GrassInteractorShape.Box, ext.x, ext.y, ext.z);
                }
                else
                {
                    shapeParamsDest[i] = new Vector4((float)GrassInteractorShape.Sphere, 0f, 0f, 0f);
                }
            }
        }

        if (count == 0 && GlobalInteractionEnabled && legacyEnabled && legacyFallbackTransform != null && legacyRadius > 0.0001f && legacyStrength > 0.0001f)
        {
            Vector3 p = legacyFallbackTransform.position;
            posRadiusDest[0] = new Vector4(p.x, p.y, p.z, legacyRadius);
            velStrengthDest[0] = new Vector4(0f, 0f, 0f, legacyStrength);
            shapeParamsDest[0] = new Vector4((float)GrassInteractorShape.Sphere, 0f, 0f, 0f);
            if (prevPosDest != null && prevPosDest.Length > 0)
                prevPosDest[0] = new Vector4(p.x, p.y, p.z, 0f);
            if (selectedInteractorsDest != null && selectedInteractorsDest.Length > 0)
                selectedInteractorsDest[0] = null;
            count = 1;
        }

        for (int i = count; i < cap; i++)
        {
            posRadiusDest[i] = new Vector4(0f, -1e6f, 0f, 0f);
            velStrengthDest[i] = Vector4.zero;
            shapeParamsDest[i] = Vector4.zero;
            if (prevPosDest != null && i < prevPosDest.Length)
                prevPosDest[i] = Vector4.zero;
            if (selectedInteractorsDest != null && i < selectedInteractorsDest.Length)
                selectedInteractorsDest[i] = null;
        }

        return count;
    }

    /// <summary>
    /// Referência matemática na CPU idêntica ao shader HLSL (Sprint 11.1):
    /// calcula direção de flexão coerente por folha (avaliada em bladeRootWS), ângulo limitado com
    /// saturação suave assintótica (1 - exp(-raw)) e deformação por arco circular de comprimento constante
    /// + rotação de Rodrigues da seção transversal e normais (conserva comprimento <= 2% e largura <= 1%).
    /// </summary>
    public static void EvaluateCircularArcBendCpu(
        Vector3 bladeRootWS,
        Vector3 sectionCenterWS,
        Vector3 lateralWS,
        Vector3 bladeNormalWS,
        float height01,
        float bladeLengthWS,
        float stiffnessFactor,
        int interactorCount,
        Vector4[] posRadius,
        Vector4[] velStrength,
        Vector4[] shapeParams,
        float maxBendDegrees,
        float falloff,
        float rootStiffness,
        float compression,
        out Vector3 outPositionWS,
        out Vector3 outNormalWS,
        out float outBendAngleRad,
        out float outInfluence)
    {
        Vector3 upWS = Vector3.up;
        Vector3 basePos = sectionCenterWS + lateralWS;
        outPositionWS = basePos;
        outNormalWS = bladeNormalWS.sqrMagnitude > 1e-6f ? bladeNormalWS.normalized : upWS;
        outBendAngleRad = 0f;
        outInfluence = 0f;

        if (!GlobalInteractionEnabled || interactorCount <= 0 || bladeLengthWS <= 1e-4f)
            return;

        // 1. Avalia TODOS os interatores na MESMA referência por folha (bladeRootWS) -> 0 divergência entre vértices!
        Vector2 sumBendXZ = Vector2.zero;
        float maxRawInfluence = 0f;
        int count = Mathf.Clamp(interactorCount, 0, MaxGpuInteractors);
        float safeFalloff = Mathf.Clamp(falloff, 0.5f, 5f);

        for (int i = 0; i < count; i++)
        {
            Vector4 pr = posRadius[i];
            float radius = pr.w;
            Vector4 vs = velStrength[i];
            float strength = vs.w;
            if (radius <= 0.0001f || strength <= 0.0001f)
                continue;

            Vector3 center = new Vector3(pr.x, pr.y, pr.z);
            Vector4 sp = shapeParams[i];
            int shapeType = Mathf.RoundToInt(sp.x);
            Vector3 diff = bladeRootWS - center;

            float dist;
            Vector2 awayXZ;
            if (shapeType == (int)GrassInteractorShape.Capsule)
            {
                float halfH = Mathf.Max(0f, sp.y);
                float clampedY = Mathf.Clamp(diff.y, -halfH, halfH);
                Vector3 closest = new Vector3(center.x, center.y + clampedY, center.z);
                Vector3 dVec = bladeRootWS - closest;
                dist = dVec.magnitude;
                awayXZ = new Vector2(dVec.x, dVec.z);
            }
            else if (shapeType == (int)GrassInteractorShape.Box)
            {
                Vector3 ext = new Vector3(Mathf.Max(0.1f, sp.y), Mathf.Max(0.1f, sp.z), Mathf.Max(0.1f, sp.w));
                Vector3 q = new Vector3(
                    Mathf.Max(0f, Mathf.Abs(diff.x) - ext.x),
                    Mathf.Max(0f, Mathf.Abs(diff.y) - ext.y),
                    Mathf.Max(0f, Mathf.Abs(diff.z) - ext.z)
                );
                dist = q.magnitude;
                awayXZ = new Vector2(diff.x, diff.z);
            }
            else
            {
                dist = diff.magnitude;
                awayXZ = new Vector2(diff.x, diff.z);
            }

            if (dist >= radius)
                continue;

            float normDist = Mathf.Clamp01((radius - dist) / radius);
            float weight = Mathf.Pow(normDist, safeFalloff) * strength;
            if (weight > maxRawInfluence) maxRawInfluence = weight;

            float lenXZ = awayXZ.magnitude;
            Vector2 radialDir = lenXZ > 0.0001f ? (awayXZ / lenXZ) : new Vector2(1f, 0f);
            Vector2 velDirXZ = new Vector2(vs.x, vs.z);
            Vector2 combDir = radialDir + velDirXZ;
            float combLen = combDir.magnitude;
            Vector2 pushDir = combLen > 0.0001f ? (combDir / combLen) : radialDir;

            sumBendXZ += pushDir * weight;
        }

        float rawMag = sumBendXZ.magnitude;
        if (rawMag <= 1e-5f)
            return;

        // 2. Saturação suave assintótica C∞ (evita corte rígido em múltiplos interatores)
        float softInfluence = 1f - Mathf.Exp(-rawMag);
        outInfluence = softInfluence;

        float maxBendRad = Mathf.Deg2Rad * Mathf.Clamp(maxBendDegrees, 5f, 88f);
        float rootStiffScale = 1f - Mathf.Clamp01(rootStiffness) * 0.35f;
        float theta = maxBendRad * softInfluence * Mathf.Clamp01(stiffnessFactor) * rootStiffScale;
        outBendAngleRad = theta;

        if (theta <= 1e-4f || height01 <= 1e-5f)
            return;

        Vector2 dir2 = sumBendXZ / rawMag;
        Vector3 rawBendDir = new Vector3(dir2.x, 0f, dir2.y);
        Vector3 projBend = rawBendDir - upWS * Vector3.Dot(rawBendDir, upWS);
        Vector3 bendDirWS = projBend.sqrMagnitude > 1e-6f ? projBend.normalized : Vector3.right;
        Vector3 rotAxis = Vector3.Cross(upWS, bendDirWS);
        if (rotAxis.sqrMagnitude < 1e-6f) rotAxis = Vector3.right;
        else rotAxis.Normalize();

        // 3. Flexão por arco circular usando a projeção axial real (conserva comprimento inclusive em folhas curvadas):
        float t = Mathf.Clamp01(height01);
        float L = bladeLengthWS;
        Vector3 relCenter = sectionCenterWS - bladeRootWS;
        float axialProj = Mathf.Max(0f, Vector3.Dot(relCenter, upWS));
        Vector3 naturalDeviation = relCenter - upWS * axialProj;

        float arcAngle = theta * Mathf.Clamp01(axialProj / L);
        float arcX = (L / theta) * (1f - Mathf.Cos(arcAngle));
        float arcY = (L / theta) * Mathf.Sin(arcAngle);

        float effComp = Mathf.Clamp(compression, 0f, 0.5f) * softInfluence * t;
        arcY *= (1f - effComp * 0.15f);

        Vector3 rotatedNaturalDev = RotateAroundAxis(naturalDeviation, rotAxis, arcAngle);
        Vector3 rotatedLateral = RotateAroundAxis(lateralWS, rotAxis, arcAngle);
        Vector3 rotatedNormal = RotateAroundAxis(outNormalWS, rotAxis, arcAngle).normalized;

        Vector3 newCenterWS = bladeRootWS + upWS * arcY + bendDirWS * arcX + rotatedNaturalDev;
        outPositionWS = newCenterWS + rotatedLateral;
        outNormalWS = rotatedNormal;
    }

    /// <summary>
    /// Versão explícita com vetor up local da encosta (basisU), idêntica ao shader em terrenos inclinados.
    /// </summary>
    public static void EvaluateCircularArcBendCpuOnSlope(
        Vector3 bladeRootWS,
        Vector3 sectionCenterWS,
        Vector3 lateralWS,
        Vector3 slopeUpWS,
        Vector3 bladeNormalWS,
        float height01,
        float bladeLengthWS,
        float stiffnessFactor,
        int interactorCount,
        Vector4[] posRadius,
        Vector4[] velStrength,
        Vector4[] shapeParams,
        float maxBendDegrees,
        float falloff,
        float rootStiffness,
        float compression,
        out Vector3 outPositionWS,
        out Vector3 outNormalWS,
        out float outBendAngleRad,
        out float outInfluence)
    {
        Vector3 upWS = slopeUpWS.sqrMagnitude > 1e-6f ? slopeUpWS.normalized : Vector3.up;
        Vector3 basePos = sectionCenterWS + lateralWS;
        outPositionWS = basePos;
        outNormalWS = bladeNormalWS.sqrMagnitude > 1e-6f ? bladeNormalWS.normalized : upWS;
        outBendAngleRad = 0f;
        outInfluence = 0f;

        if (!GlobalInteractionEnabled || interactorCount <= 0 || bladeLengthWS <= 1e-4f)
            return;

        Vector2 sumBendXZ = Vector2.zero;
        int count = Mathf.Clamp(interactorCount, 0, MaxGpuInteractors);
        float safeFalloff = Mathf.Clamp(falloff, 0.5f, 5f);

        for (int i = 0; i < count; i++)
        {
            Vector4 pr = posRadius[i];
            float radius = pr.w;
            Vector4 vs = velStrength[i];
            float strength = vs.w;
            if (radius <= 0.0001f || strength <= 0.0001f)
                continue;

            Vector3 center = new Vector3(pr.x, pr.y, pr.z);
            Vector4 sp = shapeParams[i];
            float shapeType = sp.x;
            Vector3 diff = bladeRootWS - center;

            float dist;
            Vector2 awayXZ;
            if (shapeType > 0.5f && shapeType < 1.5f)
            {
                float halfH = Mathf.Max(0f, sp.y);
                float clampedY = Mathf.Clamp(diff.y, -halfH, halfH);
                Vector3 closest = new Vector3(center.x, center.y + clampedY, center.z);
                Vector3 dVec = bladeRootWS - closest;
                dist = dVec.magnitude;
                awayXZ = new Vector2(dVec.x, dVec.z);
            }
            else if (shapeType >= 1.5f)
            {
                Vector3 ext = new Vector3(Mathf.Max(0.1f, sp.y), Mathf.Max(0.1f, sp.z), Mathf.Max(0.1f, sp.w));
                Vector3 q = new Vector3(
                    Mathf.Max(0f, Mathf.Abs(diff.x) - ext.x),
                    Mathf.Max(0f, Mathf.Abs(diff.y) - ext.y),
                    Mathf.Max(0f, Mathf.Abs(diff.z) - ext.z));
                dist = q.magnitude;
                awayXZ = new Vector2(diff.x, diff.z);
            }
            else
            {
                dist = diff.magnitude;
                awayXZ = new Vector2(diff.x, diff.z);
            }

            if (dist >= radius)
                continue;

            float normDist = Mathf.Clamp01((radius - dist) / radius);
            float weight = Mathf.Pow(normDist, safeFalloff) * strength;
            float lenXZ = awayXZ.magnitude;
            Vector2 radialDir = lenXZ > 0.0001f ? (awayXZ / lenXZ) : new Vector2(1f, 0f);
            Vector2 combDir = radialDir + new Vector2(vs.x, vs.z);
            Vector2 pushDir = combDir.magnitude > 0.0001f ? combDir.normalized : radialDir;
            sumBendXZ += pushDir * weight;
        }

        float rawMag = sumBendXZ.magnitude;
        if (rawMag <= 1e-5f)
            return;

        float softInfluence = 1f - Mathf.Exp(-rawMag);
        outInfluence = softInfluence;
        float maxBendRad = Mathf.Deg2Rad * Mathf.Clamp(maxBendDegrees, 5f, 88f);
        float rootStiffScale = 1f - Mathf.Clamp01(rootStiffness) * 0.35f;
        float theta = maxBendRad * softInfluence * Mathf.Clamp01(stiffnessFactor) * rootStiffScale;
        outBendAngleRad = theta;

        if (theta <= 1e-4f || height01 <= 1e-5f)
            return;

        Vector2 dir2 = sumBendXZ / rawMag;
        Vector3 rawBendDir = new Vector3(dir2.x, 0f, dir2.y);
        Vector3 projBend = rawBendDir - upWS * Vector3.Dot(rawBendDir, upWS);
        Vector3 bendDirWS = projBend.sqrMagnitude > 1e-6f ? projBend.normalized : Vector3.right;
        Vector3 rotAxis = Vector3.Cross(upWS, bendDirWS);
        if (rotAxis.sqrMagnitude < 1e-6f) rotAxis = Vector3.right;
        else rotAxis.Normalize();

        float t = Mathf.Clamp01(height01);
        float L = bladeLengthWS;
        Vector3 relCenter = sectionCenterWS - bladeRootWS;
        float axialProj = Mathf.Max(0f, Vector3.Dot(relCenter, upWS));
        Vector3 naturalDeviation = relCenter - upWS * axialProj;

        float arcAngle = theta * Mathf.Clamp01(axialProj / L);
        float arcX = (L / theta) * (1f - Mathf.Cos(arcAngle));
        float arcY = (L / theta) * Mathf.Sin(arcAngle);
        float effComp = Mathf.Clamp(compression, 0f, 0.5f) * softInfluence * t;
        arcY *= (1f - effComp * 0.15f);

        Vector3 rotatedNaturalDev = RotateAroundAxis(naturalDeviation, rotAxis, arcAngle);
        Vector3 rotatedLateral = RotateAroundAxis(lateralWS, rotAxis, arcAngle);
        Vector3 rotatedNormal = RotateAroundAxis(outNormalWS, rotAxis, arcAngle).normalized;

        Vector3 newCenterWS = bladeRootWS + upWS * arcY + bendDirWS * arcX + rotatedNaturalDev;
        outPositionWS = newCenterWS + rotatedLateral;
        outNormalWS = rotatedNormal;
    }

    /// <summary>
    /// Calcula máscara espacial de 16 bits indicando quais interatores ativos intersectam o AABB do chunk (0 GC).
    /// Chunks com máscara 0 usam a variante sem _GRASS_INTERACTION_ON (custo 0 de interação na GPU).
    /// </summary>
    public static uint ComputeChunkInteractorMask(
        Bounds chunkBounds,
        int activeCount,
        Vector4[] posRadius,
        Vector4[] shapeParams,
        float padding = 0.5f)
    {
        if (!GlobalInteractionEnabled || activeCount <= 0 || posRadius == null)
            return 0u;

        uint mask = 0u;
        int count = Mathf.Clamp(activeCount, 0, MaxGpuInteractors);
        Vector3 bMin = chunkBounds.min;
        Vector3 bMax = chunkBounds.max;

        for (int i = 0; i < count; i++)
        {
            Vector4 pr = posRadius[i];
            float r = pr.w + padding;
            if (r <= 0.0001f) continue;

            float extX = r, extY = r, extZ = r;
            if (shapeParams != null)
            {
                Vector4 sp = shapeParams[i];
                if (sp.x > 0.5f && sp.x < 1.5f) // Capsule
                {
                    extY += Mathf.Max(0f, sp.y);
                }
                else if (sp.x >= 1.5f) // Box
                {
                    extX += Mathf.Max(0.1f, sp.y);
                    extY += Mathf.Max(0.1f, sp.z);
                    extZ += Mathf.Max(0.1f, sp.w);
                }
            }

            if (pr.x + extX >= bMin.x && pr.x - extX <= bMax.x &&
                pr.y + extY >= bMin.y && pr.y - extY <= bMax.y &&
                pr.z + extZ >= bMin.z && pr.z - extZ <= bMax.z)
            {
                mask |= (1u << i);
            }
        }

        return mask;
    }

    private static Vector3 RotateAroundAxis(Vector3 v, Vector3 axis, float angleRad)
    {
        float s = Mathf.Sin(angleRad);
        float c = Mathf.Cos(angleRad);
        return v * c + Vector3.Cross(axis, v) * s + axis * (Vector3.Dot(axis, v) * (1f - c));
    }

    /// <summary>
    /// Wrapper legado preservado para compatibilidade de assinaturas anteriores.
    /// </summary>
    public static Vector3 EvaluateCpuDisplacement(
        Vector3 baseWorldPos,
        float bendMask,
        int interactorCount,
        Vector4[] posRadius,
        Vector4[] velStrength,
        Vector4[] shapeParams,
        out float maxInteractionMask)
    {
        Vector3 fakeRoot = baseWorldPos - Vector3.up;
        EvaluateCircularArcBendCpu(
            fakeRoot, baseWorldPos, Vector3.zero, Vector3.back,
            height01: Mathf.Clamp01(bendMask), bladeLengthWS: 1f, stiffnessFactor: 1f,
            interactorCount, posRadius, velStrength, shapeParams,
            maxBendDegrees: 75f, falloff: 2f, rootStiffness: 0.8f, compression: 0.15f,
            out Vector3 outPos, out _, out _, out maxInteractionMask);
        return outPos - baseWorldPos;
    }
}
