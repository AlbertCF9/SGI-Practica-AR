using SGI.Shared;
using SGI.World;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// A14 · Texto pequeño con el rendimiento, abajo a la izquierda de la vista: FPS frente a la frecuencia de las
    /// gafas, el fotograma más lento, zombis, manchas y el nivel de ahorro de PerformanceMonitor.
    /// Se enciende en el menú de la muñeca (Depurar › Ver rendimiento). Sigue a la cabeza con suavidad.
    /// </summary>
    public class PerformanceOverlay : MonoBehaviour
    {
        const float Distance = 1.2f;
        static PerformanceOverlay s_Instance;

        TextMesh m_Text;
        float m_Refresh;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (s_Instance != null) return;
            var go = new GameObject("PerformanceOverlay");
            DontDestroyOnLoad(go);
            s_Instance = go.AddComponent<PerformanceOverlay>();
        }

        void Awake()
        {
            var textGo = new GameObject("Text");
            textGo.transform.SetParent(transform, false);
            int ui = LayerMask.NameToLayer("UI");
            if (ui >= 0) textGo.layer = ui;
            m_Text = textGo.AddComponent<TextMesh>();
            m_Text.font = UiText.Font;
            textGo.GetComponent<MeshRenderer>().sharedMaterial = UiText.Font.material;
            m_Text.fontSize = 48;
            m_Text.characterSize = 0.0058f * 0.55f; // ~1,6 cm por línea a 1,2 m: legible sin tapar
            m_Text.anchor = TextAnchor.LowerLeft;
            m_Text.alignment = TextAlignment.Left;
            textGo.SetActive(false);
        }

        void LateUpdate()
        {
            bool show = GameSettings.Instance.showPerformance;
            if (m_Text.gameObject.activeSelf != show) m_Text.gameObject.SetActive(show);
            if (!show) return;

            var cam = Camera.main;
            if (cam != null)
            {
                Transform head = cam.transform;
                // Abajo a la izquierda del centro de la vista
                Vector3 pos = head.position + head.forward * Distance - head.right * 0.35f - head.up * 0.25f;
                Quaternion rot = Quaternion.LookRotation(pos - head.position, head.up);
                float k = 1f - Mathf.Exp(-8f * Time.unscaledDeltaTime);
                transform.position = Vector3.Lerp(transform.position, pos, k);
                transform.rotation = Quaternion.Slerp(transform.rotation, rot, k);
            }

            if ((m_Refresh -= Time.unscaledDeltaTime) > 0f) return;
            m_Refresh = 0.5f;
            float fps = PerformanceMonitor.Fps, target = PerformanceMonitor.TargetFps;
            int zombies = ZombieSpawner.Instance != null ? ZombieSpawner.Instance.ActiveCount : 0;
            int decals = DecalManager.Instance != null ? DecalManager.Instance.ActiveCount : 0;
            int level = PerformanceMonitor.Level;
            m_Text.text = $"{fps:0} / {target:0} fps · peor {PerformanceMonitor.WorstMs:0} ms\n" +
                          $"Zombis {zombies} · manchas {decals}" +
                          (GameSettings.Instance.adaptivePerformance ? $" · ahorro {level}" : " · ahorro apagado");
            m_Text.color = fps >= target * 0.95f ? new Color(0.5f, 1f, 0.6f)
                         : fps >= target * 0.85f ? new Color(1f, 0.85f, 0.4f)
                         : new Color(1f, 0.4f, 0.35f);
        }
    }
}
