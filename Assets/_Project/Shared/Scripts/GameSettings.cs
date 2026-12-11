using System;
using UnityEngine;

namespace SGI.Shared
{
    public enum GameMode { Sandbox, Waves }
    public enum OcclusionMode { Off, Depth, Mesh, Hybrid }
    public enum UltimateChargeMode { Time, Kills, Mixed }
    public enum BloodColor { Red, Green, Purple }

    [Flags]
    public enum ZombieTypes
    {
        None = 0,
        Walker = 1 << 0,    // Caminante
        Climber = 1 << 1,   // Trepador
        Jumper = 1 << 2,    // Saltador
        Crawler = 1 << 3,   // Reptante
        All = Walker | Climber | Jumper | Crawler,
    }

    /// <summary>
    /// CONTRATO COMPARTIDO (A y B).
    /// Todos los parámetros configurables. El menú de B los escribe y los sistemas de A los leen.
    /// El asset vive en Assets/_Project/Shared/Resources/GameSettings.asset.
    /// Si cambiáis un campo, avisad al otro antes (rompe el contrato).
    /// </summary>
    [CreateAssetMenu(fileName = "GameSettings", menuName = "SGI/Game Settings")]
    public class GameSettings : ScriptableObject
    {
        public event Action Changed;

        [Header("Modo")]
        public GameMode mode = GameMode.Sandbox;
        [Tooltip("Duración de cada oleada en segundos (modo juego).")]
        public float waveDuration = 30f;
        [Tooltip("Descanso entre oleadas en segundos.")]
        public float waveBreak = 8f;
        [Range(1, 10)] public int startDifficulty = 1;

        [Header("Zombis (modo libre)")]
        [Range(0.1f, 3f)] public float zombiesPerSecond = 0.5f;
        [Range(1, 6)] public int activePortals = 2;
        public bool doorActive = true;
        [Range(1, 30)] public int maxZombies = 10;
        public ZombieTypes allowedTypes = ZombieTypes.All;
        [Range(0.6f, 1.2f)] public float zombieScale = 0.85f;
        [Range(0.5f, 2f)] public float zombieSpeed = 1f;

        [Header("Gore")]
        [Range(0, 3)] public int goreLevel = 2;
        public BloodColor bloodColor = BloodColor.Red;
        [Range(10, 300)] public int maxDecals = 120;

        [Header("Poderes")]
        [ColorUsage(false, true)] public Color energyColor = new Color(0.2f, 0.8f, 2.5f);
        public bool aimAssist = true;
        [Range(0f, 20f)] public float aimAssistAngle = 8f;
        [Tooltip("0 = gestos estrictos, 1 = gestos muy permisivos.")]
        [Range(0f, 1f)] public float gestureSensitivity = 0.5f;
        [Tooltip("Si está activo, la pistola dispara sola mientras se mantiene el gesto (sin bajar el pulgar).")]
        public bool quickShotAutoFire = false;
        [Tooltip("Disparar también bajando el pulgar. Por defecto se dispara con un golpe de muñeca hacia arriba (retroceso).")]
        public bool quickShotThumbTrigger = false;
        public float quickShotDamage = 25f;
        public float quickShotCooldown = 0.18f;
        public float quickShotSpeed = 14f;
        public UltimateChargeMode ultimateChargeMode = UltimateChargeMode.Mixed;
        public float ultimateChargeSeconds = 90f;
        public int ultimateChargeKills = 15;

        [Header("Jugador")]
        public float playerMaxHealth = 100f;
        public float playerRegenPerSecond = 4f;
        public float playerRegenDelay = 4f;
        public float respawnSeconds = 3f;

        [Header("Sonido")]
        [Tooltip("Volumen general de los efectos (0-1). Se aplica a AudioListener.volume.")]
        [Range(0f, 1f)] public float sfxVolume = 0.6f;

        [Header("Depuración")]
        public bool showHandDebug = false;
        public bool showSceneDebug = false;
        [Tooltip("A14 · Texto con los FPS, el fotograma más lento, zombis y manchas (PerformanceOverlay).")]
        public bool showPerformance = false;
        [Tooltip("A14 · Si las gafas no llegan a su frecuencia, se limitan los zombis a la vez y las manchas (PerformanceMonitor).")]
        public bool adaptivePerformance = true;
        public OcclusionMode occlusionMode = OcclusionMode.Hybrid;

        /// <summary>Llamar después de cambiar valores desde el menú.</summary>
        public void NotifyChanged() => Changed?.Invoke();

        void OnValidate() => Changed?.Invoke();

        static GameSettings s_Instance;

        /// <summary>Ajustes activos. Carga Resources/GameSettings o crea unos por defecto.</summary>
        public static GameSettings Instance
        {
            get
            {
                if (s_Instance == null)
                {
                    s_Instance = Resources.Load<GameSettings>("GameSettings");
                    if (s_Instance == null)
                    {
                        s_Instance = CreateInstance<GameSettings>();
                        s_Instance.name = "GameSettings (por defecto)";
                    }
                }
                return s_Instance;
            }
        }
    }
}
