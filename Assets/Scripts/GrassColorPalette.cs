using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fonte de cor da vegetação (Entrega 2).
/// Legacy preserva exatamente a aparência existente nas cenas antigas.
/// </summary>
public enum GrassColorSourceMode
{
    Legacy = 0,
    Palette = 1,
    PalettePlusTerrain = 2
}

/// <summary>
/// Presets iniciais de aparência artística por espécie.
/// </summary>
public enum GrassAppearancePreset
{
    Legacy = 0,
    GreenMeadow = 1,
    DryVegetation = 2,
    Autumn = 3
}

/// <summary>
/// Unidade de distribuição da vegetação (Entrega 3).
/// </summary>
public enum GrassDistributionMode
{
    LegacyIndividual = 0,
    Clumps = 1
}

/// <summary>
/// Formato de instância na GPU para o renderizador indireto (Entrega 4).
/// </summary>
public enum GrassInstanceFormat
{
    Full32Bytes = 0,
    Compact16Bytes = 1
}

/// <summary>
/// Versão do algoritmo de distribuição determinística (Legado V1 vs Progressivo Direto V2).
/// </summary>
public enum GrassDistributionVersion
{
    LegacyV1 = 0,
    ProgressiveV2 = 1
}

/// <summary>
/// Presets de faixas de LOD de distância, densidade residente e geometria.
/// </summary>
public enum GrassLodPreset
{
    Legacy5Bands = 0,
    ContinuousField7Bands = 1,
    Custom = 2,
    LushField9Bands = 3
}

/// <summary>
/// Métrica de distância unificada entre Distance Culling, Streaming, LOD, Geometry Fade e Color Blending.
/// Distance3D é consistente em câmeras elevadas e relevo montanhoso; HorizontalXZ mede apenas o plano XZ.
/// </summary>
public enum GrassDistanceMetric
{
    Distance3D = 0,
    HorizontalXZ = 1
}

/// <summary>
/// Utilitário centralizado para cálculo de distância consistente entre CPU (culling/streaming/LOD) e GPU (shaders).
/// </summary>
public static class GrassDistanceMetricUtility
{
    public static float ComputeBoundsSqrDistance(in Bounds bounds, Vector3 cameraPosition, GrassDistanceMetric metric)
    {
        if (metric == GrassDistanceMetric.HorizontalXZ)
        {
            float dx = 0f;
            if (cameraPosition.x < bounds.min.x) dx = bounds.min.x - cameraPosition.x;
            else if (cameraPosition.x > bounds.max.x) dx = cameraPosition.x - bounds.max.x;

            float dz = 0f;
            if (cameraPosition.z < bounds.min.z) dz = bounds.min.z - cameraPosition.z;
            else if (cameraPosition.z > bounds.max.z) dz = cameraPosition.z - bounds.max.z;

            return dx * dx + dz * dz;
        }

        return bounds.SqrDistance(cameraPosition);
    }

    public static float ComputePointDistance(Vector3 point, Vector3 cameraPosition, GrassDistanceMetric metric)
    {
        if (metric == GrassDistanceMetric.HorizontalXZ)
        {
            float dx = point.x - cameraPosition.x;
            float dz = point.z - cameraPosition.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        return Vector3.Distance(point, cameraPosition);
    }
}

/// <summary>
/// Configuração das folhas curtas de preenchimento de raiz por espécie (Etapa 1 de plano-campo-continuo.md).
/// Pertencem apenas à mesh de referência e NÃO alteram a contagem de tufos ou registros de instância na GPU.
/// </summary>
[Serializable]
public class GrassRootFillSettings
{
    [SerializeField] private bool _enabled = false;
    [Range(0, 16)] [SerializeField] private int _maxFillBlades = 7;
    [Range(0.15f, 0.45f)] [SerializeField] private float _heightFraction = 0.35f;
    [Range(1.20f, 1.60f)] [SerializeField] private float _widthFraction = 1.30f;
    [Range(35f, 65f)] [SerializeField] private float _tiltDegrees = 55f;
    [Range(0.5f, 2.0f)] [SerializeField] private float _radiusMultiplier = 1.15f;
    [Range(0f, 1f)] [SerializeField] private float _windResponseScale = 0.25f;

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public int MaxFillBlades
    {
        get => Mathf.Clamp(_maxFillBlades, 0, 16);
        set => _maxFillBlades = Mathf.Clamp(value, 0, 16);
    }

    public float HeightFraction
    {
        get => Mathf.Clamp(_heightFraction, 0.15f, 0.45f);
        set => _heightFraction = Mathf.Clamp(value, 0.15f, 0.45f);
    }

    public float WidthFraction
    {
        get => Mathf.Clamp(_widthFraction, 1.20f, 1.60f);
        set => _widthFraction = Mathf.Clamp(value, 1.20f, 1.60f);
    }

    public float TiltDegrees
    {
        get => Mathf.Clamp(_tiltDegrees, 35f, 65f);
        set => _tiltDegrees = Mathf.Clamp(value, 35f, 65f);
    }

    public float RadiusMultiplier
    {
        get => Mathf.Clamp(_radiusMultiplier, 0.5f, 2.0f);
        set => _radiusMultiplier = Mathf.Clamp(value, 0.5f, 2.0f);
    }

    public float WindResponseScale
    {
        get => Mathf.Clamp01(_windResponseScale);
        set => _windResponseScale = Mathf.Clamp01(value);
    }

    public GrassRootFillSettings Clone()
    {
        return new GrassRootFillSettings
        {
            _enabled = _enabled,
            _maxFillBlades = _maxFillBlades,
            _heightFraction = _heightFraction,
            _widthFraction = _widthFraction,
            _tiltDegrees = _tiltDegrees,
            _radiusMultiplier = _radiusMultiplier,
            _windResponseScale = _windResponseScale
        };
    }
}

/// <summary>
/// Configuração geométrica de um tufo (clump) por espécie (Entrega 3 + preenchimento de raiz).
/// </summary>
[Serializable]
public class GrassClumpSettings
{
    [SerializeField] private int _bladesPerClump = 5;
    [Range(0.02f, 1.0f)] [SerializeField] private float _clumpRadius = 0.18f;
    [Range(0f, 60f)] [SerializeField] private float _openingAngleDegrees = 18f;
    [Range(0f, 360f)] [SerializeField] private float _dominantDirectionDegrees = 0f;
    [Range(0f, 1f)] [SerializeField] private float _angularDispersion = 0.85f;
    [Range(0f, 45f)] [SerializeField] private float _tiltDegrees = 8f;
    [Range(0f, 35f)] [SerializeField] private float _individualTiltVariationDegrees = 0f;
    [Range(5f, 75f)] [SerializeField] private float _maxSlopeForFullRadius = 35f;
    [SerializeField] private bool _useCustomBladeShape = false;
    [Range(0f, 0.8f)] [SerializeField] private float _bladeCurvature = 0f;
    [Range(0f, 120f)] [SerializeField] private float _maxTwistDegrees = 0f;
    [Range(0f, 1f)] [SerializeField] private float _stiffness = 0f;
    [Range(0.5f, 30f)] [SerializeField] private float _trailRecoveryTimeSeconds = 6.0f;
    [Range(0f, 1f)] [SerializeField] private float _trailElasticity = 0.45f;
    [Range(0.1f, 1f)] [SerializeField] private float _trailDamping = 0.65f;
    [Range(0f, 0.85f)] [SerializeField] private float _trailTrampleRetention = 0.40f;
    [SerializeField] private GrassRootFillSettings _rootFill = new GrassRootFillSettings();

    public int BladesPerClump
    {
        get => Mathf.Clamp(_bladesPerClump, 1, 16);
        set => _bladesPerClump = Mathf.Clamp(value, 1, 16);
    }

    public float ClumpRadius
    {
        get => Mathf.Clamp(_clumpRadius, 0.02f, 1.0f);
        set => _clumpRadius = Mathf.Clamp(value, 0.02f, 1.0f);
    }

    public float OpeningAngleDegrees
    {
        get => Mathf.Clamp(_openingAngleDegrees, 0f, 60f);
        set => _openingAngleDegrees = Mathf.Clamp(value, 0f, 60f);
    }

    public float DominantDirectionDegrees
    {
        get => Mathf.Repeat(_dominantDirectionDegrees, 360f);
        set => _dominantDirectionDegrees = Mathf.Repeat(value, 360f);
    }

    public float AngularDispersion
    {
        get => Mathf.Clamp01(_angularDispersion);
        set => _angularDispersion = Mathf.Clamp01(value);
    }

    public float TiltDegrees
    {
        get => Mathf.Clamp(_tiltDegrees, 0f, 45f);
        set => _tiltDegrees = Mathf.Clamp(value, 0f, 45f);
    }

    /// <summary>
    /// Variação individual determinística (± graus) combinada à inclinação base do tufo.
    /// Valor padrão 0 preserva integralmente os perfis anteriores.
    /// </summary>
    public float IndividualTiltVariationDegrees
    {
        get => Mathf.Clamp(_individualTiltVariationDegrees, 0f, 35f);
        set => _individualTiltVariationDegrees = Mathf.Clamp(value, 0f, 35f);
    }

    public float MaxSlopeForFullRadius
    {
        get => Mathf.Clamp(_maxSlopeForFullRadius, 5f, 75f);
        set => _maxSlopeForFullRadius = Mathf.Clamp(value, 5f, 75f);
    }

    /// <summary>
    /// Ativa curvatura, torção máxima e rigidez específicas desta espécie (Sprint 06).
    /// Padrão false (0/0/0) preserva integralmente perfis antigos e usa o ajuste global.
    /// </summary>
    public bool UseCustomBladeShape
    {
        get => _useCustomBladeShape;
        set => _useCustomBladeShape = value;
    }

    public float BladeCurvature
    {
        get => Mathf.Clamp(_bladeCurvature, 0f, 0.8f);
        set => _bladeCurvature = Mathf.Clamp(value, 0f, 0.8f);
    }

    public float MaxTwistDegrees
    {
        get => Mathf.Clamp(_maxTwistDegrees, 0f, 120f);
        set => _maxTwistDegrees = Mathf.Clamp(value, 0f, 120f);
    }

    /// <summary>
    /// Rigidez da espécie (0 = padrão legado / flexibilidade máxima, 1 = muito rígida / menor resposta ao vento).
    /// </summary>
    public float Stiffness
    {
        get => Mathf.Clamp01(_stiffness);
        set => _stiffness = Mathf.Clamp01(value);
    }

    /// <summary>
    /// Tempo característico (segundos) para a espécie retornar à posição de repouso após passagem/impacto (Sprint 12).
    /// </summary>
    public float TrailRecoveryTimeSeconds
    {
        get => Mathf.Clamp(_trailRecoveryTimeSeconds > 0.01f ? _trailRecoveryTimeSeconds : 6.0f, 0.5f, 30f);
        set => _trailRecoveryTimeSeconds = Mathf.Clamp(value, 0.5f, 30f);
    }

    /// <summary>
    /// Elasticidade de retorno da espécie (0 = retorno inelástico lento, 1 = retorno elástico vivo com leve oscilação).
    /// </summary>
    public float TrailElasticity
    {
        get => Mathf.Clamp01(_trailElasticity);
        set => _trailElasticity = Mathf.Clamp01(value);
    }

    /// <summary>
    /// Amortecimento da recuperação elástica (0.1 = subamortecido com overshoot suave, 1.0 = criticamente amortecido).
    /// </summary>
    public float TrailDamping
    {
        get => Mathf.Clamp(_trailDamping > 0.01f ? _trailDamping : 0.65f, 0.1f, 1.0f);
        set => _trailDamping = Mathf.Clamp(value, 0.1f, 1.0f);
    }

    /// <summary>
    /// Fração de amassamento residual retida após impactos repetidos (permite vegetação parcialmente amassada).
    /// </summary>
    public float TrailTrampleRetention
    {
        get => Mathf.Clamp(_trailTrampleRetention, 0f, 0.85f);
        set => _trailTrampleRetention = Mathf.Clamp(value, 0f, 0.85f);
    }

    public Vector4 GetTrailRecoveryParamsVector()
    {
        return new Vector4(TrailRecoveryTimeSeconds, TrailElasticity, TrailDamping, TrailTrampleRetention);
    }

    public GrassRootFillSettings RootFill
    {
        get
        {
            if (_rootFill == null)
                _rootFill = new GrassRootFillSettings();
            return _rootFill;
        }
        set => _rootFill = value ?? new GrassRootFillSettings();
    }

    public float MaxLateralReach =>
        RootFill.Enabled && RootFill.MaxFillBlades > 0
            ? ClumpRadius * Mathf.Max(1f, RootFill.RadiusMultiplier)
            : ClumpRadius;

    public GrassClumpSettings Clone()
    {
        return new GrassClumpSettings
        {
            _bladesPerClump = _bladesPerClump,
            _clumpRadius = _clumpRadius,
            _openingAngleDegrees = _openingAngleDegrees,
            _dominantDirectionDegrees = _dominantDirectionDegrees,
            _angularDispersion = _angularDispersion,
            _tiltDegrees = _tiltDegrees,
            _individualTiltVariationDegrees = _individualTiltVariationDegrees,
            _maxSlopeForFullRadius = _maxSlopeForFullRadius,
            _useCustomBladeShape = _useCustomBladeShape,
            _bladeCurvature = _bladeCurvature,
            _maxTwistDegrees = _maxTwistDegrees,
            _stiffness = _stiffness,
            _trailRecoveryTimeSeconds = _trailRecoveryTimeSeconds,
            _trailElasticity = _trailElasticity,
            _trailDamping = _trailDamping,
            _trailTrampleRetention = _trailTrampleRetention,
            _rootFill = RootFill.Clone()
        };
    }
}

/// <summary>
/// Peso de afinidade de uma espécie para uma camada específica do Terrain (0 = proibida, 1 = afinidade máxima).
/// </summary>
[Serializable]
public struct GrassSpeciesLayerWeight
{
    [SerializeField] private int _layerIndex;
    [Range(0f, 1f)] [SerializeField] private float _weight;

    public int LayerIndex
    {
        get => _layerIndex;
        set => _layerIndex = Mathf.Max(0, value);
    }

    public float Weight
    {
        get => Mathf.Clamp01(_weight);
        set => _weight = Mathf.Clamp01(value);
    }

    public GrassSpeciesLayerWeight(int layerIndex, float weight)
    {
        _layerIndex = Mathf.Max(0, layerIndex);
        _weight = Mathf.Clamp01(weight);
    }
}

/// <summary>
/// Regras de habitat ambiental por espécie (Sprint 04): pesos por camada do Terrain,
/// curva de altitude e curva de inclinação. Valores iniciais são estritamente neutros (= 1,0)
/// para preservar 100% das cenas existentes.
/// </summary>
[Serializable]
public class GrassSpeciesHabitatSettings
{
    [SerializeField] private List<GrassSpeciesLayerWeight> _layerWeights = new List<GrassSpeciesLayerWeight>();

    [SerializeField] private bool _useAltitudeFilter = false;
    [SerializeField] private float _minAltitudeMeters = -1000f;
    [SerializeField] private float _maxAltitudeMeters = 10000f;
    [SerializeField] private AnimationCurve _altitudeCurve = AnimationCurve.Constant(0f, 1f, 1f);

    [SerializeField] private bool _useSlopeFilter = false;
    [Range(0f, 90f)] [SerializeField] private float _minSlopeDegrees = 0f;
    [Range(0f, 90f)] [SerializeField] private float _maxSlopeDegrees = 90f;
    [SerializeField] private AnimationCurve _slopeCurve = AnimationCurve.Constant(0f, 1f, 1f);

    public List<GrassSpeciesLayerWeight> LayerWeights
    {
        get
        {
            if (_layerWeights == null)
                _layerWeights = new List<GrassSpeciesLayerWeight>();
            return _layerWeights;
        }
        set => _layerWeights = value ?? new List<GrassSpeciesLayerWeight>();
    }

    public bool UseAltitudeFilter
    {
        get => _useAltitudeFilter;
        set => _useAltitudeFilter = value;
    }

    public float MinAltitudeMeters
    {
        get => _minAltitudeMeters;
        set => _minAltitudeMeters = value;
    }

    public float MaxAltitudeMeters
    {
        get => _maxAltitudeMeters;
        set => _maxAltitudeMeters = value;
    }

    public AnimationCurve AltitudeCurve
    {
        get
        {
            if (_altitudeCurve == null || _altitudeCurve.length == 0)
                _altitudeCurve = AnimationCurve.Constant(0f, 1f, 1f);
            return _altitudeCurve;
        }
        set => _altitudeCurve = value ?? AnimationCurve.Constant(0f, 1f, 1f);
    }

    public bool UseSlopeFilter
    {
        get => _useSlopeFilter;
        set => _useSlopeFilter = value;
    }

    public float MinSlopeDegrees
    {
        get => Mathf.Clamp(_minSlopeDegrees, 0f, 90f);
        set => _minSlopeDegrees = Mathf.Clamp(value, 0f, 90f);
    }

    public float MaxSlopeDegrees
    {
        get => Mathf.Clamp(_maxSlopeDegrees, 0f, 90f);
        set => _maxSlopeDegrees = Mathf.Clamp(value, 0f, 90f);
    }

    public AnimationCurve SlopeCurve
    {
        get
        {
            if (_slopeCurve == null || _slopeCurve.length == 0)
                _slopeCurve = AnimationCurve.Constant(0f, 1f, 1f);
            return _slopeCurve;
        }
        set => _slopeCurve = value ?? AnimationCurve.Constant(0f, 1f, 1f);
    }

    /// <summary>
    /// Retorna true se houver qualquer regra não-neutra configurada (pesos por camada, altitude ou inclinação).
    /// </summary>
    public bool HasActiveRules =>
        (_layerWeights != null && _layerWeights.Count > 0) ||
        _useAltitudeFilter ||
        _useSlopeFilter;

    /// <summary>
    /// Avalia o multiplicador ambiental [0..1] da espécie no ponto informado.
    /// Retorna 0 estrito fora das faixas proibidas de camada, altitude ou inclinação.
    /// </summary>
    public float EvaluateHabitatMultiplier(float[] alphamapWeights, int alphamapLayerCount, float altitudeMeters, float slopeDegrees)
    {
        float factor = 1f;

        if (_layerWeights != null && _layerWeights.Count > 0 && alphamapWeights != null && alphamapLayerCount > 0)
        {
            float layerAffinity = 0f;
            for (int i = 0; i < _layerWeights.Count; i++)
            {
                int idx = _layerWeights[i].LayerIndex;
                if (idx >= 0 && idx < alphamapLayerCount)
                {
                    layerAffinity += alphamapWeights[idx] * _layerWeights[i].Weight;
                }
            }
            factor *= Mathf.Clamp01(layerAffinity);
            if (factor <= 1e-6f)
                return 0f;
        }

        if (_useAltitudeFilter)
        {
            float minAlt = Mathf.Min(_minAltitudeMeters, _maxAltitudeMeters);
            float maxAlt = Mathf.Max(_minAltitudeMeters, _maxAltitudeMeters);
            if (altitudeMeters < minAlt || altitudeMeters > maxAlt)
                return 0f;

            float span = maxAlt - minAlt;
            float t = span > 1e-4f ? Mathf.Clamp01((altitudeMeters - minAlt) / span) : 0.5f;
            factor *= Mathf.Clamp01(AltitudeCurve.Evaluate(t));
            if (factor <= 1e-6f)
                return 0f;
        }

        if (_useSlopeFilter)
        {
            float minSlope = Mathf.Min(MinSlopeDegrees, MaxSlopeDegrees);
            float maxSlope = Mathf.Max(MinSlopeDegrees, MaxSlopeDegrees);
            if (slopeDegrees < minSlope || slopeDegrees > maxSlope)
                return 0f;

            float span = maxSlope - minSlope;
            float t = span > 1e-4f ? Mathf.Clamp01((slopeDegrees - minSlope) / span) : 0.5f;
            factor *= Mathf.Clamp01(SlopeCurve.Evaluate(t));
            if (factor <= 1e-6f)
                return 0f;
        }

        return factor;
    }

    /// <summary>
    /// Cria uma curva suave em trapézio (0 -> 1 -> 1 -> 0) útil para transições graduais de altitude ou inclinação.
    /// </summary>
    public static AnimationCurve CreateSmoothBandCurve(float fadeInFraction = 0.2f, float fadeOutFraction = 0.2f)
    {
        float fIn = Mathf.Clamp(fadeInFraction, 0f, 0.49f);
        float fOut = Mathf.Clamp(fadeOutFraction, 0f, 0.49f);
        List<Keyframe> keys = new List<Keyframe>(4);
        if (fIn > 0.001f)
        {
            keys.Add(new Keyframe(0f, 0f));
            keys.Add(new Keyframe(fIn, 1f));
        }
        else
        {
            keys.Add(new Keyframe(0f, 1f));
        }

        if (fOut > 0.001f)
        {
            keys.Add(new Keyframe(1f - fOut, 1f));
            keys.Add(new Keyframe(1f, 0f));
        }
        else
        {
            keys.Add(new Keyframe(1f, 1f));
        }

        return new AnimationCurve(keys.ToArray());
    }

    public GrassSpeciesHabitatSettings Clone()
    {
        List<GrassSpeciesLayerWeight> lwCopy = new List<GrassSpeciesLayerWeight>();
        if (_layerWeights != null)
        {
            for (int i = 0; i < _layerWeights.Count; i++)
                lwCopy.Add(_layerWeights[i]);
        }

        return new GrassSpeciesHabitatSettings
        {
            _layerWeights = lwCopy,
            _useAltitudeFilter = _useAltitudeFilter,
            _minAltitudeMeters = _minAltitudeMeters,
            _maxAltitudeMeters = _maxAltitudeMeters,
            _altitudeCurve = new AnimationCurve(AltitudeCurve.keys),
            _useSlopeFilter = _useSlopeFilter,
            _minSlopeDegrees = _minSlopeDegrees,
            _maxSlopeDegrees = _maxSlopeDegrees,
            _slopeCurve = new AnimationCurve(SlopeCurve.keys)
        };
    }
}

/// <summary>
/// Perfil reutilizável de aparência, gradiente, variação e tufo por espécie (Entregas 2 e 3).
/// Usa ProfileId estável para manter referências intactas ao reordenar a lista de espécies.
/// </summary>
[Serializable]
public class GrassSpeciesAppearance
{
    [SerializeField] private string _profileId;
    [SerializeField] private Gradient _heightGradient;
    [Range(0f, 1f)] [SerializeField] private float _terrainColorInfluence = 0.35f;
    [Range(0f, 1f)] [SerializeField] private float _regionalVariationStrength = 0.15f;
    [Range(0f, 1f)] [SerializeField] private float _clumpVariationStrength = 0.12f;
    [Range(0f, 1f)] [SerializeField] private float _bladeVariationStrength = 0.08f;
    [Range(0f, 0.25f)] [SerializeField] private float _maxHueShift = 0.04f;
    [Range(0f, 0.5f)] [SerializeField] private float _maxSaturationShift = 0.12f;
    [Range(0f, 0.5f)] [SerializeField] private float _maxBrightnessShift = 0.15f;
    [Range(0.05f, 10f)] [SerializeField] private float _speciesWeight = 1f;

    [Header("Iluminação, Translucência e Superfície (Sprint 14)")]
    [Range(0f, 2f)] [SerializeField] private float _translucencyStrength = 0.55f;
    [Range(0.05f, 1f)] [SerializeField] private float _roughness = 0.52f;
    [Range(0f, 1.5f)] [SerializeField] private float _anisotropicSpecStrength = 0.35f;
    [Range(0f, 1f)] [SerializeField] private float _clumpOcclusionStrength = 0.45f;

    [Header("Maturidade das Folhas (Sprint 15)")]
    [Range(0f, 1f)] [SerializeField] private float _youngProportion = 0.20f;
    [Range(0f, 1f)] [SerializeField] private float _adultProportion = 0.45f;
    [Range(0f, 1f)] [SerializeField] private float _matureProportion = 0.25f;
    [Range(0f, 1f)] [SerializeField] private float _dryProportion = 0.10f;

    [SerializeField] private GrassClumpSettings _clumpSettings = new GrassClumpSettings();
    [SerializeField] private GrassSpeciesHabitatSettings _habitatSettings = new GrassSpeciesHabitatSettings();

    public string ProfileId
    {
        get
        {
            if (string.IsNullOrEmpty(_profileId))
                _profileId = Guid.NewGuid().ToString("N");
            return _profileId;
        }
    }

    public Gradient HeightGradient
    {
        get
        {
            if (_heightGradient == null)
                _heightGradient = CreatePresetGradient(GrassAppearancePreset.GreenMeadow);
            return _heightGradient;
        }
        set => _heightGradient = value;
    }

    public float TerrainColorInfluence
    {
        get => Mathf.Clamp01(_terrainColorInfluence);
        set => _terrainColorInfluence = Mathf.Clamp01(value);
    }

    public float RegionalVariationStrength
    {
        get => Mathf.Clamp01(_regionalVariationStrength);
        set => _regionalVariationStrength = Mathf.Clamp01(value);
    }

    public float ClumpVariationStrength
    {
        get => Mathf.Clamp01(_clumpVariationStrength);
        set => _clumpVariationStrength = Mathf.Clamp01(value);
    }

    public float BladeVariationStrength
    {
        get => Mathf.Clamp01(_bladeVariationStrength);
        set => _bladeVariationStrength = Mathf.Clamp01(value);
    }

    public float MaxHueShift
    {
        get => Mathf.Clamp(_maxHueShift, 0f, 0.25f);
        set => _maxHueShift = Mathf.Clamp(value, 0f, 0.25f);
    }

    public float MaxSaturationShift
    {
        get => Mathf.Clamp(_maxSaturationShift, 0f, 0.5f);
        set => _maxSaturationShift = Mathf.Clamp(value, 0f, 0.5f);
    }

    public float MaxBrightnessShift
    {
        get => Mathf.Clamp(_maxBrightnessShift, 0f, 0.5f);
        set => _maxBrightnessShift = Mathf.Clamp(value, 0f, 0.5f);
    }

    public float SpeciesWeight
    {
        get => Mathf.Max(0.05f, _speciesWeight);
        set => _speciesWeight = Mathf.Max(0.05f, value);
    }

    public float TranslucencyStrength
    {
        get => Mathf.Clamp(_translucencyStrength, 0f, 2f);
        set => _translucencyStrength = Mathf.Clamp(value, 0f, 2f);
    }

    public float Roughness
    {
        get => Mathf.Clamp(_roughness, 0.05f, 1f);
        set => _roughness = Mathf.Clamp(value, 0.05f, 1f);
    }

    public float AnisotropicSpecStrength
    {
        get => Mathf.Clamp(_anisotropicSpecStrength, 0f, 1.5f);
        set => _anisotropicSpecStrength = Mathf.Clamp(value, 0f, 1.5f);
    }

    public float ClumpOcclusionStrength
    {
        get => Mathf.Clamp01(_clumpOcclusionStrength);
        set => _clumpOcclusionStrength = Mathf.Clamp01(value);
    }

    public float YoungProportion
    {
        get => Mathf.Clamp01(_youngProportion);
        set => _youngProportion = Mathf.Clamp01(value);
    }

    public float AdultProportion
    {
        get => Mathf.Clamp01(_adultProportion);
        set => _adultProportion = Mathf.Clamp01(value);
    }

    public float MatureProportion
    {
        get => Mathf.Clamp01(_matureProportion);
        set => _matureProportion = Mathf.Clamp01(value);
    }

    public float DryProportion
    {
        get => Mathf.Clamp01(_dryProportion);
        set => _dryProportion = Mathf.Clamp01(value);
    }

    /// <summary>
    /// Retorna os limiares acumulados (CDF) normalizados [tYoung, tAdult, tMature, 1.0]
    /// para classificação determinística O(1) de maturidade na GPU e CPU.
    /// </summary>
    public Vector4 GetNormalizedMaturityThresholds()
    {
        float y = Mathf.Max(0f, _youngProportion);
        float a = Mathf.Max(0f, _adultProportion);
        float m = Mathf.Max(0f, _matureProportion);
        float d = Mathf.Max(0f, _dryProportion);
        float sum = y + a + m + d;
        if (sum <= 1e-5f)
            return new Vector4(0f, 1f, 1f, 1f); // fallback neutro: 100% adulta
        float inv = 1f / sum;
        float t0 = y * inv;
        float t1 = (y + a) * inv;
        float t2 = (y + a + m) * inv;
        return new Vector4(t0, t1, t2, 1f);
    }

    /// <summary>
    /// Empacota parâmetros ópticos por espécie para _GrassSpeciesLightingParams[i]:
    /// x=translucency, y=roughness, z=anisotropicSpecStrength, w=effectiveClumpDensityAo [0..1].
    /// </summary>
    public Vector4 GetLightingParamsVector()
    {
        GrassClumpSettings cs = ClumpSettings;
        float clumpBladesNorm = Mathf.Clamp01((cs.BladesPerClump - 1f) / 11f);
        float fillBonus = cs.RootFill.Enabled ? Mathf.Clamp01(cs.RootFill.MaxFillBlades / 12f) * 0.25f : 0f;
        float effectiveDensityAo = Mathf.Clamp01(ClumpOcclusionStrength * (0.45f + 0.55f * Mathf.Clamp01(clumpBladesNorm + fillBonus)));
        return new Vector4(TranslucencyStrength, Roughness, AnisotropicSpecStrength, effectiveDensityAo);
    }

    public GrassClumpSettings ClumpSettings
    {
        get
        {
            if (_clumpSettings == null)
                _clumpSettings = new GrassClumpSettings();
            return _clumpSettings;
        }
        set => _clumpSettings = value ?? new GrassClumpSettings();
    }

    public GrassSpeciesHabitatSettings HabitatSettings
    {
        get
        {
            if (_habitatSettings == null)
                _habitatSettings = new GrassSpeciesHabitatSettings();
            return _habitatSettings;
        }
        set => _habitatSettings = value ?? new GrassSpeciesHabitatSettings();
    }

    /// <summary>
    /// Avalia a cor média representativa da espécie (ponderada do meio até a ponta) em espaço sRGB.
    /// </summary>
    public Color EvaluateMeanVegetationColor()
    {
        Gradient g = HeightGradient;
        Color c0 = g.Evaluate(0.25f);
        Color c1 = g.Evaluate(0.55f);
        Color c2 = g.Evaluate(0.85f);
        return new Color(
            c0.r * 0.25f + c1.r * 0.45f + c2.r * 0.30f,
            c0.g * 0.25f + c1.g * 0.45f + c2.g * 0.30f,
            c0.b * 0.25f + c1.b * 0.45f + c2.b * 0.30f,
            1f
        );
    }

    public static GrassSpeciesAppearance CreateDefault(GrassAppearancePreset preset = GrassAppearancePreset.GreenMeadow)
    {
        GrassSpeciesAppearance appearance = new GrassSpeciesAppearance
        {
            _profileId = Guid.NewGuid().ToString("N"),
            _clumpSettings = new GrassClumpSettings(),
            _habitatSettings = new GrassSpeciesHabitatSettings()
        };
        appearance.ApplyPreset(preset);
        return appearance;
    }

    public void ApplyPreset(GrassAppearancePreset preset)
    {
        _heightGradient = CreatePresetGradient(preset);
        switch (preset)
        {
            case GrassAppearancePreset.Legacy:
                _terrainColorInfluence = 1f;
                _regionalVariationStrength = 0f;
                _clumpVariationStrength = 0.08f;
                _bladeVariationStrength = 0.05f;
                _maxHueShift = 0.01f;
                _maxSaturationShift = 0.05f;
                _maxBrightnessShift = 0.10f;
                _translucencyStrength = 0f;
                _roughness = 0.85f;
                _anisotropicSpecStrength = 0f;
                _clumpOcclusionStrength = 0.35f;
                _youngProportion = 0f;
                _adultProportion = 1f;
                _matureProportion = 0f;
                _dryProportion = 0f;
                break;
            case GrassAppearancePreset.GreenMeadow:
                _terrainColorInfluence = 0.35f;
                _regionalVariationStrength = 0.16f;
                _clumpVariationStrength = 0.12f;
                _bladeVariationStrength = 0.08f;
                _maxHueShift = 0.04f;
                _maxSaturationShift = 0.12f;
                _maxBrightnessShift = 0.16f;
                _translucencyStrength = 0.65f;
                _roughness = 0.44f;
                _anisotropicSpecStrength = 0.42f;
                _clumpOcclusionStrength = 0.45f;
                _youngProportion = 0.25f;
                _adultProportion = 0.50f;
                _matureProportion = 0.20f;
                _dryProportion = 0.05f;
                break;
            case GrassAppearancePreset.DryVegetation:
                _terrainColorInfluence = 0.25f;
                _regionalVariationStrength = 0.20f;
                _clumpVariationStrength = 0.15f;
                _bladeVariationStrength = 0.10f;
                _maxHueShift = 0.03f;
                _maxSaturationShift = 0.15f;
                _maxBrightnessShift = 0.18f;
                _translucencyStrength = 0.22f;
                _roughness = 0.78f;
                _anisotropicSpecStrength = 0.14f;
                _clumpOcclusionStrength = 0.50f;
                _youngProportion = 0.05f;
                _adultProportion = 0.20f;
                _matureProportion = 0.30f;
                _dryProportion = 0.45f;
                break;
            case GrassAppearancePreset.Autumn:
                _terrainColorInfluence = 0.20f;
                _regionalVariationStrength = 0.24f;
                _clumpVariationStrength = 0.18f;
                _bladeVariationStrength = 0.10f;
                _maxHueShift = 0.06f;
                _maxSaturationShift = 0.16f;
                _maxBrightnessShift = 0.18f;
                _translucencyStrength = 0.38f;
                _roughness = 0.62f;
                _anisotropicSpecStrength = 0.24f;
                _clumpOcclusionStrength = 0.48f;
                _youngProportion = 0.08f;
                _adultProportion = 0.27f;
                _matureProportion = 0.40f;
                _dryProportion = 0.25f;
                break;
        }
    }

    public GrassSpeciesAppearance Clone(bool preserveId = false)
    {
        Gradient gradCopy = new Gradient();
        gradCopy.SetKeys(HeightGradient.colorKeys, HeightGradient.alphaKeys);

        return new GrassSpeciesAppearance
        {
            _profileId = preserveId ? ProfileId : Guid.NewGuid().ToString("N"),
            _heightGradient = gradCopy,
            _terrainColorInfluence = _terrainColorInfluence,
            _regionalVariationStrength = _regionalVariationStrength,
            _clumpVariationStrength = _clumpVariationStrength,
            _bladeVariationStrength = _bladeVariationStrength,
            _maxHueShift = _maxHueShift,
            _maxSaturationShift = _maxSaturationShift,
            _maxBrightnessShift = _maxBrightnessShift,
            _speciesWeight = _speciesWeight,
            _translucencyStrength = _translucencyStrength,
            _roughness = _roughness,
            _anisotropicSpecStrength = _anisotropicSpecStrength,
            _clumpOcclusionStrength = _clumpOcclusionStrength,
            _youngProportion = _youngProportion,
            _adultProportion = _adultProportion,
            _matureProportion = _matureProportion,
            _dryProportion = _dryProportion,
            _clumpSettings = ClumpSettings.Clone(),
            _habitatSettings = HabitatSettings.Clone()
        };
    }

    public static Gradient CreatePresetGradient(GrassAppearancePreset preset)
    {
        Gradient g = new Gradient();
        GradientAlphaKey[] alphaKeys =
        {
            new GradientAlphaKey(1f, 0f),
            new GradientAlphaKey(1f, 1f)
        };

        switch (preset)
        {
            case GrassAppearancePreset.DryVegetation:
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.26f, 0.22f, 0.10f), 0f),
                        new GradientColorKey(new Color(0.56f, 0.49f, 0.22f), 0.55f),
                        new GradientColorKey(new Color(0.78f, 0.70f, 0.36f), 1f)
                    },
                    alphaKeys
                );
                break;
            case GrassAppearancePreset.Autumn:
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.24f, 0.15f, 0.08f), 0f),
                        new GradientColorKey(new Color(0.62f, 0.34f, 0.12f), 0.55f),
                        new GradientColorKey(new Color(0.84f, 0.56f, 0.18f), 1f)
                    },
                    alphaKeys
                );
                break;
            case GrassAppearancePreset.Legacy:
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.20f, 0.35f, 0.14f), 0f),
                        new GradientColorKey(new Color(0.28f, 0.48f, 0.18f), 0.5f),
                        new GradientColorKey(new Color(0.36f, 0.58f, 0.22f), 1f)
                    },
                    alphaKeys
                );
                break;
            case GrassAppearancePreset.GreenMeadow:
            default:
                g.SetKeys(
                    new[]
                    {
                        new GradientColorKey(new Color(0.14f, 0.28f, 0.09f), 0f),
                        new GradientColorKey(new Color(0.26f, 0.50f, 0.16f), 0.55f),
                        new GradientColorKey(new Color(0.46f, 0.68f, 0.24f), 1f)
                    },
                    alphaKeys
                );
                break;
        }

        return g;
    }
}

/// <summary>
/// Faixa individual de LOD de densidade residente (0,01..4,00 no gerador progressivo), contagem de folhas
/// (principais e preenchimento), geometria e compensação de largura.
/// Compatível com cenas antigas (campos novos <= 0 caem para os padrões legados).
/// </summary>
[Serializable]
public struct GrassLodBand
{
    public const float MinResidentMultiplier = 0.01f;
    public const float MaxResidentMultiplier = 4.00f;
    public const float MaxWidthCompensation = 2.50f;

    [SerializeField] private float _maxDistance;
    [Range(0.01f, 1f)] [SerializeField] private float _densityFraction;
    [Tooltip("0 = 5 triângulos (2 segs), 1 = 3 triângulos (1 seg), 2 = 1 triângulo (0 segs)")]
    [Range(0, 2)] [SerializeField] private int _geometryTier;
    [Range(0.01f, 1f)] [SerializeField] private float _primaryBladeFraction;
    [Range(0f, 1f)] [SerializeField] private float _fillBladeFraction;
    [Tooltip("Multiplicador de tufos residentes no gerador progressivo (0,01 a 4,00; 0 usa fração legada).")]
    [Range(0f, 4f)] [SerializeField] private float _residentDensityMultiplier;
    [Tooltip("Multiplicador de largura lateral por distância (1,00 a 2,50).")]
    [Range(1f, 2.5f)] [SerializeField] private float _widthMultiplier;

    public float MaxDistance
    {
        get => Mathf.Max(1f, _maxDistance);
        set => _maxDistance = Mathf.Max(1f, value);
    }

    /// <summary>
    /// Fração de desenho/legada estritamente limitada a [0,01..1,00]. Nunca ultrapassa 1 para proteger comandos indiretos.
    /// </summary>
    public float DensityFraction
    {
        get => Mathf.Clamp(_densityFraction, 0.01f, 1f);
        set => _densityFraction = Mathf.Clamp(value, 0.01f, 1f);
    }

    /// <summary>
    /// Fração segura para submissão de draw calls na GPU (sempre em [0,01..1,00]).
    /// </summary>
    public float SafeDrawDensityFraction => Mathf.Clamp(_densityFraction, 0.01f, 1f);

    /// <summary>
    /// Multiplicador de residência de tufos para o amostrador progressivo direto (0,01..4,00).
    /// Se <= 0 (cenas serializadas antes deste campo), usa DensityFraction para retrocompatibilidade.
    /// </summary>
    public float ResidentDensityMultiplier
    {
        get => _residentDensityMultiplier <= 0.0001f
            ? DensityFraction
            : Mathf.Clamp(_residentDensityMultiplier, MinResidentMultiplier, MaxResidentMultiplier);
        set
        {
            float clamped = Mathf.Clamp(value, MinResidentMultiplier, MaxResidentMultiplier);
            _residentDensityMultiplier = clamped;
            _densityFraction = Mathf.Clamp(clamped, 0.01f, 1f);
        }
    }

    /// <summary>
    /// Fator de compensação lateral da folha nesta faixa (1,00..2,50).
    /// Valores <= 0 (cenas antigas) retornam 1,00.
    /// </summary>
    public float WidthMultiplier
    {
        get => _widthMultiplier <= 0.001f ? 1f : Mathf.Clamp(_widthMultiplier, 1f, MaxWidthCompensation);
        set => _widthMultiplier = Mathf.Clamp(value, 1f, MaxWidthCompensation);
    }

    public int GeometryTier
    {
        get => Mathf.Clamp(_geometryTier, 0, 2);
        set => _geometryTier = Mathf.Clamp(value, 0, 2);
    }

    /// <summary>
    /// Fração das folhas principais do perfil mantidas nesta faixa (0.01..1).
    /// Valores <= 0 (de cenas serializadas antes deste campo) retornam 1.0 por compatibilidade.
    /// </summary>
    public float PrimaryBladeFraction
    {
        get => _primaryBladeFraction <= 0.0001f ? 1f : Mathf.Clamp(_primaryBladeFraction, 0.01f, 1f);
        set => _primaryBladeFraction = Mathf.Clamp(value, 0.01f, 1f);
    }

    /// <summary>
    /// Fração das folhas de preenchimento de raiz mantidas nesta faixa (0..1).
    /// </summary>
    public float FillBladeFraction
    {
        get => Mathf.Clamp01(_fillBladeFraction);
        set => _fillBladeFraction = Mathf.Clamp01(value);
    }

    public int TrianglesPerBlade => GeometryTier == 0 ? 5 : (GeometryTier == 1 ? 3 : 1);

    public GrassLodBand(
        float maxDistance,
        float densityFraction,
        int geometryTier,
        float primaryBladeFraction = 1f,
        float fillBladeFraction = 0f,
        float residentDensityMultiplier = 0f,
        float widthMultiplier = 1f)
    {
        _maxDistance = maxDistance;
        _densityFraction = Mathf.Clamp(densityFraction, 0.01f, 1f);
        _geometryTier = Mathf.Clamp(geometryTier, 0, 2);
        _primaryBladeFraction = Mathf.Clamp(primaryBladeFraction, 0.01f, 1f);
        _fillBladeFraction = Mathf.Clamp01(fillBladeFraction);
        _residentDensityMultiplier = residentDensityMultiplier <= 0.0001f
            ? _densityFraction
            : Mathf.Clamp(residentDensityMultiplier, MinResidentMultiplier, MaxResidentMultiplier);
        _widthMultiplier = Mathf.Clamp(widthMultiplier <= 0.001f ? 1f : widthMultiplier, 1f, MaxWidthCompensation);
    }

    public int ResolvePrimaryBladeCount(int basePrimaryBlades)
    {
        int safeBase = Mathf.Max(1, basePrimaryBlades);
        return Mathf.Clamp(Mathf.RoundToInt(safeBase * PrimaryBladeFraction), 1, safeBase);
    }

    public int ResolveFillBladeCount(int maxFillBlades, bool fillEnabled)
    {
        if (!fillEnabled || maxFillBlades <= 0 || FillBladeFraction <= 0.001f)
            return 0;
        return Mathf.Clamp(Mathf.RoundToInt(maxFillBlades * FillBladeFraction), 0, maxFillBlades);
    }

    public int EstimateTrianglesPerClump(int basePrimaryBlades, int maxFillBlades, bool fillEnabled)
    {
        int primary = ResolvePrimaryBladeCount(basePrimaryBlades);
        int fill = ResolveFillBladeCount(maxFillBlades, fillEnabled);
        return primary * TrianglesPerBlade + fill;
    }
}

/// <summary>
/// Configurações de LOD contínuo e transição individual por raiz na GPU (Sprint 07.1).
/// Mantém chunks para streaming/culling e suaviza densidade, geometria e largura por raiz.
/// </summary>
[Serializable]
public class GrassSmoothLodSettings
{
    [SerializeField] private bool _enabled = true;
    [SerializeField] private bool _perRootDistance = true;
    [SerializeField] private bool _deterministicDensityFade = true;
    [SerializeField] private bool _geometryMorphing = true;
    [SerializeField] private bool _continuousWidthCompensation = true;

    [Range(0.05f, 0.50f)] [SerializeField] private float _transitionRatio = 0.25f;
    [Range(0.5f, 10.0f)] [SerializeField] private float _minimumTransitionWidth = 2.0f;
    [Range(2.0f, 40.0f)] [SerializeField] private float _maximumTransitionWidth = 20.0f;
    [Range(0f, 0.5f)] [SerializeField] private float _rootDistanceJitter = 0.15f;
    [Range(0.01f, 0.25f)] [SerializeField] private float _densityFadeSoftness = 0.08f;
    [Range(0f, 1f)] [SerializeField] private float _widthCompensationStrength = 0.85f;

    public bool Enabled { get => _enabled; set => _enabled = value; }
    public bool PerRootDistance { get => _perRootDistance; set => _perRootDistance = value; }
    public bool DeterministicDensityFade { get => _deterministicDensityFade; set => _deterministicDensityFade = value; }
    public bool GeometryMorphing { get => _geometryMorphing; set => _geometryMorphing = value; }
    public bool ContinuousWidthCompensation { get => _continuousWidthCompensation; set => _continuousWidthCompensation = value; }

    public float TransitionRatio
    {
        get => Mathf.Clamp(_transitionRatio, 0.05f, 0.50f);
        set => _transitionRatio = Mathf.Clamp(value, 0.05f, 0.50f);
    }

    public float MinimumTransitionWidth
    {
        get => Mathf.Clamp(_minimumTransitionWidth, 0.5f, 10.0f);
        set => _minimumTransitionWidth = Mathf.Clamp(value, 0.5f, 10.0f);
    }

    public float MaximumTransitionWidth
    {
        get => Mathf.Clamp(_maximumTransitionWidth, MinimumTransitionWidth, 40.0f);
        set => _maximumTransitionWidth = Mathf.Clamp(value, MinimumTransitionWidth, 40.0f);
    }

    public float RootDistanceJitter
    {
        get => Mathf.Clamp(_rootDistanceJitter, 0f, 0.5f);
        set => _rootDistanceJitter = Mathf.Clamp(value, 0f, 0.5f);
    }

    public float DensityFadeSoftness
    {
        get => Mathf.Clamp(_densityFadeSoftness, 0.01f, 0.25f);
        set => _densityFadeSoftness = Mathf.Clamp(value, 0.01f, 0.25f);
    }

    public float WidthCompensationStrength
    {
        get => Mathf.Clamp01(_widthCompensationStrength);
        set => _widthCompensationStrength = Mathf.Clamp01(value);
    }

    public Vector4 ToFlagsVector()
    {
        return new Vector4(
            _enabled ? 1f : 0f,
            _perRootDistance ? 1f : 0f,
            _deterministicDensityFade ? 1f : 0f,
            _geometryMorphing ? 1f : 0f
        );
    }

    public Vector4 ToParamsVector()
    {
        return new Vector4(
            RootDistanceJitter,
            DensityFadeSoftness,
            WidthCompensationStrength,
            _continuousWidthCompensation ? 1f : 0f
        );
    }

    public GrassSmoothLodSettings Clone()
    {
        return new GrassSmoothLodSettings
        {
            _enabled = _enabled,
            _perRootDistance = _perRootDistance,
            _deterministicDensityFade = _deterministicDensityFade,
            _geometryMorphing = _geometryMorphing,
            _continuousWidthCompensation = _continuousWidthCompensation,
            _transitionRatio = _transitionRatio,
            _minimumTransitionWidth = _minimumTransitionWidth,
            _maximumTransitionWidth = _maximumTransitionWidth,
            _rootDistanceJitter = _rootDistanceJitter,
            _densityFadeSoftness = _densityFadeSoftness,
            _widthCompensationStrength = _widthCompensationStrength
        };
    }
}

/// <summary>
/// Lista validada e editável de faixas de LOD de densidade residente, folhas por tufo e geometria.
/// Suporta de 1 a 12 faixas preservando integralmente o preset legado de 5 faixas e adicionando o preset Campo Contínuo de 7 faixas.
/// </summary>
[Serializable]
public class GrassLodSettings
{
    public const int LegacyBandCount = 5;
    public const int ContinuousFieldBandCount = 7;
    public const int LushFieldBandCount = 9;
    public const int MaxSupportedBands = 12;

    // Mantido por compatibilidade com referências antigas ao limite legado
    public const int BandCount = LegacyBandCount;

    [SerializeField] private bool _enabled = true;
    [Range(0f, 15f)] [SerializeField] private float _hysteresisMeters = 4f;
    [SerializeField] private GrassLodPreset _activePreset = GrassLodPreset.Legacy5Bands;
    [SerializeField] private GrassLodBand[] _bands = CreateDefaultBands();
    [SerializeField] private GrassSmoothLodSettings _smoothLod = new GrassSmoothLodSettings();

    public GrassSmoothLodSettings SmoothLod
    {
        get
        {
            if (_smoothLod == null)
                _smoothLod = new GrassSmoothLodSettings();
            return _smoothLod;
        }
        set => _smoothLod = value ?? new GrassSmoothLodSettings();
    }

    public bool Enabled
    {
        get => _enabled;
        set => _enabled = value;
    }

    public float HysteresisMeters
    {
        get => Mathf.Clamp(_hysteresisMeters, 0f, 15f);
        set => _hysteresisMeters = Mathf.Clamp(value, 0f, 15f);
    }

    public GrassLodPreset ActivePreset
    {
        get => _activePreset;
        set => _activePreset = value;
    }

    public int ActiveBandCount => Bands.Length;

    public void SetCustomBands(GrassLodBand[] customBands)
    {
        Bands = customBands;
        _activePreset = GrassLodPreset.Custom;
    }

    public GrassLodBand[] Bands
    {
        get
        {
            if (_bands == null || _bands.Length == 0)
                _bands = CreateDefaultBands();
            return _bands;
        }
        set
        {
            if (value == null || value.Length == 0)
            {
                _bands = CreateDefaultBands();
            }
            else if (value.Length > MaxSupportedBands)
            {
                _bands = new GrassLodBand[MaxSupportedBands];
                Array.Copy(value, _bands, MaxSupportedBands);
            }
            else
            {
                _bands = value;
            }
        }
    }

    /// <summary>
    /// Preset legado de 5 faixas (0–90 m), preservado para cenas existentes.
    /// </summary>
    public static GrassLodBand[] CreateDefaultBands()
    {
        return new[]
        {
            new GrassLodBand(20f, 1.00f, 0, 1.00f, 1.00f), // 0-20 m: 100%, 5 tri
            new GrassLodBand(40f, 0.60f, 0, 1.00f, 0.43f), // 20-40 m: 60%, 5 tri
            new GrassLodBand(60f, 0.30f, 1, 1.00f, 0.00f), // 40-60 m: 30%, 3 tri
            new GrassLodBand(80f, 0.15f, 2, 1.00f, 0.00f), // 60-80 m: 15%, 1 tri
            new GrassLodBand(90f, 0.05f, 2, 1.00f, 0.00f)  // 80-90 m: 5%, 1 tri + fade até zero
        };
    }

    /// <summary>
    /// Preset experimental Campo Contínuo de 7 faixas (0–200 m, escalável para 95/130/160/200 m).
    /// Para um perfil de 5 folhas principais + 7 preenchimento: 32 -> 28 -> 15 -> 12 -> 3 -> 2 -> 1 triângulos/tufo.
    /// </summary>
    public static GrassLodBand[] CreateContinuousFieldBands(float maxDistance = 200f)
    {
        float scale = Mathf.Clamp(maxDistance, 40f, 500f) / 200f;
        return new[]
        {
            new GrassLodBand(Mathf.Max(6f, 10f * scale),   1.00f, 0, 1.00f, 1.00f), // 0-10 m:   5 princ + 7 fill, 100%, 5 tri (32)
            new GrassLodBand(Mathf.Max(14f, 25f * scale),  1.00f, 0, 1.00f, 3f / 7f), // 10-25 m: 5 princ + 3 fill, 100%, 5 tri (28)
            new GrassLodBand(Mathf.Max(26f, 50f * scale),  0.90f, 1, 1.00f, 0.00f), // 25-50 m:  5 princ + 0 fill,  90%, 3 tri (15)
            new GrassLodBand(Mathf.Max(42f, 80f * scale),  0.65f, 1, 0.80f, 0.00f), // 50-80 m:  4 princ + 0 fill,  65%, 3 tri (12)
            new GrassLodBand(Mathf.Max(60f, 120f * scale), 0.40f, 2, 0.60f, 0.00f), // 80-120 m: 3 princ + 0 fill,  40%, 1 tri (3)
            new GrassLodBand(Mathf.Max(78f, 160f * scale), 0.20f, 2, 0.40f, 0.00f), // 120-160m: 2 princ + 0 fill,  20%, 1 tri (2)
            new GrassLodBand(Mathf.Max(90f, 200f * scale), 0.10f, 2, 0.20f, 0.00f)  // 160-200m: 1 princ + 0 fill,  10%, 1 tri (1)
        };
    }

    /// <summary>
    /// Preset experimental Campo Exuberante de 9 faixas (0–250 m, escalável para 200/250 m).
    /// Concentra densidade residente até 300% perto do jogador e amplia largura até 2,50× no horizonte.
    /// </summary>
    public static GrassLodBand[] CreateLushFieldBands(float maxDistance = 250f, float nearMultiplier = 3.00f)
    {
        float safeMax = Mathf.Clamp(maxDistance, 60f, 500f);
        float outerScale = safeMax / 250f;
        float m0 = Mathf.Clamp(nearMultiplier, 1.00f, GrassLodBand.MaxResidentMultiplier);
        float m1 = m0 > 1.00f ? Mathf.Lerp(1.00f, m0, 0.60f) : 1.00f;
        float m2 = m0 > 1.00f ? Mathf.Lerp(1.00f, m0, 0.30f) : 1.00f;

        // Mantém faixas próximas fiéis (5/12/25/45 m) e escala o alcance intermediário/distante suavemente
        float d0 = Mathf.Min(5f, safeMax * 0.04f);
        float d1 = Mathf.Min(12f, safeMax * 0.09f);
        float d2 = Mathf.Min(25f, safeMax * 0.16f);
        float d3 = Mathf.Min(45f, safeMax * 0.28f);
        float d4 = Mathf.Max(d3 + 5f, 75f * outerScale);
        float d5 = Mathf.Max(d4 + 5f, 110f * outerScale);
        float d6 = Mathf.Max(d5 + 5f, 160f * outerScale);
        float d7 = Mathf.Max(d6 + 5f, 210f * outerScale);
        float d8 = Mathf.Max(d7 + 5f, safeMax);

        return new[]
        {
            new GrassLodBand(d0, 1.00f, 0, 1.00f, 11f / 11f, m0,    1.00f), // 0-5 m:     300%, 5+11, 5 tri, 1.00x
            new GrassLodBand(d1, 1.00f, 0, 1.00f, 7f / 11f,  m1,    1.05f), // 5-12 m:    220%, 5+7,  5 tri, 1.05x
            new GrassLodBand(d2, 1.00f, 0, 1.00f, 5f / 11f,  m2,    1.10f), // 12-25 m:   160%, 5+5,  5 tri, 1.10x
            new GrassLodBand(d3, 1.00f, 1, 1.00f, 2f / 11f,  1.00f, 1.20f), // 25-45 m:   100%, 5+2,  3 tri, 1.20x
            new GrassLodBand(d4, 0.65f, 1, 1.00f, 0.00f,     0.65f, 1.40f), // 45-75 m:    65%, 5+0,  3 tri, 1.40x
            new GrassLodBand(d5, 0.40f, 2, 0.80f, 0.00f,     0.40f, 1.60f), // 75-110 m:   40%, 4+0,  1 tri, 1.60x
            new GrassLodBand(d6, 0.20f, 2, 0.60f, 0.00f,     0.20f, 1.90f), // 110-160 m:  20%, 3+0,  1 tri, 1.90x
            new GrassLodBand(d7, 0.10f, 2, 0.40f, 0.00f,     0.10f, 2.20f), // 160-210 m:  10%, 2+0,  1 tri, 2.20x
            new GrassLodBand(d8, 0.05f, 2, 0.20f, 0.00f,     0.05f, 2.50f)  // 210-250 m:   5%, 1+0,  1 tri, 2.50x
        };
    }

    public void ApplyPreset(GrassLodPreset preset, float targetFadeEnd = 200f, float nearMultiplier = 3.00f)
    {
        _activePreset = preset;
        if (preset == GrassLodPreset.LushField9Bands)
        {
            _bands = CreateLushFieldBands(targetFadeEnd, nearMultiplier);
            _hysteresisMeters = 3f;
        }
        else if (preset == GrassLodPreset.ContinuousField7Bands)
        {
            _bands = CreateContinuousFieldBands(targetFadeEnd);
            _hysteresisMeters = 4f;
        }
        else if (preset == GrassLodPreset.Legacy5Bands)
        {
            _bands = CreateDefaultBands();
            _hysteresisMeters = 4f;
        }
    }

    public void ScaleDistancesToMaxRange(float targetFadeEnd)
    {
        GrassLodBand[] bands = Bands;
        if (bands.Length == 0) return;

        float currentMax = Mathf.Max(1f, bands[bands.Length - 1].MaxDistance);
        float factor = Mathf.Clamp(targetFadeEnd, 20f, 1000f) / currentMax;
        for (int i = 0; i < bands.Length; i++)
        {
            bands[i].MaxDistance = Mathf.Max(1f + i, bands[i].MaxDistance * factor);
        }
    }

    public GrassLodSettings Clone()
    {
        GrassLodBand[] src = Bands;
        GrassLodBand[] copy = new GrassLodBand[src.Length];
        Array.Copy(src, copy, src.Length);
        return new GrassLodSettings
        {
            _enabled = _enabled,
            _hysteresisMeters = _hysteresisMeters,
            _activePreset = _activePreset,
            _bands = copy,
            _smoothLod = SmoothLod.Clone()
        };
    }

    /// <summary>
    /// Garante faixas crescentes de distância, densidades/folhas monotonicamente não-crescentes
    /// e multiplicadores de largura monotonicamente não-decrescentes.
    /// </summary>
    public void Validate(float maxRenderDistance)
    {
        GrassLodBand[] bands = Bands;
        float prevDist = 1f;
        float prevDensity = 1f;
        float prevResident = GrassLodBand.MaxResidentMultiplier;
        float prevPrimary = 1f;
        float prevFill = 1f;
        float prevWidth = 1f;

        for (int i = 0; i < bands.Length; i++)
        {
            float d = Mathf.Clamp(bands[i].MaxDistance, prevDist + 1f, Mathf.Max(prevDist + 1f, maxRenderDistance));
            float resMult = Mathf.Clamp(bands[i].ResidentDensityMultiplier, GrassLodBand.MinResidentMultiplier, prevResident);
            float dens = Mathf.Clamp(Mathf.Min(bands[i].DensityFraction, Mathf.Min(1f, resMult)), 0.01f, prevDensity);
            float prim = Mathf.Clamp(bands[i].PrimaryBladeFraction, 0.01f, prevPrimary);
            float fill = Mathf.Clamp(bands[i].FillBladeFraction, 0f, prevFill);
            float width = Mathf.Clamp(bands[i].WidthMultiplier, prevWidth, GrassLodBand.MaxWidthCompensation);
            bands[i].MaxDistance = d;
            bands[i].ResidentDensityMultiplier = resMult;
            bands[i].DensityFraction = dens;
            bands[i].PrimaryBladeFraction = prim;
            bands[i].FillBladeFraction = fill;
            bands[i].WidthMultiplier = width;
            bands[i].GeometryTier = Mathf.Clamp(bands[i].GeometryTier, 0, 2);
            prevDist = d;
            prevDensity = dens;
            prevResident = resMult;
            prevPrimary = prim;
            prevFill = fill;
            prevWidth = width;
        }
    }

    /// <summary>
    /// Limita a histerese a uma fração segura (35%) da largura da faixa para evitar sobreposição em faixas próximas estreitas.
    /// </summary>
    public float GetEffectiveHysteresisForBand(int bandIndex)
    {
        GrassLodBand[] bands = Bands;
        if (bandIndex < 0 || bandIndex >= bands.Length)
            return HysteresisMeters;

        float lower = bandIndex > 0 ? bands[bandIndex - 1].MaxDistance : 0f;
        float upper = bands[bandIndex].MaxDistance;
        float span = Mathf.Max(1f, upper - lower);
        return Mathf.Min(HysteresisMeters, span * 0.35f);
    }

    /// <summary>
    /// Avalia a faixa de LOD [0..ActiveBandCount-1] para uma distância, aplicando histerese limitada à largura da faixa.
    /// </summary>
    public int EvaluateBandIndex(float distance, int previousBandIndex = -1)
    {
        if (!_enabled)
            return 0;

        GrassLodBand[] bands = Bands;

        if (previousBandIndex >= 0 && previousBandIndex < bands.Length)
        {
            float lowerBoundary = previousBandIndex > 0 ? bands[previousBandIndex - 1].MaxDistance : 0f;
            float upperBoundary = bands[previousBandIndex].MaxDistance;
            float hyst = GetEffectiveHysteresisForBand(previousBandIndex);

            // Permanece na faixa atual enquanto dentro da zona de histerese limitada à largura da faixa
            if (distance >= Mathf.Max(0f, lowerBoundary - hyst) && distance <= upperBoundary + hyst)
                return previousBandIndex;
        }

        for (int i = 0; i < bands.Length; i++)
        {
            if (distance <= bands[i].MaxDistance)
                return i;
        }

        return bands.Length - 1;
    }

    /// <summary>
    /// Avalia a compensação de largura interpolada suavemente pela curva das faixas ativas (limitada a [1, maxWidthCap]).
    /// </summary>
    public float EvaluateWidthMultiplier(float distance, float maxWidthCap = GrassLodBand.MaxWidthCompensation)
    {
        GrassLodBand[] bands = Bands;
        if (bands.Length == 0)
            return 1f;

        float cap = Mathf.Clamp(maxWidthCap, 1f, GrassLodBand.MaxWidthCompensation);
        float d = Mathf.Max(0f, distance);
        float prevMid = 0f;
        float prevW = Mathf.Clamp(bands[0].WidthMultiplier, 1f, cap);

        for (int i = 0; i < bands.Length; i++)
        {
            float lower = i > 0 ? bands[i - 1].MaxDistance : 0f;
            float upper = bands[i].MaxDistance;
            float mid = (lower + upper) * 0.5f;
            float w = Mathf.Clamp(bands[i].WidthMultiplier, 1f, cap);

            if (d <= mid)
            {
                if (i == 0 || mid <= prevMid + 0.001f)
                    return w;
                float t = Mathf.Clamp01((d - prevMid) / (mid - prevMid));
                return Mathf.Lerp(prevW, w, t);
            }

            prevMid = mid;
            prevW = w;
        }

        return prevW;
    }

    /// <summary>
    /// Preenche array fixo de até 12 pontos (x = distância média da faixa, y = multiplicador de largura) para o shader.
    /// </summary>
    public int FillWidthCurvePoints(Vector4[] destination, float maxWidthCap = GrassLodBand.MaxWidthCompensation)
    {
        if (destination == null || destination.Length == 0)
            return 0;

        GrassLodBand[] bands = Bands;
        int count = Mathf.Min(bands.Length, destination.Length);
        float cap = Mathf.Clamp(maxWidthCap, 1f, GrassLodBand.MaxWidthCompensation);

        for (int i = 0; i < count; i++)
        {
            float lower = i > 0 ? bands[i - 1].MaxDistance : 0f;
            float upper = bands[i].MaxDistance;
            float mid = (lower + upper) * 0.5f;
            float w = Mathf.Clamp(bands[i].WidthMultiplier, 1f, cap);
            destination[i] = new Vector4(mid, w, lower, upper);
        }

        for (int i = count; i < destination.Length; i++)
        {
            destination[i] = count > 0 ? destination[count - 1] : new Vector4(0f, 1f, 0f, 1f);
        }

        return count;
    }

    /// <summary>
    /// Retorna o maior multiplicador residente configurado entre todas as faixas.
    /// </summary>
    public float GetMaxResidentMultiplier()
    {
        GrassLodBand[] bands = Bands;
        float maxM = 1f;
        for (int i = 0; i < bands.Length; i++)
        {
            if (bands[i].ResidentDensityMultiplier > maxM)
                maxM = bands[i].ResidentDensityMultiplier;
        }
        return maxM;
    }

    public GrassLodBand GetBand(int bandIndex)
    {
        GrassLodBand[] bands = Bands;
        return bands[Mathf.Clamp(bandIndex, 0, bands.Length - 1)];
    }

    /// <summary>
    /// Retorna a faixa de distância de início e fim da janela de encolhimento das folhas que saem ao passar da faixa bandIndex para bandIndex+1.
    /// </summary>
    public void GetOutgoingTransitionWindow(int bandIndex, out float shrinkStart, out float shrinkEnd)
    {
        GrassLodBand[] bands = Bands;
        if (bandIndex < 0 || bandIndex >= bands.Length - 1)
        {
            shrinkStart = 99999f;
            shrinkEnd = 99999f;
            return;
        }

        float upper = bands[bandIndex].MaxDistance;
        float lower = bandIndex > 0 ? bands[bandIndex - 1].MaxDistance : 0f;
        float span = Mathf.Max(2f, upper - lower);
        if (SmoothLod.Enabled)
        {
            ComputeSmoothTransitionWindow(bandIndex, out shrinkStart, out shrinkEnd);
            return;
        }
        float window = Mathf.Min(span * 0.45f, Mathf.Max(2.5f, _hysteresisMeters * 1.25f));
        shrinkStart = Mathf.Max(lower, upper - window);
        shrinkEnd = upper + Mathf.Min(2f, _hysteresisMeters * 0.5f);
    }

    /// <summary>
    /// Calcula a janela parametrizada [transitionStart, transitionEnd] ao redor da fronteira bandIndex -> bandIndex+1.
    /// </summary>
    public void ComputeSmoothTransitionWindow(int bandIndex, out float transitionStart, out float transitionEnd)
    {
        GrassLodBand[] bands = Bands;
        if (bandIndex < 0 || bandIndex >= bands.Length - 1)
        {
            transitionStart = 99999f;
            transitionEnd = 99999f;
            return;
        }

        GrassSmoothLodSettings sl = SmoothLod;
        float lower = bandIndex > 0 ? bands[bandIndex - 1].MaxDistance : 0f;
        float boundary = bands[bandIndex].MaxDistance;
        float nextUpper = bands[bandIndex + 1].MaxDistance;

        float prevSpan = Mathf.Max(1f, boundary - lower);
        float nextSpan = Mathf.Max(1f, nextUpper - boundary);
        float refSpan = Mathf.Min(prevSpan, nextSpan);
        float fullWidth = Mathf.Clamp(refSpan * sl.TransitionRatio * 2f, sl.MinimumTransitionWidth, sl.MaximumTransitionWidth);
        float halfWidth = fullWidth * 0.5f;

        // Evita sobrepor o centro da faixa anterior ou seguinte
        float maxBack = Mathf.Max(0.5f, prevSpan * 0.48f);
        float maxFwd = Mathf.Max(0.5f, nextSpan * 0.48f);
        transitionStart = Mathf.Max(lower, boundary - Mathf.Min(halfWidth, maxBack));
        transitionEnd = Mathf.Min(nextUpper, boundary + Mathf.Min(halfWidth, maxFwd));
        if (transitionEnd <= transitionStart + 0.05f)
            transitionEnd = transitionStart + 0.05f;
    }

    /// <summary>
    /// Seleção conservadora de faixa para um chunk: quando Smooth LOD está ativo, mantém a faixa mais detalhada
    /// até que o ponto mais próximo do chunk ultrapasse o fim da janela de transição, evitando troca coletiva prematura.
    /// </summary>
    public int EvaluateBandIndexConservative(float chunkMinDistance, int previousBandIndex = -1)
    {
        if (!_enabled)
            return 0;

        if (!SmoothLod.Enabled)
            return EvaluateBandIndex(chunkMinDistance, previousBandIndex);

        GrassLodBand[] bands = Bands;
        int chosen = bands.Length - 1;
        for (int i = 0; i < bands.Length; i++)
        {
            if (i < bands.Length - 1)
            {
                ComputeSmoothTransitionWindow(i, out _, out float tEnd);
                if (chunkMinDistance <= tEnd)
                {
                    chosen = i;
                    break;
                }
            }
            else
            {
                chosen = i;
            }
        }

        if (previousBandIndex >= 0 && previousBandIndex < bands.Length && previousBandIndex != chosen)
        {
            float hyst = GetEffectiveHysteresisForBand(previousBandIndex);
            float lowerBoundary = previousBandIndex > 0 ? bands[previousBandIndex - 1].MaxDistance : 0f;
            float upperBoundary = bands[previousBandIndex].MaxDistance;
            if (previousBandIndex < bands.Length - 1)
                ComputeSmoothTransitionWindow(previousBandIndex, out _, out upperBoundary);
            if (chunkMinDistance >= Mathf.Max(0f, lowerBoundary - hyst) && chunkMinDistance <= upperBoundary + hyst)
                return previousBandIndex;
        }

        return chosen;
    }

    /// <summary>
    /// Preenche arrays fixos (12 elementos, 0 alocações) com as janelas de transição e parâmetros de cada faixa para o shader.
    /// bandParamsDest[i]        = (maxDist, densityFrac, geometryTier, widthMult)
    /// transitionWindowsDest[i] = (transStart, transEnd, nextDensityFrac, nextGeometryTier)
    /// </summary>
    public int FillSmoothLodGpuBuffers(Vector4[] bandParamsDest, Vector4[] transitionWindowsDest, float maxWidthCap = GrassLodBand.MaxWidthCompensation)
    {
        if (bandParamsDest == null || transitionWindowsDest == null)
            return 0;

        GrassLodBand[] bands = Bands;
        int count = Mathf.Min(bands.Length, Mathf.Min(bandParamsDest.Length, transitionWindowsDest.Length));
        float cap = Mathf.Clamp(maxWidthCap, 1f, GrassLodBand.MaxWidthCompensation);

        for (int i = 0; i < count; i++)
        {
            GrassLodBand b = bands[i];
            bandParamsDest[i] = new Vector4(
                b.MaxDistance,
                b.SafeDrawDensityFraction,
                b.GeometryTier,
                Mathf.Clamp(b.WidthMultiplier, 1f, cap)
            );

            if (i < count - 1)
            {
                ComputeSmoothTransitionWindow(i, out float tStart, out float tEnd);
                GrassLodBand next = bands[i + 1];
                transitionWindowsDest[i] = new Vector4(tStart, tEnd, next.SafeDrawDensityFraction, next.GeometryTier);
            }
            else
            {
                transitionWindowsDest[i] = new Vector4(99999f, 99999f, b.SafeDrawDensityFraction, b.GeometryTier);
            }
        }

        for (int i = count; i < bandParamsDest.Length; i++)
        {
            bandParamsDest[i] = count > 0 ? bandParamsDest[count - 1] : new Vector4(99999f, 1f, 0f, 1f);
            transitionWindowsDest[i] = new Vector4(99999f, 99999f, 1f, 0f);
        }

        return count;
    }

    /// <summary>
    /// Avaliação de referência na CPU idêntica ao shader HLSL (Sprint 07.1):
    /// retorna densidade efetiva, visibilidade estocástica determinística, fator de geomorphing,
    /// multiplicador contínuo de largura e calor de transição [0..1] para diagnóstico.
    /// </summary>
    public void EvaluateContinuousLodAtRoot(
        float rootDistance,
        float clumpRandom01,
        int currentBandIndex,
        float maxWidthCap,
        out float effectiveDensity,
        out float densityVisibility,
        out float geomMorphBlend,
        out float widthMultiplier,
        out float transitionHeat)
    {
        GrassLodBand[] bands = Bands;
        int count = bands.Length;
        int curIdx = Mathf.Clamp(currentBandIndex, 0, Mathf.Max(0, count - 1));
        GrassLodBand curBand = bands[curIdx];
        GrassSmoothLodSettings sl = SmoothLod;

        float cap = Mathf.Clamp(maxWidthCap, 1f, GrassLodBand.MaxWidthCompensation);
        effectiveDensity = curBand.SafeDrawDensityFraction;
        densityVisibility = 1f;
        geomMorphBlend = 0f;
        widthMultiplier = Mathf.Clamp(curBand.WidthMultiplier, 1f, cap);
        transitionHeat = 0f;

        if (!_enabled || !sl.Enabled || count <= 1)
            return;

        float d = Mathf.Max(0f, rootDistance);
        float rand01 = Mathf.Clamp01(clumpRandom01);

        // 1. Densidade contínua e calor de transição ao longo de todas as janelas
        float contDensity = bands[0].SafeDrawDensityFraction;
        float maxHeat = 0f;

        for (int i = 0; i < count - 1; i++)
        {
            ComputeSmoothTransitionWindow(i, out float tStart, out float tEnd);
            float winW = Mathf.Max(0.05f, tEnd - tStart);
            float jitter = (rand01 - 0.5f) * 2f * winW * sl.RootDistanceJitter;
            float u = SmoothStep01(tStart, tEnd, d + jitter);

            float nextD = bands[i + 1].SafeDrawDensityFraction;
            contDensity = Mathf.Lerp(contDensity, nextD, u);

            // Sino suave de calor: 0 fora da transição, 1 no centro da transição (u = 0.5)
            float bandHeat = 4f * u * (1f - u);
            if (bandHeat > maxHeat)
                maxHeat = bandHeat;

            if (i == curIdx)
            {
                if (bands[i + 1].GeometryTier > curBand.GeometryTier && sl.GeometryMorphing)
                {
                    geomMorphBlend = u;
                }
            }
        }

        effectiveDensity = Mathf.Clamp(contDensity, 0.01f, 1f);
        transitionHeat = Mathf.Clamp01(maxHeat);

        // 2. Redução estocástica determinística sincronizada com a densidade da faixa atual
        if (sl.DeterministicDensityFade)
        {
            float bandRefDens = Mathf.Max(0.001f, curBand.SafeDrawDensityFraction);
            float relTarget = Mathf.Clamp01(effectiveDensity / bandRefDens);
            if (relTarget >= 0.999f)
            {
                densityVisibility = 1f;
            }
            else if (relTarget <= 0.001f)
            {
                densityVisibility = 0f;
            }
            else
            {
                float halfSoft = Mathf.Max(0.005f, sl.DensityFadeSoftness * 0.5f);
                densityVisibility = SmoothStep01(rand01 - halfSoft, rand01 + halfSoft, relTarget);
            }
        }

        // 3. Compensação contínua de largura sincronizada com effectiveDensity
        if (sl.ContinuousWidthCompensation)
        {
            float rsqrtComp = 1f / Mathf.Sqrt(Mathf.Max(effectiveDensity, 0.1f));
            float continuousW = Mathf.Lerp(1f, Mathf.Clamp(rsqrtComp, 1f, cap), sl.WidthCompensationStrength);
            widthMultiplier = Mathf.Clamp(Mathf.Max(EvaluateWidthMultiplier(d, cap), continuousW), 1f, cap);
        }
        else
        {
            widthMultiplier = EvaluateWidthMultiplier(d, cap);
        }
    }

    private static float SmoothStep01(float edge0, float edge1, float x)
    {
        float span = Mathf.Max(0.0001f, edge1 - edge0);
        float t = Mathf.Clamp01((x - edge0) / span);
        return t * t * (3f - 2f * t);
    }
}

/// <summary>
/// Constrói e atualiza a textura LUT 256×N de gradientes das espécies (1 linha por espécie,
/// amostrada no centro vertical da linha para evitar contaminação entre espécies).
/// </summary>
public static class GrassPaletteLutBuilder
{
    public const int LutWidth = 256;
    public const int MaxSupportedSpecies = 16;

    /// <summary>
    /// Gera ou atualiza in-place uma textura LUT RGBA32 sRGB de dimensões 256 × speciesCount.
    /// </summary>
    public static Texture2D BuildOrUpdateLut(
        List<BladeType> bladeTypes,
        ref Texture2D existingLut,
        Vector4[] outSpeciesColorParams,
        Vector4[] outSpeciesVariationParams)
    {
        int speciesCount = bladeTypes != null && bladeTypes.Count > 0
            ? Mathf.Min(bladeTypes.Count, MaxSupportedSpecies)
            : 1;

        if (existingLut == null || existingLut.width != LutWidth || existingLut.height != speciesCount)
        {
            if (existingLut != null)
            {
                if (Application.isPlaying)
                    UnityEngine.Object.Destroy(existingLut);
                else
                    UnityEngine.Object.DestroyImmediate(existingLut);
            }

            existingLut = new Texture2D(LutWidth, speciesCount, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "GrassPaletteLUT_Runtime",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };
        }

        Color[] pixels = new Color[LutWidth * speciesCount];
        float invWidth = 1f / (LutWidth - 1);

        for (int row = 0; row < speciesCount; row++)
        {
            GrassSpeciesAppearance appearance = (bladeTypes != null && row < bladeTypes.Count && bladeTypes[row] != null)
                ? bladeTypes[row].Appearance
                : GrassSpeciesAppearance.CreateDefault();

            Gradient grad = appearance.HeightGradient;
            int rowOffset = row * LutWidth;

            float encodedSpeciesAlpha = (row + 0.5f) / MaxSupportedSpecies;
            for (int x = 0; x < LutWidth; x++)
            {
                float t = x * invWidth;
                Color c = grad.Evaluate(t);
                // Canal alfa linear carrega o índice da espécie [0..15] para paridade cromática no ShaderGraph (ChunkMeshes)
                c.a = encodedSpeciesAlpha;
                pixels[rowOffset + x] = c;
            }

            if (outSpeciesColorParams != null && row < outSpeciesColorParams.Length)
            {
                outSpeciesColorParams[row] = new Vector4(
                    appearance.TerrainColorInfluence,
                    appearance.MaxHueShift,
                    appearance.MaxSaturationShift,
                    appearance.MaxBrightnessShift
                );
            }

            if (outSpeciesVariationParams != null && row < outSpeciesVariationParams.Length)
            {
                outSpeciesVariationParams[row] = new Vector4(
                    appearance.RegionalVariationStrength,
                    appearance.ClumpVariationStrength,
                    appearance.BladeVariationStrength,
                    1f // Flag de presença: permite distinguir TerrainColorInfluence == 0 explícito de buffer vazio
                );
            }
        }

        existingLut.SetPixels(pixels);
        existingLut.Apply(updateMipmaps: false, makeNoLongerReadable: false);
        return existingLut;
    }

    public static long EstimateLutBytes(int speciesCount)
    {
        return (long)LutWidth * Mathf.Max(1, speciesCount) * 4L;
    }
}

/// <summary>
/// Avaliador determinístico em CPU espelhando 1:1 as funções HLSL da Sprint 14
/// (EvaluateGrassEnhancedAO, EvaluateGrassTranslucency e EvaluateGrassAnisotropicSpecular).
/// Usado em testes unitários para validar física, limites e ausência de escurecimento duplicado na raiz.
/// </summary>
public static class GrassLightingEvaluator
{
    public static float EvaluateEnhancedAO(
        float height01,
        float rootBlendStrength,
        float rootBlendHeight,
        float farMask,
        float fillMask,
        float clumpDensityAo,
        float coverageR,
        float globalAoStrength)
    {
        float h = Mathf.Clamp01(height01);
        float rootH = Mathf.Max(0.001f, rootBlendHeight);
        float rootMask = (1f - SmoothStep(0f, rootH, h)) * Mathf.Clamp01(rootBlendStrength);

        float effDensity = Mathf.Clamp01(clumpDensityAo * Mathf.Lerp(0.65f, 1.15f, Mathf.Clamp01(coverageR)));
        float aoDepth = Mathf.Clamp01(globalAoStrength) * Mathf.Lerp(0.20f, 0.62f, effDensity);

        float heightCurve = SmoothStep(0f, 0.55f, h);
        float rawAo = Mathf.Lerp(1f - aoDepth * Mathf.Lerp(1f, 0.78f, fillMask), 1f, heightCurve);
        float antiDoubleDark = Mathf.Lerp(rawAo, Mathf.Max(rawAo, 0.88f), rootMask * 0.85f);
        return Mathf.Clamp01(Mathf.Lerp(antiDoubleDark, 1f, Mathf.Clamp01(farMask)));
    }

    public static Vector3 EvaluateTranslucency(
        Vector3 baseColor,
        Vector3 normalWS,
        Vector3 viewDirWS,
        Vector3 lightDirWS,
        Vector3 lightColor,
        float shadowAtten,
        float height01,
        float fillMask,
        float farMask,
        float spTranslucency,
        float globalIntensity,
        float power,
        Vector3 tintLinear)
    {
        float strength = Mathf.Max(0f, spTranslucency) * Mathf.Max(0f, globalIntensity);
        if (strength <= 1e-4f) return Vector3.zero;

        Vector3 transSum = lightDirWS + normalWS * 0.35f;
        float transLenSq = transSum.sqrMagnitude;
        Vector3 transDir = transLenSq > 1e-6f ? (transSum / Mathf.Sqrt(transLenSq)) : lightDirWS;
        float backLobe = Mathf.Pow(Mathf.Clamp01(Vector3.Dot(viewDirWS, -transDir)), Mathf.Max(1f, power));
        float wrapBack = Mathf.Clamp01((-Vector3.Dot(normalWS, lightDirWS) + 0.35f) / 1.35f) * 0.22f;
        float thickness = Mathf.Lerp(0.22f, 1f, SmoothStep(0.08f, 0.85f, Mathf.Clamp01(height01))) * (1f - Mathf.Clamp01(fillMask) * 0.65f);
        float distFade = 1f - Mathf.Clamp01(farMask) * 0.85f;
        float factor = Mathf.Clamp01(shadowAtten) * (backLobe + wrapBack) * thickness * strength * distFade;
        return new Vector3(
            lightColor.x * baseColor.x * tintLinear.x * factor,
            lightColor.y * baseColor.y * tintLinear.y * factor,
            lightColor.z * baseColor.z * tintLinear.z * factor);
    }

    public static Vector3 EvaluateAnisotropicSpecular(
        Vector3 baseColor,
        Vector3 normalWS,
        Vector3 tangentWS,
        Vector3 viewDirWS,
        Vector3 lightDirWS,
        Vector3 lightColor,
        float shadowAtten,
        float occlusion,
        float fillMask,
        float farMask,
        float spRoughness,
        float spAnisoStrength,
        float globalIntensity,
        float tangentShift)
    {
        float strength = Mathf.Max(0f, spAnisoStrength) * Mathf.Max(0f, globalIntensity);
        if (strength <= 1e-4f) return Vector3.zero;

        Vector3 halfSum = lightDirWS + viewDirWS;
        float halfLenSq = halfSum.sqrMagnitude;
        if (halfLenSq <= 1e-6f) return Vector3.zero;
        float halfAtten = SmoothStep(0.001f, 0.08f, halfLenSq);
        Vector3 H = halfSum / Mathf.Sqrt(halfLenSq);

        Vector3 tanSum = tangentWS + normalWS * Mathf.Clamp(tangentShift, -0.5f, 0.5f);
        float tanLenSq = tanSum.sqrMagnitude;
        Vector3 T = tanLenSq > 1e-6f ? (tanSum / Mathf.Sqrt(tanLenSq)) : tangentWS;
        float TdotH = Vector3.Dot(T, H);
        float sinTH = Mathf.Sqrt(Mathf.Max(0f, 1f - TdotH * TdotH));
        float dirAtten = SmoothStep(-1f, 0f, TdotH) * halfAtten;

        float smoothness = Mathf.Clamp01(1f - Mathf.Clamp(spRoughness, 0.05f, 1f));
        float exponent = Mathf.Lerp(10f, 88f, smoothness * smoothness);
        float ndlWrap = Mathf.Clamp01(Vector3.Dot(normalWS, lightDirWS) * 0.5f + 0.5f);
        float spec = dirAtten * Mathf.Pow(sinTH, exponent) * ndlWrap * Mathf.Lerp(0.06f, 0.24f, smoothness);

        float distFade = 1f - Mathf.Clamp01(farMask) * 0.90f;
        float fillAtten = 1f - Mathf.Clamp01(fillMask) * 0.75f;
        float mult = spec * strength * Mathf.Clamp01(shadowAtten) * Mathf.Clamp01(occlusion) * distFade * fillAtten;
        Vector3 tinted = new Vector3(
            Mathf.Lerp(lightColor.x, lightColor.x * Mathf.Clamp01(baseColor.x * 1.35f + 0.15f), 0.55f),
            Mathf.Lerp(lightColor.y, lightColor.y * Mathf.Clamp01(baseColor.y * 1.35f + 0.15f), 0.55f),
            Mathf.Lerp(lightColor.z, lightColor.z * Mathf.Clamp01(baseColor.z * 1.35f + 0.15f), 0.55f));
        return tinted * mult;
    }

    private static float SmoothStep(float edge0, float edge1, float x)
    {
        float t = Mathf.Clamp01((x - edge0) / Mathf.Max(1e-6f, edge1 - edge0));
        return t * t * (3f - 2f * t);
    }
}

public enum GrassMaturityStage
{
    Young = 0,
    Adult = 1,
    Mature = 2,
    Dry = 3
}

public struct GrassMaturityProfile
{
    public GrassMaturityStage Stage;
    public float HeightScale;
    public float WidthScale;
    public float CurvatureScale;
    public float TipWeightScale;
    public float StiffnessDelta;
    public Vector3 ColorTint;
    public float SaturationScale;
    public float TranslucencyScale;
    public float RoughnessDelta;
    public float AnisoScale;
}

/// <summary>
/// Avaliador determinístico de maturidade e forma da folha (Sprint 15),
/// espelhando 1:1 as funções HLSL em GrassColorCommon.hlsl e GrassIndirectURP.shader.
/// A maturidade é derivada exclusivamente de (seed, clumpRandom01, bladeRandom01),
/// permanecendo 100% estável após recarga, troca de LOD e regeneração regional.
/// </summary>
public static class GrassMaturityEvaluator
{
    public static float ComputeMaturityHash01(int seed, float clumpRandom01, float bladeRandom01)
    {
        float s = (seed & 0x7FFF) * 0.00137f;
        float v = Mathf.Sin(clumpRandom01 * 127.1f + bladeRandom01 * 311.7f + s * 74.7f) * 43758.5453f;
        return v - Mathf.Floor(v);
    }

    public static GrassMaturityStage EvaluateStage(int seed, float clumpRandom01, float bladeRandom01, Vector4 cdfThresholds)
    {
        float u = ComputeMaturityHash01(seed, clumpRandom01, bladeRandom01);
        if (u < cdfThresholds.x) return GrassMaturityStage.Young;
        if (u < cdfThresholds.y) return GrassMaturityStage.Adult;
        if (u < cdfThresholds.z) return GrassMaturityStage.Mature;
        return GrassMaturityStage.Dry;
    }

    public static GrassMaturityProfile EvaluateProfile(GrassMaturityStage stage)
    {
        switch (stage)
        {
            case GrassMaturityStage.Young:
                return new GrassMaturityProfile
                {
                    Stage = stage,
                    HeightScale = 0.72f,
                    WidthScale = 0.82f,
                    CurvatureScale = 0.55f,
                    TipWeightScale = 0.35f,
                    StiffnessDelta = 0.22f,
                    ColorTint = new Vector3(1.06f, 1.14f, 0.88f),
                    SaturationScale = 1.12f,
                    TranslucencyScale = 1.22f,
                    RoughnessDelta = -0.08f,
                    AnisoScale = 1.12f
                };
            case GrassMaturityStage.Mature:
                return new GrassMaturityProfile
                {
                    Stage = stage,
                    HeightScale = 1.16f,
                    WidthScale = 1.10f,
                    CurvatureScale = 1.35f,
                    TipWeightScale = 1.45f,
                    StiffnessDelta = -0.16f,
                    ColorTint = new Vector3(1.08f, 1.01f, 0.84f),
                    SaturationScale = 0.94f,
                    TranslucencyScale = 0.88f,
                    RoughnessDelta = 0.08f,
                    AnisoScale = 0.82f
                };
            case GrassMaturityStage.Dry:
                return new GrassMaturityProfile
                {
                    Stage = stage,
                    HeightScale = 0.94f,
                    WidthScale = 0.78f,
                    CurvatureScale = 1.55f,
                    TipWeightScale = 1.65f,
                    StiffnessDelta = -0.25f,
                    ColorTint = new Vector3(1.24f, 1.04f, 0.66f),
                    SaturationScale = 0.52f,
                    TranslucencyScale = 0.35f,
                    RoughnessDelta = 0.28f,
                    AnisoScale = 0.30f
                };
            default: // Adult
                return new GrassMaturityProfile
                {
                    Stage = GrassMaturityStage.Adult,
                    HeightScale = 1.0f,
                    WidthScale = 1.0f,
                    CurvatureScale = 1.0f,
                    TipWeightScale = 1.0f,
                    StiffnessDelta = 0f,
                    ColorTint = Vector3.one,
                    SaturationScale = 1.0f,
                    TranslucencyScale = 1.0f,
                    RoughnessDelta = 0f,
                    AnisoScale = 1.0f
                };
        }
    }

    /// <summary>
    /// Variação longitudinal de largura: mantém raiz ancorada em h=0 (1.0),
    /// produz leve alargamento orgânico na região média-baixa (h~0.32) e afinamento suave até a ponta.
    /// </summary>
    public static float EvaluateLongitudinalWidthFactor(float height01, float profileStrength)
    {
        float s = Mathf.Clamp01(profileStrength);
        if (s <= 1e-4f) return 1f;
        float h = Mathf.Clamp01(height01);
        float swell = Mathf.Sin(h * Mathf.PI) * (1f - 0.55f * h); // pico em h~0.35, zero em h=0 e h=1
        float taper = 1f - 0.22f * h * h;
        return Mathf.Lerp(1f, (1f + 0.28f * swell) * taper, s);
    }

    /// <summary>
    /// Deslocamento perpendicular da dobra transversal em V (estritamente 0 na raiz h=0 e na ponta h=1).
    /// </summary>
    public static float EvaluateVFoldDisplacement(float acrossSigned, float height01, float bladeWidth, float vFoldStrength)
    {
        float s = Mathf.Clamp01(vFoldStrength);
        if (s <= 1e-4f) return 0f;
        float h = Mathf.Clamp01(height01);
        float env = Mathf.Sin(h * Mathf.PI); // 0 na raiz (h=0) e 0 na ponta (h=1)
        return Mathf.Abs(Mathf.Clamp(acrossSigned, -1f, 1f)) * bladeWidth * 0.28f * s * env;
    }
}
