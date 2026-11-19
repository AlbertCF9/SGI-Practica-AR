using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B6 · Viñeta roja en los bordes de la vista al recibir daño, que late cuando queda poca vida.
    /// Es un quad delante de la cámara con una textura radial generada por código.
    /// Con manos no hay vibración: el aviso es visual (viñeta) y sonoro.
    /// </summary>
    public class DamageVignette : MonoBehaviour
    {
        [SerializeField] PlayerHealth health;
        [Tooltip("Material transparente (URP Unlit). Lo crea el menú SGI › B.")]
        [SerializeField] Material vignetteMaterial;
        [SerializeField] Color color = new Color(0.85f, 0f, 0f, 1f);
        [SerializeField] float distance = 0.2f;
        [SerializeField] float flashDecay = 1.6f;
        [SerializeField, Range(0f, 1f)] float lowHealthThreshold = 0.3f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        Renderer m_Renderer;
        MaterialPropertyBlock m_Mpb;
        float m_Flash;
        float m_DeathFade;

        void Start()
        {
            if (health == null) health = PlayerHealth.Instance;
            var cam = Camera.main;
            if (cam == null || vignetteMaterial == null)
            {
                Debug.LogWarning("[DamageVignette] Falta la cámara o el material de la viñeta.");
                enabled = false;
                return;
            }

            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = "DamageVignetteQuad";
            Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(cam.transform, false);
            quad.transform.localPosition = new Vector3(0f, 0f, distance);
            float size = distance * Mathf.Tan(60f * Mathf.Deg2Rad) * 2.4f; // cubre el campo de visión
            quad.transform.localScale = new Vector3(size, size, 1f);
            m_Renderer = quad.GetComponent<Renderer>();
            m_Renderer.sharedMaterial = vignetteMaterial;
            m_Renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            m_Mpb = new MaterialPropertyBlock();
            m_Mpb.SetTexture(BaseMap, CreateRadialTexture(128));
            Apply(0f);
        }

        void OnEnable()
        {
            GameEvents.PlayerHit += OnHit;
            GameEvents.PlayerDied += OnDied;
            GameEvents.PlayerRespawned += OnRespawned;
        }

        void OnDisable()
        {
            GameEvents.PlayerHit -= OnHit;
            GameEvents.PlayerDied -= OnDied;
            GameEvents.PlayerRespawned -= OnRespawned;
        }

        void OnHit(DamageInfo info) => m_Flash = Mathf.Clamp01(m_Flash + 0.35f + info.amount / 60f);
        void OnDied() => m_DeathFade = 1f;
        void OnRespawned() { m_DeathFade = 0f; m_Flash = 0f; }

        void Update()
        {
            if (m_Renderer == null) return;
            if (health == null) health = PlayerHealth.Instance;

            m_Flash = Mathf.MoveTowards(m_Flash, 0f, flashDecay * Time.deltaTime);

            float low = 0f;
            if (health != null && health.IsAlive && health.Normalized < lowHealthThreshold)
            {
                float k = 1f - health.Normalized / lowHealthThreshold;          // 0..1
                low = (0.25f + 0.25f * Mathf.Sin(Time.time * 6f)) * k;         // latido
            }

            Apply(Mathf.Clamp01(Mathf.Max(m_Flash, low, m_DeathFade * 0.9f)));
        }

        void Apply(float alpha)
        {
            m_Renderer.enabled = alpha > 0.01f;
            m_Mpb.SetColor(BaseColor, new Color(color.r, color.g, color.b, alpha));
            m_Renderer.SetPropertyBlock(m_Mpb);
        }

        /// <summary>Textura transparente en el centro y opaca en los bordes.</summary>
        static Texture2D CreateRadialTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "VignetteRadial" };
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c)) / c; // 0 centro, 1 borde
                float a = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.05f, d));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            return tex;
        }
    }
}
