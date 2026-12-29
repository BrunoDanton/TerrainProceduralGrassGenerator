using UnityEngine;

/// <summary>
/// Marca serializada anexada a cada chunk de mesh procedural criado pelo gerador.
/// Sobrevive a recargas de domínio para identificar propriedade segura de meshes e versão de layout de atributos.
/// </summary>
[DisallowMultipleComponent]
public class GrassChunkOwnedMeshTag : MonoBehaviour
{
    /// <summary>
    /// Layout v2: Position, Normal, UV0 (Vector2), UV1 (Vector4: localRoot.xyz + random01), Color (RGBA).
    /// </summary>
    public const int CurrentLayoutVersion = 2;

    [SerializeField] private bool _ownsMeshInstance = true;
    [SerializeField] private int _layoutVersion = CurrentLayoutVersion;
    [SerializeField] private int _bladeCount;
    [SerializeField] private int _generationId;
    [SerializeField] private bool _generatedWithColorMap;

    public bool OwnsMeshInstance => _ownsMeshInstance;
    public int LayoutVersion => _layoutVersion;
    public int BladeCount => _bladeCount;
    public int GenerationId => _generationId;
    public bool GeneratedWithColorMap => _generatedWithColorMap;

    public void Initialize(bool ownsMeshInstance, int layoutVersion, int bladeCount, int generationId, bool generatedWithColorMap)
    {
        _ownsMeshInstance = ownsMeshInstance;
        _layoutVersion = layoutVersion;
        _bladeCount = bladeCount;
        _generationId = generationId;
        _generatedWithColorMap = generatedWithColorMap;
    }
}
