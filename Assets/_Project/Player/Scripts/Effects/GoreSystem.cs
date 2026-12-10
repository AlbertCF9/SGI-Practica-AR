using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B13 · GORE. Escucha GameEvents.ZombieKilled y genera la sangre según el nivel de GameSettings:
    ///  0 Sin gore: desintegración en ceniza, sin manchas.
    ///  1 Bajo: pocas gotas y manchas pequeñas que desaparecen a los 10 s.
    ///  2 Medio: salpicaduras normales; las manchas duran la oleada (se limpian al empezar otra).
    ///  3 Alto: chorros grandes, manchas grandes y permanentes, charco en el suelo y goteo en paredes y techo.
    /// Las gotas visibles son partículas. Las manchas se colocan con rayos contra la sala real
    /// (más fiable y más barato en Quest 3 que las colisiones de partículas).
    ///
    /// CONTRATO: A consulta GoreSystem.Disintegrate para elegir la animación de muerte del zombi
    /// (desintegrarse si es true, caer si es false).
    /// </summary>
    public class GoreSystem : MonoBehaviour
    {
        public static GoreSystem Instance { get; private set; }

        /// <summary>True con el gore a 0: el zombi debe desintegrarse en lugar de sangrar.</summary>
        public static bool Disintegrate => GameSettings.Instance.goreLevel <= 0;

        [SerializeField] DecalManager decals;
        [Tooltip("Partículas de sangre (solo efecto visual).")]
        [SerializeField] ParticleSystem bloodSpray;
        [Tooltip("Partículas de ceniza para el nivel 0.")]
        [SerializeField] ParticleSystem ashBurst;
        [Tooltip("Material de las gotas que caen del techo.")]
        [SerializeField] Material dropMaterial;
        [Tooltip("Alcance máximo de las salpicaduras con gore alto (m).")]
        [SerializeField] float splatRange = 3f;

        struct Level
        {
            public int particles, decals;
            public float minSize, maxSize, lifetime, speed;
            public Level(int p, int d, float min, float max, float life, float speed)
            { particles = p; decals = d; minSize = min; maxSize = max; lifetime = life; this.speed = speed; }
        }

        // Índice = nivel de gore (0 no se usa: desintegración)
        static readonly Level[] Levels =
        {
            new Level(0, 0, 0f, 0f, 0f, 0f),
            new Level(14, 3, 0.10f, 0.20f, 10f, 2.5f),
            new Level(40, 8, 0.18f, 0.38f, 120f, 3.5f),
            new Level(90, 16, 0.28f, 0.6f, -1f, 4.5f),
        };

        class Drop
        {
            public Transform t;
            public Vector3 velocity;
            public float size, lifetime;
            public bool active;
        }

        readonly List<Drop> m_Drops = new List<Drop>();

        /// <summary>Superficies donde puede quedar una mancha: la sala y los muebles, nunca un zombi (al moverse
        /// o desaparecer la mancha se quedaría flotando).</summary>
        static int SurfaceMask
        {
            get
            {
                int mask = Layers.PowerHitMask;
                int z = LayerMask.NameToLayer(Layers.Zombie);
                if (z >= 0) mask &= ~(1 << z);
                return mask;
            }
        }
        Level m_Current;

        void Awake()
        {
            Instance = this;
            if (decals == null) decals = GetComponentInChildren<DecalManager>();
        }

        void OnEnable()
        {
            GameEvents.ZombieKilled += OnZombieKilled;
            GameEvents.WaveStarted += OnWaveStarted;
        }

        void OnDisable()
        {
            GameEvents.ZombieKilled -= OnZombieKilled;
            GameEvents.WaveStarted -= OnWaveStarted;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void OnWaveStarted(int wave)
        {
            // Nivel 2: las manchas duran la oleada.
            if (GameSettings.Instance.goreLevel == 2) ClearRoom();
        }

        /// <summary>"Limpiar sala" del menú.</summary>
        public void ClearRoom()
        {
            var dm = decals != null ? decals : DecalManager.Instance;
            if (dm != null) dm.ClearAll();
        }

        void OnZombieKilled(Vector3 position, Vector3 direction)
        {
            var s = GameSettings.Instance;
            int level = Mathf.Clamp(s.goreLevel, 0, 3);

            if (level == 0)
            {
                if (ashBurst != null)
                {
                    ashBurst.transform.position = position;
                    ashBurst.Emit(70);
                }
                ProceduralSfx.Play(ProceduralSfx.Ash, position, 0.55f);
                return;
            }

            m_Current = Levels[level];
            Vector3 dir = direction.sqrMagnitude > 0.01f ? direction.normalized : Random.onUnitSphere;
            dir = (dir + Vector3.up * 0.6f).normalized; // la sangre sale un poco hacia arriba

            // Gotas visibles (solo efecto visual)
            if (bloodSpray != null)
            {
                bloodSpray.transform.SetPositionAndRotation(position, Quaternion.LookRotation(dir));

                var main = bloodSpray.main;
                main.startColor = (Color)DecalManager.BloodColorOf(s.bloodColor);
                main.startSpeed = new ParticleSystem.MinMaxCurve(m_Current.speed * 0.4f, m_Current.speed);
                bloodSpray.Emit(m_Current.particles);
            }

            // Manchas: rayos en la dirección de la salpicadura. Donde chocan con la sala real aparece una mancha,
            // con un retraso según la distancia para que coincida con la llegada de las gotas.
            QueueSplats(position, dir, level);

            // Nivel 3: charco en el suelo debajo del zombi.
            if (level == 3 && decals != null &&
                Physics.Raycast(position + Vector3.up * 0.1f, Vector3.down, out RaycastHit floor, 3f, SurfaceMask, QueryTriggerInteraction.Ignore))
            {
                decals.Spawn(DecalType.Blood, floor.point, floor.normal, Random.Range(0.6f, 0.9f), m_Current.lifetime);
            }

            ProceduralSfx.Play(ProceduralSfx.Splat, position, 0.25f + 0.1f * level);
        }

        struct PendingSplat
        {
            public float time;
            public Vector3 point, normal;
            public float size, lifetime;
            public int level;
        }

        readonly List<PendingSplat> m_Pending = new List<PendingSplat>();

        /// <summary>Total de manchas de salpicadura programadas (diagnóstico).</summary>
        public int SplatsQueued { get; private set; }

        void QueueSplats(Vector3 origin, Vector3 dir, int level)
        {
            if (decals == null) return;
            int wanted = m_Current.decals;
            int attempts = wanted * 3;
            int mask = SurfaceMask;
            for (int i = 0; i < attempts && wanted > 0; i++)
            {
                // Cono amplio alrededor de la dirección del golpe, con caída por la gravedad
                Vector3 d = Vector3.Slerp(dir, Random.onUnitSphere, Random.Range(0.15f, 0.55f));
                d = (d + Vector3.down * Random.Range(0f, 0.9f)).normalized;
                if (!Physics.Raycast(origin, d, out RaycastHit hit, splatRange * level / 3f + 1f, mask, QueryTriggerInteraction.Ignore))
                    continue;
                // No manchar a otros objetivos vivos (zombis, jugador) ni al propio zombi que muere
                if (hit.collider.GetComponentInParent<IDamageable>() != null) continue;

                wanted--;
                SplatsQueued++;
                m_Pending.Add(new PendingSplat
                {
                    time = Time.time + 0.05f + hit.distance / Mathf.Max(0.5f, m_Current.speed * 0.8f),
                    point = hit.point,
                    normal = hit.normal,
                    size = Random.Range(m_Current.minSize, m_Current.maxSize) * Mathf.Lerp(0.6f, 1f, Mathf.Clamp01(1f - hit.distance / 4f)),
                    lifetime = m_Current.lifetime,
                    level = level,
                });
            }
        }

        void ApplySplat(PendingSplat p)
        {
            decals.Spawn(DecalType.Blood, p.point, p.normal, p.size, p.lifetime);
            float up = Vector3.Dot(p.normal, Vector3.up);
            if (p.level >= 3 && Mathf.Abs(up) < 0.5f)                 // pared: goteo
                decals.Spawn(DecalType.Drip, p.point, p.normal, Random.Range(0.15f, 0.35f), p.lifetime);
            else if (p.level >= 2 && up < -0.6f)                      // techo: gotas que caen
                SpawnDrops(p.point + p.normal * 0.02f, p.level == 3 ? 3 : 1);
        }

        // ---------------------------------------------------------------- gotas del techo

        void SpawnDrops(Vector3 from, int count)
        {
            for (int i = 0; i < count; i++)
            {
                var d = GetDrop();
                d.t.position = from + new Vector3(Random.Range(-0.05f, 0.05f), 0f, Random.Range(-0.05f, 0.05f));
                d.velocity = Vector3.down * Random.Range(0f, 0.3f);
                d.size = Random.Range(0.05f, 0.1f);
                d.lifetime = 4f + i * 0.4f;
                d.active = true;
                d.t.gameObject.SetActive(true);
            }
        }

        Drop GetDrop()
        {
            foreach (var d in m_Drops) if (!d.active) return d;
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "BloodDrop";
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            go.transform.localScale = new Vector3(0.012f, 0.02f, 0.012f);
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (dropMaterial != null) r.sharedMaterial = dropMaterial;
            var drop = new Drop { t = go.transform };
            m_Drops.Add(drop);
            return drop;
        }

        void Update()
        {
            for (int i = m_Pending.Count - 1; i >= 0; i--)
            {
                if (Time.time < m_Pending[i].time) continue;
                if (decals != null) ApplySplat(m_Pending[i]);
                m_Pending.RemoveAt(i);
            }

            float dt = Time.deltaTime;
            foreach (var d in m_Drops)
            {
                if (!d.active) continue;
                d.lifetime -= dt;
                d.velocity += Physics.gravity * dt;
                Vector3 step = d.velocity * dt;
                if (Physics.Raycast(d.t.position, step.normalized, out RaycastHit hit, step.magnitude + 0.01f, SurfaceMask, QueryTriggerInteraction.Ignore))
                {
                    if (decals != null) decals.Spawn(DecalType.Blood, hit.point, hit.normal, d.size, m_Current.lifetime);
                    d.active = false;
                }
                else
                {
                    d.t.position += step;
                    if (d.lifetime <= 0f) d.active = false;
                }
                if (!d.active) d.t.gameObject.SetActive(false);
            }
        }
    }
}
