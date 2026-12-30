using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// Exporta todas as evidências de aceite da Sprint 06 (#9 · Aplicar curvatura e torção):
/// 1. Comparativo lado a lado de folhas Reta vs. Curva vs. Curva + Torcida (com iluminação direcional evidenciando normais);
/// 2. Sequência visual 2×2 em GPU real (GrassIndirectURP): Repouso (Fade OFF) | Vento (Fade OFF) | Interação (Fade OFF) | Vento+Interação+Fade ON;
/// 3. Captura panorâmica Full HD (1920×1080) da cena CampoMultibioma.unity com curvatura, torção e rigidez por espécie;
/// 4. Relatório geométrico de raiz fixa, normais unitárias/ortogonais, 0 inversões de face, UV/gradiente nos LODs 0/1/2 e bounds.
/// </summary>
public static class Sprint06ValidationExporter
{
    [MenuItem("Tools/Grass Validation/Export Sprint 06 Evidence")]
    public static void ExportSprint06Evidence()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "docs", "validacao", "sprint-06"));
        Directory.CreateDirectory(outDir);

        // Reconstrói CampoMultibioma com os parâmetros artísticos de curvatura, torção e rigidez por espécie
        CampoMultibiomaSceneBuilder.BuildCampoMultibiomaScene();

        ExportGeometryMetricsReport(outDir);
        ExportStraightCurvedTwistedComparison(outDir);
        ExportWindInteractionFadeSequence(outDir);
        ExportCampoMultibiomaFullHD(outDir);

        Debug.Log($"[Sprint06ValidationExporter] Evidências da Sprint 06 exportadas em {outDir}.");
    }

    private static void ExportGeometryMetricsReport(string outDir)
    {
        List<BladeType> species = CampoMultibiomaSceneBuilder.CreateFourDistinctBiomeSpecies();
        CultureInfo pt = CultureInfo.GetCultureInfo("pt-BR");
        StringBuilder md = new StringBuilder();
        md.AppendLine("# Relatório Geométrico de Curvatura e Torção — Sprint 06");
        md.AppendLine();
        md.AppendLine("- Verificação analítica via `GrassBladeDeformationUtility.EvaluateSectionDeformation` (espelho exato de `GrassIndirectURP.shader`) + validação de malhas `LOD 0`, `LOD 1` e `LOD 2` (`BuildSharedLodReferenceMesh`).");
        md.AppendLine();
        md.AppendLine("| Espécie | Curvatura | Torção máx. | Rigidez | LOD | Desloc. Raiz (m) | Norma `|N|` | Máx. `|dot(N,T)|` | Inversões de face | UV/Grad. preservados | Expansão Bounds XZ |");
        md.AppendLine("|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|");

        for (int i = 0; i < species.Count; i++)
        {
            BladeType sp = species[i];
            float curv = sp.ClumpSettings.BladeCurvature;
            float twist = sp.ClumpSettings.MaxTwistDegrees;
            float stiff = sp.ClumpSettings.Stiffness;

            for (int tier = 0; tier <= 2; tier++)
            {
                Mesh straightM = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, geometryTier: tier, clumpBladeCount: 1, bakedCurvatureStrength: 0f, bakedSignedTwistDegrees: 0f);
                Mesh deformedM = GrassMeshBuilder.BuildSharedLodReferenceMesh(sp, geometryTier: tier, clumpBladeCount: 1, bakedCurvatureStrength: curv, bakedSignedTwistDegrees: twist);
                try
                {
                    Vector3[] sVerts = straightM.vertices;
                    Vector3[] dVerts = deformedM.vertices;
                    Vector2[] sUv = straightM.uv;
                    Vector2[] dUv = deformedM.uv;
                    Color[] sCol = straightM.colors;
                    Color[] dCol = deformedM.colors;
                    int[] tris = deformedM.triangles;

                    // 1. Erro na raiz (vértices com UV0.y == 0)
                    float maxRootErr = 0f;
                    bool uvGradMatch = sUv.Length == dUv.Length && sCol.Length == dCol.Length;
                    for (int v = 0; v < dVerts.Length; v++)
                    {
                        if (dUv[v].y <= 1e-4f)
                            maxRootErr = Mathf.Max(maxRootErr, Vector3.Distance(sVerts[v], dVerts[v]));
                        if (uvGradMatch)
                        {
                            if (Vector2.Distance(sUv[v], dUv[v]) > 1e-5f || Mathf.Abs(sCol[v].a - dCol[v].a) > 1e-5f)
                                uvGradMatch = false;
                        }
                    }

                    // 2. Validação analítica das normais e inversões de face
                    bool isSeg = GrassMeshBuilder.ResolveSegmentsForGeometryTier(sp, tier) > 0;
                    float minNormLen = 1f, maxNormLen = 1f, maxDotNT = 0f;
                    for (int step = 0; step <= 8; step++)
                    {
                        float t = step / 8f;
                        GrassBladeDeformationUtility.EvaluateSectionDeformation(
                            new Vector3(0f, sp.BladeSize.y * t, 0f),
                            new Vector3(sp.BladeSize.x * 0.5f * (1f - t), 0f, 0f),
                            Vector3.up, Vector3.forward, Vector3.back,
                            t, sp.BladeSize.y, isSeg, curv, twist,
                            out _, out Vector3 n, out Vector3 tan);
                        float len = n.magnitude;
                        minNormLen = Mathf.Min(minNormLen, len);
                        maxNormLen = Mathf.Max(maxNormLen, len);
                        maxDotNT = Mathf.Max(maxDotNT, Mathf.Abs(Vector3.Dot(n, tan)));
                    }

                    int inversions = 0;
                    for (int tIdx = 0; tIdx < tris.Length; tIdx += 3)
                    {
                        Vector3 a = dVerts[tris[tIdx]];
                        Vector3 b = dVerts[tris[tIdx + 1]];
                        Vector3 c = dVerts[tris[tIdx + 2]];
                        Vector3 triN = Vector3.Cross(b - a, c - a);
                        if (triN.sqrMagnitude <= 1e-12f)
                        {
                            inversions++;
                            continue;
                        }
                        float avgT = Mathf.Clamp01((dUv[tris[tIdx]].y + dUv[tris[tIdx + 1]].y + dUv[tris[tIdx + 2]].y) / 3f);
                        GrassBladeDeformationUtility.EvaluateSectionDeformation(
                            new Vector3(0f, sp.BladeSize.y * avgT, 0f), Vector3.zero,
                            Vector3.up, Vector3.forward, Vector3.back,
                            avgT, sp.BladeSize.y, isSeg, curv, twist,
                            out _, out Vector3 expectedN, out _);
                        // Transforma expectedN pela rotação local da folha 0 do tufo
                        Quaternion rot0 = GrassDistributionSampler.ComputeClumpBladeLayouts(sp.ClumpSettings, 0, 1)[0].LocalRotation;
                        Vector3 worldExpectedN = rot0 * expectedN;
                        if (Vector3.Dot(triN.normalized, worldExpectedN) <= 0f)
                            inversions++;
                    }

                    float straightXZ = new Vector2(straightM.bounds.size.x, straightM.bounds.size.z).magnitude;
                    float deformedXZ = new Vector2(deformedM.bounds.size.x, deformedM.bounds.size.z).magnitude;
                    float expandDelta = deformedXZ - straightXZ;

                    md.AppendLine(
                        $"| {sp.Name} | `{curv.ToString("F2", pt)}` | `{twist.ToString("F0", pt)}°` | `{stiff.ToString("F2", pt)}` | LOD {tier} | `{maxRootErr.ToString("F4", pt)}` | `{((minNormLen + maxNormLen) * 0.5f).ToString("F4", pt)}` | `{maxDotNT.ToString("F5", pt)}` | **{inversions}** | {(uvGradMatch ? "✅ 100%" : "❌")} | `{(expandDelta >= 0f ? "+" : "")}{expandDelta.ToString("F3", pt)} m` |");
                }
                finally
                {
                    Object.DestroyImmediate(straightM);
                    Object.DestroyImmediate(deformedM);
                }
            }
        }

        File.WriteAllText(Path.Combine(outDir, "geometry-twist-metrics.md"), md.ToString(), Encoding.UTF8);
    }

    private static void ExportStraightCurvedTwistedComparison(string outDir)
    {
        // Compara o mesmo perfil de 3 segmentos (Capim Alto): Reta (0/0°) | Curva (0.50/0°) | Curva + Torcida (0.50/55°)
        BladeType tall = CampoMultibiomaSceneBuilder.CreateFourDistinctBiomeSpecies()[1];
        GameObject stage = new GameObject("__Sprint06_CompareStage");
        List<Object> assets = new List<Object>();
        RenderTexture rt = null;
        Texture2D tex = null;

        try
        {
            Shader litShader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            Material floorMat = new Material(litShader) { color = new Color(0.16f, 0.17f, 0.18f, 1f) };
            assets.Add(floorMat);

            GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            floor.transform.SetParent(stage.transform, false);
            floor.transform.position = new Vector3(0f, -0.025f, 0f);
            floor.transform.localScale = new Vector3(5f, 0.05f, 2f);
            floor.GetComponent<Renderer>().sharedMaterial = floorMat;

            GameObject lightGo = new GameObject("__StudioKeyLight");
            lightGo.transform.SetParent(stage.transform, false);
            lightGo.transform.rotation = Quaternion.Euler(32f, -45f, 0f);
            Light keyLight = lightGo.AddComponent<Light>();
            keyLight.type = LightType.Directional;
            keyLight.intensity = 2.0f;
            keyLight.color = new Color(1f, 0.96f, 0.88f);

            float[] curvs = { 0f, 0.52f, 0.52f };
            float[] twists = { 0f, 0f, 65f };
            float[] xs = { -1.05f, 0f, 1.05f };
            Color[] tints =
            {
                new Color(0.32f, 0.55f, 0.24f),
                new Color(0.38f, 0.62f, 0.24f),
                new Color(0.46f, 0.68f, 0.26f)
            };

            for (int i = 0; i < 3; i++)
            {
                Mesh m = GrassMeshBuilder.BuildSharedLodReferenceMesh(
                    tall, geometryTier: 0, clumpBladeCount: 5, variantSeed: 2027,
                    meshName: $"Sprint06_Compare_{i}",
                    bakedCurvatureStrength: curvs[i],
                    bakedSignedTwistDegrees: twists[i]
                );
                assets.Add(m);

                Material mat = new Material(litShader) { color = tints[i] };
                mat.SetFloat("_Cull", (float)CullMode.Off);
                mat.SetFloat("_Smoothness", 0.35f);
                assets.Add(mat);

                GameObject go = new GameObject($"Tuft_{i}");
                go.transform.SetParent(stage.transform, false);
                go.transform.position = new Vector3(xs[i], 0f, 0f);
                go.transform.rotation = Quaternion.Euler(0f, 22f, 0f);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                go.AddComponent<MeshRenderer>().sharedMaterial = mat;
            }

            GameObject camGo = new GameObject("__CompareCam");
            camGo.transform.SetParent(stage.transform, false);
            camGo.transform.position = new Vector3(0f, 0.68f, -2.9f);
            camGo.transform.LookAt(new Vector3(0f, 0.55f, 0f));
            Camera cam = camGo.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 0.72f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.10f, 0.11f, 0.13f, 1f);
            camGo.AddComponent<UniversalAdditionalCameraData>();

            const int w = 1200;
            const int h = 420;
            rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.targetTexture = rt;
            cam.Render();

            RenderTexture prev = RenderTexture.active;
            RenderTexture.active = rt;
            tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply(false, false);
            RenderTexture.active = prev;

            File.WriteAllBytes(Path.Combine(outDir, "straight-vs-curved-vs-twisted-profiles.png"), tex.EncodeToPNG());
        }
        finally
        {
            if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            if (tex != null) Object.DestroyImmediate(tex);
            for (int i = 0; i < assets.Count; i++) if (assets[i] != null) Object.DestroyImmediate(assets[i]);
            Object.DestroyImmediate(stage);
        }
    }

    private static void ExportWindInteractionFadeSequence(string outDir)
    {
        EditorSceneManager.OpenScene(CampoMultibiomaSceneBuilder.ScenePath, OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Camera cam = Camera.main;
        if (ctrl == null || cam == null)
            return;

        // Posiciona câmera perto da transição Prado Largo + Capim Alto para ver curvatura, torção, vento, interação e fade
        Vector3 savedPos = cam.transform.position;
        Quaternion savedRot = cam.transform.rotation;
        Terrain terrain = ctrl.TerrainInstance;
        float groundY = terrain.SampleHeight(new Vector3(84f, 0f, 76f));
        cam.transform.position = new Vector3(84f, groundY + 2.6f, 68f);
        cam.transform.LookAt(new Vector3(84f, groundY + 0.6f, 88f));

        GameObject interactor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        interactor.name = "__Sprint06_Interactor";
        interactor.transform.position = new Vector3(84f, terrain.SampleHeight(new Vector3(84f, 0f, 76f)) + 0.65f, 76f);
        interactor.transform.localScale = Vector3.one * 1.1f;
        interactor.SetActive(false);

        const int pw = 640;
        const int ph = 360;
        RenderTexture rt = new RenderTexture(pw, ph, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Texture2D[] panels = new Texture2D[4];
        Texture2D grid = new Texture2D(pw * 2 + 4, ph * 2 + 4, TextureFormat.RGB24, false);
        RenderTexture prev = RenderTexture.active;

        try
        {
            ctrl.GenerateGrass();
            DrainStreaming(ctrl, cam.transform.position, 100);

            var updateMethod = typeof(GrassGenerationController).GetMethod("Update",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            SerializedObject so = new SerializedObject(ctrl);

            void CapturePanel(int idx, bool windOn, float windStr, bool interactOn, bool fadeOn, float fadeStart, float fadeEnd)
            {
                interactor.SetActive(interactOn);
                so.Update();
                so.FindProperty("_isWindEnabled").boolValue = windOn;
                so.FindProperty("_windStrength").floatValue = windStr;
                so.FindProperty("_canInteract").boolValue = interactOn;
                so.FindProperty("_playerTransform").objectReferenceValue = interactOn ? interactor.transform : null;
                so.FindProperty("_interactionRadius").floatValue = 3.5f;
                so.FindProperty("_interactionStrength").floatValue = 1.6f;
                so.FindProperty("_isDistanceFadeEnabled").boolValue = fadeOn;
                so.FindProperty("_distanceFadeStart").floatValue = fadeStart;
                so.FindProperty("_distanceFadeEnd").floatValue = fadeEnd;
                so.ApplyModifiedPropertiesWithoutUndo();
                ctrl.SyncShaderProperties();

                // Injeta fase de vento visível no material indireto quando vento está ligado
                if (windOn && ctrl.IndirectRenderer?.IndirectMaterial != null)
                {
                    ctrl.IndirectRenderer.IndirectMaterial.SetVector("_WindParams", new Vector4(0.85f, 1.4f, 0.52f, 2.35f));
                }

                updateMethod?.Invoke(ctrl, null);
                cam.targetTexture = rt;
                cam.Render();

                RenderTexture.active = rt;
                panels[idx] = new Texture2D(pw, ph, TextureFormat.RGB24, false);
                panels[idx].ReadPixels(new Rect(0, 0, pw, ph), 0, 0);
                panels[idx].Apply(false, false);
                RenderTexture.active = prev;
                cam.targetTexture = null;
            }

            // 4 painéis: (0) Repouso · Fade OFF | (1) Vento · Fade OFF | (2) Interação · Fade OFF | (3) Vento+Interação+Fade ON (12..26 m)
            CapturePanel(0, windOn: false, windStr: 0f, interactOn: false, fadeOn: false, fadeStart: 168f, fadeEnd: 200f);
            CapturePanel(1, windOn: true, windStr: 1.8f, interactOn: false, fadeOn: false, fadeStart: 168f, fadeEnd: 200f);
            CapturePanel(2, windOn: false, windStr: 0f, interactOn: true, fadeOn: false, fadeStart: 168f, fadeEnd: 200f);
            CapturePanel(3, windOn: true, windStr: 1.8f, interactOn: true, fadeOn: true, fadeStart: 12f, fadeEnd: 26f);

            Color32[] bg = new Color32[grid.width * grid.height];
            for (int i = 0; i < bg.Length; i++) bg[i] = new Color32(20, 20, 22, 255);
            grid.SetPixels32(bg);
            // Linha superior: (0) esq, (1) dir | Linha inferior: (2) esq, (3) dir
            grid.SetPixels(0, ph + 4, pw, ph, panels[0].GetPixels());
            grid.SetPixels(pw + 4, ph + 4, pw, ph, panels[1].GetPixels());
            grid.SetPixels(0, 0, pw, ph, panels[2].GetPixels());
            grid.SetPixels(pw + 4, 0, pw, ph, panels[3].GetPixels());
            grid.Apply(false, false);

            File.WriteAllBytes(Path.Combine(outDir, "wind-interaction-fade-sequence.png"), grid.EncodeToPNG());
        }
        finally
        {
            ctrl.ClearOldGrass();
            cam.transform.position = savedPos;
            cam.transform.rotation = savedRot;
            cam.targetTexture = null;
            RenderTexture.active = prev;
            Object.DestroyImmediate(interactor);
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(grid);
            for (int i = 0; i < panels.Length; i++) if (panels[i] != null) Object.DestroyImmediate(panels[i]);
        }
    }

    private static void ExportCampoMultibiomaFullHD(string outDir)
    {
        EditorSceneManager.OpenScene(CampoMultibiomaSceneBuilder.ScenePath, OpenSceneMode.Single);
        GrassGenerationController ctrl = Object.FindFirstObjectByType<GrassGenerationController>();
        Camera cam = Camera.main;
        if (ctrl == null || cam == null)
            return;

        const int w = 1920;
        const int h = 1080;
        RenderTexture rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        Texture2D tex = new Texture2D(w, h, TextureFormat.RGB24, false);
        RenderTexture prev = RenderTexture.active;

        try
        {
            ctrl.GenerateGrass();
            DrainStreaming(ctrl, cam.transform.position, 140);

            var updateMethod = typeof(GrassGenerationController).GetMethod("Update",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            updateMethod?.Invoke(ctrl, null);

            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply(false, false);
            RenderTexture.active = prev;
            cam.targetTexture = null;

            File.WriteAllBytes(Path.Combine(outDir, "campo-multibioma-sprint06.png"), tex.EncodeToPNG());
            Debug.Log($"[Sprint06ValidationExporter] Panorâmica Full HD (1920×1080) salva (residentes={ctrl.IndirectRenderer?.ResidentInstanceCount ?? 0:N0}, desenhadas={ctrl.IndirectRenderer?.LastDrawnBladesCount ?? 0:N0}).");
        }
        finally
        {
            ctrl.ClearOldGrass();
            cam.targetTexture = null;
            RenderTexture.active = prev;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
        }
    }

    private static void DrainStreaming(GrassGenerationController ctrl, Vector3 camPos, int maxSteps)
    {
        for (int step = 0; step < maxSteps; step++)
        {
            if (ctrl.StreamingManager == null || !ctrl.StreamingManager.IsInitialized)
                break;

            ctrl.StreamingManager.UpdateStreaming(
                camPos,
                ctrl.MaxRenderDistance,
                ctrl.StreamingPreloadRadius,
                ctrl.StreamingUnloadRadius,
                maxBuildMsPerFrame: 50f,
                maxUploadBytesPerFrame: 16L * 1024L * 1024L,
                terrainNormalBlend: 0.7f,
                hasBakedTerrainColor: false,
                lodSettings: ctrl.LodSettings,
                distanceMetric: ctrl.DistanceMetric,
                enableNearSubcells: true,
                nearSubcell4mRadius: 15f,
                nearSubcell8mRadius: 40f
            );
            if (ctrl.StreamingManager.PendingRequestCount == 0 && step > 10)
                break;
        }
    }
}
