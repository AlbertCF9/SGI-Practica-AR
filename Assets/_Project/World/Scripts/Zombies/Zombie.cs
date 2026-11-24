using System;
using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// A6 · Tamaño del zombi según los ajustes y la sala real.
    /// Altura base 1,55 m × zombieScale (por defecto 0,85 → 1,32 m, dentro del rango 1,2–1,4 m del diseño).
    /// Se reduce si el techo es bajo o si la sala es pequeña, para que nunca ocupe toda la vista.
    /// </summary>
    public static class ZombieSizing
    {
        public const float BaseHeight = 1.55f;
        public const float MinHeight = 0.9f;

        public static float ComputeHeight()
        {
            float h = BaseHeight * GameSettings.Instance.zombieScale;

            // Techo bajo: como máximo el 55 % de la altura libre.
            h = Mathf.Min(h, RoomModel.CeilingHeight * 0.55f);

            // Sala pequeña: por debajo de 12 m² se encoge hasta un 15 %.
            float area = RoomModel.FloorArea;
            if (area < 12f) h *= Mathf.Lerp(0.85f, 1f, Mathf.InverseLerp(4f, 12f, area));

            return Mathf.Max(MinHeight, h);
        }
    }

    /// <summary>
    /// A6 · Zombi base. Implementa IDamageable (B le hace daño con los poderes), anda hacia el jugador
    /// y lo ataca. Al morir lanza GameEvents.ZombieKilled (el GORE de B genera la sangre).
    /// Provisional hasta la semana 2: sin rutas (A7) camina en línea recta y atraviesa los muebles.
    /// </summary>
    [RequireComponent(typeof(ZombieAnimator))]
    public class Zombie : MonoBehaviour, IDamageable
    {
        public enum State { Rising, Walking, Attacking, Dying, Dead }

        [Header("Cuerpo")]
        [SerializeField] Transform model;              // se escala a la altura final
        [SerializeField] Renderer[] tintRenderers;
        [SerializeField] float modelBaseHeight = 1.6f; // altura del modelo con escala 1

        [Header("Vida y combate")]
        [SerializeField] float maxHealth = 50f;
        [SerializeField] float baseSpeed = 0.8f;       // m/s, se multiplica por GameSettings.zombieSpeed
        [SerializeField] float stopDistance = 1.0f;    // se detiene a 1 m del jugador
        [SerializeField] float attackDamage = 10f;
        [SerializeField] float attackInterval = 1.5f;
        [SerializeField] float riseTime = 0.7f;
        [SerializeField] float deathTime = 2.2f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public bool IsAlive => m_State != State.Dying && m_State != State.Dead;
        public State Current => m_State;
        public float Health => m_Health;
        public float Height { get; private set; }

        /// <summary>Se avisa cuando el zombi ya no se usa (el spawner lo recoge para reutilizarlo).</summary>
        public event Action<Zombie> Finished;

        State m_State = State.Dead;
        float m_Health, m_StateTime, m_Flash, m_AttackTimer;
        Vector3 m_DeathDir;
        ZombieAnimator m_Anim;
        MaterialPropertyBlock m_Mpb;
        Color[] m_BaseColors;

        void Awake()
        {
            m_Anim = GetComponent<ZombieAnimator>();
            m_Mpb = new MaterialPropertyBlock();
            m_BaseColors = new Color[tintRenderers != null ? tintRenderers.Length : 0];
            for (int i = 0; i < m_BaseColors.Length; i++)
                m_BaseColors[i] = tintRenderers[i].sharedMaterial.HasProperty(BaseColor)
                    ? tintRenderers[i].sharedMaterial.GetColor(BaseColor) : Color.white;
        }

        /// <summary>Pone el zombi en juego en esa posición (en el suelo). Sirve también para reutilizar zombis.</summary>
        public void Activate(Vector3 position)
        {
            gameObject.SetActive(true);
            position.y = RoomModel.HasData ? RoomModel.FloorY : position.y;
            transform.position = position;
            FaceTarget(true);

            Height = ZombieSizing.ComputeHeight();
            if (model != null) model.localScale = Vector3.one * (Height / modelBaseHeight);

            m_Health = maxHealth;
            KilledSilently = false;
            m_Flash = 0f;
            m_AttackTimer = attackInterval * 0.5f;
            SetState(State.Rising);
            ApplyTint(0f);
        }

        // ------------------------------------------------------------------ IDamageable

        public void TakeDamage(DamageInfo info)
        {
            if (!IsAlive) return;
            m_Health -= info.amount;
            m_Flash = 1f;
            if (m_Health <= 0f)
            {
                m_DeathDir = info.direction.sqrMagnitude > 0.001f ? info.direction.normalized : -transform.forward;
                Die();
            }
        }

        /// <summary>
        /// Mata al zombi sin que el jugador lo haya hecho (al reiniciar o con KillAll).
        /// No lanza ZombieKilled: no hay sangre ni cuenta como eliminación (puntos, carga del ataque definitivo).
        /// </summary>
        public void Kill()
        {
            if (!IsAlive) return;
            m_DeathDir = -transform.forward;
            Die(silent: true);
        }

        void Die(bool silent = false)
        {
            KilledSilently = silent;
            SetState(State.Dying);
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            if (silent) return;
            Vector3 chest = transform.position + Vector3.up * (Height * 0.6f);
            GameEvents.RaiseZombieKilled(chest, m_DeathDir);
        }

        /// <summary>True si murió con Kill() (sin jugador): la animación lo desintegra sin sangre.</summary>
        public bool KilledSilently { get; private set; }

        // ------------------------------------------------------------------ comportamiento

        void SetState(State s)
        {
            m_State = s;
            m_StateTime = 0f;
            if (s == State.Rising)
                foreach (var c in GetComponentsInChildren<Collider>(true)) c.enabled = true;
            m_Anim.OnStateChanged(s);
        }

        void Update()
        {
            if (m_State == State.Dead) return;
            float dt = Time.deltaTime;
            m_StateTime += dt;

            m_Flash = Mathf.MoveTowards(m_Flash, 0f, dt * 6f);
            ApplyTint(m_Flash);

            switch (m_State)
            {
                case State.Rising:
                    FaceTarget(false);
                    if (m_StateTime >= riseTime) SetState(State.Walking);
                    break;

                case State.Walking:
                    UpdateWalking(dt);
                    break;

                case State.Attacking:
                    UpdateAttacking(dt);
                    break;

                case State.Dying:
                    if (m_StateTime >= deathTime)
                    {
                        m_State = State.Dead;
                        gameObject.SetActive(false);
                        Finished?.Invoke(this);
                    }
                    break;
            }
        }

        Vector3 TargetPosition()
        {
            if (PlayerRef.Head != null) return PlayerRef.Head.position;
            var cam = Camera.main;
            return cam != null ? cam.transform.position : transform.position + transform.forward * 5f;
        }

        float DistanceToTarget(out Vector3 flatDir)
        {
            Vector3 to = TargetPosition() - transform.position;
            to.y = 0f;
            float d = to.magnitude;
            flatDir = d > 0.001f ? to / d : transform.forward;
            return d;
        }

        void FaceTarget(bool instant)
        {
            DistanceToTarget(out var dir);
            var rot = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = instant ? rot : Quaternion.Slerp(transform.rotation, rot, Time.deltaTime * 6f);
        }

        void UpdateWalking(float dt)
        {
            float dist = DistanceToTarget(out var dir);
            FaceTarget(false);

            if (dist > stopDistance)
            {
                float speed = baseSpeed * GameSettings.Instance.zombieSpeed;
                transform.position += dir * (Mathf.Min(speed * dt, dist - stopDistance));
            }
            else
            {
                SetState(State.Attacking);
            }
        }

        void UpdateAttacking(float dt)
        {
            float dist = DistanceToTarget(out _);
            FaceTarget(false);

            // El jugador se aleja: vuelve a perseguirlo.
            if (dist > stopDistance + 0.35f)
            {
                SetState(State.Walking);
                return;
            }

            m_AttackTimer -= dt;
            if (m_AttackTimer <= 0f)
            {
                m_AttackTimer = attackInterval;
                m_Anim.TriggerAttack();
                var target = PlayerRef.Damageable;
                if (target != null && target.IsAlive)
                {
                    Vector3 head = TargetPosition();
                    Vector3 dir = (head - (transform.position + Vector3.up * Height * 0.6f)).normalized;
                    target.TakeDamage(new DamageInfo(attackDamage, head, dir, DamageSource.Zombie));
                }
            }
        }

        void ApplyTint(float flash)
        {
            if (tintRenderers == null) return;
            for (int i = 0; i < tintRenderers.Length; i++)
            {
                if (tintRenderers[i] == null) continue;
                m_Mpb.SetColor(BaseColor, Color.Lerp(m_BaseColors[i], Color.white, flash));
                tintRenderers[i].SetPropertyBlock(m_Mpb);
            }
        }

        /// <summary>Progreso de la muerte (0–1), para la animación.</summary>
        public float DeathProgress => m_State == State.Dying ? Mathf.Clamp01(m_StateTime / deathTime) : (m_State == State.Dead ? 1f : 0f);
        public float RiseProgress => m_State == State.Rising ? Mathf.Clamp01(m_StateTime / riseTime) : 1f;
        public float StateTime => m_StateTime;
    }
}
