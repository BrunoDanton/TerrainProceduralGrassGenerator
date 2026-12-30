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

    private static readonly List<GrassInteractor> _registered = new List<GrassInteractor>(32);
    private static readonly GrassInteractor[] _selectedScratch = new GrassInteractor[MaxGpuInteractors];
    private static readonly float[] _selectedDistSqrScratch = new float[MaxGpuInteractors];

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
        float legacyStrength = 0f)
    {
        int count = 0;

        if (GlobalInteractionEnabled && _registered.Count > 0)
        {
            // Remove referências destruídas de forma segura sem alocar
            for (int i = _registered.Count - 1; i >= 0; i--)
            {
                if (_registered[i] == null)
                    _registered.RemoveAt(i);
            }

            // Seleção top-K (K <= 16) por menor distância ao quadrado à câmera (O(N * K), 0 alocações)
            for (int i = 0; i < _registered.Count; i++)
            {
                GrassInteractor inter = _registered[i];
                if (!inter.InteractionActive || inter.Strength <= 0.0001f || inter.Radius <= 0.0001f)
                    continue;

                Vector3 center = inter.WorldCenter;
                float sqrDist = (center - referencePos).sqrMagnitude;

                if (count < MaxGpuInteractors)
                {
                    _selectedScratch[count] = inter;
                    _selectedDistSqrScratch[count] = sqrDist;
                    count++;
                }
                else
                {
                    int worstIdx = 0;
                    float worstDist = _selectedDistSqrScratch[0];
                    for (int k = 1; k < MaxGpuInteractors; k++)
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
                // Empurrão direcional proporcional à velocidade (xyz = dir * speedNorm * velocityInfluence)
                Vector3 velPush = speed > 1e-4f
                    ? (vel / speed) * (speedNorm * inter.VelocityInfluence)
                    : Vector3.zero;
                // Intensidade efetiva amplificada suavemente pela velocidade (1x parado -> até 1 + 0.65*velInf em movimento)
                float effStrength = inter.Strength * (1f + speedNorm * inter.VelocityInfluence * 0.65f);

                posRadiusDest[i] = new Vector4(c.x, c.y, c.z, effRadius);
                velStrengthDest[i] = new Vector4(velPush.x, velPush.y, velPush.z, effStrength);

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

        // Compatibilidade 100% preservada: se nenhum GrassInteractor está ativo mas o alvo legado está configurado, inclui-o!
        if (count == 0 && GlobalInteractionEnabled && legacyEnabled && legacyFallbackTransform != null && legacyRadius > 0.0001f && legacyStrength > 0.0001f)
        {
            Vector3 p = legacyFallbackTransform.position;
            posRadiusDest[0] = new Vector4(p.x, p.y, p.z, legacyRadius);
            velStrengthDest[0] = new Vector4(0f, 0f, 0f, legacyStrength);
            shapeParamsDest[0] = new Vector4((float)GrassInteractorShape.Sphere, 0f, 0f, 0f);
            count = 1;
        }

        for (int i = count; i < MaxGpuInteractors; i++)
        {
            posRadiusDest[i] = new Vector4(0f, -1e6f, 0f, 0f);
            velStrengthDest[i] = Vector4.zero;
            shapeParamsDest[i] = Vector4.zero;
        }

        return count;
    }

    /// <summary>
    /// Referência matemática na CPU idêntica ao shader HLSL (GrassIndirectURP.shader) para validar
    /// formatos (Sphere/Capsule/Box), direção proporcional à velocidade, múltiplos interatores e raiz fixa.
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
        Vector3 totalDisp = Vector3.zero;
        maxInteractionMask = 0f;

        int count = Mathf.Clamp(interactorCount, 0, MaxGpuInteractors);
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

            Vector3 diff = baseWorldPos - center;
            float dist;
            Vector2 awayXZ;

            if (shapeType == (int)GrassInteractorShape.Capsule)
            {
                // Cápsula vertical: projeta Y no segmento [-halfH, +halfH]
                float halfH = Mathf.Max(0f, sp.y);
                float clampedY = Mathf.Clamp(diff.y, -halfH, halfH);
                Vector3 closest = new Vector3(center.x, center.y + clampedY, center.z);
                Vector3 dVec = baseWorldPos - closest;
                dist = dVec.magnitude;
                awayXZ = new Vector2(dVec.x, dVec.z);
            }
            else if (shapeType == (int)GrassInteractorShape.Box)
            {
                // Caixa alinhada aos eixos (AABB): distância até a superfície da caixa + margem suave = radius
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
            float mask = normDist * normDist * (3f - 2f * normDist); // smoothstep(0, 1, normDist)
            if (mask > maxInteractionMask) maxInteractionMask = mask;

            float lenXZ = awayXZ.magnitude;
            Vector2 radialDir = lenXZ > 0.0001f ? (awayXZ / lenXZ) : new Vector2(1f, 0f);
            Vector2 velDirXZ = new Vector2(vs.x, vs.z);
            float velMag = velDirXZ.magnitude;

            // Combina afastamento radial com empurrão na direção do movimento proporcional à velocidade
            Vector2 combinedDir = radialDir + velDirXZ;
            float combLen = combinedDir.magnitude;
            Vector2 pushDir = combLen > 0.0001f ? (combinedDir / combLen) : radialDir;

            float pushMag = mask * strength * bendMask;
            totalDisp += new Vector3(pushDir.x * pushMag, -0.35f * pushMag * (1f + 0.25f * Mathf.Min(1f, velMag)), pushDir.y * pushMag);
        }

        // Saturação suave para múltiplos interatores sobrepostos (impede explosão de deslocamento)
        float totalLen = totalDisp.magnitude;
        float maxAllowed = Mathf.Max(0.001f, 2.5f * bendMask);
        if (totalLen > maxAllowed)
        {
            totalDisp *= maxAllowed / totalLen;
        }

        return totalDisp;
    }
}
