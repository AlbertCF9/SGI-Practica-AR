using System;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Puntuación y estadísticas de la partida (para el HUD y los resultados).
    /// Cada eliminación da 100 × dificultad × combo. El combo sube (hasta ×5) si se elimina otro zombi en menos
    /// de 3 s. Guarda el récord de cada modo en PlayerPrefs. Solo cuenta mientras hay partida en marcha.
    /// </summary>
    public class ScoreKeeper : MonoBehaviour
    {
        public static ScoreKeeper Instance { get; private set; }

        [SerializeField] int pointsPerKill = 100;
        [SerializeField] float comboWindow = 3f;
        [SerializeField] int maxCombo = 5;

        public int Score { get; private set; }
        public int Kills { get; private set; }
        public int Combo { get; private set; } = 1;
        /// <summary>Segundos que quedan para mantener el combo.</summary>
        public float ComboTimeLeft => Mathf.Max(0f, m_LastKill + comboWindow - Time.time);
        public int BestScore => PlayerPrefs.GetInt(BestKey, 0);
        public bool NewRecord { get; private set; }

        int m_ShotsAtStart, m_HitsAtStart;
        float m_LastKill = -99f;
        QuickShot m_Shot;

        /// <summary>(posición, puntos ganados, combo)</summary>
        public event Action<Vector3, int, int> PointsScored;

        string BestKey => "SGI_Best_" + GameSettings.Instance.mode;

        /// <summary>Precisión del disparo rápido (0..1) en esta partida.</summary>
        public float Accuracy
        {
            get
            {
                if (m_Shot == null) m_Shot = FindFirstObjectByType<QuickShot>();
                if (m_Shot == null) return 0f;
                int shots = m_Shot.ShotsFired - m_ShotsAtStart;
                return shots > 0 ? Mathf.Clamp01((m_Shot.ShotsHit - m_HitsAtStart) / (float)shots) : 0f;
            }
        }

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnEnable() => GameEvents.ZombieKilled += OnKill;
        void OnDisable() => GameEvents.ZombieKilled -= OnKill;

        /// <summary>Empieza a contar de cero (lo llama el flujo de juego al empezar la partida).</summary>
        public void ResetStats()
        {
            Score = 0;
            Kills = 0;
            Combo = 1;
            NewRecord = false;
            m_LastKill = -99f;
            if (m_Shot == null) m_Shot = FindFirstObjectByType<QuickShot>();
            m_ShotsAtStart = m_Shot != null ? m_Shot.ShotsFired : 0;
            m_HitsAtStart = m_Shot != null ? m_Shot.ShotsHit : 0;
        }

        /// <summary>Guarda el récord si se ha superado. Devuelve true si es nuevo récord.</summary>
        public bool CommitBest()
        {
            if (Score > BestScore)
            {
                PlayerPrefs.SetInt(BestKey, Score);
                PlayerPrefs.Save();
                NewRecord = true;
            }
            return NewRecord;
        }

        /// <summary>Puntos extra (por ejemplo, al matar al jefe, A13). Solo cuenta durante la partida.</summary>
        public void AddBonus(Vector3 position, int points)
        {
            var dir = WaveDirector.Instance;
            if (dir == null || !dir.Running || points <= 0) return;
            Score += points;
            PointsScored?.Invoke(position, points, Combo);
        }

        void OnKill(Vector3 position, Vector3 direction)
        {
            var dir = WaveDirector.Instance;
            if (dir == null || !dir.Running) return;

            Combo = Time.time - m_LastKill <= comboWindow ? Mathf.Min(maxCombo, Combo + 1) : 1;
            m_LastKill = Time.time;
            int points = pointsPerKill * Mathf.Max(1, dir.Difficulty) * Combo;
            Score += points;
            Kills++;

            // B11 · confirmación: un "ding" que sube de tono con el combo
            ProceduralSfx.Play(ProceduralSfx.Ding, position, 0.35f, 1f + 0.12f * (Combo - 1));
            PointsScored?.Invoke(position, points, Combo);
        }
    }
}
