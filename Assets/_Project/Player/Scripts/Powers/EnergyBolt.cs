using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B2 · Bola de energía del disparo rápido. Avanza con SphereCast cada frame (sin Rigidbody),
    /// así no atraviesa paredes finas aunque vaya rápida.
    /// </summary>
    public class EnergyBolt : MonoBehaviour
    {
        [SerializeField] float radius = 0.03f;
        [SerializeField] float maxLifetime = 3f;
        [SerializeField] Renderer[] tintRenderers;
        [SerializeField] TrailRenderer trail;
        [Tooltip("Halo aditivo alrededor del núcleo (más tenue).")]
        [SerializeField] Renderer glow;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        Vector3 m_Dir;
        float m_Speed, m_Damage, m_Life;
        Color m_Color;
        int m_Mask;
        System.Action<EnergyBolt, RaycastHit?> m_OnFinish;
        MaterialPropertyBlock m_Mpb;
        bool m_First;
        const float BackOffset = 0.35f;

        public Color Color => m_Color;

        public void Launch(Vector3 direction, float speed, float damage, Color color,
                           System.Action<EnergyBolt, RaycastHit?> onFinish)
        {
            m_Dir = direction.normalized;
            m_Speed = speed;
            m_Damage = damage;
            m_Color = color;
            m_Life = maxLifetime;
            m_Mask = Layers.PowerHitMask;
            m_OnFinish = onFinish;
            m_First = true;

            m_Mpb ??= new MaterialPropertyBlock();
            m_Mpb.SetColor(BaseColor, color);
            if (tintRenderers != null)
                foreach (var r in tintRenderers) if (r) r.SetPropertyBlock(m_Mpb);
            if (glow)
            {
                m_Mpb.SetColor(BaseColor, new Color(color.r * 0.45f, color.g * 0.45f, color.b * 0.45f, 0.55f));
                glow.SetPropertyBlock(m_Mpb);
            }
            if (trail)
            {
                trail.Clear();
                trail.startColor = color;
                trail.endColor = new Color(color.r, color.g, color.b, 0f);
            }
        }

        void Update()
        {
            float step = m_Speed * Time.deltaTime;
            Vector3 pos = transform.position;

            // Primer tramo: un SphereCast no ve lo que ya toca al empezar. Con un zombi pegado a la mano la bola
            // nacería dentro de él y lo atravesaría, así que el primer tramo empieza un poco por detrás (en el
            // antebrazo). Lo que se encuentre detrás de la punta solo cuenta si es un objetivo (no una pared).
            bool got = false;
            RaycastHit hit = default;
            if (m_First)
            {
                m_First = false;
                if (Physics.SphereCast(pos - m_Dir * BackOffset, radius, m_Dir, out hit, step + BackOffset, m_Mask, QueryTriggerInteraction.Ignore))
                    got = hit.distance >= BackOffset || hit.collider.GetComponentInParent<IDamageable>() != null;
            }
            if (!got) got = Physics.SphereCast(pos, radius, m_Dir, out hit, step, m_Mask, QueryTriggerInteraction.Ignore);

            if (got)
            {
                transform.position = hit.point;
                var target = hit.collider.GetComponentInParent<IDamageable>();
                if (target != null && target.IsAlive)
                {
                    target.TakeDamage(new DamageInfo(m_Damage, hit.point, m_Dir, DamageSource.QuickShot));
                }
                else
                {
                    GameEvents.RaisePowerImpacted(new PowerImpact(hit.point, hit.normal, hit.collider, DamageSource.QuickShot, 0.06f));
                }
                Finish(hit);
                return;
            }

            transform.position = pos + m_Dir * step;
            m_Life -= Time.deltaTime;
            if (m_Life <= 0f) Finish(null);
        }

        void Finish(RaycastHit? hit)
        {
            var cb = m_OnFinish;
            m_OnFinish = null;
            if (cb != null) cb(this, hit);
            else gameObject.SetActive(false);
        }
    }
}
