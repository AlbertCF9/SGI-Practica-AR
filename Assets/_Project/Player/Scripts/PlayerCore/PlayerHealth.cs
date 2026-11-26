using System;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B6 · Vida del jugador. Va en un objeto hijo de la cámara con un collider (capa Player).
    /// Los zombis (A) le hacen daño con PlayerRef.Damageable.TakeDamage(...).
    /// El escudo (B4) podrá reducir el daño con DamageFilter.
    /// </summary>
    public class PlayerHealth : MonoBehaviour, IDamageable
    {
        public static PlayerHealth Instance { get; private set; }

        public float Health { get; private set; }
        public float MaxHealth => GameSettings.Instance.playerMaxHealth;
        public float Normalized => MaxHealth > 0f ? Health / MaxHealth : 0f;
        public bool IsAlive => Health > 0f;
        public bool Invulnerable { get; set; }
        /// <summary>Reaparecer solo a los pocos segundos (modo libre). En el modo oleadas, el flujo de juego
        /// lo desactiva: al caer se acaba la partida y se muestran los resultados.</summary>
        public bool AutoRespawn { get; set; } = true;

        /// <summary>Permite modificar el daño antes de aplicarlo (por ejemplo, el escudo).</summary>
        public Func<DamageInfo, DamageInfo> DamageFilter;

        /// <summary>(vida actual, vida máxima)</summary>
        public event Action<float, float> HealthChanged;
        public event Action<DamageInfo> Damaged;

        float m_LastDamageTime = -999f;
        float m_RespawnTimer = -1f;

        public float RespawnRemaining => m_RespawnTimer;

        void Awake()
        {
            Instance = this;
            Health = MaxHealth;
            int layer = Layers.Index(Layers.Player);
            if (layer >= 0) gameObject.layer = layer;
        }

        void OnEnable()
        {
            PlayerRef.Damageable = this;
            if (Camera.main != null) PlayerRef.Head = Camera.main.transform;
        }

        void OnDisable()
        {
            if (ReferenceEquals(PlayerRef.Damageable, this)) PlayerRef.Damageable = null;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void TakeDamage(DamageInfo info)
        {
            if (!IsAlive || Invulnerable || info.amount <= 0f) return;
            if (DamageFilter != null) info = DamageFilter(info);
            if (info.amount <= 0f) return;

            Health = Mathf.Max(0f, Health - info.amount);
            m_LastDamageTime = Time.time;
            ProceduralSfx.Play(ProceduralSfx.Hurt, transform.position, 0.55f);

            Damaged?.Invoke(info);
            GameEvents.RaisePlayerHit(info);
            HealthChanged?.Invoke(Health, MaxHealth);

            if (Health <= 0f) Die();
        }

        public void Heal(float amount)
        {
            if (!IsAlive || amount <= 0f) return;
            float before = Health;
            Health = Mathf.Min(MaxHealth, Health + amount);
            if (!Mathf.Approximately(before, Health)) HealthChanged?.Invoke(Health, MaxHealth);
        }

        void Die()
        {
            ProceduralSfx.Play(ProceduralSfx.Death, transform.position, 0.65f);
            m_RespawnTimer = AutoRespawn ? GameSettings.Instance.respawnSeconds : -1f;
            GameEvents.RaisePlayerDied();
        }

        /// <summary>Restaura la vida. Hasta B10 (flujo de juego) se llama sola tras unos segundos.</summary>
        public void Respawn()
        {
            m_RespawnTimer = -1f;
            Health = MaxHealth;
            ProceduralSfx.Play(ProceduralSfx.Respawn, transform.position, 0.5f);
            HealthChanged?.Invoke(Health, MaxHealth);
            GameEvents.RaisePlayerRespawned();
        }

        void Update()
        {
            if (PlayerRef.Head == null && Camera.main != null) PlayerRef.Head = Camera.main.transform;

            if (!IsAlive)
            {
                if (m_RespawnTimer > 0f)
                {
                    m_RespawnTimer -= Time.deltaTime;
                    if (m_RespawnTimer <= 0f) Respawn();
                }
                return;
            }

            var s = GameSettings.Instance;
            if (Health < MaxHealth && Time.time - m_LastDamageTime > s.playerRegenDelay)
                Heal(s.playerRegenPerSecond * Time.deltaTime);
        }
    }
}
