using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B5 · Ataque definitivo ("Núcleo Solar").
    /// Carga: con el tiempo y con cada zombi eliminado (GameSettings.ultimateChargeMode). La barra está
    /// sobre la muñeca izquierda y late cuando está llena.
    /// Gesto: con la barra llena, cerrar el puño con la palma mirando al cielo (cualquier mano): la energía
    /// se acumula en la mano. Al abrir la mano, explosión alrededor del jugador: elimina a los zombis
    /// cercanos, deja quemaduras permanentes en las superficies de alrededor y avisa a A
    /// (GameEvents.UltimateTriggered) para cerrar los portales unos segundos.
    /// </summary>
    public class UltimateAttack : MonoBehaviour
    {
        enum State { Idle, Gathering, Exploding }

        [SerializeField] GestureDetector detector;
        [SerializeField] Material orbMaterial;
        [Tooltip("Material aditivo de la onda expansiva.")]
        [SerializeField] Material shockwaveMaterial;
        [SerializeField] Material barMaterial;

        [Header("Gesto")]
        [SerializeField] float gatherTime = 1.0f;
        [SerializeField, Range(0f, 1f)] float minGather = 0.5f;
        [Tooltip("Tiempo que se tolera perder el puño con la palma arriba sin abrir la mano.")]
        [SerializeField] float cancelGrace = 0.4f;

        [Header("Explosión")]
        [SerializeField] float radius = 4f;
        [SerializeField] float damage = 500f;
        [SerializeField] float shockwaveTime = 0.6f;
        [SerializeField] int scorchRays = 24;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly Collider[] s_Overlap = new Collider[128];

        State m_State;
        HandSide m_Hand;
        float m_Charge, m_Gather, m_Lost, m_WaveTime;
        Vector3 m_Center;

        Transform m_Orb, m_Wave, m_BarRoot, m_BarFill, m_Ring;
        Renderer m_OrbR, m_WaveR, m_FillR, m_RingR;
        Light m_Flash;
        AudioSource m_Hum;
        MaterialPropertyBlock m_Mpb;
        readonly HashSet<IDamageable> m_Hit = new HashSet<IDamageable>();

        /// <summary>Carga de la barra 0..1.</summary>
        public float Charge => m_Charge;
        public bool IsReady => m_Charge >= 1f;
        public bool IsGathering => m_State == State.Gathering;
        public float Radius => radius;
        /// <summary>(centro, radio, objetivos eliminados)</summary>
        public event System.Action<Vector3, float, int> Exploded;

        void Reset() => detector = GetComponent<GestureDetector>();

        void Awake()
        {
            m_Mpb = new MaterialPropertyBlock();
            m_Orb = MakeSphere("UltimateOrb", orbMaterial, out m_OrbR);
            m_Wave = MakeSphere("UltimateShockwave", shockwaveMaterial, out m_WaveR);

            // Anillo que se expande por el suelo real
            var ringGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            ringGo.name = "UltimateGroundRing";
            Destroy(ringGo.GetComponent<Collider>());
            ringGo.transform.SetParent(transform, false);
            m_Ring = ringGo.transform;
            m_RingR = ringGo.GetComponent<Renderer>();
            m_RingR.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (shockwaveMaterial) m_RingR.sharedMaterial = shockwaveMaterial;
            int powerLayer = Layers.Index(Layers.Power);
            if (powerLayer >= 0) ringGo.layer = powerLayer;
            ringGo.SetActive(false);

            m_BarRoot = new GameObject("UltimateBar").transform;
            m_BarRoot.SetParent(transform, false);
            MakeQuad("Bg", m_BarRoot, barMaterial, new Color(0.05f, 0.05f, 0.08f, 0.8f), out _);
            m_BarFill = MakeQuad("Fill", m_BarRoot, barMaterial, Color.white, out m_FillR);
            m_BarRoot.gameObject.SetActive(false);

            var flashGo = new GameObject("UltimateFlash");
            flashGo.transform.SetParent(transform, false);
            m_Flash = flashGo.AddComponent<Light>();
            m_Flash.type = LightType.Point;
            m_Flash.range = radius * 2f;
            m_Flash.intensity = 0f;
            m_Flash.enabled = false;

            var humGo = new GameObject("UltimateHum");
            humGo.transform.SetParent(transform, false);
            m_Hum = humGo.AddComponent<AudioSource>();
            m_Hum.clip = ProceduralSfx.Hum;
            m_Hum.loop = true;
            m_Hum.playOnAwake = false;
            m_Hum.spatialBlend = 0.5f;
        }

        Transform MakeSphere(string name, Material mat, out Renderer r)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (mat) r.sharedMaterial = mat;
            int layer = Layers.Index(Layers.Power);
            if (layer >= 0) go.layer = layer;
            go.SetActive(false);
            return go.transform;
        }

        Transform MakeQuad(string name, Transform parent, Material mat, Color c, out Renderer r)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (mat) r.sharedMaterial = mat;
            m_Mpb.SetColor(BaseColor, c);
            r.SetPropertyBlock(m_Mpb);
            return go.transform;
        }

        void OnEnable() => GameEvents.ZombieKilled += OnKill;
        void OnDisable() => GameEvents.ZombieKilled -= OnKill;

        void OnKill(Vector3 pos, Vector3 dir)
        {
            var s = GameSettings.Instance;
            if (s.ultimateChargeMode == UltimateChargeMode.Time || m_State == State.Exploding) return;
            AddCharge(1f / Mathf.Max(1, s.ultimateChargeKills));
        }

        /// <summary>Llena la barra (botón "Cargar al 100 %" del menú, para la demo).</summary>
        public void FillCharge() => AddCharge(1f);

        void AddCharge(float amount)
        {
            bool wasReady = IsReady;
            m_Charge = Mathf.Clamp01(m_Charge + amount);
            if (!wasReady && IsReady && PlayerRef.Head != null)
                ProceduralSfx.Play(ProceduralSfx.Respawn, PlayerRef.Head.position, 0.45f); // "¡Listo!"
        }

        void Update()
        {
            if (detector == null) detector = GestureDetector.Instance;
            var cam = Camera.main;
            if (detector == null || cam == null) return;
            float dt = Time.deltaTime;
            var s = GameSettings.Instance;

            bool powers = GameFlow.PowersEnabled;
            if (powers && m_State != State.Exploding && s.ultimateChargeMode != UltimateChargeMode.Kills)
                AddCharge(dt / Mathf.Max(1f, s.ultimateChargeSeconds));

            switch (m_State)
            {
                case State.Idle:
                    if (powers && IsReady)
                    {
                        if (IsGatherPose(HandSide.Right)) BeginGather(HandSide.Right);
                        else if (IsGatherPose(HandSide.Left)) BeginGather(HandSide.Left);
                    }
                    break;

                case State.Gathering:
                {
                    var hs = detector.GetState(m_Hand);
                    bool pose = powers && IsGatherPose(m_Hand);
                    if (pose)
                    {
                        m_Lost = 0f;
                        m_Gather = Mathf.Min(1f, m_Gather + dt / gatherTime);
                    }
                    else
                    {
                        m_Lost += dt;
                    }

                    // Abrir la mano = explotar (también justo después de perder el puño)
                    if (powers && m_Gather >= minGather && IsOpenHand(m_Hand))
                    {
                        Explode(cam.transform);
                        break;
                    }
                    if (!powers || m_Lost > cancelGrace || !hs.isTracked) { CancelGather(); break; }

                    m_Orb.gameObject.SetActive(true);
                    m_Orb.position = hs.palmPosition + Vector3.up * (0.06f + m_Gather * 0.05f);
                    float flicker = 1f + Mathf.Sin(Time.time * 35f) * 0.08f * m_Gather;
                    m_Orb.localScale = Vector3.one * Mathf.Lerp(0.03f, 0.13f, m_Gather) * flicker;
                    m_Mpb.SetColor(BaseColor, Color.Lerp(s.energyColor, Color.white, m_Gather * 0.5f) * Mathf.Lerp(1f, 2f, m_Gather));
                    m_OrbR.SetPropertyBlock(m_Mpb);
                    m_Hum.transform.position = m_Orb.position;
                    m_Hum.pitch = Mathf.Lerp(0.6f, 2.4f, m_Gather);
                    m_Hum.volume = Mathf.Lerp(0.1f, 0.5f, m_Gather);
                    break;
                }

                case State.Exploding:
                {
                    m_WaveTime += dt;
                    float k = Mathf.Clamp01(m_WaveTime / shockwaveTime);
                    float e = 1f - (1f - k) * (1f - k);
                    m_Wave.position = m_Center;
                    m_Wave.localScale = Vector3.one * (radius * 2f * e);
                    Color c = s.energyColor;
                    m_Mpb.SetColor(BaseColor, new Color(c.r, c.g, c.b, (1f - k) * 0.35f));
                    m_WaveR.SetPropertyBlock(m_Mpb);

                    // Anillo del suelo: más rápido que la esfera y más brillante
                    float kr = Mathf.Clamp01(m_WaveTime / (shockwaveTime * 0.8f));
                    float er = 1f - (1f - kr) * (1f - kr) * (1f - kr);
                    m_Ring.localScale = new Vector3(radius * 2.2f * er, radius * 2.2f * er, 1f);
                    m_Mpb.SetTexture("_BaseMap", FxTextures.Ring);
                    m_Mpb.SetColor(BaseColor, new Color(c.r, c.g, c.b, (1f - kr) * 1.2f));
                    m_RingR.SetPropertyBlock(m_Mpb);
                    m_Mpb.Clear();
                    m_Flash.intensity = Mathf.Lerp(8f, 0f, k * 1.5f);
                    if (k >= 1f)
                    {
                        m_Wave.gameObject.SetActive(false);
                        m_Ring.gameObject.SetActive(false);
                        m_Flash.enabled = false;
                        m_State = State.Idle;
                    }
                    break;
                }
            }

            UpdateBar(cam.transform, s.energyColor);
        }

        EnergyShield m_Shield;

        /// <summary>Con el escudo puesto (puño izquierdo) no se carga el definitivo (los dos usan el puño).</summary>
        bool ShieldUp()
        {
            if (m_Shield == null) m_Shield = FindFirstObjectByType<EnergyShield>();
            return m_Shield != null && m_Shield.IsActive;
        }

        bool IsGatherPose(HandSide side) =>
            detector.GetPose(side) == HandPose.Fist && detector.IsPalmUp(side) && !ShieldUp();

        bool IsOpenHand(HandSide side)
        {
            var p = detector.GetPose(side);
            if (p == HandPose.Open) return true;
            var hs = detector.GetState(side);
            return hs.isTracked && hs.Extension(Finger.Index) > 0.6f && hs.Extension(Finger.Middle) > 0.6f;
        }

        void BeginGather(HandSide side)
        {
            m_State = State.Gathering;
            m_Hand = side;
            m_Gather = 0f;
            m_Lost = 0f;
            m_Hum.Play();
        }

        void CancelGather()
        {
            m_State = State.Idle;
            m_Orb.gameObject.SetActive(false);
            m_Hum.Stop();
        }

        void Explode(Transform head)
        {
            // Primero el estado: las muertes de esta explosión llegan ya mismo por ZombieKilled
            // y no deben recargar el siguiente ataque definitivo.
            m_State = State.Exploding;
            m_Orb.gameObject.SetActive(false);
            m_Hum.Stop();
            m_Charge = 0f;
            m_Center = head.position - Vector3.up * 0.6f; // a la altura del pecho

            // Daño a todo lo que esté en el radio (menos el propio jugador)
            m_Hit.Clear();
            int n = Physics.OverlapSphereNonAlloc(m_Center, radius, s_Overlap, ~0, QueryTriggerInteraction.Collide);
            int kills = 0;
            for (int i = 0; i < n; i++)
            {
                var d = s_Overlap[i].GetComponentInParent<IDamageable>();
                if (d == null || !d.IsAlive || d is PlayerHealth || !m_Hit.Add(d)) continue;
                Vector3 p = s_Overlap[i].bounds.center;
                Vector3 dir = Vector3.ProjectOnPlane(p - m_Center, Vector3.up).normalized;
                d.TakeDamage(new DamageInfo(damage, p, dir, DamageSource.Ultimate));
                if (!d.IsAlive) kills++;
            }

            // Quemaduras en las superficies de alrededor (suelo, paredes, muebles)
            int mask = Layers.PowerHitMask;
            for (int i = 0; i < scorchRays; i++)
            {
                float yaw = i * 360f / scorchRays + Random.Range(-6f, 6f);
                float pitch = (i % 3) switch { 0 => 15f, 1 => 40f, _ => 70f }; // grados hacia abajo
                Vector3 d = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
                if (Physics.Raycast(m_Center, d, out RaycastHit hit, radius * 1.2f, mask, QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<IDamageable>() == null)
                {
                    GameEvents.RaisePowerImpacted(new PowerImpact(hit.point, hit.normal, hit.collider, DamageSource.Ultimate,
                        Random.Range(0.25f, 0.45f)));
                }
            }

            // Efectos
            m_WaveTime = 0f;
            m_Wave.gameObject.SetActive(true);
            float floorY = SGI.World.RoomModel.HasData ? SGI.World.RoomModel.FloorY : head.position.y - 1.6f;
            m_Ring.gameObject.SetActive(true);
            m_Ring.position = new Vector3(m_Center.x, floorY + 0.02f, m_Center.z);
            m_Ring.rotation = Quaternion.Euler(90f, 0f, 0f);
            m_Ring.localScale = Vector3.zero;
            m_Flash.transform.position = m_Center;
            m_Flash.color = GameSettings.Instance.energyColor;
            m_Flash.enabled = true;
            ProceduralSfx.Play(ProceduralSfx.Blast, m_Center, 0.75f);
            ProceduralSfx.Play(ProceduralSfx.Blast, m_Center + Vector3.up, 0.45f);

            GameEvents.RaiseUltimateTriggered(m_Center, radius);
            Exploded?.Invoke(m_Center, radius, kills);
            m_State = State.Exploding;
        }

        void UpdateBar(Transform head, Color energy)
        {
            var L = detector.GetState(HandSide.Left);
            bool show = L != null && L.isTracked;
            m_BarRoot.gameObject.SetActive(show);
            if (!show) return;

            const float w = 0.09f, h = 0.012f;
            Vector3 pos = L.wristPosition + Vector3.up * 0.05f;
            m_BarRoot.position = pos;
            m_BarRoot.rotation = Quaternion.LookRotation(pos - head.position, Vector3.up);
            var bg = m_BarRoot.GetChild(0);
            bg.localScale = new Vector3(w + 0.004f, h + 0.004f, 1f);
            bg.localPosition = new Vector3(0f, 0f, 0.001f);
            float f = m_Charge;
            m_BarFill.localScale = new Vector3(Mathf.Max(0.0001f, w * f), h, 1f);
            m_BarFill.localPosition = new Vector3(-w * 0.5f + w * f * 0.5f, 0f, 0f);

            float pulse = IsReady ? 0.6f + 0.4f * Mathf.Sin(Time.time * 8f) : 0.7f;
            Color c = IsReady ? Color.Lerp(energy, Color.white, 0.3f) * (1f + pulse) : energy * 0.8f;
            c.a = 1f;
            m_Mpb.SetColor(BaseColor, c);
            m_FillR.SetPropertyBlock(m_Mpb);
        }
    }
}
