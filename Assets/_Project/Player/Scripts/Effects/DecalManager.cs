using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    public enum DecalType { Blood, Scorch, Drip }

    /// <summary>
    /// B12 · Manchas pegadas a las superficies reales (sangre, quemaduras y goteo).
    /// Cada mancha es un quad orientado según la normal del impacto. Para que sean baratas en Quest 3, todas las
    /// del mismo material se dibujan juntas en UNA malla dinámica: 3 llamadas de dibujo en total, en lugar de una
    /// por mancha. Hay un límite (GameSettings.maxDecals): cuando se llena, desaparecen las más antiguas.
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

        const int Capacity = 300; // máximo por material (GameSettings.maxDecals llega a 300)

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        /// <summary>Una malla con hasta Capacity quads del mismo material.</summary>
        class Batch
        {
            public Mesh mesh;
            public readonly Vector3[] vertices = new Vector3[Capacity * 4];
            public readonly Vector2[] uvs = new Vector2[Capacity * 4];
            public readonly Stack<int> free = new Stack<int>();
            public bool dirty, uvDirty;
        }

        class Decal
        {
            public DecalType type;
            public Batch batch;
            public int slot;
            public Vector3 position;
            public Quaternion rotation;
            public Vector2 size;           // ancho y alto actuales
            public Vector2 baseSize;
            public bool dripPivot;         // el goteo crece hacia abajo desde arriba
            public float bornTime, lifetime;
            public float dripLength, dripTime;
            public bool fading;
            public float fadeStart;
        }

        readonly List<Decal> m_Decals = new List<Decal>();   // de la más antigua a la más nueva
        Batch m_Blood, m_Drip, m_Scorch;
        Material m_BloodMat, m_DripMat, m_ScorchMat;
        int m_Order;

        public int ActiveCount => m_Decals.Count;

        void Awake()
        {
            Instance = this;
            if (bloodMaterial == null || scorchMaterial == null)
            {
                Debug.LogWarning("[DecalManager] Faltan materiales: no se dibujarán manchas.");
                enabled = false;
                return;
            }

            m_BloodMat = new Material(bloodMaterial) { name = "Blood (runtime)" };
            m_BloodMat.SetTexture(BaseMap, DecalTextures.CreateBloodAtlas());
            m_DripMat = new Material(bloodMaterial) { name = "Drip (runtime)" };
            m_DripMat.SetTexture(BaseMap, DecalTextures.CreateDrip());
            m_ScorchMat = new Material(scorchMaterial) { name = "Scorch (runtime)" };
            m_ScorchMat.SetTexture(BaseMap, DecalTextures.CreateScorchAtlas());
            m_ScorchMat.SetColor(BaseColor, scorchColor);

            // Las quemaduras debajo de la sangre
            m_ScorchMat.renderQueue = 3000;
            m_BloodMat.renderQueue = 3001;
            m_DripMat.renderQueue = 3002;

            m_Scorch = CreateBatch("Decals_Scorch", m_ScorchMat);
            m_Blood = CreateBatch("Decals_Blood", m_BloodMat);
            m_Drip = CreateBatch("Decals_Drip", m_DripMat);
            ApplyBloodColor();
        }

        Batch CreateBatch(string name, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            go.transform.localScale = Vector3.one;
            int layer = Layers.Index(Layers.Power);
            if (layer >= 0) go.layer = layer;

            var b = new Batch();
            var tris = new int[Capacity * 6];
            for (int i = 0; i < Capacity; i++)
            {
                int v = i * 4, t = i * 6;
                tris[t] = v; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
                b.free.Push(Capacity - 1 - i);
            }
            b.mesh = new Mesh { name = name };
            b.mesh.MarkDynamic();
            b.mesh.vertices = b.vertices;
            b.mesh.uv = b.uvs;
            b.mesh.triangles = tris;
            b.mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 200f); // nunca se recorta
            go.AddComponent<MeshFilter>().sharedMesh = b.mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return b;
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
            if (m_BloodMat == null) return;
            var c = BloodColorOf(GameSettings.Instance.bloodColor);
            m_BloodMat.SetColor(BaseColor, c);
            m_DripMat.SetColor(BaseColor, c);
        }

        void OnPowerImpacted(PowerImpact impact)
        {
            float life = impact.source == DamageSource.QuickShot ? quickShotScorchLifetime
                       : impact.source == DamageSource.Ultimate ? -1f
                       : beamScorchLifetime;
            Spawn(DecalType.Scorch, impact.point, impact.normal, impact.size * 2f, life);
        }

        static readonly Vector2[] s_Corners = { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(1, 1), new Vector2(-1, 1) };

        /// <summary>¿Hay superficie bajo las 4 esquinas de la mancha (al 80 %, la textura no llega al borde)?</summary>
        static bool Fits(Vector3 point, Vector3 normal, Quaternion rot, float size)
        {
            int mask = Layers.PowerHitMask;
            int z = LayerMask.NameToLayer(Layers.Zombie);
            if (z >= 0) mask &= ~(1 << z);
            float h = size * 0.5f * 0.8f;
            foreach (var c in s_Corners)
            {
                Vector3 corner = point + rot * new Vector3(c.x * h, c.y * h, 0f);
                if (!Physics.Raycast(corner + normal * 0.05f, -normal, out var hit, 0.1f, mask, QueryTriggerInteraction.Ignore))
                    return false;
                if (Vector3.Dot(hit.normal, normal) < 0.8f) return false;   // la esquina cae en otra cara
            }
            return true;
        }

        /// <summary>
        /// Crea una mancha. size = diámetro en metros (en el goteo, la longitud). lifetime en segundos
        /// (&lt;= 0: hasta que se limpie la sala o se supere el límite).
        /// </summary>
        public void Spawn(DecalType type, Vector3 point, Vector3 normal, float size, float lifetime = -1f)
        {
            if (!enabled || size <= 0f) return;
            if (normal.sqrMagnitude < 0.0001f) normal = Vector3.up;
            normal.Normalize();

            // Que no sobresalga del borde de un mueble o de una pared: si alguna esquina queda en el aire se
            // achica la mancha, y si ni así cabe no se pinta. El goteo se queda como está (cuelga del borde).
            float spin = Random.Range(0f, 360f);
            Vector3 up0 = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion rot0 = Quaternion.LookRotation(normal, up0) * Quaternion.AngleAxis(spin, Vector3.forward);
            if (type != DecalType.Drip)
            {
                int tries = 0;
                while (!Fits(point, normal, rot0, size))
                {
                    if (++tries > 3) return;
                    size *= 0.65f;
                }
            }

            // Límite global: se quita la más antigua
            int max = Mathf.Clamp(PerformanceMonitor.CapDecals(GameSettings.Instance.maxDecals), 10, Capacity);
            while (m_Decals.Count >= max) Remove(0);

            var batch = type == DecalType.Blood ? m_Blood : type == DecalType.Drip ? m_Drip : m_Scorch;
            if (batch.free.Count == 0) RemoveOldestOf(batch);

            m_Order = (m_Order + 1) % 12;
            float offset = surfaceOffset + m_Order * 0.0004f;
            Vector3 up = Mathf.Abs(Vector3.Dot(normal, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
            Quaternion rot = Quaternion.LookRotation(normal, up);

            var d = new Decal
            {
                type = type,
                batch = batch,
                slot = batch.free.Pop(),
                position = point + normal * offset,
                bornTime = Time.time,
                lifetime = lifetime,
            };

            Vector2 uvMin = Vector2.zero, uvMax = Vector2.one;
            if (type == DecalType.Drip)
            {
                d.rotation = rot;
                d.dripPivot = true;
                d.dripLength = size;
                d.dripTime = Random.Range(1.8f, 3.2f);
                d.baseSize = new Vector2(size * 0.12f, 0.001f);
            }
            else
            {
                d.rotation = rot0;
                d.baseSize = new Vector2(size, size);
                int n = DecalTextures.Cells, cell = Random.Range(0, n * n);
                float s = 1f / n;
                uvMin = new Vector2((cell % n) * s, (cell / n) * s);
                uvMax = uvMin + new Vector2(s, s);
            }
            d.size = d.baseSize;

            int v = d.slot * 4;
            batch.uvs[v] = new Vector2(uvMin.x, uvMin.y);
            batch.uvs[v + 1] = new Vector2(uvMax.x, uvMin.y);
            batch.uvs[v + 2] = new Vector2(uvMax.x, uvMax.y);
            batch.uvs[v + 3] = new Vector2(uvMin.x, uvMax.y);
            batch.uvDirty = true;

            WriteQuad(d);
            m_Decals.Add(d);
        }

        /// <summary>Borra todas las manchas con un desvanecido ("Limpiar sala").</summary>
        public void ClearAll()
        {
            foreach (var d in m_Decals)
                if (!d.fading) StartFade(d);
        }

        void Update()
        {
            float now = Time.time;
            for (int i = m_Decals.Count - 1; i >= 0; i--)
            {
                var d = m_Decals[i];
                if (d.dripPivot && !d.fading)
                {
                    float k = Mathf.Clamp01((now - d.bornTime) / d.dripTime);
                    if (k < 1f || d.size.y < d.dripLength)
                    {
                        k = 1f - (1f - k) * (1f - k); // frena al final
                        d.size = new Vector2(d.baseSize.x, Mathf.Max(0.001f, d.dripLength * k));
                        WriteQuad(d);
                    }
                }

                if (!d.fading && d.lifetime > 0f && now - d.bornTime > d.lifetime) StartFade(d);

                if (d.fading)
                {
                    float f = 1f - (now - d.fadeStart) / fadeDuration;
                    if (f <= 0f) { Remove(i); continue; }
                    d.size = d.baseSize * f;
                    WriteQuad(d);
                }
            }

            Upload(m_Scorch);
            Upload(m_Blood);
            Upload(m_Drip);
        }

        void StartFade(Decal d)
        {
            d.fading = true;
            d.fadeStart = Time.time;
            d.baseSize = d.size;
        }

        void Remove(int index)
        {
            var d = m_Decals[index];
            int v = d.slot * 4;
            for (int k = 0; k < 4; k++) d.batch.vertices[v + k] = Vector3.zero; // quad degenerado: no se dibuja
            d.batch.free.Push(d.slot);
            d.batch.dirty = true;
            m_Decals.RemoveAt(index);
        }

        void RemoveOldestOf(Batch b)
        {
            for (int i = 0; i < m_Decals.Count; i++)
                if (m_Decals[i].batch == b) { Remove(i); return; }
        }

        void WriteQuad(Decal d)
        {
            Vector3 right = d.rotation * Vector3.right * d.size.x;
            Vector3 up = d.rotation * Vector3.up * d.size.y;
            Vector3 c = d.position;
            int v = d.slot * 4;
            var verts = d.batch.vertices;
            if (d.dripPivot)
            {
                // De arriba (0) hacia abajo (-1)
                verts[v] = c - right * 0.5f - up;
                verts[v + 1] = c + right * 0.5f - up;
                verts[v + 2] = c + right * 0.5f;
                verts[v + 3] = c - right * 0.5f;
            }
            else
            {
                verts[v] = c - right * 0.5f - up * 0.5f;
                verts[v + 1] = c + right * 0.5f - up * 0.5f;
                verts[v + 2] = c + right * 0.5f + up * 0.5f;
                verts[v + 3] = c - right * 0.5f + up * 0.5f;
            }
            d.batch.dirty = true;
        }

        static void Upload(Batch b)
        {
            if (b.uvDirty) { b.mesh.uv = b.uvs; b.uvDirty = false; }
            if (!b.dirty) return;
            b.mesh.vertices = b.vertices;
            b.dirty = false;
        }
    }
}
