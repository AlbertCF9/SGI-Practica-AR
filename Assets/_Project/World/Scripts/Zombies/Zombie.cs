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
    /// Camina por la ruta de la NavMesh de la sala (A7), rodeando los muebles; sin NavMesh, en línea recta.
    /// Puede aparecer levantándose del suelo (Spawn) o saliendo de un portal o de la puerta (A4):
    /// mientras sale, un plano de recorte oculta la parte que aún está dentro de la pared.
    /// </summary>
    [RequireComponent(typeof(ZombieAnimator))]
    public class Zombie : MonoBehaviour, IDamageable
    {
        public enum State { Rising, Walking, Attacking, Dying, Dead, Emerging }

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
        static readonly int ClipPlane = Shader.PropertyToID("_ClipPlane");
        static readonly Vector4 NoClip = new Vector4(0f, 0f, 0f, 1f);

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
        readonly NavPathFollower m_Path = new NavPathFollower();
        Vector4 m_Clip = new Vector4(0f, 0f, 0f, 1f);
        Vector3 m_EmergeDir;
        float m_EmergeLeft;
        float m_SpeedMul = 1f;

        /// <summary>La ruta actual tiene al menos dos puntos (para la depuración y las pruebas).</summary>
        public bool HasPath => m_Path.HasPath;
        public float SpeedMultiplier => m_SpeedMul;
        MaterialPropertyBlock m_Mpb;
        Color[] m_BaseColors;
        Color[] m_Variant;           // color de este zombi (variación por aparición)
        Collider[] m_Colliders;      // en caché: sin buscarlos en cada muerte
        Renderer[] m_OtherRenderers; // ojos, etc.: solo reciben el plano de recorte
        bool m_TintDirty;
        float m_SpeedVariation = 1f;

        // Ropa: cada zombi lleva un color distinto
        static readonly Color[] ClothPalette =
        {
            new Color(0.28f, 0.22f, 0.20f), new Color(0.17f, 0.21f, 0.31f), new Color(0.31f, 0.29f, 0.24f),
            new Color(0.33f, 0.12f, 0.12f), new Color(0.15f, 0.15f, 0.16f), new Color(0.22f, 0.27f, 0.18f),
        };

        void Awake()
        {
            m_Anim = GetComponent<ZombieAnimator>();
            m_Mpb = new MaterialPropertyBlock();
            m_BaseColors = new Color[tintRenderers != null ? tintRenderers.Length : 0];
            for (int i = 0; i < m_BaseColors.Length; i++)
                m_BaseColors[i] = tintRenderers[i].sharedMaterial.HasProperty(BaseColor)
                    ? tintRenderers[i].sharedMaterial.GetColor(BaseColor) : Color.white;
            m_Variant = (Color[])m_BaseColors.Clone();
            m_Colliders = GetComponentsInChildren<Collider>(true);

            var others = new System.Collections.Generic.List<Renderer>();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                if (System.Array.IndexOf(tintRenderers, r) < 0) others.Add(r);
            m_OtherRenderers = others.ToArray();
        }

        /// <summary>Variación de aspecto y velocidad para que no parezcan clones.</summary>
        void Randomize()
        {
            Color cloth = ClothPalette[UnityEngine.Random.Range(0, ClothPalette.Length)];
            float skinShade = UnityEngine.Random.Range(0.82f, 1.1f);
            float skinGreen = UnityEngine.Random.Range(0.9f, 1.12f);
            for (int i = 0; i < m_BaseColors.Length; i++)
            {
                Color b = m_BaseColors[i];
                bool isCloth = b.r + b.g + b.b < 0.9f;
                m_Variant[i] = isCloth
                    ? cloth * UnityEngine.Random.Range(0.92f, 1.08f)
                    : new Color(b.r * skinShade, b.g * skinShade * skinGreen, b.b * skinShade, b.a);
                m_Variant[i].a = b.a;
            }
            m_SpeedVariation = UnityEngine.Random.Range(0.9f, 1.12f);
            m_TintDirty = true;
        }

        /// <summary>Pone el zombi en juego en esa posición (en el suelo). Sirve también para reutilizar zombis.</summary>
        public void Activate(Vector3 position)
        {
            Prepare(position);
            FaceTarget(true);
            SetState(State.Rising);
            ApplyTint(0f);
        }

        /// <summary>
        /// A4 · Sale de un portal o de la puerta: empieza detrás de la pared (inside) y camina en outDir
        /// la distancia indicada. clipPlane (a, b, c, d) oculta lo que queda detrás de la pared.
        /// </summary>
        public void ActivateEmerging(Vector3 inside, Vector3 outDir, Vector4 clipPlane, float distance)
        {
            Prepare(inside);
            outDir.y = 0f;
            m_EmergeDir = outDir.sqrMagnitude > 0.001f ? outDir.normalized : transform.forward;
            m_EmergeLeft = distance;
            m_Clip = clipPlane;
            transform.rotation = Quaternion.LookRotation(m_EmergeDir, Vector3.up);
            SetState(State.Emerging);
            ApplyTint(0f);
        }

        /// <summary>Dificultad de la oleada (B8): multiplica la velocidad y la vida de este zombi.</summary>
        public void ApplyDifficulty(float speedMultiplier, float healthMultiplier)
        {
            m_SpeedMul = Mathf.Max(0.1f, speedMultiplier);
            m_Health = maxHealth * Mathf.Max(0.1f, healthMultiplier);
        }

        void Prepare(Vector3 position)
        {
            gameObject.SetActive(true);
            position.y = RoomModel.HasData ? RoomModel.FloorY : position.y;
            transform.position = position;

            Height = ZombieSizing.ComputeHeight() * UnityEngine.Random.Range(0.94f, 1.06f);
            if (model != null) model.localScale = Vector3.one * (Height / modelBaseHeight);

            m_Health = maxHealth;
            m_SpeedMul = 1f;
            KilledSilently = false;
            m_Flash = 0f;
            m_AttackTimer = attackInterval * 0.5f;
            m_Clip = NoClip;
            m_Path.Reset();
            Randomize();
        }

        // ------------------------------------------------------------------ IDamageable

        public void TakeDamage(DamageInfo info)
        {
            if (!IsAlive) return;
            m_Health -= info.amount;
            m_Flash = 1f;
            m_TintDirty = true;
            if (m_Health > 0f && m_State != State.Emerging && m_State != State.Rising)
            {
                // Reacción al golpe: retrocede un poco y echa el cuerpo atrás
                Vector3 push = info.direction; push.y = 0f;
                if (push.sqrMagnitude > 0.001f) transform.position += push.normalized * Mathf.Min(0.08f, info.amount * 0.003f);
                m_Anim.TriggerHit();
            }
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
            foreach (var c in m_Colliders) c.enabled = false;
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
            if (s == State.Rising || s == State.Emerging)
                foreach (var c in m_Colliders) c.enabled = true;
            m_Anim.OnStateChanged(s);
        }

        void Update()
        {
            if (m_State == State.Dead) return;
            float dt = Time.deltaTime;
            m_StateTime += dt;

            // Solo se actualizan los colores cuando cambian (parpadeo, recorte, aparición)
            if (m_Flash > 0f || m_TintDirty)
            {
                m_Flash = Mathf.MoveTowards(m_Flash, 0f, dt * 6f);
                ApplyTint(m_Flash);
                m_TintDirty = m_Flash > 0f;
            }

            switch (m_State)
            {
                case State.Rising:
                    FaceTarget(false);
                    if (m_StateTime >= riseTime) SetState(State.Walking);
                    break;

                case State.Emerging:
                {
                    float step = baseSpeed * GameSettings.Instance.zombieSpeed * m_SpeedMul * m_SpeedVariation * 0.8f * dt;
                    transform.position += m_EmergeDir * step;
                    m_EmergeLeft -= step;
                    if (m_EmergeLeft <= 0f)
                    {
                        m_Clip = NoClip; // ya está entero dentro de la sala
                        m_TintDirty = true;
                        SetState(State.Walking);
                    }
                    break;
                }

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
            float dist = DistanceToTarget(out _);

            if (dist > stopDistance)
            {
                // A7: dirección según la ruta de la NavMesh (rodea los muebles)
                Vector3 dir = m_Path.Steer(transform.position, TargetPosition());
                if (dir.sqrMagnitude < 0.0001f) DistanceToTarget(out dir);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 6f);
                float speed = baseSpeed * GameSettings.Instance.zombieSpeed * m_SpeedMul * m_SpeedVariation;
                transform.position += dir * Mathf.Min(speed * dt, dist - stopDistance);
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
                m_Mpb.SetColor(BaseColor, Color.Lerp(m_Variant[i], Color.white, flash));
                m_Mpb.SetVector(ClipPlane, m_Clip);
                tintRenderers[i].SetPropertyBlock(m_Mpb);
            }
            // Ojos y demás piezas: solo el recorte (conservan su color)
            if (m_OtherRenderers != null)
            {
                m_Mpb.Clear();
                m_Mpb.SetVector(ClipPlane, m_Clip);
                foreach (var r in m_OtherRenderers) if (r != null) r.SetPropertyBlock(m_Mpb);
            }
        }

        /// <summary>Progreso de la muerte (0–1), para la animación.</summary>
        public float DeathProgress => m_State == State.Dying ? Mathf.Clamp01(m_StateTime / deathTime) : (m_State == State.Dead ? 1f : 0f);
        public float RiseProgress => m_State == State.Rising ? Mathf.Clamp01(m_StateTime / riseTime) : 1f;
        public float StateTime => m_StateTime;
    }
}
