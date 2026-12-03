using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B2 · Disparo rápido con la "pistola con los dedos".
    /// Se dispara con un pequeño golpe de muñeca hacia arriba, como el retroceso al simular un disparo: el dedo
    /// sube rápido y el disparo sale en la dirección de justo antes del golpe. Opcionalmente también bajando el
    /// pulgar (GameSettings.quickShotThumbTrigger; en el editor siempre, para el simulador). Con
    /// GameSettings.quickShotAutoFire dispara solo mientras se mantiene el gesto. Funciona con las dos manos.
    /// </summary>
    public class QuickShot : MonoBehaviour
    {
        [SerializeField] GestureDetector detector;
        [SerializeField] EnergyBolt boltPrefab;
        [SerializeField] ImpactFx impactPrefab;
        [Tooltip("Material del brillo en la punta del dedo (el mismo que el de la bola).")]
        [SerializeField] Material muzzleMaterial;
        [SerializeField] float muzzleSize = 0.025f;
        [SerializeField] float aimAssistRange = 20f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly Collider[] s_Overlap = new Collider[64];

        ComponentPool<EnergyBolt> m_Bolts;
        ComponentPool<ImpactFx> m_Impacts;
        readonly float[] m_Cooldown = new float[2];
        readonly Transform[] m_Muzzle = new Transform[2];
        readonly float[] m_MuzzlePulse = new float[2];
        MaterialPropertyBlock m_Mpb;

        // Puntería estable: al bajar el pulgar la mano se mueve un poco y el dedo cambia de dirección justo al
        // disparar. Se guarda la dirección de los últimos fotogramas y se dispara con la de ~0,1 s antes.
        const int HistSize = 24;
        const float AimDelay = 0.1f;
        readonly Vector3[,] m_HistPos = new Vector3[2, HistSize];
        readonly Vector3[,] m_HistDir = new Vector3[2, HistSize];
        readonly float[,] m_HistTime = new float[2, HistSize];
        readonly int[] m_HistIdx = new int[2];
        readonly LineRenderer[] m_AimLine = new LineRenderer[2];
        const float MinAimAssist = 12f; // la ayuda para apuntar nunca baja de este ángulo (en las gafas cuesta más)

        // Retroceso: el dedo sube más de FlickRate grados/s tras apuntar al menos FlickAim s
        const float FlickRate = 160f;
        const float FlickRearm = 40f;
        const float FlickAim = 0.2f;
        const float FlickAimDelay = 0.16f; // dirección de antes de empezar a subir el dedo
        readonly float[] m_PrevPitch = new float[2];
        readonly float[] m_PitchRate = new float[2];
        readonly float[] m_GunTime = new float[2];
        readonly bool[] m_FlickArmed = { true, true };
        float m_AimDelayOverride = -1f;

        /// <summary>Disparos y aciertos desde que empezó la escena (la puntuación calcula la precisión).</summary>
        public int ShotsFired { get; private set; }
        public int ShotsHit { get; private set; }

        /// <summary>Se dispara al lanzar una bola (mano, origen, dirección). Útil para estadísticas y HUD.</summary>
        public event System.Action<HandSide, Vector3, Vector3> Fired;

        void Reset() => detector = GetComponent<GestureDetector>();

        void Awake()
        {
            var poolRoot = new GameObject("QuickShotPool").transform;
            poolRoot.SetParent(transform, false);
            if (boltPrefab) m_Bolts = new ComponentPool<EnergyBolt>(boltPrefab, poolRoot, 8);
            if (impactPrefab) m_Impacts = new ComponentPool<ImpactFx>(impactPrefab, poolRoot, 6);
            m_Mpb = new MaterialPropertyBlock();
            for (int i = 0; i < 2; i++)
            {
                m_Muzzle[i] = CreateMuzzle((HandSide)i);
                m_AimLine[i] = CreateAimLine((HandSide)i);
            }
        }

        /// <summary>Línea tenue que sale del dedo mientras se hace la pistola: enseña hacia dónde irá el disparo.</summary>
        LineRenderer CreateAimLine(HandSide side)
        {
            var go = new GameObject($"AimLine_{side}");
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            var shader = Shader.Find("Sprites/Default");
            if (shader != null) lr.sharedMaterial = new Material(shader) { renderQueue = 3050 };
            lr.positionCount = 2;
            lr.useWorldSpace = true;
            lr.startWidth = 0.006f;
            lr.endWidth = 0.001f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.enabled = false;
            return lr;
        }

        void RecordAim(int i, HandState s)
        {
            int k = m_HistIdx[i] = (m_HistIdx[i] + 1) % HistSize;
            m_HistPos[i, k] = s.indexTip;
            m_HistDir[i, k] = s.indexDirection;
            m_HistTime[i, k] = Time.time;
        }

        /// <summary>Origen y dirección de hace ~AimDelay segundos (si hay historial de la pistola).</summary>
        void StableAim(int i, HandState s, out Vector3 tip, out Vector3 dir)
        {
            tip = s.indexTip; dir = s.indexDirection;
            float target = Time.time - (m_AimDelayOverride > 0f ? m_AimDelayOverride : AimDelay);
            for (int n = 0; n < HistSize; n++)
            {
                int k = (m_HistIdx[i] - n + HistSize) % HistSize;
                float t = m_HistTime[i, k];
                if (t <= 0f || Time.time - t > 0.5f) break;          // historial viejo o vacío
                tip = m_HistPos[i, k]; dir = m_HistDir[i, k];
                if (t <= target) break;
            }
        }

        Transform CreateMuzzle(HandSide side)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = $"Muzzle_{side}";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = Vector3.one * muzzleSize;
            if (muzzleMaterial) go.GetComponent<Renderer>().sharedMaterial = muzzleMaterial;
            go.SetActive(false);
            return go.transform;
        }

        void OnEnable()
        {
            if (detector == null) detector = GestureDetector.Instance;
            if (detector != null) detector.ThumbTriggered += OnThumbTriggered;
        }

        void OnDisable()
        {
            if (detector != null) detector.ThumbTriggered -= OnThumbTriggered;
        }

        void OnThumbTriggered(HandSide side)
        {
            var s = GameSettings.Instance;
            if (s.quickShotAutoFire) return;
            if (s.quickShotThumbTrigger || Application.isEditor) TryFire(side);
        }

        /// <summary>Detecta el golpe de muñeca hacia arriba (subida rápida del dedo) con la pistola puesta.</summary>
        void UpdateFlick(int i, bool gun, HandState s, float dt)
        {
            float pitch = Mathf.Asin(Mathf.Clamp(s.indexDirection.y, -1f, 1f)) * Mathf.Rad2Deg;
            if (!gun || dt <= 0f)
            {
                m_GunTime[i] = 0f; m_PitchRate[i] = 0f; m_PrevPitch[i] = pitch; m_FlickArmed[i] = true;
                return;
            }
            float rate = (pitch - m_PrevPitch[i]) / dt;
            m_PrevPitch[i] = pitch;
            m_PitchRate[i] = Mathf.Lerp(m_PitchRate[i], rate, 0.6f);   // suaviza el ruido del seguimiento
            m_GunTime[i] += dt;

            if (!m_FlickArmed[i])
            {
                if (m_PitchRate[i] < FlickRearm) m_FlickArmed[i] = true; // vuelve a estar listo al parar
                return;
            }
            if (m_GunTime[i] >= FlickAim && m_PitchRate[i] > FlickRate && !GameSettings.Instance.quickShotAutoFire)
            {
                m_FlickArmed[i] = false;
                m_AimDelayOverride = FlickAimDelay;
                TryFire((HandSide)i);
                m_AimDelayOverride = -1f;
            }
        }

        void Update()
        {
            if (detector == null)
            {
                detector = GestureDetector.Instance;
                if (detector != null) detector.ThumbTriggered += OnThumbTriggered;
                return;
            }

            var settings = GameSettings.Instance;
            for (int i = 0; i < 2; i++)
            {
                var side = (HandSide)i;
                m_Cooldown[i] -= Time.deltaTime;
                bool gun = GameFlow.PowersEnabled && detector.GetPose(side) == HandPose.FingerGun;

                if (gun) RecordAim(i, detector.GetState(side));
                UpdateFlick(i, gun, detector.GetState(side), Time.deltaTime);
                if (gun && settings.quickShotAutoFire) TryFire(side);
                UpdateMuzzle(side, gun, settings.energyColor);
                UpdateAimLine(i, gun, settings.energyColor);
            }
        }

        void UpdateAimLine(int i, bool visible, Color color)
        {
            var lr = m_AimLine[i];
            if (lr == null) return;
            lr.enabled = visible;
            if (!visible) return;
            var s = detector.GetState((HandSide)i);
            StableAim(i, s, out Vector3 tip, out Vector3 dir);
            lr.SetPosition(0, tip + dir * 0.03f);
            lr.SetPosition(1, tip + dir * 1.2f);
            Color c = new Color(Mathf.Clamp01(color.r), Mathf.Clamp01(color.g), Mathf.Clamp01(color.b), 0.35f);
            lr.startColor = c;
            lr.endColor = new Color(c.r, c.g, c.b, 0f);
        }

        void UpdateMuzzle(HandSide side, bool visible, Color color)
        {
            var m = m_Muzzle[(int)side];
            if (m == null) return;
            m.gameObject.SetActive(visible);
            if (!visible) return;

            var s = detector.GetState(side);
            m.position = s.indexTip;
            float pulse = m_MuzzlePulse[(int)side] = Mathf.MoveTowards(m_MuzzlePulse[(int)side], 0f, Time.deltaTime * 6f);
            float breathe = 1f + Mathf.Sin(Time.time * 8f) * 0.1f;
            m.localScale = Vector3.one * muzzleSize * (breathe + pulse * 1.5f);
            m_Mpb.SetColor(BaseColor, color);
            m.GetComponent<Renderer>().SetPropertyBlock(m_Mpb);
        }

        /// <summary>Dispara desde la mano indicada si no está en espera. Devuelve true si ha disparado.</summary>
        public bool TryFire(HandSide side)
        {
            if (m_Bolts == null || detector == null) return false;
            // Mientras se usa un menú o un panel (o se apunta a un botón) la pistola no dispara: hacer la pistola
            // con el índice para pulsar botones no debe soltar disparos, tampoco con el disparo automático
            if (!GameFlow.PowersEnabled || WristMenu.AnyOpen || PinchPointer.IsPointing) return false;
            int i = (int)side;
            var hs = detector.GetState(side);
            if (hs != null && PokePanel.IsNear(hs.indexTip)) return false;
            var settings = GameSettings.Instance;
            if (m_Cooldown[i] > 0f) return false;
            if (detector.GetPose(side) != HandPose.FingerGun) return false;

            var s = detector.GetState(side);
            StableAim(i, s, out Vector3 tip, out Vector3 dir);
            Vector3 origin = tip + dir * 0.03f;
            if (settings.aimAssist) dir = ApplyAimAssist(origin, dir, Mathf.Max(settings.aimAssistAngle, MinAimAssist));

            m_Cooldown[i] = settings.quickShotCooldown;
            m_MuzzlePulse[i] = 1f;

            var bolt = m_Bolts.Get(origin, Quaternion.LookRotation(dir));
            bolt.Launch(dir, settings.quickShotSpeed, settings.quickShotDamage, settings.energyColor, OnBoltFinished);
            ProceduralSfx.Play(ProceduralSfx.Zap, origin, 0.35f, Random.Range(0.94f, 1.08f)); // un poco distinto cada vez
            ShotsFired++;
            Fired?.Invoke(side, origin, dir);
            return true;
        }

        void OnBoltFinished(EnergyBolt bolt, RaycastHit? hit)
        {
            if (hit.HasValue && hit.Value.collider != null && hit.Value.collider.GetComponentInParent<IDamageable>() != null)
                ShotsHit++;
            if (hit.HasValue && m_Impacts != null)
            {
                var h = hit.Value;
                var fx = m_Impacts.Get(h.point + h.normal * 0.01f, Quaternion.LookRotation(h.normal));
                fx.Play(bolt.Color, m_Impacts.Release);
                ProceduralSfx.Play(ProceduralSfx.Impact, h.point, 0.4f);
            }
            m_Bolts.Release(bolt);
        }

        /// <summary>Corrige la dirección hacia el objetivo vivo más cercano dentro de un cono.</summary>
        Vector3 ApplyAimAssist(Vector3 origin, Vector3 dir, float maxAngle)
        {
            int n = Physics.OverlapSphereNonAlloc(origin, aimAssistRange, s_Overlap, Layers.PowerHitMask, QueryTriggerInteraction.Ignore);
            float best = maxAngle;
            Vector3 bestDir = dir;
            for (int k = 0; k < n; k++)
            {
                var col = s_Overlap[k];
                var dmg = col.GetComponentInParent<IDamageable>();
                if (dmg == null || !dmg.IsAlive) continue;
                Vector3 to = col.bounds.center - origin;
                float angle = Vector3.Angle(dir, to);
                if (angle < best)
                {
                    // Solo si se ve: no apuntar a algo que está detrás de una pared o un mueble.
                    if (Physics.Raycast(origin, to.normalized, out RaycastHit los, to.magnitude, Layers.PowerHitMask, QueryTriggerInteraction.Ignore)
                        && los.collider.GetComponentInParent<IDamageable>() != dmg)
                        continue;
                    best = angle;
                    bestDir = to.normalized;
                }
            }
            return bestDir;
        }
    }
}
