using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace SGI.Shared
{
    /// <summary>
    /// A14 · Rendimiento. Mide los FPS reales (con el tiempo sin escalar, así la pausa no cuenta) y los compara con
    /// la frecuencia de las gafas (72/90/120 Hz en Meta Quest 3). Si durante unos segundos no se llega, sube el
    /// nivel de ahorro (0-2) y se reducen el máximo de zombis a la vez y el de manchas; cuando vuelve a ir bien,
    /// baja de nivel poco a poco. Los ajustes del menú no se tocan: solo se limita lo que se usa.
    /// Cada 30 s escribe un resumen en el log ("[SGI][Rendimiento]", visible con adb logcat -s Unity) para
    /// medir en las gafas sin abrir el profiler.
    /// </summary>
    public class PerformanceMonitor : MonoBehaviour
    {
        public static PerformanceMonitor Instance { get; private set; }

        /// <summary>FPS medios del último segundo.</summary>
        public static float Fps => Instance != null ? Instance.m_Fps : 0f;
        /// <summary>El fotograma más lento del último segundo, en milisegundos.</summary>
        public static float WorstMs => Instance != null ? Instance.m_WorstMs : 0f;
        /// <summary>Frecuencia de la pantalla (FPS objetivo).</summary>
        public static float TargetFps => Instance != null ? Instance.m_Target : 72f;
        /// <summary>Nivel de ahorro: 0 normal, 1 y 2 reducen zombis y manchas.</summary>
        public static int Level => Instance != null ? Instance.m_Level : 0;

        static readonly float[] ZombieFactor = { 1f, 0.7f, 0.5f };
        static readonly float[] DecalFactor = { 1f, 0.6f, 0.4f };

        /// <summary>Máximo de zombis a la vez teniendo en cuenta el nivel de ahorro (nunca menos de 3).</summary>
        public static int CapZombies(int max) => Cap(max, ZombieFactor, 3);

        /// <summary>Máximo de manchas teniendo en cuenta el nivel de ahorro (nunca menos de 20).</summary>
        public static int CapDecals(int max) => Cap(max, DecalFactor, 20);

        static int Cap(int max, float[] factor, int floor)
        {
            int level = GameSettings.Instance.adaptivePerformance ? Level : 0;
            if (level <= 0) return max;
            return Mathf.Min(max, Mathf.Max(floor, Mathf.RoundToInt(max * factor[level])));
        }

        // Bajar de nivel si falta más de un 15 % durante 3 s; subir si se va sobrado (95 %) durante 10 s
        const float SlowRatio = 0.85f, FineRatio = 0.95f, SlowSeconds = 3f, FineSeconds = 10f;
        const float ReportEvery = 30f;

        float m_Fps, m_WorstMs, m_Target = 72f;
        int m_Level;
        float m_WindowTime, m_WindowWorst, m_SlowTime, m_FineTime, m_TargetCheck;
        int m_WindowFrames;
        // Resumen periódico
        float m_ReportTime, m_ReportWorst, m_ReportMinFps = float.MaxValue;
        int m_ReportFrames, m_ReportSlowFrames;
        readonly List<XRDisplaySubsystem> m_Displays = new List<XRDisplaySubsystem>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (Instance != null) return;
            var go = new GameObject("PerformanceMonitor");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<PerformanceMonitor>();
        }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0f || dt > 0.5f) return; // carga de escena o la app en segundo plano: no cuenta

            if ((m_TargetCheck -= dt) <= 0f) { m_TargetCheck = 2f; m_Target = ReadTargetFps(); }

            m_WindowTime += dt;
            m_WindowFrames++;
            m_WindowWorst = Mathf.Max(m_WindowWorst, dt);
            m_ReportTime += dt;
            m_ReportFrames++;
            m_ReportWorst = Mathf.Max(m_ReportWorst, dt);
            if (1f / dt < m_Target * SlowRatio) m_ReportSlowFrames++;

            if (m_WindowTime >= 1f)
            {
                m_Fps = m_WindowFrames / m_WindowTime;
                m_WorstMs = m_WindowWorst * 1000f;
                m_ReportMinFps = Mathf.Min(m_ReportMinFps, m_Fps);
                UpdateLevel(m_WindowTime);
                m_WindowTime = 0f;
                m_WindowFrames = 0;
                m_WindowWorst = 0f;
            }

            if (m_ReportTime >= ReportEvery) Report();
        }

        void UpdateLevel(float seconds)
        {
            if (!GameSettings.Instance.adaptivePerformance) { m_Level = 0; m_SlowTime = m_FineTime = 0f; return; }
            if (m_Fps < m_Target * SlowRatio) { m_SlowTime += seconds; m_FineTime = 0f; }
            else if (m_Fps >= m_Target * FineRatio) { m_FineTime += seconds; m_SlowTime = 0f; }
            else { m_SlowTime = 0f; m_FineTime = 0f; }

            if (m_SlowTime >= SlowSeconds && m_Level < 2)
            {
                m_Level++;
                m_SlowTime = 0f;
                Debug.Log($"[SGI][Rendimiento] {m_Fps:0} fps de {m_Target:0}: nivel de ahorro {m_Level} (menos zombis y manchas)");
            }
            else if (m_FineTime >= FineSeconds && m_Level > 0)
            {
                m_Level--;
                m_FineTime = 0f;
                Debug.Log($"[SGI][Rendimiento] {m_Fps:0} fps de {m_Target:0}: nivel de ahorro {m_Level}");
            }
        }

        void Report()
        {
            float avg = m_ReportFrames / Mathf.Max(0.001f, m_ReportTime);
            float slowPct = 100f * m_ReportSlowFrames / Mathf.Max(1, m_ReportFrames);
            Debug.Log($"[SGI][Rendimiento] {m_ReportTime:0} s: media {avg:0.0} fps (objetivo {m_Target:0}), " +
                      $"peor segundo {m_ReportMinFps:0} fps, peor fotograma {m_ReportWorst * 1000f:0.0} ms, " +
                      $"{slowPct:0} % de fotogramas lentos, nivel de ahorro {m_Level}");
            m_ReportTime = 0f;
            m_ReportFrames = 0;
            m_ReportSlowFrames = 0;
            m_ReportWorst = 0f;
            m_ReportMinFps = float.MaxValue;
        }

        /// <summary>Frecuencia de las gafas; sin XR (editor), la del monitor o 60.</summary>
        float ReadTargetFps()
        {
            SubsystemManager.GetSubsystems(m_Displays);
            foreach (var d in m_Displays)
                if (d != null && d.running && d.TryGetDisplayRefreshRate(out float hz) && hz > 1f) return hz;
            double screenHz = Screen.currentResolution.refreshRateRatio.value;
            return screenHz > 1.0 ? (float)screenHz : 60f;
        }
    }
}
