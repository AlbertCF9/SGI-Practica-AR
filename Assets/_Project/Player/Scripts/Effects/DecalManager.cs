using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    public enum DecalType { Blood, Scorch, Drip }

    /// <summary>
    /// B12 · Manchas pegadas a las superficies reales (sangre, quemaduras y goteo).
    /// Son quads orientados según la normal del impacto (plan B del documento, el más ligero en Quest 3).
    /// Hay un límite (GameSettings.maxDecals): cuando se llena, desaparecen las más antiguas.
    ///
    /// CONTRATO: A puede usar DecalManager.Instance.Spawn(...) para marcas de garras o pisadas.
    /// </summary>
    public class DecalManager : MonoBehaviour
    {
        public static DecalManager Instance { get; private set; }

        [Tooltip("Material transparente para la sangre (URP Unlit). La textura se genera por código.")]
        [SerializeField] Material bloodMaterial;
        [Tooltip("Material transparente para las quemaduras (URP Unlit).")]
        [SerializeField] Material scorchMaterial;
        [Tooltip("Separación de la superficie para que no parpadee (z-fighting).")]
        [SerializeField] float surfaceOffset = 0.003f;
        [SerializeField] float fadeDuration = 0.6f;
        [SerializeField] Color scorchColor = new Color(0.06f, 0.045f, 0.035f, 0.92f);
        [Header("Quemaduras de los poderes")]
        [SerializeField] float quickShotScorchLifetime = 45f;
        [SerializeField] float beamScorchLifetime = 120f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        class Decal
        {
            public GameObject go;
            public Transform t;
            public MeshFilter filter;
            public MeshRenderer renderer;
            public DecalType type;
            public float bornTime, lifetime;         // lifetime <= 0: permanente
            public Vector3 scale;
            public float dripLength, dripTime;       // solo goteo
            public bool fading;
            public float fadeStart;
            public bool active;
        }

        readonly List<Decal> m_Decals = new List<Decal>();
        int m_Next;
        int m_Order;
        Material m_Blood, m_Drip, m_Scorch;
        Mesh[] m_SplatMeshes, m_ScorchMeshes;
        Mesh m_DripMesh;
        Transform m_Root;

        public int ActiveCount { get; private set; }

        void Awake()
        {
            Instance = this;
            m_Root = new GameObject("Decals").transform;
            m_Root.SetParent(transform, false);

            if (bloodMaterial == null || scorchMaterial == null)
            {
                Debug.LogWarning("[DecalManager] Faltan materiales: no se dibujarán manchas.");
                enabled = false;
                return;
            }

            m_Blood = new Material(bloodMaterial) { name = "Blood (runtime)" };
            m_Blood.SetTexture(BaseMap, DecalTextures.CreateBloodAtlas());
            m_Drip = new Material(bloodMaterial) { name = "Drip (runtime)" };
            m_Drip.SetTexture(BaseMap, DecalTextures.CreateDrip());
            m_Scorch = new Material(scorchMaterial) { name = "Scorch (runtime)" };
            m_Scorch.SetTexture(BaseMap, DecalTextures.CreateScorchAtlas());
            m_Scorch.SetColor(BaseColor, scorchColor);

            m_SplatMeshes = AtlasMeshes("Splat");
            m_ScorchMeshes = AtlasMeshes("Scorch");
            m_DripMesh = DripMesh();
            ApplyBloodColor();
        }

        void OnEnable()
        {
            GameSettings.Instance.Changed += ApplyBloodColor;
            GameEvents.PowerImpacted += OnPowerImpacted;
        }

        void OnDisable()
        {
            GameSettings.Instance.Changed -= ApplyBloodColor;
            GameEvents.PowerImpacted -= OnPowerImpacted;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Color de la sangre según GameSettings.bloodColor.</summary>
        public static Color BloodColorOf(BloodColor c)
        {
            switch (c)
            {
                case BloodColor.Green: return new Color(0.22f, 0.5f, 0.05f, 0.95f);
                case BloodColor.Purple: return new Color(0.42f, 0.08f, 0.6f, 0.95f);
                default: return new Color(0.42f, 0.0f, 0.0f, 0.95f);
            }
        }

        void ApplyBloodColor()
        {
            if (m_Blood == null) return;
            var c = BloodColorOf(GameSettings.Instance.bloodColor);
            m_Blood.SetColor(BaseColor, c);
            m_Drip.SetColor(BaseColor, c);
        }

        void OnPowerImpacted(PowerImpact impact)
        {
            float life = impact.source == DamageSource.QuickShot ? quickShotScorchLifetime
                       : impact.source == DamageSource.Ultimate ? -1f
                       : beamScorchLifetime;
            Spawn(DecalType.Scorch, impact.point, impact.normal, impact.size * 2f, life);
        }

        /// <summary>
        /// Crea una mancha. size = diámetro en metros. lifetime en segundos (&lt;= 0: hasta que se limpie
        /// la sala o se supere el límite).
        /// </summary>
        public void Spawn(DecalType type, Vector3 point, Vector3 normal, float size, float lifetime = -1f)
        {
            if (!enabled || size <= 0f) return;
            if (normal.sqrMagnitude < 0.0001f) normal = Vector3.up;
            normal.Normalize();

            var d = NextSlot();
            d.type = type;
            d.bornTime = Time.time;
            d.lifetime = lifetime;
            d.fading = false;
            d.active = true;

            // Cada mancha nueva un poco más separada que la anterior, para que no parpadeen al solaparse.
            m_Order = (m_Order + 1) % 12;
            float offset = surfaceOffset + m_Order * 0.0004f;

            Vector3 up = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion rot = Quaternion.LookRotation(normal, up);

            if (type == DecalType.Drip)
            {
                d.filter.sharedMesh = m_DripMesh;
                d.renderer.sharedMaterial = m_Drip;
                d.dripLength = size;
                d.dripTime = Random.Range(1.8f, 3.2f);
                d.scale = new Vector3(size * 0.12f, 0.001f, 1f);
            }
            else
            {
                rot = rot * Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.forward);
                var meshes = type == DecalType.Blood ? m_SplatMeshes : m_ScorchMeshes;
                d.filter.sharedMesh = meshes[Random.Range(0, meshes.Length)];
                d.renderer.sharedMaterial = type == DecalType.Blood ? m_Blood : m_Scorch;
                d.scale = Vector3.one * size;
            }

            d.t.SetPositionAndRotation(point + normal * offset, rot);
            d.t.localScale = d.scale;
            d.go.SetActive(true);
        }

        /// <summary>Borra todas las manchas con un desvanecido ("Limpiar sala").</summary>
        public void ClearAll()
        {
            foreach (var d in m_Decals)
                if (d.active && !d.fading) StartFade(d);
        }

        void Update()
        {
            int count = 0;
            float now = Time.time;
            foreach (var d in m_Decals)
            {
                if (!d.active) continue;
                count++;

                if (d.type == DecalType.Drip && !d.fading)
                {
                    float k = Mathf.Clamp01((now - d.bornTime) / d.dripTime);
                    k = 1f - (1f - k) * (1f - k); // frena al final
                    d.t.localScale = new Vector3(d.scale.x, Mathf.Max(0.001f, d.dripLength * k), 1f);
                }

                if (!d.fading && d.lifetime > 0f && now - d.bornTime > d.lifetime)
                    StartFade(d);

                if (d.fading)
                {
                    float f = 1f - (now - d.fadeStart) / fadeDuration;
                    if (f <= 0f)
                    {
                        d.active = false;
                        d.go.SetActive(false);
                    }
                    else
                    {
                        d.t.localScale = d.scale * f;
                    }
                }
            }
            ActiveCount = count;
        }

        void StartFade(Decal d)
        {
            d.fading = true;
            d.fadeStart = Time.time;
            d.scale = d.t.localScale;
        }

        Decal NextSlot()
        {
            int max = Mathf.Max(10, GameSettings.Instance.maxDecals);

            // Reutilizar una libre
            foreach (var d in m_Decals)
                if (!d.active) return d;

            if (m_Decals.Count < max)
            {
                var nd = CreateDecal();
                m_Decals.Add(nd);
                return nd;
            }

            // Lleno: se reutiliza la más antigua (anillo).
            m_Next %= m_Decals.Count;
            return m_Decals[m_Next++];
        }

        Decal CreateDecal()
        {
            var go = new GameObject("Decal");
            go.transform.SetParent(m_Root, false);
            int layer = Layers.Index(Layers.Power);
            if (layer >= 0) go.layer = layer;
            var d = new Decal
            {
                go = go,
                t = go.transform,
                filter = go.AddComponent<MeshFilter>(),
                renderer = go.AddComponent<MeshRenderer>(),
            };
            d.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            d.renderer.receiveShadows = false;
            return d;
        }

        // ---------------------------------------------------------------- mallas

        /// <summary>Quad 1x1 centrado (normal +Z) con las UV de cada celda del atlas.</summary>
        static Mesh[] AtlasMeshes(string name)
        {
            int n = DecalTextures.Cells;
            var meshes = new Mesh[n * n];
            for (int c = 0; c < meshes.Length; c++)
            {
                float u0 = (c % n) / (float)n, v0 = (c / n) / (float)n, s = 1f / n;
                meshes[c] = Quad($"{name}{c}", new Vector3(-0.5f, -0.5f), new Vector3(0.5f, 0.5f),
                                 new Vector2(u0, v0), new Vector2(u0 + s, v0 + s));
            }
            return meshes;
        }

        /// <summary>Quad con el punto de anclaje arriba: crece hacia abajo (-Y) al escalar en Y.</summary>
        static Mesh DripMesh() =>
            Quad("Drip", new Vector3(-0.5f, -1f), new Vector3(0.5f, 0f), Vector2.zero, Vector2.one);

        static Mesh Quad(string name, Vector3 min, Vector3 max, Vector2 uvMin, Vector2 uvMax)
        {
            var m = new Mesh { name = name };
            m.vertices = new[]
            {
                new Vector3(min.x, min.y, 0f), new Vector3(max.x, min.y, 0f),
                new Vector3(max.x, max.y, 0f), new Vector3(min.x, max.y, 0f),
            };
            m.uv = new[]
            {
                new Vector2(uvMin.x, uvMin.y), new Vector2(uvMax.x, uvMin.y),
                new Vector2(uvMax.x, uvMax.y), new Vector2(uvMin.x, uvMax.y),
            };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            m.RecalculateBounds();
            return m;
        }
    }
}
