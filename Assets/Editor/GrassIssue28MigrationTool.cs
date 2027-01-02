using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ferramenta reproduzível da Issue #28:
/// 1) Captura referência visual e métricas de geração da SampleScene em ChunkMeshes (antes da migração).
/// 2) Preserva o cenário legado em Assets/Scenes/Tests/ChunkMeshesCompatibility.unity (sem malhas serializadas).
/// 3) Migra Assets/Scenes/SampleScene.unity para IndirectInstanced + Streaming Async Burst preservando câmera, terreno e identidade visual.
/// 4) Captura comparativos visuais (câmera autoral e X > 448 m) após a migração.
/// </summary>
public static class GrassIssue28MigrationTool
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string CompatScenePath = "Assets/Scenes/Tests/ChunkMeshesCompatibility.unity";
    private const string OutputDirRel = "docs/validacao/issue-28";

    public static void RunAllStepsInBatch()
    {
        CaptureBeforeReference();
        CreateCompatibilitySceneAndMigrateSampleScene();
        CaptureAfterComparison();
        GrassDevBuildRunner.BuildAllScenesFullHDDevBuild();
    }

    [MenuItem("Tools/Grass Validation/Issue #28 - 1. Capture ChunkMeshes Reference (Before)")]
    public static void CaptureBeforeReference()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputDirRel));
        Directory.CreateDirectory(outDir);

        string sourcePath = SampleScenePath;
        Scene scene = EditorSceneManager.OpenScene(sourcePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("[Issue28] Falha ao abrir SampleScene.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        bool compatExists = File.Exists(Path.GetFullPath(CompatScenePath));
        if (ctrl != null)
        {
            string resolvedBefore = ResolveCaptureScenePath(isBeforeCapture: true, ctrl.RenderingMode, compatExists);
            if (ctrl.RenderingMode != GrassRenderingMode.ChunkMeshes && !compatExists)
            {
                Debug.LogError($"[Issue28] SampleScene já está em {ctrl.RenderingMode} e {CompatScenePath} está ausente; impossível capturar referência legada ChunkMeshes.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            if (!string.Equals(resolvedBefore, sourcePath, StringComparison.OrdinalIgnoreCase))
            {
                sourcePath = resolvedBefore;
                scene = EditorSceneManager.OpenScene(sourcePath, OpenSceneMode.Single);
                ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
                Debug.Log($"[Issue28] SampleScene já migrada; usando {sourcePath} como referência ChunkMeshes.");
            }
        }
        Terrain terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
        Camera cam = Camera.main;
        if (ctrl == null || terrain == null || cam == null)
        {
            Debug.LogError("[Issue28] Componentes essenciais ausentes em SampleScene.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        Vector3 origPos = cam.transform.position;
        Quaternion origRot = cam.transform.rotation;

        try
        {
            ctrl.SetReferenceCamera(cam);
            ctrl.GenerateGrass();
            GrassGenerationMetrics m = ctrl.LastGenerationMetrics;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"Mode={ctrl.RenderingMode}");
            sb.AppendLine($"Streaming={ctrl.EnableProximityStreaming}");
            sb.AppendLine($"ChunkSize={new SerializedObject(ctrl).FindProperty("_chunkSize").intValue}");
            sb.AppendLine($"MemoryBudgetMiB={ctrl.MemoryBudgetMiB}");
            sb.AppendLine($"LastGenerationTimeMs={m.LastGenerationTimeMs:F1}");
            sb.AppendLine($"TotalChunks={m.TotalChunks}");
            sb.AppendLine($"TotalBlades={m.TotalBlades}");
            sb.AppendLine($"OwnMiB={m.TotalOwnGeometryAndBuffersMiB:F2}");
            sb.AppendLine($"GenerationAbortedByBudget={m.GenerationAbortedByBudget}");
            sb.AppendLine($"AbortReason={m.AbortReason}");
            sb.AppendLine($"DefaultCamPos={origPos}");
            sb.AppendLine($"DefaultCamRot={origRot.eulerAngles}");
            File.WriteAllText(Path.Combine(outDir, "before-chunkmeshes-generation.txt"), sb.ToString(), Encoding.UTF8);

            // 1) Câmera autoral da SampleScene
            cam.transform.position = origPos;
            cam.transform.rotation = origRot;
            ctrl.SyncShaderProperties();
            InvokeControllerUpdate(ctrl);
            RenderToPng(cam, Path.Combine(outDir, "before-camera-default.png"), 1280, 720);

            // 2) Região além de X = 448 m (onde ChunkMeshes aborta por orçamento de 4.096 MiB)
            float gy = terrain.SampleHeight(new Vector3(520f, 0f, 250f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(520f, gy + 8f, 250f);
            cam.transform.LookAt(new Vector3(570f, gy, 250f));
            ctrl.SyncShaderProperties();
            InvokeControllerUpdate(ctrl);
            RenderToPng(cam, Path.Combine(outDir, "before-beyond-448m.png"), 1280, 720);

            Debug.Log($"[Issue28] Referência ANTES capturada: genMs={m.LastGenerationTimeMs:F1}, chunks={m.TotalChunks}, blades={m.TotalBlades}, ownMiB={m.TotalOwnGeometryAndBuffersMiB:F2}, aborted={m.GenerationAbortedByBudget} ({m.AbortReason})");
        }
        finally
        {
            cam.transform.position = origPos;
            cam.transform.rotation = origRot;
            ctrl.ClearOldGrass();
        }
    }

    /// <summary>
    /// Resolve qual cena cada etapa de captura deve abrir:
    /// - Before: usa ChunkMeshesCompatibility.unity se SampleScene já foi migrada e a cena legada existir.
    /// - After: usa SEMPRE SampleScene.unity (nunca volta para ChunkMeshesCompatibility.unity).
    /// </summary>
    public static string ResolveCaptureScenePath(bool isBeforeCapture, GrassRenderingMode sampleMode, bool compatSceneExists)
    {
        if (isBeforeCapture && sampleMode != GrassRenderingMode.ChunkMeshes && compatSceneExists)
            return CompatScenePath;
        return SampleScenePath;
    }

    /// <summary>
    /// Proteção de idempotência: só permite criar a cópia de compatibilidade se o arquivo ainda não existir
    /// e a cena de origem ainda estiver no modo legado ChunkMeshes.
    /// </summary>
    public static bool CanCreateCompatibilityCopy(bool compatSceneAlreadyExists, GrassRenderingMode sourceRenderingMode)
    {
        return !compatSceneAlreadyExists && sourceRenderingMode == GrassRenderingMode.ChunkMeshes;
    }

    [MenuItem("Tools/Grass Validation/Issue #28 - 2. Create Compatibility Scene & Migrate SampleScene")]
    public static void CreateCompatibilitySceneAndMigrateSampleScene()
    {
        Scene scene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("[Issue28] Falha ao abrir SampleScene.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        if (ctrl == null)
        {
            Debug.LogError("[Issue28] GrassGenerationController ausente.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        // 1. Garante cena limpa (sem malhas serializadas) e só salva ChunkMeshesCompatibility.unity
        //    se ela ainda não existir E a cena de origem ainda estiver em ChunkMeshes (nunca sobrescreve a referência legada!)
        ctrl.ClearOldGrass();
        string fullCompatPath = Path.GetFullPath(CompatScenePath);
        bool compatExists = File.Exists(fullCompatPath);
        if (CanCreateCompatibilityCopy(compatExists, ctrl.RenderingMode))
        {
            string compatDir = Path.GetDirectoryName(fullCompatPath);
            if (!string.IsNullOrEmpty(compatDir)) Directory.CreateDirectory(compatDir);

            if (!EditorSceneManager.SaveScene(scene, CompatScenePath, saveAsCopy: true))
            {
                Debug.LogError("[Issue28] Falha ao salvar ChunkMeshesCompatibility.unity.");
                if (Application.isBatchMode) EditorApplication.Exit(1);
                return;
            }
            AssetDatabase.ImportAsset(CompatScenePath);
        }
        else if (compatExists)
        {
            Debug.Log($"[Issue28] {CompatScenePath} já existe; referência legada preservada sem sobrescrita.");
        }
        else
        {
            Debug.LogWarning($"[Issue28] SampleScene já está em {ctrl.RenderingMode} (não ChunkMeshes); cópia de compatibilidade não foi gerada para evitar sobrescrever referência inválida.");
        }

        if (ctrl.RenderingMode == GrassRenderingMode.IndirectInstanced && ctrl.EnableProximityStreaming)
        {
            Debug.Log("[Issue28] SampleScene já está migrada para IndirectInstanced + Streaming; nenhuma alteração destrutiva aplicada.");
            return;
        }

        // 2. Migra SampleScene.unity para IndirectInstanced + Compact16Bytes + ProgressiveV2 + Streaming Async Burst
        //    preservando câmera, terreno, luz, seed (1337), espécie, paleta, alcances (95m / fade 50-90m) e material compatível M_Grass!
        SerializedObject so = new SerializedObject(ctrl);
        so.FindProperty("_renderingMode").enumValueIndex = (int)GrassRenderingMode.IndirectInstanced;
        so.FindProperty("_instanceFormat").enumValueIndex = (int)GrassInstanceFormat.Compact16Bytes;
        so.FindProperty("_distributionVersion").enumValueIndex = (int)GrassDistributionVersion.ProgressiveV2;
        so.FindProperty("_chunkSize").intValue = 32;
        so.FindProperty("_memoryBudgetMiB").floatValue = 512f;
        so.FindProperty("_enableProximityStreaming").boolValue = true;
        SerializedProperty asyncProp = so.FindProperty("_useAsyncBurstStreaming");
        if (asyncProp != null) asyncProp.boolValue = true;
        so.FindProperty("_streamingPreloadRadius").floatValue = 128f;
        so.FindProperty("_streamingUnloadRadius").floatValue = 160f;
        so.FindProperty("_streamingMaxBuildMsPerFrame").floatValue = 2f;
        so.FindProperty("_streamingMaxUploadMiBPerFrame").floatValue = 4f;
        so.FindProperty("_enableNearSubcells").boolValue = true;
        SerializedProperty trailsProp = so.FindProperty("_enableInteractionTrails");
        if (trailsProp != null) trailsProp.boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();

        ctrl.ValidateParameters();
        ctrl.ClearOldGrass();
        ctrl.SyncShaderProperties();

        EditorUtility.SetDirty(ctrl);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!EditorSceneManager.SaveScene(scene, SampleScenePath))
        {
            Debug.LogError("[Issue28] Falha ao salvar SampleScene.unity migrada.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        AssetDatabase.SaveAssets();
        long sampleBytes = new FileInfo(Path.GetFullPath(SampleScenePath)).Length;
        long compatBytes = new FileInfo(Path.GetFullPath(CompatScenePath)).Length;
        int migratedChunkSize = new SerializedObject(ctrl).FindProperty("_chunkSize").intValue;
        Debug.Log($"[Issue28] Migração concluída! SampleScene={sampleBytes} B (Mode={ctrl.RenderingMode}, Streaming={ctrl.EnableProximityStreaming}, AsyncBurst={ctrl.UseAsyncBurstStreaming}, Chunk={migratedChunkSize}m, Budget={ctrl.MemoryBudgetMiB} MiB) | ChunkMeshesCompatibility={compatBytes} B.");
    }

    [MenuItem("Tools/Grass Validation/Issue #28 - 3. Capture Indirect Streaming Comparison (After)")]
    public static void CaptureAfterComparison()
    {
        string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", OutputDirRel));
        Directory.CreateDirectory(outDir);

        string targetPath = ResolveCaptureScenePath(isBeforeCapture: false, GrassRenderingMode.IndirectInstanced, File.Exists(Path.GetFullPath(CompatScenePath)));
        Scene scene = EditorSceneManager.OpenScene(targetPath, OpenSceneMode.Single);
        if (!scene.IsValid())
        {
            Debug.LogError("[Issue28] Falha ao abrir SampleScene.unity.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        GrassGenerationController ctrl = UnityEngine.Object.FindFirstObjectByType<GrassGenerationController>();
        Terrain terrain = UnityEngine.Object.FindFirstObjectByType<Terrain>();
        Camera cam = Camera.main;
        if (ctrl == null || terrain == null || cam == null)
        {
            Debug.LogError("[Issue28] Componentes essenciais ausentes.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }
        if (ctrl.RenderingMode != GrassRenderingMode.IndirectInstanced || !ctrl.EnableProximityStreaming)
        {
            Debug.LogError("[Issue28] A cena posterior deve utilizar IndirectInstanced com streaming.");
            if (Application.isBatchMode) EditorApplication.Exit(1);
            return;
        }

        Vector3 origPos = cam.transform.position;
        Quaternion origRot = cam.transform.rotation;

        try
        {
            ctrl.SetReferenceCamera(cam);
            ctrl.GenerateGrass();

            // 1) Câmera autoral: drena streaming até fila = 0 e captura
            cam.transform.position = origPos;
            cam.transform.rotation = origRot;
            DrainStreamingAndRender(ctrl, cam, Path.Combine(outDir, "after-camera-default.png"));
            GrassGenerationMetrics mDefault = ctrl.LastGenerationMetrics;

            // 2) Região além de X = 448 m (X = 520 m): drena streaming e captura
            float gy = terrain.SampleHeight(new Vector3(520f, 0f, 250f)) + terrain.GetPosition().y;
            cam.transform.position = new Vector3(520f, gy + 8f, 250f);
            cam.transform.LookAt(new Vector3(570f, gy, 250f));
            DrainStreamingAndRender(ctrl, cam, Path.Combine(outDir, "after-beyond-448m.png"));
            GrassGenerationMetrics m448 = ctrl.LastGenerationMetrics;

            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"Mode={ctrl.RenderingMode}");
            sb.AppendLine($"Streaming={ctrl.EnableProximityStreaming}");
            sb.AppendLine($"AsyncBurst={ctrl.UseAsyncBurstStreaming}");
            sb.AppendLine($"ChunkSize={new SerializedObject(ctrl).FindProperty("_chunkSize").intValue}");
            sb.AppendLine($"MemoryBudgetMiB={ctrl.MemoryBudgetMiB}");
            sb.AppendLine($"Default_DrawnBlades={mDefault.DrawnBlades}");
            sb.AppendLine($"Default_OwnMiB={mDefault.TotalOwnGeometryAndBuffersMiB:F2}");
            sb.AppendLine($"Default_Aborted={mDefault.GenerationAbortedByBudget}");
            sb.AppendLine($"Beyond448_DrawnBlades={m448.DrawnBlades}");
            sb.AppendLine($"Beyond448_OwnMiB={m448.TotalOwnGeometryAndBuffersMiB:F2}");
            sb.AppendLine($"Beyond448_Aborted={m448.GenerationAbortedByBudget}");
            File.WriteAllText(Path.Combine(outDir, "after-streaming-capture.txt"), sb.ToString(), Encoding.UTF8);

            ComposeSideBySide(
                Path.Combine(outDir, "before-camera-default.png"),
                Path.Combine(outDir, "after-camera-default.png"),
                Path.Combine(outDir, "comparison-default.png"));
            ComposeSideBySide(
                Path.Combine(outDir, "before-beyond-448m.png"),
                Path.Combine(outDir, "after-beyond-448m.png"),
                Path.Combine(outDir, "comparison-beyond-448m.png"));

            Debug.Log($"[Issue28] Comparativo DEPOIS capturado: DefaultBlades={mDefault.DrawnBlades} ({mDefault.TotalOwnGeometryAndBuffersMiB:F2} MiB), Beyond448Blades={m448.DrawnBlades} ({m448.TotalOwnGeometryAndBuffersMiB:F2} MiB), Aborted={m448.GenerationAbortedByBudget}");
        }
        finally
        {
            cam.transform.position = origPos;
            cam.transform.rotation = origRot;
            ctrl.ClearOldGrass();
        }
    }

    private static void InvokeControllerUpdate(GrassGenerationController ctrl)
    {
        var method = typeof(GrassGenerationController).GetMethod(
            "Update",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        method?.Invoke(ctrl, null);
    }

    private static void DrainStreamingAndRender(GrassGenerationController ctrl, Camera cam, string pngPath)
    {
        ctrl.SetReferenceCamera(cam);
        for (int i = 0; i < 400; i++)
        {
            InvokeControllerUpdate(ctrl);
            if (ctrl.CullingStats.PendingLoadChunks == 0 &&
                (ctrl.StreamingManager == null || ctrl.StreamingManager.InFlightAsyncJobCount == 0) &&
                i >= 4)
            {
                break;
            }
        }
        ctrl.SyncShaderProperties();
        InvokeControllerUpdate(ctrl);
        RenderToPng(cam, pngPath, 1280, 720);
    }

    private static void RenderToPng(Camera cam, string path, int width, int height)
    {
        RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
        Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
        RenderTexture prevTarget = cam.targetTexture;
        RenderTexture prevActive = RenderTexture.active;
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply(false, false);
            File.WriteAllBytes(path, tex.EncodeToPNG());
        }
        finally
        {
            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;
            rt.Release();
            UnityEngine.Object.DestroyImmediate(rt);
            UnityEngine.Object.DestroyImmediate(tex);
        }
    }

    private static void ComposeSideBySide(string leftPath, string rightPath, string outputPath)
    {
        if (!File.Exists(leftPath) || !File.Exists(rightPath))
            return;

        Texture2D left = new Texture2D(2, 2);
        Texture2D right = new Texture2D(2, 2);
        Texture2D combined = null;
        try
        {
            left.LoadImage(File.ReadAllBytes(leftPath));
            right.LoadImage(File.ReadAllBytes(rightPath));
            int w = left.width;
            int h = Mathf.Min(left.height, right.height);
            int divider = 6;
            combined = new Texture2D(w * 2 + divider, h, TextureFormat.RGB24, false);
            Color[] divPx = new Color[divider * h];
            for (int i = 0; i < divPx.Length; i++) divPx[i] = new Color(0.95f, 0.75f, 0.15f, 1f);

            combined.SetPixels(0, 0, w, h, left.GetPixels(0, 0, w, h));
            combined.SetPixels(w, 0, divider, h, divPx);
            combined.SetPixels(w + divider, 0, w, h, right.GetPixels(0, 0, w, h));
            combined.Apply(false, false);
            File.WriteAllBytes(outputPath, combined.EncodeToPNG());
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(left);
            UnityEngine.Object.DestroyImmediate(right);
            if (combined != null) UnityEngine.Object.DestroyImmediate(combined);
        }
    }
}
