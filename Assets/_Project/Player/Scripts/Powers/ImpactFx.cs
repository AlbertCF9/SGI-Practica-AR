using UnityEngine;

namespace SGI.Player
{
    /// <summary>Chispazo de energía en el punto de impacto. Vuelve al pool al terminar.</summary>
    [RequireComponent(typeof(ParticleSystem))]
    public class ImpactFx : MonoBehaviour
    {
        [SerializeField] float lifetime = 0.8f;

        ParticleSystem m_Ps;
        float m_Timer;
        System.Action<ImpactFx> m_Release;

        void Awake() => m_Ps = GetComponent<ParticleSystem>();

        public void Play(Color color, System.Action<ImpactFx> release)
        {
            m_Release = release;
            m_Timer = lifetime;
            var main = m_Ps.main;
            main.startColor = color;
            m_Ps.Clear(true);
            m_Ps.Play(true);
        }

        void Update()
        {
            m_Timer -= Time.deltaTime;
            if (m_Timer <= 0f)
            {
                if (m_Release != null) m_Release(this);
                else gameObject.SetActive(false);
            }
        }
    }
}
