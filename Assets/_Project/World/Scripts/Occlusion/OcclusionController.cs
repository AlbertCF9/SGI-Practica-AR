using SGI.Shared;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace SGI.World
{
    /// <summary>
    /// CONTRATO con B: cambia el modo de oclusión (también lo hace el menú, escribiendo GameSettings).
    /// </summary>
    public static class Occlusion
    {
        public static OcclusionMode Mode => GameSettings.Instance.occlusionMode;

        public static void SetMode(OcclusionMode mode)
        {
            var s = GameSettings.Instance;
            if (s.occlusionMode == mode) return;
            s.occlusionMode = mode;
            s.NotifyChanged();
        }
    }

    /// <summary>
    /// A2 · Oclusión híbrida. Combina dos fuentes:
    ///  - Malla de la sala (estática): se dibuja con un shader que solo escribe profundidad → los muebles
    ///    y las paredes reales tapan a los zombis con bordes nítidos.
    ///  - Profundidad del sensor (AROcclusionManager, modo suave): tapa lo que se mueve, como manos y personas.
    ///
    /// Modos (OcclusionMode):  Off · Depth (solo sensor) · Mesh (solo malla) · Hybrid (los dos).
    /// </summary>
    [DefaultExecutionOrder(-30)]
    public class OcclusionController : MonoBehaviour
    {
        [SerializeField] AROcclusionManager occlusionManager;
        [Tooltip("Copia la profundidad del sensor a los shaders. Solo afecta a materiales con shader de oclusión.")]
        [SerializeField] ARShaderOcclusion shaderOcclusion;
        [Tooltip("Material con el shader SGI/DepthOccluder.")]
        [SerializeField] Material occluderMaterial;
        [Tooltip("Material translúcido con el que se ve la malla cuando se activa la depuración.")]
        [SerializeField] Material debugMeshMaterial;
        [Tooltip("Calidad de la profundidad del sensor. 'Medium' equilibra bordes y coste en Quest 3.")]
        [SerializeField] EnvironmentDepthMode depthQuality = EnvironmentDepthMode.Medium;

        OcclusionMode m_Applied = (OcclusionMode)(-1);
        bool m_DebugApplied;

        void Awake()
        {
            // El controlador cuelga del XR Origin; los componentes de oclusión están en la cámara.
            if (occlusionManager == null) occlusionManager = FindFirstObjectByType<AROcclusionManager>(FindObjectsInactive.Include);
            if (shaderOcclusion == null) shaderOcclusion = FindFirstObjectByType<ARShaderOcclusion>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            GameSettings.Instance.Changed += Apply;
            RoomModel.MeshAdded += OnMeshAdded;
            SceneDebug.VisibilityChanged += OnDebugChanged;
            Apply();
        }

        void OnDisable()
        {
            GameSettings.Instance.Changed -= Apply;
            RoomModel.MeshAdded -= OnMeshAdded;
            SceneDebug.VisibilityChanged -= OnDebugChanged;
        }

        void OnDebugChanged(bool _) => ApplyMeshVisuals();
        void OnMeshAdded(MeshRenderer r) => ApplyMeshVisual(r);

        void Apply()
        {
            var mode = GameSettings.Instance.occlusionMode;
            bool debug = SceneDebug.Visible;
            if (mode == m_Applied && debug == m_DebugApplied) return;
            m_Applied = mode;
            m_DebugApplied = debug;

            ApplyDepth(mode);
            ApplyMeshVisuals();
        }

        // ------------------------------------------------------------------ profundidad del sensor

        static bool UsesDepth(OcclusionMode m) => m == OcclusionMode.Depth || m == OcclusionMode.Hybrid;
        static bool UsesMesh(OcclusionMode m) => m == OcclusionMode.Mesh || m == OcclusionMode.Hybrid;

        void ApplyDepth(OcclusionMode mode)
        {
            if (occlusionManager == null) return;
            bool on = UsesDepth(mode);

            occlusionManager.requestedEnvironmentDepthMode = on ? depthQuality : EnvironmentDepthMode.Disabled;
            occlusionManager.requestedOcclusionPreferenceMode = on
                ? OcclusionPreferenceMode.PreferEnvironmentOcclusion
                : OcclusionPreferenceMode.NoOcclusion;
            // Modo suave: filtra el parpadeo de los bordes de las manos.
            occlusionManager.environmentDepthTemporalSmoothingRequested = on;
            // No se apaga el componente (AR Foundation falla al desactivarlo sin subsistema, p. ej. en el editor):
            // pidiendo profundidad desactivada el sensor deja de trabajar igualmente.

            if (shaderOcclusion != null)
            {
                // Depth = oclusión dura (bordes nítidos); Hybrid = suave, para manos y personas.
                shaderOcclusion.occlusionShaderMode = mode == OcclusionMode.Hybrid
                    ? AROcclusionShaderMode.SoftOcclusion
                    : on ? AROcclusionShaderMode.HardOcclusion : AROcclusionShaderMode.None;
                shaderOcclusion.enabled = on;
            }
        }

        // ------------------------------------------------------------------ malla de la sala

        void ApplyMeshVisuals()
        {
            foreach (var r in RoomModel.MeshRenderers) ApplyMeshVisual(r);
        }

        void ApplyMeshVisual(MeshRenderer r)
        {
            if (r == null) return;
            bool debug = SceneDebug.Visible;
            bool occlude = UsesMesh(GameSettings.Instance.occlusionMode);

            // Con la depuración se ve la malla; si no, solo escribe profundidad (invisible).
            var mat = debug && debugMeshMaterial != null ? debugMeshMaterial : occluderMaterial;
            if (mat != null && r.sharedMaterial != mat) r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.enabled = occlude || debug;
        }
    }
}
