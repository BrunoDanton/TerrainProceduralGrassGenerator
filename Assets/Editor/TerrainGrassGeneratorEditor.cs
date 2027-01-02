using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector modular reformulado (Entrega 1 de plano-vegetacao.md):
/// faixa de estado, ações principais com menu secundário, prévia local 32×32 m, busca por termos técnicos,
/// 7 seções expansíveis com preferências por usuário (apenas Campo aberta por padrão),
/// editor de paletas/espécies com presets e suporte completo a Undo/Redo.
/// </summary>
[CustomEditor(typeof(GrassGenerationController))]
public class TerrainGrassGeneratorEditor : Editor
{
    private const string PrefPrefix = "GrassInspectorV2_";

    /// <summary>
    /// Lista explícita de campos serializados cobertos pelas 7 seções do Inspector (validada por teste automatizado).
    /// </summary>
    public static readonly string[] CoveredSerializedFields =
    {
        // Campo
        "_grassLayersList", "_bladeTypesList", "_distributionMode", "_distributionVersion", "_targetBladesPerSquareMeter",
        "_grassDensity", "_useFixedSeed", "_randomSeed", "_leafDispersion", "_noiseSpaceMode", "_perlinNoiseScale",
        "_clumpingScale", "_perlinWorldScaleMeters", "_clumpingWorldScaleMeters", "_densityMap",
        "_minimumAcceptableNoise", "_terrainNormalBlend", "_minScaleMultiplier", "_maxScaleMultiplier",
        // Aparência e cores
        "_colorSourceMode", "_regionalVariationScale", "_globalGrassTint", "_globalGrassIntensity",
        "_globalGrassSaturation", "_rootBlendStrength", "_rootBlendHeight", "_fallbackGrassColor",
        "_continuousFieldEnabled", "_groundCoverageStrength", "_groundPaletteInfluence", "_nearGroundCoverageWeight",
        "_bladeCurvatureStrength", "_bladeCurvatureVariation",
        "_bladeTwistDegrees", "_bladeTwistVariation",
        "_enableEnhancedLighting", "_translucencyIntensity", "_translucencyPower", "_translucencyTint",
        "_ambientOcclusionStrength", "_anisotropicIntensity", "_anisotropicShift",
        "_enableMaturityAndBladeShape", "_bladeVFoldStrength", "_bladeMidribNormalStrength",
        "_bladeWidthProfileStrength", "_bladeTipWeightStrength", "_maturityColorStrength",
        // Movimento
        "_isWindEnabled", "_windSpeed", "_windStrength", "_windDirection", "_windTurbulence",
        "_canInteract", "_playerTransform", "_interactionRadius", "_interactionStrength",
        "_interactionMaxBendAngle", "_interactionFalloff", "_interactionRootStiffness", "_interactionCompression",
        "_enableInteractionTrails", "_trailStrength", "_trailMapResolution", "_trailMapWorldSize", "_trailMaxDeformation", "_trailTrampleRate",
        "_interactionLodFullDistance", "_interactionLodTrailOnlyDistance", "_interactionLodMaxDistance",
        // Distância e qualidade
        "_shouldUseDistanceCulling", "_maxRenderDistance", "_shouldUseFrustumCulling", "_frustumPadding", "_distanceMetric",
        "_useGpuComputeCulling", "_useGpuTerrainOcclusion",
        "_isDistanceFadeEnabled", "_distanceFadeStart", "_distanceFadeEnd", "_distanceFadeVariation",
        "_colorBlendStart", "_colorBlendEnd", "_distanceColorBlendStrength",
        "_rootNormalBlendStrength", "_distanceNormalBlendStrength", "_lodSettings",
        "_widthCompensationEnabled", "_maxWidthMultiplier",
        // Memória e streaming
        "_renderingMode", "_instanceFormat", "_memoryBudgetMiB", "_chunkSize",
        "_maxVerticesPerChunk", "_markRuntimeMeshesNoLongerReadable", "_autoGenerateChunkMeshesOnStart",
        "_enableProximityStreaming", "_useAsyncBurstStreaming", "_streamingPreloadRadius", "_streamingUnloadRadius",
        "_streamingMaxBuildMsPerFrame", "_streamingMaxUploadMiBPerFrame",
        "_enableNearSubcells", "_nearSubcell4mRadius", "_nearSubcell8mRadius",
        "_streamingLookAheadSeconds", "_streamingRearCoverageRadius",
        // Mapas e materiais
        "_terrainColorMapResolution", "_terrainColorMap", "_generateTerrainNormalMap", "_terrainNormalMap",
        "_coverageMapResolution", "_grassCoverageMap", "_grassMeanColorMap",
        "_applyContinuousTerrainMaterial", "_originalTerrainMaterial", "_continuousTerrainMaterial",
        "_grassMaterial", "_indirectGrassMaterial", "_interactionFadeMaterial",
        // Diagnóstico
        "_debugVisualizationMode", "_showChunkBoundsGizmos", "_showDistanceRangesGizmos"
    };

    /// <summary>
    /// Campos serializados internos explicitamente excluídos da exibição direta no Inspector.
    /// </summary>
    public static readonly string[] ExcludedInternalSerializedFields =
    {
        "_lastGenerationMetrics",
        "_lastGeneratedConfigHash"
    };

    private static readonly string[] SectionKeywords =
    {
        "campo camadas especies densidade folhas tufos clump seed sorteio dispersao perlin voronoi ruido escala encosta preenchimento raiz exuberante progressivo subcelulas 4m 8m 300%",
        "aparencia cores paleta gradiente especie preset prado seco outono legado variacao regional matiz saturacao brilho raiz fallback segmentos forma largura altura tufo preenchimento cobertura continuo solo curvatura bezier silhueta",
        "movimento vento direcao velocidade forca turbulencia interacao jogador raio",
        "distancia qualidade culling frustum margem fade variacao cor normais lod triangulos histerese campo continuo exuberante 95 130 160 205 250 alcance faixas largura compensacao",
        "memoria streaming renderizador indireto mesh chunk vertices uploadmeshdata cpu gpu 16 bytes 32 bytes compact formato orcamento 256 preload unload faixas subcelulas antecipacao velocidade cobertura traseira",
        "mapas materiais color map normal map cobertura coverage cor media resolucao textura material dissipacao urp terreno restaurar original",
        "diagnostico relatorio estatisticas uv1 bounds gizmos alertas buffers tempo gargalo lod preenchimento exclusao cobertura sem luz subcelulas candidatos fragmentacao comandos picos"
    };

    private GrassGenerationController _controller;
    private string _searchQuery = string.Empty;
    private int _selectedSpeciesIndex;
    private float _previewRegionSize = 24f;
    private static GrassSpeciesAppearance _copiedAppearanceClipboard;

    private bool _foldCampo;
    private bool _foldCampoAvancado;
    private bool _foldAparencia;
    private bool _foldAparenciaAvancado;
    private bool _foldMovimento;
    private bool _foldDistancia;
    private bool _foldDistanciaAvancado;
    private bool _foldMemoria;
    private bool _foldMapas;
    private bool _foldDiagnostico;
    private bool _showColorMapPreview;

    private void OnEnable()
    {
        _controller = (GrassGenerationController)target;

        // Apenas Campo começa aberta em um projeto novo; preferências salvas por usuário em EditorPrefs
        _foldCampo = EditorPrefs.GetBool(PrefPrefix + "Campo", true);
        _foldCampoAvancado = EditorPrefs.GetBool(PrefPrefix + "CampoAdv", false);
        _foldAparencia = EditorPrefs.GetBool(PrefPrefix + "Aparencia", false);
        _foldAparenciaAvancado = EditorPrefs.GetBool(PrefPrefix + "AparenciaAdv", false);
        _foldMovimento = EditorPrefs.GetBool(PrefPrefix + "Movimento", false);
        _foldDistancia = EditorPrefs.GetBool(PrefPrefix + "Distancia", false);
        _foldDistanciaAvancado = EditorPrefs.GetBool(PrefPrefix + "DistanciaAdv", false);
        _foldMemoria = EditorPrefs.GetBool(PrefPrefix + "Memoria", false);
        _foldMapas = EditorPrefs.GetBool(PrefPrefix + "Mapas", false);
        _foldDiagnostico = EditorPrefs.GetBool(PrefPrefix + "Diagnostico", false);
        _showColorMapPreview = EditorPrefs.GetBool(PrefPrefix + "MapPreview", false);

        Undo.undoRedoPerformed += HandleUndoRedo;
        EditorApplication.playModeStateChanged += HandlePlayModeChanged;

        if (_controller != null)
        {
            _controller.RecoverExistingChunksIfNeeded();
            _controller.RebuildPaletteLut();
            _controller.SyncShaderProperties();
        }
    }

    private void OnDisable()
    {
        Undo.undoRedoPerformed -= HandleUndoRedo;
        EditorApplication.playModeStateChanged -= HandlePlayModeChanged;

        if (_controller != null && _controller.HasLocalPreview)
        {
            _controller.ClearLocalPreview();
            SceneView.RepaintAll();
        }
    }

    private void HandleUndoRedo()
    {
        if (_controller == null) return;
        serializedObject.Update();
        _controller.ValidateParameters();
        _controller.RebuildPaletteLut();
        _controller.SyncShaderProperties();
        Repaint();
        SceneView.RepaintAll();
    }

    private void HandlePlayModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode && _controller != null && _controller.HasLocalPreview)
        {
            _controller.ClearLocalPreview();
        }
    }

    public override void OnInspectorGUI()
    {
        if (_controller == null) return;
        serializedObject.Update();

        DrawTopStatusAndActions();
        DrawInlineCriticalAlerts();
        DrawSearchBar();

        EditorGUI.BeginChangeCheck();

        DrawSection(0, "Campo", BuildCampoSummary(), ref _foldCampo, PrefPrefix + "Campo", DrawCampoSection);
        DrawSection(1, "Aparência e cores", BuildAparenciaSummary(), ref _foldAparencia, PrefPrefix + "Aparencia", DrawAparenciaSection);
        DrawSection(2, "Movimento", BuildMovimentoSummary(), ref _foldMovimento, PrefPrefix + "Movimento", DrawMovimentoSection);
        DrawSection(3, "Distância e qualidade", BuildDistanciaSummary(), ref _foldDistancia, PrefPrefix + "Distancia", DrawDistanciaQualidadeSection);
        DrawSection(4, "Memória e streaming", BuildMemoriaSummary(), ref _foldMemoria, PrefPrefix + "Memoria", DrawMemoriaStreamingSection);
        DrawSection(5, "Mapas e materiais", BuildMapasSummary(), ref _foldMapas, PrefPrefix + "Mapas", DrawMapasMateriaisSection);
        DrawSection(6, "Diagnóstico", BuildDiagnosticoSummary(), ref _foldDiagnostico, PrefPrefix + "Diagnostico", DrawDiagnosticoSection);

        bool changed = EditorGUI.EndChangeCheck();
        serializedObject.ApplyModifiedProperties();

        if (changed)
        {
            // Atualização ao vivo (paletas, vento, fade, cores) sem regenerar o campo durante arraste de sliders
            _controller.ValidateParameters();
            _controller.RebuildPaletteLut();
            _controller.SyncShaderProperties();
            SceneView.RepaintAll();
        }
    }

    // =========================================================================
    // Faixa de estado, ações principais e busca
    // =========================================================================
    private void DrawTopStatusAndActions()
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            // Linha 1: Título + Estado
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Grama procedural", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();

            string statusText;
            Color statusColor;
            if (!_controller.HasGeneratedField)
            {
                statusText = "○ Aguardando geração";
                statusColor = new Color(0.75f, 0.75f, 0.75f);
            }
            else if (_controller.IsFieldUpToDate)
            {
                statusText = "● Atualizada";
                statusColor = new Color(0.35f, 0.85f, 0.45f);
            }
            else
            {
                statusText = "● Desatualizada";
                statusColor = new Color(0.95f, 0.75f, 0.25f);
            }

            Color prevColor = GUI.contentColor;
            GUI.contentColor = statusColor;
            EditorGUILayout.LabelField(statusText, EditorStyles.miniBoldLabel, GUILayout.Width(135f));
            GUI.contentColor = prevColor;
            EditorGUILayout.EndHorizontal();

            // Linha 2: Modo efetivo + uso estimado de memória
            GrassGenerationMetrics m = _controller.LastGenerationMetrics;
            string modeLabel = m.ActiveRenderingMode == GrassRenderingMode.IndirectInstanced
                ? $"Instâncias indiretas ({(m.ActiveInstanceFormat == GrassInstanceFormat.Compact16Bytes ? "16 B" : "32 B")})"
                : "Meshes por chunk";

            if (_controller.HasGeneratedField && m.RequestedRenderingMode != m.ActiveRenderingMode)
            {
                modeLabel += $" [fallback de {m.RequestedRenderingMode}]";
            }

            string memLabel = _controller.HasGeneratedField
                ? $"{m.TotalOwnGeometryAndBuffersMiB:F1} MiB de {_controller.MemoryBudgetMiB:F0} MiB estimados"
                : $"Orçamento {_controller.MemoryBudgetMiB:F0} MiB · Aguardando geração";

            EditorGUILayout.LabelField($"{modeLabel}  •  {memLabel}", EditorStyles.miniLabel);

            if (_controller.HasLocalPreview)
            {
                EditorGUILayout.LabelField($"Prévia local ativa: {_controller.LocalPreviewBladeCount:N0} folhas (temporária, não salva na cena)", EditorStyles.miniBoldLabel);
            }

            EditorGUILayout.Space(4);

            // Linha 3: [ Prévia local ]  [ Gerar campo ]  [ ⋯ ]
            EditorGUILayout.BeginHorizontal();

            string previewBtnLabel = _controller.HasLocalPreview ? "Fechar prévia" : "Prévia local";
            if (GUILayout.Button(previewBtnLabel, GUILayout.Height(28)))
            {
                if (_controller.HasLocalPreview)
                {
                    _controller.ClearLocalPreview();
                }
                else
                {
                    Vector3 pivot = SceneView.lastActiveSceneView != null
                        ? SceneView.lastActiveSceneView.pivot
                        : (_controller.TerrainInstance != null
                            ? _controller.TerrainInstance.GetPosition() + _controller.TerrainInstance.terrainData.size * 0.5f
                            : Vector3.zero);
                    _controller.BuildLocalPreview(pivot, _previewRegionSize);
                }
                SceneView.RepaintAll();
            }

            GUI.backgroundColor = new Color(0.32f, 0.62f, 0.38f);
            if (GUILayout.Button("Gerar campo", GUILayout.Height(28)))
            {
                _controller.GenerateGrass();
                EditorUtility.SetDirty(_controller);
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = Color.white;

            if (GUILayout.Button("⋯", GUILayout.Width(30), GUILayout.Height(28)))
            {
                ShowSecondaryActionsMenu();
            }

            EditorGUILayout.EndHorizontal();
        }
    }

    private void ShowSecondaryActionsMenu()
    {
        GenericMenu menu = new GenericMenu();
        menu.AddItem(new GUIContent("Atualizar mapas (sem reconstruir campo)"), false, () =>
        {
            _controller.GenerateTerrainColorMap();
            serializedObject.Update();
            SceneView.RepaintAll();
        });

        int chunks = _controller.IsIndirectActive ? _controller.IndirectRenderer.ResidentChunkCount : _controller.ActiveChunks.Count;
        int blades = _controller.LastGenerationMetrics.ResidentBlades;
        string clearLabel = $"Limpar grama gerada ({chunks} chunks · {blades:N0} folhas)";
        menu.AddItem(new GUIContent(clearLabel), false, () =>
        {
            _controller.ClearOldGrass();
            EditorUtility.SetDirty(_controller);
            SceneView.RepaintAll();
        });

        if (_controller.StreamingManager.IsInitialized && _controller.StreamingManager.PendingRequestCount > 0)
        {
            menu.AddItem(new GUIContent("Cancelar geração incremental pendente"), false, () =>
            {
                _controller.CancelPendingStreaming();
                SceneView.RepaintAll();
            });
        }
        else
        {
            menu.AddDisabledItem(new GUIContent("Cancelar geração incremental pendente"));
        }

        menu.AddSeparator("");
        menu.AddItem(new GUIContent("Preencher dados de teste"), false, () =>
        {
            Undo.RecordObject(_controller, "Preencher dados de teste da grama");
            _controller.InjectDefaultTestData();
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        });
        menu.AddItem(new GUIContent("Restaurar visibilidade dos chunks"), false, () =>
        {
            _controller.RestoreAllChunksVisibility();
            SceneView.RepaintAll();
        });
        menu.AddItem(new GUIContent("Copiar relatório de diagnóstico"), false, () =>
        {
            string report = _controller.BuildDiagnosticReport();
            EditorGUIUtility.systemCopyBuffer = report;
            Debug.Log(report);
        });

        menu.ShowAsContext();
    }

    private void DrawInlineCriticalAlerts()
    {
        if (_controller.RenderingMode == GrassRenderingMode.ChunkMeshes && _controller.GrassMaterial == null)
        {
            EditorGUILayout.HelpBox("[Erro] Material da grama ausente. Atribua um material em Mapas e materiais.", MessageType.Error);
        }

        if (_controller.HasLegacyMeshesWithoutUV1)
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("[Aviso] Meshes sem UV1 detectadas (fade desativado até reconstrução).", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("Reconstruir", GUILayout.Width(84)))
            {
                _controller.GenerateGrass();
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();
        }

        if (_controller.HasColorMapMismatch)
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
            EditorGUILayout.LabelField("[Aviso] Modo de Terrain Color Map mudou após a última geração (evitando escurecimento duplicado; reconstrua para sincronizar vértices).", EditorStyles.wordWrappedMiniLabel);
            if (GUILayout.Button("Reconstruir", GUILayout.Width(84)))
            {
                _controller.GenerateGrass();
                SceneView.RepaintAll();
            }
            EditorGUILayout.EndHorizontal();
        }

        if (_controller.LastGenerationMetrics.BudgetExceeded || _controller.LastGenerationMetrics.DensityReducedByBudget)
        {
            string reason = _controller.LastGenerationMetrics.DensityReducedByBudget
                ? "[Aviso] O limite de memória reduziu a densidade efetiva próxima (enriquecimento/pré-carga adiados para preservar a base visível)."
                : (string.IsNullOrEmpty(_controller.LastGenerationMetrics.AbortReason)
                    ? "[Alerta] Orçamento de memória excedido. Ative Streaming, use Tufos ou formato 16 bytes."
                    : $"[Alerta] {_controller.LastGenerationMetrics.AbortReason}");
            EditorGUILayout.HelpBox(reason, MessageType.Warning);
        }

        if (_controller.RenderingMode == GrassRenderingMode.IndirectInstanced && !GrassIndirectRenderer.IsPlatformSupported())
        {
            float fallbackMiB = _controller.EstimateFullMapFallbackCostMiB();
            EditorGUILayout.HelpBox(
                $"[Compatibilidade GPU] RenderMeshIndirect não suportado nesta GPU. Modo efetivo cairá para ChunkMeshes (custo estimado para o mapa inteiro: ~{fallbackMiB:F0} MiB).",
                MessageType.Warning
            );
        }
    }

    private void DrawSearchBar()
    {
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Buscar", GUILayout.Width(48));
        _searchQuery = EditorGUILayout.TextField(_searchQuery ?? string.Empty);
        if (!string.IsNullOrEmpty(_searchQuery) && GUILayout.Button("×", GUILayout.Width(22)))
        {
            _searchQuery = string.Empty;
            GUI.FocusControl(null);
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.Space(4);
    }

    private bool SectionMatchesSearch(int sectionIndex)
    {
        if (string.IsNullOrWhiteSpace(_searchQuery))
            return true;

        string[] terms = _searchQuery.Trim().ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string corpus = SectionKeywords[sectionIndex];
        for (int i = 0; i < terms.Length; i++)
        {
            if (!corpus.Contains(terms[i]))
                return false;
        }
        return true;
    }

    private void DrawSection(int sectionIndex, string title, string summary, ref bool foldout, string prefKey, Action drawBody)
    {
        bool searching = !string.IsNullOrWhiteSpace(_searchQuery);
        if (searching && !SectionMatchesSearch(sectionIndex))
            return;

        bool isOpen = searching || foldout;
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        bool nextOpen = EditorGUILayout.Foldout(isOpen, title, true, EditorStyles.foldoutHeader);
        GUILayout.FlexibleSpace();
        EditorGUILayout.LabelField(summary, EditorStyles.miniLabel, GUILayout.MaxWidth(190));
        EditorGUILayout.EndHorizontal();

        if (!searching && nextOpen != foldout)
        {
            foldout = nextOpen;
            EditorPrefs.SetBool(prefKey, foldout);
        }

        if (isOpen)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                drawBody();
            }
        }
        EditorGUILayout.Space(2);
    }

    // =========================================================================
    // 1. Campo
    // =========================================================================
    private void DrawCampoSection()
    {
        // Acesso principal: Presets rápidos (Campo exuberante / Campo contínuo / Restaurar)
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Presets de campo (reversíveis com Undo/Restaurar)", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Campo exuberante (205 m)", "Indireto 16 B, progressivo V2, subcélulas 4m/8m, 9 faixas (300% perto), largura e Bézier, 256 MiB")))
            {
                Undo.RecordObject(_controller, "Aplicar preset Campo exuberante (205 m)");
                _controller.ApplyLushFieldPreset(205f, enableExtendedFill11: false, nearDensityMultiplier: 3.0f, budgetMiB: 256f);
                EditorUtility.SetDirty(_controller);
                serializedObject.Update();
                SceneView.RepaintAll();
            }
            if (GUILayout.Button(new GUIContent("250 m (+11 fill)", "Alcance experimental de 250 m com 11 folhas de preenchimento próximas"), GUILayout.Width(104)))
            {
                Undo.RecordObject(_controller, "Aplicar preset Campo exuberante (250 m)");
                _controller.ApplyLushFieldPreset(250f, enableExtendedFill11: true, nearDensityMultiplier: 3.0f, budgetMiB: 256f);
                EditorUtility.SetDirty(_controller);
                serializedObject.Update();
                SceneView.RepaintAll();
            }
            using (new EditorGUI.DisabledScope(!_controller.HasSavedPresetSnapshot))
            {
                if (GUILayout.Button("Restaurar", GUILayout.Width(72)))
                {
                    Undo.RecordObject(_controller, "Restaurar preset anterior");
                    _controller.RestorePreviousPreset();
                    EditorUtility.SetDirty(_controller);
                    serializedObject.Update();
                    SceneView.RepaintAll();
                }
            }
            EditorGUILayout.EndHorizontal();

            // Conversão imediata em unidades reais: tufos/m², folhas visuais/m² e triângulos/m²
            _controller.EstimateDensityConversion(
                out float baseClumpsM2,
                out float nearClumpsM2,
                out float baseVisualBladesM2,
                out float nearVisualBladesM2,
                out float nearTrisM2);
            float nearPct = _controller.LodSettings.GetBand(0).ResidentDensityMultiplier * 100f;
            EditorGUILayout.LabelField(
                $"Base (100%): {baseClumpsM2:F1} tufos/m² ({baseVisualBladesM2:F0} folhas visuais/m²)  •  Perto ({nearPct:F0}%): {nearClumpsM2:F1} tufos/m² · {nearVisualBladesM2:F0} folhas/m² · {nearTrisM2:F0} tri/m²",
                EditorStyles.wordWrappedMiniLabel
            );
        }

        EditorGUILayout.PropertyField(serializedObject.FindProperty("_grassLayersList"), new GUIContent("Camadas permitidas", "Índices das Terrain Layers onde a grama pode crescer"), true);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_bladeTypesList"), new GUIContent("Espécies / perfis", "Perfis de folhas, gradientes e tufos"), true);

        SerializedProperty distModeProp = serializedObject.FindProperty("_distributionMode");
        EditorGUILayout.PropertyField(distModeProp, new GUIContent("Distribuição (exige reamostragem)", "Tufos reduz instâncias em ~5× mantendo densidade visual"));

        if (distModeProp.enumValueIndex == (int)GrassDistributionMode.Clumps)
        {
            EditorGUILayout.Slider(serializedObject.FindProperty("_targetBladesPerSquareMeter"), 1f, 80f, new GUIContent("Densidade base (folhas/m²)", "Folhas principais esperadas por m² a 100% em área apta"));
        }
        else
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_grassDensity"), new GUIContent("Tentativas por célula (legado)", "Semântica legada por célula de 1 m²"));
        }

        // Controle rápido de densidade próxima (faixa 0) e raio de detalhe
        if (_controller.DistributionVersion == GrassDistributionVersion.ProgressiveV2 && _controller.LodSettings.Enabled)
        {
            GrassLodBand band0 = _controller.LodSettings.GetBand(0);
            float curNearPct = band0.ResidentDensityMultiplier * 100f;
            float nextNearPct = EditorGUILayout.Slider(new GUIContent("Densidade próxima 0–5 m (%)", "Multiplicador residente da faixa 0 (ex.: 100% a 300%, exige reamostragem)"), curNearPct, 100f, 400f);
            if (Mathf.Abs(nextNearPct - curNearPct) > 0.5f)
            {
                Undo.RecordObject(_controller, "Alterar densidade próxima");
                GrassLodBand[] bands = _controller.LodSettings.Bands;
                float m0 = nextNearPct / 100f;
                bands[0].ResidentDensityMultiplier = m0;
                if (bands.Length > 2 && _controller.LodSettings.ActivePreset == GrassLodPreset.LushField9Bands)
                {
                    bands[1].ResidentDensityMultiplier = Mathf.Lerp(1f, m0, 0.60f);
                    bands[2].ResidentDensityMultiplier = Mathf.Lerp(1f, m0, 0.30f);
                }
                EditorUtility.SetDirty(_controller);
                serializedObject.Update();
            }
            EditorGUILayout.Slider(serializedObject.FindProperty("_nearSubcell4mRadius"), 4f, 40f, new GUIContent("Raio de detalhe 4 m (m)", "Subcélulas esparsas de 4 m até este raio"));
        }

        // Seed fixa + Sortear
        EditorGUILayout.BeginHorizontal();
        SerializedProperty fixedSeedProp = serializedObject.FindProperty("_useFixedSeed");
        EditorGUILayout.PropertyField(fixedSeedProp, new GUIContent("Seed fixa", "Mantém a distribuição reproduzível entre gerações"));
        if (fixedSeedProp.boolValue)
        {
            SerializedProperty seedProp = serializedObject.FindProperty("_randomSeed");
            EditorGUILayout.PropertyField(seedProp, GUIContent.none, GUILayout.Width(72));
            if (GUILayout.Button("Sortear", GUILayout.Width(60)))
            {
                seedProp.intValue = UnityEngine.Random.Range(1, 999999);
            }
        }
        EditorGUILayout.EndHorizontal();

        _previewRegionSize = EditorGUILayout.Slider(new GUIContent("Tamanho da prévia local (m)", "Região temporária máxima de 32×32 m (não dispara geração integral)"), _previewRegionSize, 8f, 32f);

        SerializedProperty dispersion = serializedObject.FindProperty("_leafDispersion");
        EditorGUILayout.PropertyField(dispersion, new GUIContent("Dispersão das raízes (m)",
            "Deslocamento máximo do centro de cada tufo em X e Z. A mesma semente mantém o padrão ao regenerar."));
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Grade (0 m)")) dispersion.floatValue = 0f;
            if (GUILayout.Button("Natural (0,5 m)")) dispersion.floatValue = 0.5f;
            if (GUILayout.Button("Ampla (1 m)")) dispersion.floatValue = 1f;
        }
        if (dispersion.floatValue < 0.5f)
            EditorGUILayout.HelpBox("Em células de 1 m, valores abaixo de 0,5 m deixam faixas entre os centros dos tufos e podem destacar as fileiras.", MessageType.Info);

        bool advOpen = !string.IsNullOrWhiteSpace(_searchQuery) || _foldCampoAvancado;
        bool nextAdv = EditorGUILayout.Foldout(advOpen, "Ajustes avançados do campo (algoritmo, subdivisões e ruído)", true);
        if (string.IsNullOrWhiteSpace(_searchQuery) && nextAdv != _foldCampoAvancado)
        {
            _foldCampoAvancado = nextAdv;
            EditorPrefs.SetBool(PrefPrefix + "CampoAdv", _foldCampoAvancado);
        }

        if (advOpen)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_distributionVersion"), new GUIContent("Versão do gerador", "LegacyV1 preserva campos publicados; ProgressiveV2 gera diretamente a densidade residente aninhada"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_enableNearSubcells"), new GUIContent("Subcélulas próximas (4 m / 8 m)", "Armazena a base de 100% uma só vez nos chunks de 32 m e concentra >100% apenas perto da câmera"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_nearSubcell8mRadius"), 8f, 100f, new GUIContent("Raio de detalhe 8 m (m)"));
            SerializedProperty noiseSpaceProp = serializedObject.FindProperty("_noiseSpaceMode");
            EditorGUILayout.PropertyField(noiseSpaceProp, new GUIContent("Espaço do ruído"));
            if ((GrassNoiseSpaceMode)noiseSpaceProp.enumValueIndex == GrassNoiseSpaceMode.WorldMeters)
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_perlinWorldScaleMeters"), new GUIContent("Período Perlin (m)"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_clumpingWorldScaleMeters"), new GUIContent("Período Voronoi (m)"));
            }
            else
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_perlinNoiseScale"), new GUIContent("Escala Perlin (legado 0..1)"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_clumpingScale"), new GUIContent("Escala Voronoi (legado 0..1)"));
            }
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_densityMap"), new GUIContent("Mapa de densidade (opcional, neutro = 1)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_minimumAcceptableNoise"), new GUIContent("Limiar de ruído"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_terrainNormalBlend"), 0f, 1f, new GUIContent("Alinhamento à encosta"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_minScaleMultiplier"), new GUIContent("Escala mínima"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_maxScaleMultiplier"), new GUIContent("Escala máxima"));
            EditorGUI.indentLevel--;
        }
    }

    // =========================================================================
    // 2. Aparência e cores
    // =========================================================================
    private void DrawAparenciaSection()
    {
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_colorSourceMode"), new GUIContent("Fonte da cor", "Legado mantém aparência atual; Paleta/Paleta+Terreno atualizam ao vivo via LUT 256×N"));

        List<BladeType> speciesList = _controller.BladeTypesList;
        if (speciesList != null && speciesList.Count > 0)
        {
            _selectedSpeciesIndex = Mathf.Clamp(_selectedSpeciesIndex, 0, speciesList.Count - 1);
            string[] names = new string[speciesList.Count];
            for (int i = 0; i < speciesList.Count; i++)
                names[i] = speciesList[i] != null ? $"{i}: {speciesList[i].Name}" : $"{i}: (Nulo)";

            _selectedSpeciesIndex = EditorGUILayout.Popup("Espécie em edição", _selectedSpeciesIndex, names);
            BladeType activeSpecies = speciesList[_selectedSpeciesIndex];

            if (activeSpecies != null)
            {
                SerializedProperty speciesProp = serializedObject.FindProperty("_bladeTypesList").GetArrayElementAtIndex(_selectedSpeciesIndex);
                SerializedProperty appearanceProp = speciesProp.FindPropertyRelative("_appearance");

                // Presets rápidos de paleta
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.LabelField("Presets", GUILayout.Width(54));
                DrawPresetButton(activeSpecies, "Legado", GrassAppearancePreset.Legacy);
                DrawPresetButton(activeSpecies, "Prado", GrassAppearancePreset.GreenMeadow);
                DrawPresetButton(activeSpecies, "Seco", GrassAppearancePreset.DryVegetation);
                DrawPresetButton(activeSpecies, "Outono", GrassAppearancePreset.Autumn);
                EditorGUILayout.EndHorizontal();

                // Gradiente + prévia de albedo
                EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_heightGradient"), new GUIContent("Gradiente (raiz → ponta)"));
                DrawPalettePreviewStrip(activeSpecies.Appearance.HeightGradient);

                EditorGUILayout.Slider(appearanceProp.FindPropertyRelative("_terrainColorInfluence"), 0f, 1f, new GUIContent("Influência do solo"));

                // Copiar / Colar / Duplicar espécie / Restaurar
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Copiar paleta", EditorStyles.miniButtonLeft))
                    _copiedAppearanceClipboard = activeSpecies.Appearance.Clone(preserveId: false);
                using (new EditorGUI.DisabledScope(_copiedAppearanceClipboard == null))
                {
                    if (GUILayout.Button("Colar", EditorStyles.miniButtonMid))
                    {
                        Undo.RecordObject(_controller, "Colar paleta da espécie");
                        activeSpecies.Appearance = _copiedAppearanceClipboard.Clone(preserveId: false);
                        EditorUtility.SetDirty(_controller);
                        serializedObject.Update();
                    }
                }
                if (GUILayout.Button("Duplicar espécie", EditorStyles.miniButtonMid))
                {
                    Undo.RecordObject(_controller, "Duplicar espécie de grama");
                    speciesList.Add(activeSpecies.Clone());
                    _selectedSpeciesIndex = speciesList.Count - 1;
                    EditorUtility.SetDirty(_controller);
                    serializedObject.Update();
                }
                if (GUILayout.Button("Restaurar", EditorStyles.miniButtonRight))
                {
                    Undo.RecordObject(_controller, "Restaurar aparência padrão da espécie");
                    activeSpecies.Appearance.ApplyPreset(GrassAppearancePreset.GreenMeadow);
                    EditorUtility.SetDirty(_controller);
                    serializedObject.Update();
                }
                EditorGUILayout.EndHorizontal();

                bool advOpen = !string.IsNullOrWhiteSpace(_searchQuery) || _foldAparenciaAvancado;
                bool nextAdv = EditorGUILayout.Foldout(advOpen, "Variação, forma e parâmetros de tufo", true);
                if (string.IsNullOrWhiteSpace(_searchQuery) && nextAdv != _foldAparenciaAvancado)
                {
                    _foldAparenciaAvancado = nextAdv;
                    EditorPrefs.SetBool(PrefPrefix + "AparenciaAdv", _foldAparenciaAvancado);
                }

                if (advOpen)
                {
                    EditorGUI.indentLevel++;
                    EditorGUILayout.PropertyField(serializedObject.FindProperty("_regionalVariationScale"), new GUIContent("Escala regional (m)"));
                    EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_regionalVariationStrength"), new GUIContent("Variação regional"));
                    EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_clumpVariationStrength"), new GUIContent("Variação por tufo"));
                    EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_bladeVariationStrength"), new GUIContent("Variação por folha"));
                    EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_maxHueShift"), new GUIContent("Limite de matiz (H)"));
                    EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_maxSaturationShift"), new GUIContent("Limite de saturação (S)"));
                    EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_maxBrightnessShift"), new GUIContent("Limite de brilho (V)"));
                    EditorGUILayout.PropertyField(appearanceProp.FindPropertyRelative("_speciesWeight"), new GUIContent("Peso relativo da espécie"));

                    EditorGUILayout.Space(3);
                    EditorGUILayout.LabelField("Tufo (variantes 3 / 5 / 8 folhas)", EditorStyles.miniBoldLabel);
                    SerializedProperty clumpProp = appearanceProp.FindPropertyRelative("_clumpSettings");
                    EditorGUILayout.BeginHorizontal();
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_bladesPerClump"), new GUIContent("Folhas por tufo"));
                    if (GUILayout.Button("3", GUILayout.Width(24))) clumpProp.FindPropertyRelative("_bladesPerClump").intValue = 3;
                    if (GUILayout.Button("5", GUILayout.Width(24))) clumpProp.FindPropertyRelative("_bladesPerClump").intValue = 5;
                    if (GUILayout.Button("8", GUILayout.Width(24))) clumpProp.FindPropertyRelative("_bladesPerClump").intValue = 8;
                    EditorGUILayout.EndHorizontal();
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_clumpRadius"), new GUIContent("Raio do tufo (m)"));
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_openingAngleDegrees"), new GUIContent("Abertura (°)"));
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_dominantDirectionDegrees"), new GUIContent("Direção dominante (°)"));
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_angularDispersion"), new GUIContent("Dispersão angular"));
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_tiltDegrees"), new GUIContent("Inclinação (°)"));
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_individualTiltVariationDegrees"), new GUIContent("Variação individual de inclinação (°)"));
                    EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_maxSlopeForFullRadius"), new GUIContent("Encosta máx. raio cheio (°)"));
                    SerializedProperty customShapeProp = clumpProp.FindPropertyRelative("_useCustomBladeShape");
                    if (customShapeProp != null)
                    {
                        EditorGUILayout.PropertyField(customShapeProp, new GUIContent("Curvatura, torção e rigidez por espécie"));
                        if (customShapeProp.boolValue)
                        {
                            EditorGUI.indentLevel++;
                            EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_bladeCurvature"), new GUIContent("Curvatura da espécie"));
                            EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_maxTwistDegrees"), new GUIContent("Torção máxima (°)"));
                            EditorGUILayout.PropertyField(clumpProp.FindPropertyRelative("_stiffness"), new GUIContent("Rigidez (0=flexível, 1=rígida)"));
                            EditorGUI.indentLevel--;
                        }
                    }

                    EditorGUILayout.Space(3);
                    EditorGUILayout.LabelField("Preenchimento de raízes (1 tri/folha curta, 0 B extras por instância)", EditorStyles.miniBoldLabel);
                    SerializedProperty rfProp = clumpProp.FindPropertyRelative("_rootFill");
                    SerializedProperty rfEnabled = rfProp.FindPropertyRelative("_enabled");
                    EditorGUILayout.PropertyField(rfEnabled, new GUIContent("Ativar preenchimento de raízes"));
                    using (new EditorGUI.DisabledScope(!rfEnabled.boolValue))
                    {
                        EditorGUI.indentLevel++;
                        EditorGUILayout.PropertyField(rfProp.FindPropertyRelative("_maxFillBlades"), new GUIContent("Folhas extras (máx.)"));
                        EditorGUILayout.PropertyField(rfProp.FindPropertyRelative("_heightFraction"), new GUIContent("Altura relativa (15–45%)"));
                        EditorGUILayout.PropertyField(rfProp.FindPropertyRelative("_widthFraction"), new GUIContent("Largura relativa (120–160%)"));
                        EditorGUILayout.PropertyField(rfProp.FindPropertyRelative("_tiltDegrees"), new GUIContent("Inclinação (35–65°)"));
                        EditorGUILayout.PropertyField(rfProp.FindPropertyRelative("_radiusMultiplier"), new GUIContent("Multiplicador de raio"));
                        EditorGUILayout.PropertyField(rfProp.FindPropertyRelative("_windResponseScale"), new GUIContent("Resposta ao vento"));
                        EditorGUI.indentLevel--;
                    }

                    EditorGUILayout.Space(3);
                    EditorGUILayout.LabelField("Habitat ambiental (camadas, altitude e inclinação · neutro = 1)", EditorStyles.miniBoldLabel);
                    SerializedProperty habProp = appearanceProp.FindPropertyRelative("_habitatSettings");
                    if (habProp != null)
                    {
                        EditorGUILayout.PropertyField(habProp.FindPropertyRelative("_layerWeights"), new GUIContent("Pesos por camada (vazio = neutro)"), true);
                        SerializedProperty useAlt = habProp.FindPropertyRelative("_useAltitudeFilter");
                        EditorGUILayout.PropertyField(useAlt, new GUIContent("Filtrar por altitude (m)"));
                        if (useAlt.boolValue)
                        {
                            EditorGUI.indentLevel++;
                            EditorGUILayout.PropertyField(habProp.FindPropertyRelative("_minAltitudeMeters"), new GUIContent("Altitude mínima (m)"));
                            EditorGUILayout.PropertyField(habProp.FindPropertyRelative("_maxAltitudeMeters"), new GUIContent("Altitude máxima (m)"));
                            EditorGUILayout.PropertyField(habProp.FindPropertyRelative("_altitudeCurve"), new GUIContent("Curva de altitude"));
                            EditorGUI.indentLevel--;
                        }
                        SerializedProperty useSlope = habProp.FindPropertyRelative("_useSlopeFilter");
                        EditorGUILayout.PropertyField(useSlope, new GUIContent("Filtrar por inclinação (°)"));
                        if (useSlope.boolValue)
                        {
                            EditorGUI.indentLevel++;
                            EditorGUILayout.PropertyField(habProp.FindPropertyRelative("_minSlopeDegrees"), new GUIContent("Inclinação mínima (°)"));
                            EditorGUILayout.PropertyField(habProp.FindPropertyRelative("_maxSlopeDegrees"), new GUIContent("Inclinação máxima (°)"));
                            EditorGUILayout.PropertyField(habProp.FindPropertyRelative("_slopeCurve"), new GUIContent("Curva de inclinação"));
                            EditorGUI.indentLevel--;
                        }
                    }
                    EditorGUI.indentLevel--;
                }
            }
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Curvatura Bézier e torção axial (ao vivo no shader · sem reamostrar)", EditorStyles.miniBoldLabel);
        EditorGUILayout.Slider(serializedObject.FindProperty("_bladeCurvatureStrength"), 0f, 0.8f, new GUIContent("Curvatura das folhas", "Aplicada apenas em folhas segmentadas (raiz fixa; 1 triângulo mantém silhueta simples)"));
        EditorGUILayout.Slider(serializedObject.FindProperty("_bladeCurvatureVariation"), 0f, 1f, new GUIContent("Variação da curvatura"));
        EditorGUILayout.Slider(serializedObject.FindProperty("_bladeTwistDegrees"), 0f, 120f, new GUIContent("Torção axial (°)", "Gira cada seção em torno da tangente local (0° na raiz; padrão 0° preserva perfis antigos)"));
        EditorGUILayout.Slider(serializedObject.FindProperty("_bladeTwistVariation"), 0f, 1f, new GUIContent("Variação da torção"));
        DrawBladeSilhouettePreview(_controller.BladeCurvatureStrength, _controller.BladeCurvatureVariation);

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Campo contínuo • cobertura do solo (ao vivo)", EditorStyles.miniBoldLabel);
        SerializedProperty contProp = serializedObject.FindProperty("_continuousFieldEnabled");
        EditorGUILayout.PropertyField(contProp, new GUIContent("Ativar mistura contínua (terreno + grama)", "Unifica o albedo do solo e das folhas antes da iluminação usando a função compartilhada HLSL"));
        using (new EditorGUI.DisabledScope(!contProp.boolValue))
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.Slider(serializedObject.FindProperty("_groundCoverageStrength"), 0f, 1f, new GUIContent("Cobertura do solo"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_groundPaletteInfluence"), 0f, 1f, new GUIContent("Influência da paleta no campo"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_nearGroundCoverageWeight"), 0f, 1f, new GUIContent("Contribuição próxima no solo"));
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Iluminação, translucência e oclusão (Sprint 14 • ao vivo)", EditorStyles.miniBoldLabel);
        SerializedProperty enhLightProp = serializedObject.FindProperty("_enableEnhancedLighting");
        EditorGUILayout.PropertyField(enhLightProp, new GUIContent("Ativar iluminação aprimorada", "Habilita translucência em contraluz, AO por altura/densidade sem escurecimento duplicado e brilho anisotrópico por espécie"));
        using (new EditorGUI.DisabledScope(!enhLightProp.boolValue))
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.Slider(serializedObject.FindProperty("_translucencyIntensity"), 0f, 2f, new GUIContent("Translucência global"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_translucencyPower"), 1f, 8f, new GUIContent("Foco do contraluz"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_translucencyTint"), new GUIContent("Tom da luz transmitida"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_ambientOcclusionStrength"), 0f, 1f, new GUIContent("Oclusão ambiente (tufo/altura)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_anisotropicIntensity"), 0f, 2f, new GUIContent("Brilho anisotrópico global"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_anisotropicShift"), -0.5f, 0.5f, new GUIContent("Deslocamento tangencial"));
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Forma e maturidade das folhas (Sprint 15 • ao vivo)", EditorStyles.miniBoldLabel);
        SerializedProperty matShapeProp = serializedObject.FindProperty("_enableMaturityAndBladeShape");
        EditorGUILayout.PropertyField(matShapeProp, new GUIContent("Ativar maturidade e forma botânica", "Deriva estágios jovem/adulta/madura/seca da seed e raiz + dobra em V, nervura central e variação longitudinal de largura sem triângulos extras"));
        using (new EditorGUI.DisabledScope(!matShapeProp.boolValue))
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.Slider(serializedObject.FindProperty("_bladeVFoldStrength"), 0f, 1f, new GUIContent("Dobra transversal em V"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_bladeMidribNormalStrength"), 0f, 1f, new GUIContent("Nervura central (normais)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_bladeWidthProfileStrength"), 0f, 1f, new GUIContent("Perfil longitudinal de largura"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_bladeTipWeightStrength"), 0f, 1f, new GUIContent("Peso da ponta (tombamento)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_maturityColorStrength"), 0f, 1f, new GUIContent("Influência cromática/óptica da maturidade"));
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Mistura na raiz e ajuste global do terreno", EditorStyles.miniBoldLabel);
        EditorGUILayout.Slider(serializedObject.FindProperty("_rootBlendStrength"), 0f, 1f, new GUIContent("Força da raiz"));
        EditorGUILayout.Slider(serializedObject.FindProperty("_rootBlendHeight"), 0f, 1f, new GUIContent("Altura da raiz"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_globalGrassTint"), new GUIContent("Multiplicador global"));
        EditorGUILayout.Slider(serializedObject.FindProperty("_globalGrassIntensity"), 0f, 2f, new GUIContent("Intensidade global"));
        EditorGUILayout.Slider(serializedObject.FindProperty("_globalGrassSaturation"), 0f, 2f, new GUIContent("Saturação global"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_fallbackGrassColor"), new GUIContent("Cor de reserva (sem mapa)"));
    }

    private void DrawPresetButton(BladeType species, string label, GrassAppearancePreset preset)
    {
        if (GUILayout.Button(label, EditorStyles.miniButton))
        {
            Undo.RecordObject(_controller, $"Aplicar preset {label}");
            species.Appearance.ApplyPreset(preset);
            if (preset != GrassAppearancePreset.Legacy && _controller.ColorSourceMode == GrassColorSourceMode.Legacy)
            {
                serializedObject.FindProperty("_colorSourceMode").enumValueIndex = (int)GrassColorSourceMode.PalettePlusTerrain;
            }
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        }
    }

    private static void DrawPalettePreviewStrip(Gradient gradient)
    {
        Rect rect = GUILayoutUtility.GetRect(120f, 16f, GUILayout.ExpandWidth(true));
        const int steps = 24;
        float stepW = rect.width / steps;
        for (int i = 0; i < steps; i++)
        {
            float t = i / (float)(steps - 1);
            Color c = gradient.Evaluate(t);
            EditorGUI.DrawRect(new Rect(rect.x + i * stepW, rect.y, stepW + 1f, rect.height), c);
        }
    }

    private static void DrawBladeSilhouettePreview(float curvatureStrength, float variation)
    {
        Rect rect = GUILayoutUtility.GetRect(120f, 38f, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(rect, new Color(0.14f, 0.16f, 0.14f, 1f));
        if (Event.current.type != EventType.Repaint)
            return;

        float baseY = rect.yMax - 4f;
        float h = rect.height - 8f;
        float[] samples = { -variation, 0f, variation };
        Color[] cols =
        {
            new Color(0.32f, 0.65f, 0.25f, 0.55f),
            new Color(0.45f, 0.88f, 0.34f, 1.00f),
            new Color(0.60f, 0.92f, 0.42f, 0.65f)
        };

        Handles.BeginGUI();
        for (int s = 0; s < samples.Length; s++)
        {
            float b = Mathf.Clamp(curvatureStrength * (1f + samples[s]), 0f, 0.85f);
            float originX = rect.x + rect.width * (0.28f + s * 0.22f);
            Handles.color = cols[s];
            Vector3 prev = new Vector3(originX, baseY, 0f);
            const int segs = 8;
            for (int k = 1; k <= segs; k++)
            {
                float t = k / (float)segs;
                float u = t - 0.22f * b * b * t * t;
                float f = b * (0.70f * t + 0.30f * t * t);
                Vector3 next = new Vector3(originX + f * h, baseY - u * h, 0f);
                Handles.DrawAAPolyLine(2.2f, prev, next);
                prev = next;
            }
        }
        Handles.EndGUI();
    }

    // =========================================================================
    // 3. Movimento
    // =========================================================================
    private void DrawMovimentoSection()
    {
        SerializedProperty windProp = serializedObject.FindProperty("_isWindEnabled");
        EditorGUILayout.PropertyField(windProp, new GUIContent("Ativar vento"));
        if (windProp.boolValue)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_windSpeed"), new GUIContent("Velocidade"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_windStrength"), new GUIContent("Intensidade"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_windDirection"), 0f, 360f, new GUIContent("Direção (°)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_windTurbulence"), new GUIContent("Turbulência"));
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);
        SerializedProperty interactProp = serializedObject.FindProperty("_canInteract");
        EditorGUILayout.PropertyField(interactProp, new GUIContent("Ativar interação"));
        if (interactProp.boolValue)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_playerTransform"), new GUIContent("Transform do jogador (opcional)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_interactionRadius"), new GUIContent("Raio de influência (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_interactionStrength"), new GUIContent("Força de flexão"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_interactionMaxBendAngle"), 10f, 88f, new GUIContent("Ângulo máx. de flexão (°)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_interactionFalloff"), 0.5f, 5f, new GUIContent("Decaimento radial (falloff)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_interactionRootStiffness"), 0f, 1f, new GUIContent("Rigidez da raiz"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_interactionCompression"), 0f, 0.5f, new GUIContent("Compressão sob pisada"));
            EditorGUILayout.Space(4);
            SerializedProperty trailsProp = serializedObject.FindProperty("_enableInteractionTrails");
            EditorGUILayout.PropertyField(trailsProp, new GUIContent("Rastros temporários e recuperação elástica"));
            if (trailsProp.boolValue)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.Slider(serializedObject.FindProperty("_trailStrength"), 0f, 3f, new GUIContent("Força do rastro"));
                EditorGUILayout.IntSlider(serializedObject.FindProperty("_trailMapResolution"), 64, 1024, new GUIContent("Resolução do mapa GPU (px)"));
                EditorGUILayout.Slider(serializedObject.FindProperty("_trailMapWorldSize"), 32f, 256f, new GUIContent("Janela mundial do mapa (m)"));
                EditorGUILayout.Slider(serializedObject.FindProperty("_trailMaxDeformation"), 0.3f, 2.5f, new GUIContent("Limite de deformação acumulada"));
                EditorGUILayout.Slider(serializedObject.FindProperty("_trailTrampleRate"), 0f, 2.5f, new GUIContent("Taxa de amassamento repetido"));
                if (GUILayout.Button("Limpar rastros agora"))
                {
                    _controller.ClearInteractionTrails();
                }
                EditorGUI.indentLevel--;
            }
            EditorGUILayout.Space(4);
            EditorGUILayout.LabelField("LOD de interação (distâncias em metros)", EditorStyles.miniBoldLabel);
            EditorGUILayout.Slider(serializedObject.FindProperty("_interactionLodFullDistance"), 10f, 100f, new GUIContent("Contato 3D completo até (m)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_interactionLodTrailOnlyDistance"), 20f, 150f, new GUIContent("Somente rastros até (m)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_interactionLodMaxDistance"), 30f, 200f, new GUIContent("Alcance máximo de interação (m)"));
            EditorGUI.indentLevel--;
        }
    }

    // =========================================================================
    // 4. Distância e qualidade
    // =========================================================================
    private void DrawDistanciaQualidadeSection()
    {
        // Preset Campo contínuo (opcional e reversível) + passos de alcance 95 / 130 / 160 / 205 m
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Preset Campo contínuo & passos de alcance", EditorStyles.miniBoldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button(new GUIContent("Aplicar Campo contínuo (205 m)", "Ativa preenchimento de raiz, 7 faixas de LOD, 16 B, streaming e mistura contínua (reversível)")))
            {
                Undo.RecordObject(_controller, "Aplicar preset Campo contínuo");
                _controller.ApplyContinuousFieldPreset(205f);
                EditorUtility.SetDirty(_controller);
                serializedObject.Update();
                SceneView.RepaintAll();
            }
            using (new EditorGUI.DisabledScope(!_controller.HasSavedPresetSnapshot))
            {
                if (GUILayout.Button(new GUIContent("Restaurar anterior", "Reverte para o preset anterior salvo"), GUILayout.Width(120)))
                {
                    Undo.RecordObject(_controller, "Restaurar preset anterior");
                    _controller.RestorePreviousPreset();
                    EditorUtility.SetDirty(_controller);
                    serializedObject.Update();
                    SceneView.RepaintAll();
                }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Escalar alcance:", EditorStyles.miniLabel, GUILayout.Width(92));
            DrawRangeStepButton(95f);
            DrawRangeStepButton(130f);
            DrawRangeStepButton(160f);
            DrawRangeStepButton(205f);
            DrawRangeStepButton(250f);
            EditorGUILayout.EndHorizontal();

            _controller.EstimatePreApplyStats(out long estClumps, out long estBlades, out long estNearTris);
            EditorGUILayout.LabelField(
                $"Estimativa no alcance: ~{estClumps:N0} tufos · ~{estBlades:N0} folhas princ. · {estNearTris} tri/tufo perto ({_controller.LodSettings.ActiveBandCount} faixas)",
                EditorStyles.wordWrappedMiniLabel
            );

            if (!_controller.IsCameraFarClipSufficient(out float camFar))
            {
                EditorGUILayout.HelpBox(
                    $"Far Clip Plane da câmera ({camFar:F0} m) está próximo ou abaixo do alcance configurado ({_controller.MaxRenderDistance:F0} m).",
                    MessageType.Warning
                );
            }
        }

        EditorGUILayout.PropertyField(serializedObject.FindProperty("_maxRenderDistance"), new GUIContent("Distância de desenho (m)"));
        SerializedProperty fadeProp = serializedObject.FindProperty("_isDistanceFadeEnabled");
        EditorGUILayout.PropertyField(fadeProp, new GUIContent("Fade geométrico ativo"));
        using (new EditorGUI.DisabledScope(!fadeProp.boolValue))
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_distanceFadeStart"), new GUIContent("Início do fade (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_distanceFadeEnd"), new GUIContent("Fim do fade (m)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_distanceFadeVariation"), 0f, 5f, new GUIContent("Variação por folha (m)"));
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("Compensação de largura por distância (ao vivo no shader)", EditorStyles.miniBoldLabel);
        SerializedProperty widthCompProp = serializedObject.FindProperty("_widthCompensationEnabled");
        EditorGUILayout.PropertyField(widthCompProp, new GUIContent("Compensação lateral de largura", "Interpola a curva da tabela LOD sem multiplicar por compensação duplicada"));
        using (new EditorGUI.DisabledScope(!widthCompProp.boolValue))
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.Slider(serializedObject.FindProperty("_maxWidthMultiplier"), 1f, 2.5f, new GUIContent("Largura máxima (×)"));
            EditorGUI.indentLevel--;
        }

        EditorGUILayout.Space(4);
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Preset de faixas LOD", EditorStyles.miniBoldLabel, GUILayout.Width(116));
        if (GUILayout.Button("Legado (5)", EditorStyles.miniButtonLeft))
        {
            Undo.RecordObject(_controller, "Preset LOD 5 faixas");
            _controller.LodSettings.ApplyPreset(GrassLodPreset.Legacy5Bands, _controller.DistanceFadeEnd);
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        }
        if (GUILayout.Button("Contínuo (7)", EditorStyles.miniButtonMid))
        {
            Undo.RecordObject(_controller, "Preset LOD 7 faixas");
            _controller.LodSettings.ApplyPreset(GrassLodPreset.ContinuousField7Bands, _controller.DistanceFadeEnd);
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        }
        if (GUILayout.Button("Exuberante (9)", EditorStyles.miniButtonRight))
        {
            Undo.RecordObject(_controller, "Preset LOD 9 faixas");
            _controller.LodSettings.ApplyPreset(GrassLodPreset.LushField9Bands, _controller.DistanceFadeEnd);
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        }
        EditorGUILayout.EndHorizontal();

        SerializedProperty lodProp = serializedObject.FindProperty("_lodSettings");
        EditorGUILayout.PropertyField(lodProp, new GUIContent("LOD de densidade, folhas e geometria"), true);

        SerializedProperty smoothProp = lodProp != null ? lodProp.FindPropertyRelative("_smoothLod") : null;
        if (smoothProp != null)
        {
            EditorGUILayout.Space(4);
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            EditorGUILayout.LabelField("LOD — Transições suaves (por raiz na GPU)", EditorStyles.boldLabel);
            EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_enabled"), new GUIContent("Enable Smooth LOD"));
            using (new EditorGUI.DisabledScope(!smoothProp.FindPropertyRelative("_enabled").boolValue))
            {
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_perRootDistance"), new GUIContent("Per Root Distance"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_deterministicDensityFade"), new GUIContent("Deterministic Density Fade"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_geometryMorphing"), new GUIContent("Geometry Morphing"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_continuousWidthCompensation"), new GUIContent("Continuous Width Compensation"));
                EditorGUILayout.Space(2);
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_transitionRatio"), new GUIContent("Transition Ratio"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_minimumTransitionWidth"), new GUIContent("Minimum Transition Width (m)"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_maximumTransitionWidth"), new GUIContent("Maximum Transition Width (m)"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_rootDistanceJitter"), new GUIContent("Root Distance Jitter"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_densityFadeSoftness"), new GUIContent("Density Fade Softness"));
                EditorGUILayout.PropertyField(smoothProp.FindPropertyRelative("_widthCompensationStrength"), new GUIContent("Width Compensation"));
            }
            EditorGUILayout.EndVertical();
        }
        if (_controller.RenderingMode == GrassRenderingMode.ChunkMeshes)
        {
            EditorGUILayout.HelpBox(
                "No modo ChunkMeshes (convencional), a mistura contínua de cor e o preenchimento fixo de raízes funcionam normalmente, " +
                "mas o LOD dinâmico de 7 faixas e o tratamento diferenciado de preenchimento no shader (UV2) são exclusivos do modo Instâncias indiretas.",
                MessageType.Info
            );
        }

        bool advOpen = !string.IsNullOrWhiteSpace(_searchQuery) || _foldDistanciaAvancado;
        bool nextAdv = EditorGUILayout.Foldout(advOpen, "Culling, métrica de distância, transição de cor e normais", true);
        if (string.IsNullOrWhiteSpace(_searchQuery) && nextAdv != _foldDistanciaAvancado)
        {
            _foldDistanciaAvancado = nextAdv;
            EditorPrefs.SetBool(PrefPrefix + "DistanciaAdv", _foldDistanciaAvancado);
        }

        if (advOpen)
        {
            EditorGUI.indentLevel++;
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_distanceMetric"), new GUIContent("Métrica de distância unificada", "Aplicada igualmente em Culling, Streaming, LOD, Fade geométrico e Cor (3D recomendado para câmeras elevadas)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_shouldUseDistanceCulling"), new GUIContent("Distance culling"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_shouldUseFrustumCulling"), new GUIContent("Frustum culling"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_frustumPadding"), new GUIContent("Margem do frustum (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_useGpuComputeCulling"), new GUIContent("GPU Compute Culling (experimental)", "Filtra bounds e compacta comandos indiretos na GPU sem readback para CPU; fallback automático se indisponível"));
            using (new EditorGUI.DisabledScope(!serializedObject.FindProperty("_useGpuComputeCulling").boolValue))
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_useGpuTerrainOcclusion"), new GUIContent("Oclusão por relevo na GPU (experimental)", "Descarta chunks completamente atrás de relevo/paredões usando o heightmap do terreno"));
            }
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_colorBlendStart"), new GUIContent("Início cor do solo (m)"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_colorBlendEnd"), new GUIContent("Fim cor do solo (m)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_distanceColorBlendStrength"), 0f, 1f, new GUIContent("Intensidade cor distante"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_rootNormalBlendStrength"), 0f, 1f, new GUIContent("Normais próximas (raiz)"));
            EditorGUILayout.Slider(serializedObject.FindProperty("_distanceNormalBlendStrength"), 0f, 1f, new GUIContent("Normais distantes"));
            EditorGUI.indentLevel--;
        }
    }

    private void DrawRangeStepButton(float rangeMeters)
    {
        if (GUILayout.Button($"{rangeMeters:F0} m", EditorStyles.miniButton))
        {
            Undo.RecordObject(_controller, $"Escalar alcance para {rangeMeters:F0} m");
            _controller.ScaleRangeToStep(rangeMeters);
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
            SceneView.RepaintAll();
        }
    }

    // =========================================================================
    // 5. Memória e streaming
    // =========================================================================
    private void DrawMemoriaStreamingSection()
    {
        // Ações explícitas e reversíveis entre Streaming (recomendado), Integral e Legado
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Modo rápido", EditorStyles.miniBoldLabel, GUILayout.Width(76));
        if (GUILayout.Button("Streaming 256 MiB", EditorStyles.miniButtonLeft))
        {
            Undo.RecordObject(_controller, "Ativar modo Streaming recomendado");
            _controller.ApplyRecommendedStreamingDefaults();
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        }
        if (GUILayout.Button("Integral", EditorStyles.miniButtonMid))
        {
            Undo.RecordObject(_controller, "Alternar para modo Integral");
            _controller.SwitchExecutionModeReversible(GrassRenderingMode.IndirectInstanced, enableStreaming: false);
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        }
        if (GUILayout.Button("Legado", EditorStyles.miniButtonRight))
        {
            Undo.RecordObject(_controller, "Alternar para modo Legado ChunkMeshes");
            _controller.SwitchExecutionModeReversible(GrassRenderingMode.ChunkMeshes, enableStreaming: false);
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
        }
        EditorGUILayout.EndHorizontal();

        SerializedProperty modeProp = serializedObject.FindProperty("_renderingMode");
        EditorGUILayout.PropertyField(modeProp, new GUIContent("Renderizador"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_memoryBudgetMiB"), new GUIContent("Orçamento máximo (MiB)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_chunkSize"), new GUIContent("Tamanho do chunk (m)"));

        bool isIndirect = modeProp.enumValueIndex == (int)GrassRenderingMode.IndirectInstanced;
        if (isIndirect)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_instanceFormat"), new GUIContent("Formato de instância"));
            GrassInstanceLayoutInfo layoutPreview = _controller.GetEffectiveInstanceLayoutPreview();
            EditorGUILayout.LabelField(layoutPreview.SelectionReason, EditorStyles.wordWrappedMiniLabel);

            SerializedProperty streamProp = serializedObject.FindProperty("_enableProximityStreaming");
            EditorGUILayout.PropertyField(streamProp, new GUIContent("Streaming por proximidade"));
            if (streamProp.boolValue)
            {
                EditorGUI.indentLevel++;
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_useAsyncBurstStreaming"), new GUIContent("Jobs + Burst assíncrono (Sprint 10)"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_streamingPreloadRadius"), new GUIContent("Pré-carga (m)"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_streamingUnloadRadius"), new GUIContent("Descarregamento (m)"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_streamingMaxBuildMsPerFrame"), new GUIContent("Limite CPU/frame (ms)"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("_streamingMaxUploadMiBPerFrame"), new GUIContent("Limite upload/frame (MiB)"));
                EditorGUILayout.Slider(serializedObject.FindProperty("_streamingLookAheadSeconds"), 0f, 2f, new GUIContent("Antecipação por velocidade (s)"));
                EditorGUILayout.Slider(serializedObject.FindProperty("_streamingRearCoverageRadius"), 0f, 40f, new GUIContent("Cobertura traseira 180° (m)"));
                EditorGUI.indentLevel--;
            }
        }
        else
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_maxVerticesPerChunk"), new GUIContent("Limite de vértices/chunk"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_markRuntimeMeshesNoLongerReadable"), new GUIContent("UploadMeshData(true) em runtime"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_autoGenerateChunkMeshesOnStart"), new GUIContent("Gerar em Play se vazio"));
            EditorGUILayout.LabelField("Streaming e formato de 16 B ficam disponíveis no modo Instâncias indiretas.", EditorStyles.miniLabel);
        }
    }

    // =========================================================================
    // 6. Mapas e materiais
    // =========================================================================
    private void DrawMapasMateriaisSection()
    {
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_terrainColorMapResolution"), new GUIContent("Resolução do Color Map"));
        int res = (int)_controller.ColorMapResolution;
        float memNoMips = TerrainColorMapGenerator.EstimateMemoryBytes(res, false) / (1024f * 1024f);
        EditorGUILayout.LabelField("Custo estimado (RGBA32)", $"{memNoMips:F0} MiB sem mipmaps", EditorStyles.miniLabel);

        EditorGUILayout.PropertyField(serializedObject.FindProperty("_terrainColorMap"), new GUIContent("Color Map do terreno"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_generateTerrainNormalMap"), new GUIContent("Gerar Normal Map"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_terrainNormalMap"), new GUIContent("Normal Map do terreno"));

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Gerar / atualizar mapas"))
        {
            _controller.GenerateTerrainColorMap();
            serializedObject.Update();
            SceneView.RepaintAll();
        }
        bool nextPreview = GUILayout.Toggle(_showColorMapPreview, "Miniatura", "Button", GUILayout.Width(80));
        if (nextPreview != _showColorMapPreview)
        {
            _showColorMapPreview = nextPreview;
            EditorPrefs.SetBool(PrefPrefix + "MapPreview", _showColorMapPreview);
        }
        EditorGUILayout.EndHorizontal();

        if (_showColorMapPreview && _controller.TerrainColorMap != null)
        {
            Rect r = GUILayoutUtility.GetRect(140f, 140f, GUILayout.ExpandWidth(true));
            float sz = Mathf.Min(r.width, 160f);
            EditorGUI.DrawPreviewTexture(new Rect(r.x + (r.width - sz) * 0.5f, r.y, sz, sz), _controller.TerrainColorMap, null, ScaleMode.ScaleToFit);
        }

        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("Mapa permanente de cobertura & material contínuo do Terrain", EditorStyles.miniBoldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_coverageMapResolution"), new GUIContent("Resolução da cobertura"));
        int covRes = (int)_controller.CoverageMapResolution;
        float covMiB = GrassCoverageMapGenerator.EstimateCoverageMapBytes(covRes) / (1024f * 1024f);
        EditorGUILayout.LabelField("Custo cobertura (RGBA32 linear)", $"{covMiB:F1} MiB sem mipmaps", EditorStyles.miniLabel);

        EditorGUILayout.PropertyField(serializedObject.FindProperty("_grassCoverageMap"), new GUIContent("Coverage Map (RGBA linear)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_grassMeanColorMap"), new GUIContent("Cor média vegetação (aux.)"));

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Gerar / atualizar cobertura"))
        {
            _controller.GenerateCoverageMap();
            serializedObject.Update();
            SceneView.RepaintAll();
        }
        if (GUILayout.Button("Só cor média", GUILayout.Width(96)))
        {
            _controller.RefreshCoverageMeanColorOnly();
            serializedObject.Update();
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        if (_showColorMapPreview && _controller.GrassCoverageMap != null)
        {
            Rect rCov = GUILayoutUtility.GetRect(120f, 120f, GUILayout.ExpandWidth(true));
            float sz = Mathf.Min(rCov.width, 140f);
            EditorGUI.DrawPreviewTexture(new Rect(rCov.x + (rCov.width - sz) * 0.5f, rCov.y, sz, sz), _controller.GrassCoverageMap, null, ScaleMode.ScaleToFit);
        }

        EditorGUILayout.Space(3);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_applyContinuousTerrainMaterial"), new GUIContent("Integração ativa no Terrain"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_originalTerrainMaterial"), new GUIContent("Material original (backup)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_continuousTerrainMaterial"), new GUIContent("Material contínuo URP"));

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Aplicar material contínuo no Terrain"))
        {
            Undo.RecordObject(_controller, "Aplicar material contínuo no Terrain");
            _controller.EnableContinuousTerrainMaterial();
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
            SceneView.RepaintAll();
        }
        if (GUILayout.Button("Restaurar original", GUILayout.Width(120)))
        {
            Undo.RecordObject(_controller, "Restaurar material original do Terrain");
            _controller.RestoreOriginalTerrainMaterial();
            EditorUtility.SetDirty(_controller);
            serializedObject.Update();
            SceneView.RepaintAll();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.Space(4);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_grassMaterial"), new GUIContent("Material convencional"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_indirectGrassMaterial"), new GUIContent("Material indireto (opcional)"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_interactionFadeMaterial"), new GUIContent("Material de dissipação"));
    }

    // =========================================================================
    // 7. Diagnóstico
    // =========================================================================
    private void DrawDiagnosticoSection()
    {
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_debugVisualizationMode"), new GUIContent("Visualização do shader", "Normal, Cor do terreno, Fade, Normais, Faixa de LOD, Preenchimento, Máscara, Cobertura ou Cor sem luz"));
        if (_controller.RenderingMode == GrassRenderingMode.ChunkMeshes)
        {
            EditorGUILayout.LabelField("Nota: visualizações de Faixa de LOD e isolamento de Preenchimento de raiz são específicas do renderizador Indireto.", EditorStyles.wordWrappedMiniLabel);
        }
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_showChunkBoundsGizmos"), new GUIContent("Gizmos de bounds dos chunks"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_showDistanceRangesGizmos"), new GUIContent("Gizmos de distâncias na Scene View"));

        GrassGenerationMetrics m = _controller.LastGenerationMetrics;
        GrassCullingStats c = _controller.CullingStats;

        EditorGUILayout.Space(4);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField($"Chunks (Grade / Res / Vis): {m.TotalChunks} / {c.ResidentChunks} / {c.VisibleChunks}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Tufos (Res / Des): {m.ResidentClumps:N0} / {m.DrawnClumps:N0}  •  Folhas (Pot / Res / Des): {m.PotentialBlades:N0} / {m.ResidentBlades:N0} / {m.DrawnBlades:N0}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Triângulos desenhados (est.): {m.EstimatedDrawnTriangles:N0}  •  Draw calls: {(_controller.IsIndirectActive ? _controller.IndirectRenderer.LastDrawCallCount : c.VisibleChunks)}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Próprio (est.): {m.TotalOwnGeometryAndBuffersMiB:F2} MiB | GPU Cap/Uso: {m.InstanceBufferCapacityMiB:F2}/{m.InstanceBufferUsedMiB:F2} MiB | Table: {m.ChunkTransformTableMiB:F3} MiB", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Texturas (sep.): {m.TextureMapsMemoryMiB:F2} MiB (Cob: {m.CoverageMapMemoryMiB:F2} | Média: {m.MeanColorMapMemoryMiB:F2}) | LUT: {m.PaletteLutMemoryMiB:F4} MiB", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Meshes ref. únicas: {m.UniqueReferenceMeshCount} | LODs adiados: {m.DeferredLodUpgrades} | Pico: {m.PeakGenerationMemoryMiB:F2} MiB | Tempo: {m.LastGenerationTimeMs:F1} ms", EditorStyles.miniLabel);

            if (m.IsStreamingEnabled && _controller.StreamingManager.IsInitialized)
            {
                GrassStreamingTimingStats st = _controller.StreamingManager.LastFrameTimings;
                EditorGUILayout.LabelField($"Streaming: {st.TotalMs:F2} ms (Evict {st.EvictionMs:F2} | Query {st.SpatialQueryMs:F2} | Sample {st.SamplingMs:F2} | Pack {st.PackingMs:F2} | GPU {st.GpuUploadMs:F2} | Over {st.OverBudgetMs:F2})", EditorStyles.miniLabel);
                EditorGUILayout.LabelField($"Subcélulas 4m/8m: {m.ActiveNearSubcell4mCount}/{m.ActiveNearSubcell8mCount} | Candidatos: {m.LastFrameCandidatesEvaluated:N0} | Comandos: {m.LastFrameCommandCount} | Frag: {m.PoolFragmentationRatio * 100f:F1}% | Vazios meio: {m.MiddleEmptyBlockCount}", EditorStyles.miniLabel);
                if (m.TimeToFirstCoverageMs > 0f)
                {
                    EditorGUILayout.LabelField($"Recuperação teleporte: 1ª cobertura {m.TimeToFirstCoverageMs:F1} ms · Qualidade máxima {m.TimeToFullQualityMs:F1} ms", EditorStyles.miniLabel);
                }
            }
        }

        if (GUILayout.Button("Copiar relatório completo"))
        {
            string report = _controller.BuildDiagnosticReport();
            EditorGUIUtility.systemCopyBuffer = report;
            Debug.Log(report);
        }

        // Sprint 13: diagnóstico ao vivo de interação, regiões (tiles) afetadas e preview do mapa GPU
        EditorGUILayout.Space(4);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Diagnóstico de Interação e Rastros (GPU)", EditorStyles.miniBoldLabel);
            GrassTrailMapSystem tm = _controller.TrailMapSystem;
            GrassIndirectRenderer ir = _controller.IndirectRenderer;
            EditorGUILayout.LabelField(
                $"Objetos: {GrassInteractionManager.RegisteredCount} registrados · {_controller.ActiveComputeInteractorCount} compute (≤128) · {_controller.ActiveInteractorCount} contato 3D (≤16)",
                EditorStyles.miniLabel);
            if (ir != null && _controller.IsIndirectActive)
            {
                string chkStr = ir.LastInteractionAffectedChunkCountValid ? ir.LastInteractionAffectedChunkCount.ToString() : "N/A";
                EditorGUILayout.LabelField(
                    $"Regiões render: {chkStr} chunks · {ir.LastInteractionAffectedSliceCount} slices · {ir.LastInteractionBucketCount}/{ir.LastTotalActiveBucketCount} buckets ({ir.LastInteractionVegetationPercent:F1}% veg.)",
                    EditorStyles.miniLabel);
            }
            if (tm != null && tm.IsInitialized)
            {
                EditorGUILayout.LabelField(
                    $"Tiles GPU: {tm.ActiveTileCount}/{GrassTrailMapSystem.TotalTileCount} ativos ({tm.ActiveContactTileCount} contato · {tm.ActiveRecoveryTileCount} recup.) · Área: {tm.ActiveTrailAreaM2:F0} m²",
                    EditorStyles.miniLabel);
                EditorGUILayout.LabelField(
                    $"Mapa GPU: {tm.Resolution}×{tm.Resolution} ({tm.WorldSizeMeters:F0} m) · Texturas: {tm.EstimatedTrailMapTexturesBytes / (1024f * 1024f):F2} MiB · Buffers: {tm.EstimatedGpuBuffersBytes / 1024f:F1} KiB · Passos: {tm.StepCount}",
                    EditorStyles.miniLabel);
                if (tm.CurrentTrailTexture != null)
                {
                    Rect previewRect = GUILayoutUtility.GetRect(128f, 128f, GUILayout.ExpandWidth(false));
                    EditorGUI.DrawPreviewTexture(previewRect, tm.CurrentTrailTexture, null, ScaleMode.ScaleToFit);
                }
            }
            else
            {
                EditorGUILayout.LabelField("Mapa de interação GPU: inativo (aguardando Play Mode ou interação).", EditorStyles.miniLabel);
            }
        }
    }

    // =========================================================================
    // Resumos curtos das seções recolhidas
    // =========================================================================
    private string BuildCampoSummary()
    {
        int species = _controller.BladeTypesList != null ? _controller.BladeTypesList.Count : 0;
        string dist = _controller.DistributionMode == GrassDistributionMode.Clumps
            ? $"Tufos · {_controller.TargetBladesPerSquareMeter:F0}/m²"
            : "Legado";
        return $"{species} esp. · {dist}";
    }

    private string BuildAparenciaSummary()
    {
        return _controller.ColorSourceMode.ToString();
    }

    private string BuildMovimentoSummary()
    {
        bool wind = serializedObject.FindProperty("_isWindEnabled").boolValue;
        bool inter = serializedObject.FindProperty("_canInteract").boolValue;
        if (wind && inter) return "Vento + interação";
        if (wind) return "Vento ativo";
        if (inter) return "Interação ativa";
        return "Desativado";
    }

    private string BuildDistanciaSummary()
    {
        return $"Até {_controller.MaxRenderDistance:F0} m" + (_controller.LodSettings.Enabled ? " · LOD" : "");
    }

    private string BuildMemoriaSummary()
    {
        string fmt = _controller.RenderingMode == GrassRenderingMode.IndirectInstanced
            ? (_controller.InstanceFormat == GrassInstanceFormat.Compact16Bytes ? "16 B" : "32 B")
            : "Mesh";
        return $"{fmt} · {_controller.MemoryBudgetMiB:F0} MiB";
    }

    private string BuildMapasSummary()
    {
        if (_controller.TerrainColorMap != null && _controller.TerrainNormalMap != null) return "Cor e normais";
        if (_controller.TerrainColorMap != null) return "Apenas cor";
        return "Sem mapas";
    }

    private string BuildDiagnosticoSummary()
    {
        if (_controller.LastGenerationMetrics.BudgetExceeded || _controller.HasLegacyMeshesWithoutUV1 || _controller.HasColorMapMismatch) return "Com alertas";
        return "Sem alertas";
    }

    // =========================================================================
    // Gizmos na Scene View
    // =========================================================================
    private void OnSceneGUI()
    {
        if (_controller == null || !_controller.ShowDistanceRangesGizmos)
            return;

        Camera referenceCamera = Application.isPlaying && Camera.main != null
            ? Camera.main
            : (Camera.main != null ? Camera.main : SceneView.lastActiveSceneView?.camera);

        if (referenceCamera == null)
            return;

        Vector3 center = referenceCamera.transform.position;
        Terrain terrain = _controller.TerrainInstance;
        if (terrain != null && terrain.terrainData != null)
        {
            center.y = terrain.SampleHeight(center) + terrain.GetPosition().y + 0.25f;
        }

        DrawRangeDisc(center, _controller.ColorBlendStart, new Color(0.2f, 0.85f, 1f, 0.85f), $"Cor ({_controller.ColorBlendStart:F0} m)");
        DrawRangeDisc(center, _controller.DistanceFadeStart, new Color(1f, 0.9f, 0.2f, 0.85f), $"Fade ({_controller.DistanceFadeStart:F0} m)");
        DrawRangeDisc(center, _controller.DistanceFadeEnd, new Color(1f, 0.5f, 0.15f, 0.9f), $"Fim ({_controller.DistanceFadeEnd:F0} m)");
        DrawRangeDisc(center, _controller.MaxRenderDistance, new Color(1f, 0.2f, 0.2f, 0.95f), $"Culling ({_controller.MaxRenderDistance:F0} m)");

        if (_controller.RenderingMode == GrassRenderingMode.IndirectInstanced && _controller.EnableProximityStreaming)
        {
            DrawRangeDisc(center, _controller.StreamingPreloadRadius, new Color(0.45f, 1f, 0.55f, 0.7f), $"Preload ({_controller.StreamingPreloadRadius:F0} m)");
            DrawRangeDisc(center, _controller.StreamingUnloadRadius, new Color(0.75f, 0.45f, 1f, 0.65f), $"Unload ({_controller.StreamingUnloadRadius:F0} m)");
        }
    }

    private static void DrawRangeDisc(Vector3 center, float radius, Color color, string label)
    {
        if (radius <= 0.1f) return;
        Handles.color = color;
        Handles.DrawWireDisc(center, Vector3.up, radius);
        Handles.Label(center + Vector3.forward * radius + Vector3.up * 0.5f, label);
    }
}
