using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B2 · Disparo rápido con la "pistola con los dedos".
    /// Se dispara bajando el pulgar (como el percutor de una pistola). Con GameSettings.quickShotAutoFire
    /// dispara solo mientras se mantiene el gesto. Funciona con las dos manos.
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
            for (int i = 0; i < 2; i++) m_Muzzle[i] = CreateMuzzle((HandSide)i);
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
            if (!GameSettings.Instance.quickShotAutoFire) TryFire(side);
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
                bool gun = detector.GetPose(side) == HandPose.FingerGun;

                if (gun && settings.quickShotAutoFire) TryFire(side);
                UpdateMuzzle(side, gun, settings.energyColor);
            }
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
            int i = (int)side;
            var settings = GameSettings.Instance;
            if (m_Cooldown[i] > 0f) return false;
            if (detector.GetPose(side) != HandPose.FingerGun) return false;

            var s = detector.GetState(side);
            Vector3 origin = s.indexTip + s.indexDirection * 0.03f;
            Vector3 dir = s.indexDirection;
            if (settings.aimAssist) dir = ApplyAimAssist(origin, dir, settings.aimAssistAngle);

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
