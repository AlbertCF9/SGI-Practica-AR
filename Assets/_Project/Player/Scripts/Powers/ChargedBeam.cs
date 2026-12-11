using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B3 · Rayo cargado.
    /// Cargar: juntar las dos manos abiertas con las palmas hacia delante (muñecas cerca).
    ///         Entre las manos crece una esfera de energía con brillo y zumbido.
    /// Disparar: empujar las manos hacia delante con la carga mínima.
    /// Cancelar: separar las manos sin empujar.
    /// El rayo atraviesa a todos los enemigos que encuentra y se detiene en la primera pared o mueble,
    /// donde deja una quemadura grande.
    /// </summary>
    public class ChargedBeam : MonoBehaviour
    {
        enum State { Idle, Charging, Firing }

        [SerializeField] GestureDetector detector;
        [SerializeField] Material orbMaterial;
        [Tooltip("Material aditivo para el rayo (Particles/Unlit).")]
        [SerializeField] Material beamMaterial;
        [SerializeField] ImpactFx impactPrefab;

        [Header("Gesto")]
        [Tooltip("Distancia máxima entre las palmas para cargar (m). Se amplía con la sensibilidad.")]
        [SerializeField] float handsMaxDistance = 0.2f;
        [Tooltip("Cuánto deben mirar las palmas hacia delante (producto escalar con la vista).")]
        [SerializeField] float palmsForwardDot = 0.15f;
        [Tooltip("Velocidad de empuje hacia delante para disparar (m/s).")]
        [SerializeField] float pushSpeed = 0.9f;
        [Tooltip("Tiempo que se tolera perder el gesto antes de cancelar (para poder empujar).")]
        [SerializeField] float cancelGrace = 0.3f;

        [Header("Carga y daño")]
        [SerializeField] float chargeTime = 1.2f;
        [SerializeField, Range(0f, 1f)] float minCharge = 0.35f;
        [SerializeField] float minDamage = 60f;
        [SerializeField] float maxDamage = 150f;
        [SerializeField] float range = 25f;
        [SerializeField] float minRadius = 0.06f;
        [SerializeField] float maxRadius = 0.18f;
        [SerializeField] float beamDuration = 0.45f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        State m_State;
        float m_Charge, m_LostTimer, m_BeamTimer, m_BeamWidth;
        Vector3 m_PrevMid, m_Velocity, m_AimDir = Vector3.forward;
        bool m_HasPrev;

        Transform m_Orb, m_OrbHalo;
        Renderer m_OrbRenderer, m_OrbHaloRenderer;
        LineRenderer m_Beam, m_BeamCore;
        AudioSource m_Hum;
        MaterialPropertyBlock m_Mpb;
        ComponentPool<ImpactFx> m_Impacts;
        readonly HashSet<IDamageable> m_Hit = new HashSet<IDamageable>();

        /// <summary>Carga actual 0..1 (para el HUD).</summary>
        public float Charge => m_State == State.Charging ? m_Charge : 0f;
        public bool IsCharging => m_State == State.Charging;

        /// <summary>(origen, dirección, carga)</summary>
        public event System.Action<Vector3, Vector3, float> Fired;

        void Reset() => detector = GetComponent<GestureDetector>();

        void Awake()
        {
            m_Mpb = new MaterialPropertyBlock();

            var orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "BeamOrb";
            Destroy(orb.GetComponent<Collider>());
            orb.transform.SetParent(transform, false);
            m_Orb = orb.transform;
            m_OrbRenderer = orb.GetComponent<Renderer>();
            m_OrbRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (orbMaterial) m_OrbRenderer.sharedMaterial = orbMaterial;
            orb.SetActive(false);

            // Halo aditivo alrededor del orbe
            var halo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            halo.name = "BeamOrbHalo";
            Destroy(halo.GetComponent<Collider>());
            halo.transform.SetParent(orb.transform, false);
            halo.transform.localScale = Vector3.one * 1.9f;
            m_OrbHalo = halo.transform;
            m_OrbHaloRenderer = halo.GetComponent<Renderer>();
            m_OrbHaloRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (beamMaterial) m_OrbHaloRenderer.sharedMaterial = beamMaterial;

            var coreGo = new GameObject("BeamCore");
            coreGo.transform.SetParent(transform, false);
            m_BeamCore = coreGo.AddComponent<LineRenderer>();
            m_BeamCore.positionCount = 2;
            m_BeamCore.useWorldSpace = true;
            m_BeamCore.numCapVertices = 6;
            m_BeamCore.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (beamMaterial) m_BeamCore.sharedMaterial = beamMaterial;
            m_BeamCore.startColor = m_BeamCore.endColor = new Color(1f, 1f, 1f, 0.9f);
            m_BeamCore.enabled = false;

            var beamGo = new GameObject("BeamLine");
            beamGo.transform.SetParent(transform, false);
            m_Beam = beamGo.AddComponent<LineRenderer>();
            m_Beam.positionCount = 2;
            m_Beam.useWorldSpace = true;
            m_Beam.numCapVertices = 6;
            m_Beam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (beamMaterial) m_Beam.sharedMaterial = beamMaterial;
            m_Beam.enabled = false;

            var humGo = new GameObject("BeamHum");
            humGo.transform.SetParent(transform, false);
            m_Hum = humGo.AddComponent<AudioSource>();
            m_Hum.clip = ProceduralSfx.Hum;
            m_Hum.loop = true;
            m_Hum.playOnAwake = false;
            m_Hum.spatialBlend = 0.6f;
            m_Hum.volume = 0f;

            if (impactPrefab)
            {
                var poolRoot = new GameObject("BeamImpactPool").transform;
                poolRoot.SetParent(transform, false);
                m_Impacts = new ComponentPool<ImpactFx>(impactPrefab, poolRoot, 2);
            }
        }

        void Update()
        {
            if (detector == null) detector = GestureDetector.Instance;
            if (detector == null) return;

            var L = detector.GetState(HandSide.Left);
            var R = detector.GetState(HandSide.Right);
            var cam = Camera.main;
            if (L == null || R == null || cam == null) return;

            bool bothTracked = L.isTracked && R.isTracked;
            Vector3 mid = bothTracked ? (L.palmPosition + R.palmPosition) * 0.5f : m_PrevMid;
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            if (bothTracked && m_HasPrev)
                m_Velocity = Vector3.Lerp(m_Velocity, (mid - m_PrevMid) / dt, 0.5f);
            m_PrevMid = mid;
            m_HasPrev = bothTracked;

            bool pose = GameFlow.PowersEnabled && bothTracked && IsChargePose(L, R, cam.transform, out m_AimDir);

            switch (m_State)
            {
                case State.Idle:
                    if (pose) { m_State = State.Charging; m_Charge = 0f; m_LostTimer = 0f; m_Hum.Play(); }
                    break;

                case State.Charging:
                    if (pose)
                    {
                        m_LostTimer = 0f;
                        m_Charge = Mathf.Min(1f, m_Charge + dt / chargeTime);
                    }
                    else
                    {
                        m_LostTimer += dt;
                    }

                    // Empuje hacia delante = disparo (también durante el margen tras perder el gesto)
                    if (GameFlow.PowersEnabled && m_Charge >= minCharge && Vector3.Dot(m_Velocity, m_AimDir) > pushSpeed)
                    {
                        Fire(mid, m_AimDir);
                        break;
                    }
                    if (m_LostTimer > cancelGrace)
                    {
                        Cancel();
                        break;
                    }
                    UpdateOrb(mid);
                    break;

                case State.Firing:
                    m_BeamTimer -= dt;
                    float k = Mathf.Clamp01(m_BeamTimer / beamDuration);
                    float jitter = 1f + Mathf.Sin(Time.time * 70f) * 0.08f;
                    float ease = k * k * (3f - 2f * k); // se estrecha con suavidad
                    m_Beam.widthMultiplier = m_BeamWidth * ease * jitter;
                    m_BeamCore.widthMultiplier = m_BeamWidth * 0.32f * ease;
                    if (m_BeamTimer <= 0f)
                    {
                        m_Beam.enabled = false;
                        m_BeamCore.enabled = false;
                        m_State = State.Idle;
                    }
                    break;
            }
        }

        bool IsChargePose(HandState L, HandState R, Transform head, out Vector3 aim)
        {
            aim = head.forward;
            float sens = GameSettings.Instance.gestureSensitivity;
            float open = Mathf.Lerp(0.6f, 0.4f, sens);
            bool lOpen = L.Extension(Finger.Index) > open && L.Extension(Finger.Middle) > open;
            bool rOpen = R.Extension(Finger.Index) > open && R.Extension(Finger.Middle) > open;
            if (!lOpen || !rOpen) return false;

            float maxDist = handsMaxDistance * (1f + sens * 0.5f);
            if (Vector3.Distance(L.palmPosition, R.palmPosition) > maxDist) return false;

            // Con los brazos cruzados no es el rayo (las manos tienen que estar cada una en su lado).
            if (head.InverseTransformPoint(L.palmPosition).x > head.InverseTransformPoint(R.palmPosition).x + 0.01f) return false;

            Vector3 n = L.palmNormal + R.palmNormal;
            if (n.sqrMagnitude < 0.04f) n = head.forward; // palmas enfrentadas: usar la vista
            n.Normalize();
            if (Vector3.Dot(n, head.forward) < palmsForwardDot) return false;

            // La dirección mezcla las palmas con la vista: más estable y fácil de apuntar.
            aim = Vector3.Slerp(n, head.forward, 0.4f).normalized;
            return true;
        }

        void UpdateOrb(Vector3 mid)
        {
            Color c = GameSettings.Instance.energyColor;
            m_Orb.gameObject.SetActive(true);
            float flicker = 1f + Mathf.Sin(Time.time * 30f) * 0.05f * m_Charge;
            m_Orb.position = mid + m_AimDir * 0.06f;
            m_Orb.localScale = Vector3.one * Mathf.Lerp(0.03f, 0.16f, m_Charge) * flicker;
            m_Mpb.SetColor(BaseColor, c * Mathf.Lerp(0.6f, 1.6f, m_Charge));
            m_OrbRenderer.SetPropertyBlock(m_Mpb);
            m_Mpb.SetColor(BaseColor, new Color(c.r * 0.5f, c.g * 0.5f, c.b * 0.5f, Mathf.Lerp(0.2f, 0.6f, m_Charge)));
            m_OrbHaloRenderer.SetPropertyBlock(m_Mpb);

            m_Hum.transform.position = mid;
            m_Hum.volume = Mathf.Lerp(0.08f, 0.4f, m_Charge);
            m_Hum.pitch = Mathf.Lerp(0.8f, 2f, m_Charge);
        }

        void Cancel()
        {
            m_State = State.Idle;
            m_Charge = 0f;
            m_Orb.gameObject.SetActive(false);
            m_Hum.Stop();
        }

        void Fire(Vector3 mid, Vector3 dir)
        {
            float charge = m_Charge;
            m_Orb.gameObject.SetActive(false);
            m_Hum.Stop();

            Vector3 origin = mid + dir * 0.1f;
            float radius = Mathf.Lerp(minRadius, maxRadius, charge);
            float damage = Mathf.Lerp(minDamage, maxDamage, charge);

            // Primero la superficie que bloquea (pared o mueble); después, todos los enemigos antes de ella.
            var hits = Physics.SphereCastAll(origin, radius, dir, range, Layers.PowerHitMask, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            float end = range;
            RaycastHit? block = null;
            foreach (var h in hits)
            {
                if (h.collider.GetComponentInParent<IDamageable>() != null) continue;
                end = h.distance > 0f ? h.distance : 0.05f;
                block = h;
                break;
            }

            m_Hit.Clear();
            foreach (var h in hits)
            {
                if (h.distance > end) break;
                var dmg = h.collider.GetComponentInParent<IDamageable>();
                if (dmg == null || !dmg.IsAlive || !m_Hit.Add(dmg)) continue;
                Vector3 p = h.point == Vector3.zero ? h.collider.bounds.center : h.point;
                dmg.TakeDamage(new DamageInfo(damage, p, dir, DamageSource.ChargedBeam));
            }

            Vector3 endPoint = origin + dir * end;
            if (block.HasValue)
            {
                var b = block.Value;
                Vector3 point = b.point == Vector3.zero ? endPoint : b.point;
                endPoint = point;
                GameEvents.RaisePowerImpacted(new PowerImpact(point, b.normal, b.collider, DamageSource.ChargedBeam, radius * 2.5f));
                if (m_Impacts != null)
                {
                    var fx = m_Impacts.Get(point + b.normal * 0.02f, Quaternion.LookRotation(b.normal));
                    fx.transform.localScale = Vector3.one * (1f + charge * 2f);
                    fx.Play(GameSettings.Instance.energyColor, m_Impacts.Release);
                }
            }

            // Rayo visible
            Color c = GameSettings.Instance.energyColor;
            m_Beam.enabled = true;
            m_Beam.SetPosition(0, origin);
            m_Beam.SetPosition(1, endPoint);
            m_BeamWidth = radius * 2f;
            m_Beam.widthMultiplier = m_BeamWidth;
            m_Beam.startColor = new Color(c.r, c.g, c.b, 0.85f);
            m_Beam.endColor = new Color(c.r, c.g, c.b, 0.5f);
            m_BeamCore.enabled = true;
            m_BeamCore.SetPosition(0, origin);
            m_BeamCore.SetPosition(1, endPoint);
            m_BeamCore.widthMultiplier = m_BeamWidth * 0.32f;
            m_BeamTimer = beamDuration;
            m_State = State.Firing;
            m_Charge = 0f;

            ProceduralSfx.Play(ProceduralSfx.Blast, origin, 0.6f);
            Fired?.Invoke(origin, dir, charge);
        }
    }
}
