using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Diana de prueba que sustituye a los zombis mientras A los termina.
    /// Implementa IDamageable igual que un zombi: parpadea al recibir daño, muestra la vida,
    /// lanza ZombieKilled al morir (para probar el GORE en la semana 2) y reaparece.
    /// </summary>
    public class TargetDummy : MonoBehaviour, IDamageable
    {
        [SerializeField] float maxHealth = 100f;
        [SerializeField] float respawnDelay = 2f;
        [SerializeField] Renderer body;
        [SerializeField] TextMesh label;
        [SerializeField] Color baseColor = new Color(0.55f, 0.75f, 0.45f);
        [SerializeField] Color hitColor = Color.white;
        [SerializeField] float bobAmplitude = 0.05f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        float m_Health, m_Flash, m_RespawnTimer;
        Vector3 m_StartPos, m_StartScale;
        MaterialPropertyBlock m_Mpb;

        public bool IsAlive => m_Health > 0f;

        void Awake()
        {
            m_Health = maxHealth;
            m_StartPos = transform.position;
            m_StartScale = transform.localScale;
            m_Mpb = new MaterialPropertyBlock();
            if (label != null && label.font == null)
            {
                label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            }
            UpdateLabel();
        }

        public void TakeDamage(DamageInfo info)
        {
            if (!IsAlive) return;
            m_Health = Mathf.Max(0f, m_Health - info.amount);
            m_Flash = 1f;
            UpdateLabel();
            if (m_Health <= 0f)
            {
                m_RespawnTimer = respawnDelay;
                GameEvents.RaiseZombieKilled(transform.position + Vector3.up * 0.5f, info.direction);
            }
        }

        void Update()
        {
            if (!IsAlive)
            {
                transform.localScale = Vector3.Lerp(transform.localScale, Vector3.zero, Time.deltaTime * 8f);
                m_RespawnTimer -= Time.deltaTime;
                if (m_RespawnTimer <= 0f)
                {
                    m_Health = maxHealth;
                    transform.localScale = m_StartScale;
                    UpdateLabel();
                }
                return;
            }

            transform.position = m_StartPos + Vector3.up * Mathf.Sin(Time.time * 1.5f + m_StartPos.x) * bobAmplitude;
            m_Flash = Mathf.MoveTowards(m_Flash, 0f, Time.deltaTime * 6f);
            if (body != null)
            {
                m_Mpb.SetColor(BaseColor, Color.Lerp(baseColor, hitColor, m_Flash));
                body.SetPropertyBlock(m_Mpb);
            }

            if (label != null && Camera.main != null)
                label.transform.rotation = Quaternion.LookRotation(label.transform.position - Camera.main.transform.position);
        }

        void UpdateLabel()
        {
            if (label != null) label.text = $"{Mathf.CeilToInt(m_Health)}";
        }
    }
}
