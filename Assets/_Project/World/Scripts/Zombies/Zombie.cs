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
        public enum State { Rising, Walking, Attacking, Dying, Dead, Emerging, Crossing, Hiding }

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
        static readonly int RimColor = Shader.PropertyToID("_RimColor");
        static readonly int ClothColor = Shader.PropertyToID("_ClothColor");
        static readonly int PantsColor = Shader.PropertyToID("_PantsColor");
        static readonly int FlashId = Shader.PropertyToID("_Flash");
        static readonly Vector4 NoClip = new Vector4(0f, 0f, 0f, 1f);

        public bool IsAlive => m_State != State.Dying && m_State != State.Dead;
        public State Current => m_State;
        public float Health => m_Health;
        public float Height { get; private set; }

        /// <summary>Los zombis pueden esconderse detrás de muebles (se puede apagar para depurar o para las pruebas).</summary>
        public static bool HidingEnabled = true;

        /// <summary>
        /// Saltar muebles (y los brincos del saltador). Lo decide el director de oleadas: en el modo oleadas solo a
        /// partir de una oleada alta, para que al principio los zombis se limiten a rodear los muebles.
        /// En las gafas es lo único que hacen con los muebles además de rodearlos (trepar, pasar por debajo y
        /// esconderse siguen solo en el editor) y cada salto se valida con la NavMesh.
        /// </summary>
        public static bool JumpingAllowed = true;
        /// <summary>
        /// El reptante pasa por debajo de las mesas (solo en el editor). Apagado: en la sala real la mesa es un bloque
        /// y parecía que la atravesaba; así rodea los muebles por la NavMesh como los caminantes.
        /// </summary>
        public static bool CrawlUnderTables = false;
        /// <summary>Probabilidad de esconderse cada vez que se dan las condiciones (se evalúa una vez por segundo).</summary>
        public static float HideChance = 0.45f;

        /// <summary>Permite que se esconda ya (sin esperar la pausa inicial). Para las pruebas.</summary>
        public void DebugAllowHideNow() => m_HideCooldown = 0f;

        /// <summary>Se avisa cuando el zombi ya no se usa (el spawner lo recoge para reutilizarlo).</summary>
        public event Action<Zombie> Finished;

        State m_State = State.Dead;
        float m_Health, m_StateTime, m_Flash, m_AttackTimer;
        Vector3 m_DeathDir;
        ZombieAnimator m_Anim;
        ZombieLook m_Look;
        Color m_Cloth = new Color(0.28f, 0.22f, 0.2f), m_Pants = new Color(0.17f, 0.18f, 0.22f);

        // Pantalones: vaqueros, marrones, grises y verdes apagados
        static readonly Color[] PantsPalette =
        {
            new Color(0.16f, 0.2f, 0.32f), new Color(0.12f, 0.14f, 0.2f), new Color(0.26f, 0.21f, 0.15f),
            new Color(0.2f, 0.2f, 0.2f), new Color(0.2f, 0.22f, 0.15f), new Color(0.3f, 0.28f, 0.24f),
        };
        readonly NavPathFollower m_Path = new NavPathFollower();
        Vector4 m_Clip = new Vector4(0f, 0f, 0f, 1f);
        Vector3 m_EmergeDir;
        float m_EmergeLeft;
        float m_SpeedMul = 1f;
        float m_HealthMul = 1f;
        float m_MaxHealth;

        // A9 · tipo
        ZombieTypes m_Type = ZombieTypes.Walker;
        ZombieTraits m_Traits = ZombieTraits.For(ZombieTypes.Walker);
        CapsuleCollider m_Capsule;
        Vector3 m_CapsuleCenter;
        float m_CapsuleHeight, m_CapsuleRadius;
        int m_CapsuleDir;

        // A8 · muebles
        bool m_Approaching;
        FurnitureHit m_ApproachHit;
        CrossKind m_ApproachKind;
        CrossKind m_CrossKind;
        Vector3 m_CrossFrom, m_CrossTo;
        float m_CrossTop, m_CrossT, m_CrossDur;
        float m_BehaviourTimer, m_CrossCooldown, m_HideCooldown, m_LeapTimer, m_StuckTime;
        Vector3 m_HideSpot;
        float m_HideWait;
        bool m_HideArrived;
        SceneSurface m_LastCrossed;
        int m_Crossings, m_Hides;

        /// <summary>La ruta actual tiene al menos dos puntos (para la depuración y las pruebas).</summary>
        public bool HasPath => m_Path.HasPath;
        public float SpeedMultiplier => m_SpeedMul;
        public ZombieTypes Type => m_Type;
        public ZombieTraits Traits => m_Traits;
        public CrossKind Cross => m_CrossKind;
        public float CrossProgress => m_State == State.Crossing ? Mathf.Clamp01(m_CrossT / Mathf.Max(0.01f, m_CrossDur)) : 0f;
        public float CrossHeight => m_CrossTop;
        public bool HideWaiting => m_State == State.Hiding && m_HideArrived;
        public bool IsCrawler => m_Type == ZombieTypes.Crawler;
        /// <summary>Veces que ha cruzado un mueble y que se ha escondido desde que apareció (para las pruebas).</summary>
        public int Crossings => m_Crossings;
        public int Hides => m_Hides;
        public float MaxHealth => m_MaxHealth;

        // A13 · jefe final
        public const float BossScale = 1.45f;
        static readonly Color BossRim = new Color(1f, 0.12f, 0.08f);
        /// <summary>Este zombi es el jefe (más grande, lento y resistente, con barra de vida).</summary>
        public bool IsBoss { get; private set; }
        /// <summary>Se avisa cuando el jugador mata a un jefe (posición del pecho).</summary>
        public static event Action<Vector3> BossDefeated;
        float m_DamageMul = 1f;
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

        // Separación: los zombis activos se apartan un poco entre sí para no quedar superpuestos
        static readonly System.Collections.Generic.List<Zombie> s_Active = new System.Collections.Generic.List<Zombie>();
        const float SeparationRadius = 0.5f;
        static int s_NextSepId;
        readonly int m_SepId = ++s_NextSepId;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetActiveList() => s_Active.Clear();

        void OnEnable() { if (!s_Active.Contains(this)) s_Active.Add(this); }
        void OnDisable() => s_Active.Remove(this);

        void Separate(float dt)
        {
            Vector3 p = transform.position;
            Vector3 push = Vector3.zero;
            float r = SeparationRadius * transform.localScale.x;
            for (int i = 0; i < s_Active.Count; i++)
            {
                var o = s_Active[i];
                if (o == this || o.m_State == State.Dying || o.m_State == State.Dead) continue;
                Vector3 d = p - o.transform.position;
                d.y = 0f;
                float sq = d.sqrMagnitude;
                if (sq >= r * r) continue;
                float dist = Mathf.Sqrt(sq);
                // Si están exactamente en el mismo punto, se separan hacia un lado fijo según su id
                Vector3 n = dist > 0.001f ? d / dist : (m_SepId > o.m_SepId ? transform.right : -transform.right);
                push += n * (1f - dist / r);
            }
            if (push.sqrMagnitude > 0f) MoveSafely(Vector3.ClampMagnitude(push, 1f) * (0.9f * dt));
        }

        void Awake()
        {
            m_Anim = GetComponent<ZombieAnimator>();
            m_Look = GetComponent<ZombieLook>();
            m_Mpb = new MaterialPropertyBlock();
            m_BaseColors = new Color[tintRenderers != null ? tintRenderers.Length : 0];
            for (int i = 0; i < m_BaseColors.Length; i++)
                m_BaseColors[i] = tintRenderers[i].sharedMaterial.HasProperty(BaseColor)
                    ? tintRenderers[i].sharedMaterial.GetColor(BaseColor) : Color.white;
            m_Variant = (Color[])m_BaseColors.Clone();
            m_Colliders = GetComponentsInChildren<Collider>(true);
            m_Capsule = GetComponentInChildren<CapsuleCollider>(true);
            if (m_Capsule != null)
            {
                m_CapsuleCenter = m_Capsule.center; m_CapsuleHeight = m_Capsule.height;
                m_CapsuleRadius = m_Capsule.radius; m_CapsuleDir = m_Capsule.direction;
            }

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
            // Ropa más clara que la piel en brillo para que se distingan bien sobre el passthrough
            m_Cloth = cloth * UnityEngine.Random.Range(1.4f, 1.8f);
            m_Pants = PantsPalette[UnityEngine.Random.Range(0, PantsPalette.Length)] * UnityEngine.Random.Range(1.2f, 1.5f);
            if (m_Look != null) m_Look.Randomize();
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
            m_HealthMul = Mathf.Max(0.1f, healthMultiplier);
            m_MaxHealth = maxHealth * m_Traits.health * m_HealthMul;
            m_Health = m_MaxHealth;
        }

        /// <summary>
        /// A9 · Cambia el tipo de este zombi (vida, velocidad, contorno y forma de cruzar los muebles).
        /// Al aparecer ya se elige uno al azar entre GameSettings.allowedTypes; esto sirve para forzarlo.
        /// </summary>
        public void SetType(ZombieTypes type)
        {
            if (type == ZombieTypes.None || type == ZombieTypes.All) type = ZombieTypes.Walker;
            m_Type = type;
            m_Traits = ZombieTraits.For(type);
            if (m_Look != null) m_Look.ApplyType(type);
            m_MaxHealth = maxHealth * m_Traits.health * m_HealthMul;
            m_Health = m_MaxHealth;
            ConfigureCapsule();
            m_TintDirty = true;
        }

        /// <summary>El reptante va a ras de suelo: su colisionador se tumba para que los disparos le acierten.</summary>
        void ConfigureCapsule()
        {
            if (m_Capsule == null) return;
            if (m_Type == ZombieTypes.Crawler)
            {
                m_Capsule.direction = 2;
                m_Capsule.height = 1.45f;
                m_Capsule.radius = 0.26f;
                m_Capsule.center = new Vector3(0f, 0.28f, -0.3f);
            }
            else
            {
                m_Capsule.direction = m_CapsuleDir;
                m_Capsule.height = m_CapsuleHeight;
                m_Capsule.radius = m_CapsuleRadius;
                m_Capsule.center = m_CapsuleCenter;
            }
        }

        /// <summary>Punto del pecho (donde nace la sangre al morir).</summary>
        public Vector3 ChestPoint => m_Type == ZombieTypes.Crawler
            ? transform.position + Vector3.up * 0.3f
            : transform.position + Vector3.up * (Height * 0.6f);

        void Prepare(Vector3 position)
        {
            gameObject.SetActive(true);
            position.y = RoomModel.HasData ? RoomModel.FloorY : position.y;
            transform.position = position;

            Height = ZombieSizing.ComputeHeight() * UnityEngine.Random.Range(0.94f, 1.06f);
            if (model != null) model.localScale = Vector3.one * (Height / modelBaseHeight);

            m_HealthMul = 1f;
            m_SpeedMul = 1f;
            KilledSilently = false;
            m_Approaching = false; m_StuckTime = 0f; m_CrossCooldown = 0f; m_LastCrossed = null;
            m_HideCooldown = Time.time + UnityEngine.Random.Range(1f, 3f);
            m_LeapTimer = UnityEngine.Random.Range(2.5f, 4.5f);
            m_BehaviourTimer = UnityEngine.Random.Range(0f, 0.2f);
            m_Crossings = 0; m_Hides = 0;
            SetType(ZombieTraits.Pick(GameSettings.Instance.allowedTypes));
            m_Flash = 0f;
            m_AttackTimer = attackInterval * 0.5f;
            m_Clip = NoClip;
            m_Path.Reset();
            Randomize();

            // Un zombi reutilizado que fue jefe vuelve a ser normal
            IsBoss = false;
            m_DamageMul = 1f;
            transform.localScale = Vector3.one;
            if (m_BossBar != null) m_BossBar.enabled = false;
        }

        BossHealthBar m_BossBar;

        /// <summary>
        /// A13 · Convierte este zombi en el jefe: más grande y lento, con mucha más vida y más daño, brillo rojo y
        /// barra de vida. Rodea los muebles (no trepa ni se esconde). Llamar después de ApplyDifficulty.
        /// </summary>
        public void MakeBoss(float healthMultiplier = 10f, float damageMultiplier = 2.5f)
        {
            if (!IsAlive) return;
            SetType(ZombieTypes.Walker);
            IsBoss = true;
            transform.localScale = Vector3.one * BossScale;
            Height *= BossScale;
            m_SpeedMul *= 0.75f;
            m_MaxHealth *= Mathf.Max(1f, healthMultiplier);
            m_Health = m_MaxHealth;
            m_DamageMul = Mathf.Max(1f, damageMultiplier);
            m_Cloth = new Color(0.5f, 0.06f, 0.05f);
            m_TintDirty = true;
            if (m_BossBar == null) m_BossBar = gameObject.AddComponent<BossHealthBar>();
            m_BossBar.enabled = true;
        }

        // ------------------------------------------------------------------ IDamageable

        public void TakeDamage(DamageInfo info)
        {
            if (!IsAlive) return;
            if (m_State == State.Hiding) { m_HideCooldown = Time.time + 6f; SetState(State.Walking); }
            m_Health -= info.amount;
            m_Flash = 1f;
            m_TintDirty = true;
            if (m_Health > 0f && !IsBoss && m_State != State.Emerging && m_State != State.Rising && m_State != State.Crossing)
            {
                // Reacción al golpe: retrocede un poco y echa el cuerpo atrás
                Vector3 push = info.direction; push.y = 0f;
                if (push.sqrMagnitude > 0.001f) MoveSafely(push.normalized * Mathf.Min(0.08f, info.amount * 0.003f));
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
            GameEvents.RaiseZombieKilled(ChestPoint, m_DeathDir);
            if (IsBoss) BossDefeated?.Invoke(ChestPoint);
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
                    float step = CurrentSpeed * 0.8f * dt;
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
                    if (m_State == State.Walking && !m_Approaching) Separate(dt);
                    break;

                case State.Attacking:
                    UpdateAttacking(dt);
                    Separate(dt);
                    break;

                case State.Crossing:
                    UpdateCrossing(dt);
                    break;

                case State.Hiding:
                    UpdateHiding(dt);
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

        void MoveSafely(Vector3 delta)
        {
            if (RoomNavMesh.TryMove(transform.position, delta, out var next)) transform.position = next;
        }

        static readonly float[] s_SlideAngles = { 0f, 35f, -35f, 70f, -70f };

        /// <summary>Avanza en dir; si una esquina o el borde de la zona caminable lo bloquea, prueba a
        /// rodearlo girando un poco a cada lado. Devuelve false si no ha podido moverse.</summary>
        bool MoveAround(Vector3 dir, float step)
        {
            foreach (float a in s_SlideAngles)
            {
                Vector3 d = Quaternion.AngleAxis(a, Vector3.up) * dir;
                if (RoomNavMesh.TryMove(transform.position, d * step, out var next))
                {
                    transform.position = next;
                    return true;
                }
            }
            return false;
        }

        /// <summary>Lleva atascado un rato: se recoloca en el punto caminable más cercano y recalcula la ruta.</summary>
        void Unstick()
        {
            m_StuckTime = 0f;
            m_Path.Reset();
            if (RoomNavMesh.IsReady && RoomNavMesh.TrySample(transform.position, 1.0f, out var p))
            {
                // Solo lo justo para volver a la zona caminable; si ya está en ella, basta con la ruta nueva
                transform.position = new Vector3(p.x, transform.position.y, p.z);
            }
        }

        void UpdateWalking(float dt)
        {
            float dist = DistanceToTarget(out Vector3 straight);

            if (dist > stopDistance)
            {
                if ((RoomModel.IsEditorRoom || JumpingAllowed) && UpdateFurnitureBehaviour(dt, dist, straight)) return;

                // A7: dirección según la ruta de la NavMesh (rodea los muebles)
                Vector3 dir = m_Path.Steer(transform.position, TargetPosition());
                // Sin ruta completa (jugador junto a un mueble o una pared): va directo hacia él
                if (dir.sqrMagnitude < 0.0001f) dir = straight;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 6f);
                // Arranca poco a poco (tras levantarse o atacar) y avanza a tirones, al ritmo de sus pasos
                float ramp = Mathf.Clamp01(m_StateTime / 0.35f);
                float gait = IsCrawler ? 1f : m_Anim.Gait;
                float step = Mathf.Min(CurrentSpeed * gait * ramp * dt, dist - stopDistance);
                if (step > 0f)
                {
                    if (MoveAround(dir, step)) m_StuckTime = 0f;
                    else m_StuckTime += dt;
                }
                if (m_StuckTime > 1.5f) Unstick();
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
                    target.TakeDamage(new DamageInfo(attackDamage * m_DamageMul, head, dir, DamageSource.Zombie));
                }
            }
        }


        // ------------------------------------------------------------------ A8 · muebles

        /// <summary>Velocidad actual en m/s (ajustes, oleada, tipo y variación propia).</summary>
        public float CurrentSpeed => baseSpeed * GameSettings.Instance.zombieSpeed * m_SpeedMul * m_Traits.speed * m_SpeedVariation;

        /// <summary>
        /// Trepador, saltador y reptante cruzan los muebles que hay en su línea recta hacia el jugador;
        /// todos (menos el saltador) pueden esconderse detrás de un mueble cuando el jugador los mira.
        /// Devuelve true si este fotograma ya se ha movido el zombi.
        /// </summary>
        bool UpdateFurnitureBehaviour(float dt, float dist, Vector3 straight)
        {
            m_BehaviourTimer -= dt;
            if (m_BehaviourTimer <= 0f)
            {
                m_BehaviourTimer = 0.2f;
                EvaluateFurniture(dist, straight);
                if (m_State != State.Walking) return true;   // ha empezado a esconderse
            }

            if (m_Type == ZombieTypes.Jumper && JumpingAllowed && !m_Approaching && dist > 3f)
            {
                m_LeapTimer -= dt;
                if (m_LeapTimer <= 0f)
                {
                    m_LeapTimer = UnityEngine.Random.Range(3.5f, 5.5f);
                    if (TryBeginLeap(straight)) return true;
                }
            }

            if (!m_Approaching) return false;

            // Va en línea recta hacia donde entra en el mueble.
            Vector3 to = m_ApproachHit.entry - transform.position; to.y = 0f;
            float d = to.magnitude;
            if (d < 0.12f)
            {
                m_Approaching = false;
                BeginCrossing(m_ApproachHit, m_ApproachKind);
                return true;
            }
            Vector3 dir = to / d;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 8f);
            transform.position += dir * Mathf.Min(CurrentSpeed * dt, d);
            return true;
        }

        void EvaluateFurniture(float dist, Vector3 straight)
        {
            // 1) cruzar el mueble que corta la línea hacia el jugador
            m_Approaching = false;
            if (m_Type != ZombieTypes.Walker && Time.time >= m_CrossCooldown && RoomModel.HasData
                && FurnitureCrossing.TryFind(transform.position, straight, 3.5f, out var hit, m_LastCrossed)
                && hit.exitDist < dist - stopDistance * 0.5f
                && FurnitureCrossing.CanCross(m_Type, hit, out var kind)
                && CrossAllowed(kind) && LandingOnNavMesh(hit))
            {
                m_Approaching = true;
                m_ApproachHit = hit;
                m_ApproachKind = kind;
                return;
            }

            // 2) esconderse detrás de un mueble si el jugador lo está mirando
            if (RoomModel.IsEditorRoom && HidingEnabled && !IsBoss && m_Type != ZombieTypes.Jumper && Time.time >= m_HideCooldown && dist > 2.5f && dist < 7f
                && UnityEngine.Random.value < HideChance)
            {
                m_HideCooldown = Time.time + 1.2f;   // no se evalúa a cada fotograma
                if (TryBeginHiding()) return;
            }
        }

        /// <summary>Saltar depende de la oleada; trepar y pasar por debajo, solo en el editor (como antes).</summary>
        static bool CrossAllowed(CrossKind kind) =>
            kind == CrossKind.Jump ? JumpingAllowed : kind == CrossKind.Under ? CrawlUnderTables && RoomModel.IsEditorRoom : RoomModel.IsEditorRoom;

        /// <summary>Al otro lado del mueble hay suelo caminable (en las gafas no se aterriza fuera de la sala).</summary>
        static bool LandingOnNavMesh(in FurnitureHit hit)
        {
            if (!RoomNavMesh.IsReady) return true;
            Vector3 dir = hit.exit - hit.entry; dir.y = 0f;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : Vector3.zero;
            return RoomNavMesh.TrySample(hit.exit + dir * 0.35f, 0.35f, out _);
        }

        bool TryBeginHiding()
        {
            var cam = PlayerRef.Head != null ? PlayerRef.Head : (Camera.main != null ? Camera.main.transform : null);
            if (cam == null || !RoomModel.HasData) return false;

            Vector3 mid = transform.position + Vector3.up * (Height * 0.5f);
            if (Vector3.Angle(cam.forward, mid - cam.position) > 35f) return false;   // no lo está mirando
            if (!FurnitureCrossing.TryFindHidingSpot(transform.position, cam.position, 2.8f, out Vector3 spot)) return false;
            if (RoomNavMesh.IsReady)
            {
                if (!RoomNavMesh.TrySample(spot, 0.6f, out Vector3 nav)) return false;
                spot = nav;
            }

            m_HideSpot = spot;
            m_HideArrived = false;
            m_HideWait = UnityEngine.Random.Range(1.6f, 3.2f);
            m_Hides++;
            m_Path.Reset();
            m_Approaching = false;
            SetState(State.Hiding);
            return true;
        }

        void UpdateHiding(float dt)
        {
            if (!m_HideArrived)
            {
                Vector3 to = m_HideSpot - transform.position; to.y = 0f;
                float d = to.magnitude;
                if (d < 0.2f || m_StateTime > 6f) m_HideArrived = true;
                else
                {
                    Vector3 dir = m_Path.Steer(transform.position, m_HideSpot);
                    if (dir.sqrMagnitude < 0.0001f) dir = to / d;
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir, Vector3.up), dt * 6f);
                    transform.position += dir * Mathf.Min(CurrentSpeed * dt, d);
                    return;
                }
                m_StateTime = 0f;
            }

            // Espera agachado y vuelve a salir.
            FaceTarget(false);
            if (m_StateTime >= m_HideWait)
            {
                m_HideCooldown = Time.time + 9f;
                m_Path.Reset();
                SetState(State.Walking);
            }
        }

        bool TryBeginLeap(Vector3 straight)
        {
            Vector3 from = transform.position;
            Vector3 to = from + straight * 1.2f;
            if (RoomNavMesh.IsReady && !RoomNavMesh.TrySample(to, 0.4f, out to)) return false;
            if (FurnitureCrossing.TryFind(from, straight, 1.4f, out _)) return false;   // hay un mueble en medio
            m_CrossKind = CrossKind.Leap;
            StartCrossing(from, new Vector3(to.x, from.y, to.z), 0.35f, 1.0f);
            return true;
        }

        void BeginCrossing(in FurnitureHit hit, CrossKind kind)
        {
            m_CrossKind = kind;
            m_LastCrossed = hit.box;
            m_CrossCooldown = Time.time + 1.2f;
            Vector3 dir = hit.exit - hit.entry; dir.y = 0f;
            dir = dir.sqrMagnitude > 0.0001f ? dir.normalized : transform.forward;
            Vector3 from, to;
            float peak, dur;
            switch (kind)
            {
                case CrossKind.Jump:
                    // Salta desde un poco antes del mueble hasta un poco después
                    from = hit.entry - dir * 0.35f;
                    to = hit.exit + dir * 0.35f;
                    peak = hit.top + 0.3f;
                    dur = 1.0f + hit.Length * 0.3f;
                    break;
                case CrossKind.Under:
                    from = hit.entry - dir * 0.1f;
                    to = hit.exit + dir * 0.3f;
                    peak = 0f;
                    dur = Mathf.Max(0.8f, Vector3.Distance(from, to) / Mathf.Max(0.2f, CurrentSpeed * 0.8f));
                    break;
                default: // Climb
                    from = hit.entry - dir * 0.15f;
                    to = hit.exit + dir * 0.25f;
                    peak = hit.top;
                    dur = 1.1f + Vector3.Distance(from, to) / Mathf.Max(0.2f, CurrentSpeed * 0.7f);
                    break;
            }
            from.y = transform.position.y; to.y = transform.position.y;
            m_Crossings++;
            StartCrossing(from, to, peak, dur);
        }

        void StartCrossing(Vector3 from, Vector3 to, float peak, float duration)
        {
            m_CrossFrom = from; m_CrossTo = to; m_CrossTop = peak;
            m_CrossT = 0f; m_CrossDur = duration;
            SetState(State.Crossing);
        }

        void UpdateCrossing(float dt)
        {
            m_CrossT += dt;
            float t = Mathf.Clamp01(m_CrossT / m_CrossDur);
            Vector3 p = Vector3.Lerp(m_CrossFrom, m_CrossTo, t);
            float floor = RoomModel.HasData ? RoomModel.FloorY : m_CrossFrom.y;

            float h;
            switch (m_CrossKind)
            {
                case CrossKind.Climb:
                {
                    // Sube por el frente (25 %), cruza por arriba y baja (25 %)
                    float up = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / 0.25f));
                    float down = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((t - 0.75f) / 0.25f));
                    h = m_CrossTop * (up - down);
                    break;
                }
                case CrossKind.Jump:
                case CrossKind.Leap:
                    h = 4f * m_CrossTop * t * (1f - t);
                    break;
                default: // Under
                    h = 0f;
                    break;
            }
            p.y = floor + h;
            transform.position = p;

            Vector3 dir = m_CrossTo - m_CrossFrom; dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir.normalized, Vector3.up), dt * 10f);

            if (t >= 1f)
            {
                var end = transform.position; end.y = floor;
                transform.position = end;
                m_Path.Reset();
                SetState(State.Walking);
            }
        }

        void ApplyTint(float flash)
        {
            if (tintRenderers == null) return;
            for (int i = 0; i < tintRenderers.Length; i++)
            {
                if (tintRenderers[i] == null) continue;
                m_Mpb.SetColor(BaseColor, Color.Lerp(m_Variant[i], Color.white, flash));
                m_Mpb.SetColor(ClothColor, m_Cloth);
                m_Mpb.SetColor(PantsColor, m_Pants);
                m_Mpb.SetFloat(FlashId, flash);
                m_Mpb.SetVector(ClipPlane, m_Clip);
                m_Mpb.SetColor(RimColor, IsBoss ? BossRim : m_Traits.rim);
                tintRenderers[i].SetPropertyBlock(m_Mpb);
            }
            // Ojos y demás piezas: solo el recorte (conservan su color)
            if (m_OtherRenderers != null)
            {
                m_Mpb.Clear();
                m_Mpb.SetVector(ClipPlane, m_Clip);
                m_Mpb.SetColor(RimColor, IsBoss ? BossRim : m_Traits.rim);
                foreach (var r in m_OtherRenderers) if (r != null) r.SetPropertyBlock(m_Mpb);
            }
        }

        /// <summary>Progreso de la muerte (0–1), para la animación.</summary>
        public float DeathProgress => m_State == State.Dying ? Mathf.Clamp01(m_StateTime / deathTime) : (m_State == State.Dead ? 1f : 0f);
        public float RiseProgress => m_State == State.Rising ? Mathf.Clamp01(m_StateTime / riseTime) : 1f;
        public float StateTime => m_StateTime;
    }
}
