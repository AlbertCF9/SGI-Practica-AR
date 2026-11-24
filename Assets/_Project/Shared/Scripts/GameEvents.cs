using System;
using UnityEngine;

namespace SGI.Shared
{
    /// <summary>Tipo de impacto de un poder sobre una superficie (para quemaduras y efectos).</summary>
    public struct PowerImpact
    {
        public Vector3 point;
        public Vector3 normal;
        public Collider collider;
        public DamageSource source;
        public float size;          // Radio aproximado del impacto en metros

        public PowerImpact(Vector3 point, Vector3 normal, Collider collider, DamageSource source, float size)
        {
            this.point = point;
            this.normal = normal;
            this.collider = collider;
            this.source = source;
            this.size = size;
        }
    }

    /// <summary>
    /// CONTRATO COMPARTIDO (A y B).
    /// Avisos entre sistemas. Quien produce el hecho llama a Raise...; quien reacciona se suscribe.
    /// Recordad desuscribiros en OnDisable.
    /// </summary>
    public static class GameEvents
    {
        // ---------------------------------------------------------------- A → B
        /// <summary>Un portal empieza a abrirse (aviso de unos 3 s). Lo usa el HUD para las flechas.</summary>
        public static event Action<Vector3> PortalOpening;
        /// <summary>Ha aparecido un zombi.</summary>
        public static event Action<GameObject> ZombieSpawned;
        /// <summary>Ha muerto un zombi: posición y dirección del golpe final. El GORE genera la sangre.</summary>
        public static event Action<Vector3, Vector3> ZombieKilled;

        // ---------------------------------------------------------------- B → A / todos
        /// <summary>El jugador recibe daño.</summary>
        public static event Action<DamageInfo> PlayerHit;
        public static event Action PlayerDied;
        public static event Action PlayerRespawned;
        /// <summary>Empieza una oleada (número de oleada).</summary>
        public static event Action<int> WaveStarted;
        /// <summary>Un poder ha chocado con una superficie (no con un enemigo).</summary>
        public static event Action<PowerImpact> PowerImpacted;
        /// <summary>
        /// Estalla el ataque definitivo (centro, radio en metros). A cierra los portales unos segundos
        /// (PortalManager.CloseAll) al recibirlo.
        /// </summary>
        public static event Action<Vector3, float> UltimateTriggered;

        public static void RaisePortalOpening(Vector3 position) => PortalOpening?.Invoke(position);
        public static void RaiseZombieSpawned(GameObject zombie) => ZombieSpawned?.Invoke(zombie);
        public static void RaiseZombieKilled(Vector3 position, Vector3 direction) => ZombieKilled?.Invoke(position, direction);
        public static void RaisePlayerHit(DamageInfo info) => PlayerHit?.Invoke(info);
        public static void RaisePlayerDied() => PlayerDied?.Invoke();
        public static void RaisePlayerRespawned() => PlayerRespawned?.Invoke();
        public static void RaiseWaveStarted(int wave) => WaveStarted?.Invoke(wave);
        public static void RaisePowerImpacted(PowerImpact impact) => PowerImpacted?.Invoke(impact);
        public static void RaiseUltimateTriggered(Vector3 center, float radius) => UltimateTriggered?.Invoke(center, radius);
    }

    /// <summary>
    /// CONTRATO COMPARTIDO: referencia al jugador para los zombis (A).
    /// La rellena PlayerHealth (B) al arrancar.
    /// </summary>
    public static class PlayerRef
    {
        /// <summary>Cabeza del jugador (la cámara).</summary>
        public static Transform Head;
        /// <summary>Objetivo al que atacan los zombis.</summary>
        public static IDamageable Damageable;
    }
}
