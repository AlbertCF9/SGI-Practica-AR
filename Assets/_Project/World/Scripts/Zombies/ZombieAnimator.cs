using SGI.Player;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// A6 · Animaciones del zombi, hechas por código sobre los pivotes del modelo (sin clips de animación):
    /// levantarse, andar, atacar y morir. Si el GORE está a 0, el zombi se desintegra en vez de caer.
    /// Los ejes: cada pivote está en la articulación y el miembro cuelga hacia -Y.
    /// </summary>
    public class ZombieAnimator : MonoBehaviour
    {
        [SerializeField] Transform rig;      // raíz de los pivotes (en los pies)
        [SerializeField] Transform torso;
        [SerializeField] Transform head;
        [SerializeField] Transform armL;
        [SerializeField] Transform armR;
        [SerializeField] Transform legL;
        [SerializeField] Transform legR;

        [SerializeField] float walkCycleSpeed = 5.5f;   // rad/s a velocidad 1
        [SerializeField] float legSwing = 30f;
        [SerializeField] float armsForward = -80f;      // brazos estirados hacia delante (zombi clásico)

        Zombie m_Zombie;
        float m_Phase, m_AttackKick, m_HitKick;
        bool m_Disintegrate;

        void Awake() => m_Zombie = GetComponent<Zombie>();

        /// <summary>Lo llama Zombie al cambiar de estado.</summary>
        public void OnStateChanged(Zombie.State state)
        {
            // Al reiniciar (Kill silencioso) también se desintegra: no hay golpe ni sangre.
            if (state == Zombie.State.Dying) m_Disintegrate = GoreSystem.Disintegrate || m_Zombie.KilledSilently;
            if (state == Zombie.State.Rising) ResetPose();
        }

        public void TriggerAttack() => m_AttackKick = 1f;

        /// <summary>Reacción a un golpe: el tronco y la cabeza se van hacia atrás un instante.</summary>
        public void TriggerHit() => m_HitKick = 1f;

        void ResetPose()
        {
            m_Phase = Random.value * Mathf.PI * 2f;
            m_AttackKick = 0f;
            if (rig != null)
            {
                rig.localScale = Vector3.one;
                rig.localRotation = Quaternion.identity;
                rig.localPosition = Vector3.zero;
            }
        }

        void LateUpdate()
        {
            if (m_Zombie == null || rig == null) return;
            float dt = Time.deltaTime;
            m_AttackKick = Mathf.MoveTowards(m_AttackKick, 0f, dt * 3f);
            m_HitKick = Mathf.MoveTowards(m_HitKick, 0f, dt * 5f);

            switch (m_Zombie.Current)
            {
                case Zombie.State.Rising: PoseRising(m_Zombie.RiseProgress); break;
                case Zombie.State.Walking:
                case Zombie.State.Emerging: PoseWalking(dt); break;
                case Zombie.State.Attacking: PoseAttacking(dt); break;
                case Zombie.State.Crossing: PoseCrossing(dt); break;
                case Zombie.State.Hiding: PoseHiding(dt); break;
                case Zombie.State.Dying: PoseDying(m_Zombie.DeathProgress); break;
            }
        }

        // ------------------------------------------------------------------ poses

        void PoseRising(float t)
        {
            float e = 1f - (1f - t) * (1f - t);                    // suave al final
            rig.localScale = new Vector3(1f, Mathf.Lerp(0.2f, 1f, e), 1f);
            rig.localRotation = Quaternion.identity;
            rig.localPosition = Vector3.zero;
            Set(torso, Mathf.Lerp(70f, 8f, e), 0f);
            Set(head, Mathf.Lerp(-30f, 0f, e), 0f);
            Set(armL, Mathf.Lerp(-10f, armsForward, e), 0f);
            Set(armR, Mathf.Lerp(-10f, armsForward, e), 0f);
            Set(legL, 0f, 0f);
            Set(legR, 0f, 0f);
        }

        void PoseWalking(float dt)
        {
            if (m_Zombie.IsCrawler) { PoseCrawling(dt, false); return; }
            float speed = GameSettingsSpeed();
            m_Phase += dt * walkCycleSpeed * speed;
            float s = Mathf.Sin(m_Phase);

            rig.localScale = Vector3.one;
            rig.localRotation = Quaternion.identity;
            rig.localPosition = new Vector3(0f, Mathf.Abs(s) * 0.02f, 0f);

            Set(legL, s * legSwing, 0f);
            Set(legR, -s * legSwing, 0f);
            Set(armL, armsForward + Mathf.Sin(m_Phase * 0.5f) * 8f, 6f);
            Set(armR, armsForward - Mathf.Sin(m_Phase * 0.5f) * 8f, -6f);
            Set(torso, 8f + m_AttackKick * 10f - m_HitKick * 22f, s * 4f);
            Set(head, 4f - m_HitKick * 25f, Mathf.Sin(m_Phase * 0.5f) * 10f);
        }

        void PoseAttacking(float dt)
        {
            if (m_Zombie.IsCrawler) { PoseCrawling(dt, true); return; }
            m_Phase += dt * 8f;
            rig.localScale = Vector3.one;
            rig.localRotation = Quaternion.identity;
            rig.localPosition = Vector3.zero;

            float swing = Mathf.Sin(m_Phase) * 25f;
            Set(legL, 6f, 0f);
            Set(legR, -6f, 0f);
            Set(armL, armsForward + swing - m_AttackKick * 25f, 8f);
            Set(armR, armsForward - swing - m_AttackKick * 25f, -8f);
            Set(torso, 14f + m_AttackKick * 22f - m_HitKick * 22f, 0f);
            Set(head, 10f - m_HitKick * 25f, Mathf.Sin(m_Phase * 0.7f) * 8f);
        }


        // ------------------------------------------------------------------ A8/A9 · poses nuevas

        const float CrawlPitch = 78f;     // el cuerpo se tumba hacia delante
        const float CrawlShift = -0.95f;  // y se echa atrás para que la cabeza quede cerca del pivote

        /// <summary>Reptante: tumbado boca abajo, arrastrándose con los brazos.</summary>
        void PoseCrawling(float dt, bool attacking)
        {
            m_Phase += dt * (attacking ? 9f : 7f) * GameSettingsSpeed();
            float s = Mathf.Sin(m_Phase);
            rig.localScale = Vector3.one;
            rig.localRotation = Quaternion.Euler(CrawlPitch - m_HitKick * 10f, 0f, 0f);
            rig.localPosition = new Vector3(0f, 0.1f + Mathf.Abs(s) * 0.015f, CrawlShift);

            float reach = attacking ? -150f + Mathf.Sin(m_Phase * 1.4f) * 25f - m_AttackKick * 20f : -120f;
            Set(armL, reach + s * 35f, 12f);
            Set(armR, reach - s * 35f, -12f);
            Set(legL, s * 10f, 0f);
            Set(legR, -s * 10f, 0f);
            Set(torso, -10f, s * 6f);
            Set(head, -55f - m_HitKick * 20f, Mathf.Sin(m_Phase * 0.5f) * 12f);
        }

        /// <summary>Cruzar un mueble: trepar, saltar, pasar por debajo o dar un salto en el suelo.</summary>
        void PoseCrossing(float dt)
        {
            float t = m_Zombie.CrossProgress;
            m_Phase += dt * 11f;
            float s = Mathf.Sin(m_Phase);

            switch (m_Zombie.Cross)
            {
                case CrossKind.Under:
                    PoseCrawling(dt, false);
                    break;

                case CrossKind.Climb:
                    rig.localScale = Vector3.one;
                    rig.localRotation = Quaternion.identity;
                    rig.localPosition = Vector3.zero;
                    // sube agarrándose (brazos arriba), cruza a gatas por encima y baja
                    bool onTop = t > 0.25f && t < 0.75f;
                    Set(armL, onTop ? -100f + s * 25f : -160f + s * 20f, 8f);
                    Set(armR, onTop ? -100f - s * 25f : -160f - s * 20f, -8f);
                    Set(legL, -35f + s * 30f, 0f);
                    Set(legR, -35f - s * 30f, 0f);
                    Set(torso, onTop ? 38f : 18f, 0f);
                    Set(head, -12f, 0f);
                    break;

                default: // Jump / Leap
                    rig.localScale = Vector3.one;
                    rig.localRotation = Quaternion.Euler(Mathf.Lerp(-10f, 14f, t), 0f, 0f);
                    rig.localPosition = Vector3.zero;
                    float tuck = Mathf.Sin(t * Mathf.PI);          // 0 al despegar y aterrizar, 1 en el aire
                    Set(legL, -70f * tuck - 10f, 0f);
                    Set(legR, -50f * tuck - 10f, 0f);
                    Set(armL, Mathf.Lerp(-80f, -165f, tuck), 10f);
                    Set(armR, Mathf.Lerp(-80f, -165f, tuck), -10f);
                    Set(torso, 6f + 14f * tuck, 0f);
                    Set(head, -8f, 0f);
                    break;
            }
        }

        /// <summary>Escondido: anda agachado hasta el mueble y espera asomándose.</summary>
        void PoseHiding(float dt)
        {
            if (!m_Zombie.HideWaiting)
            {
                PoseWalking(dt);
                return;
            }
            m_Phase += dt * 3f;
            float peek = Mathf.Sin(m_Phase) * 0.5f + 0.5f;
            rig.localScale = new Vector3(1f, 0.72f, 1f);
            rig.localRotation = Quaternion.identity;
            rig.localPosition = Vector3.zero;
            Set(legL, -20f, 0f);
            Set(legR, -20f, 0f);
            Set(armL, -40f, 14f);
            Set(armR, -40f, -14f);
            Set(torso, 28f, peek * 10f);
            Set(head, -10f, Mathf.Lerp(-18f, 18f, peek));
        }

        void PoseDying(float t)
        {
            if (m_Disintegrate)
            {
                // GORE 0: se encoge y se deshace (la ceniza la pone el GORE de B).
                float k = Mathf.Clamp01(t / 0.35f);
                rig.localScale = Vector3.one * Mathf.Lerp(1f, 0f, k * k);
                rig.localRotation = Quaternion.Euler(0f, k * 120f, 0f);
                rig.localPosition = Vector3.zero;
                return;
            }

            // Cae hacia atrás en ~0,5 s, se queda quieto y se encoge al final.
            float fall = Mathf.Clamp01(t / 0.22f);
            float ease = 1f - (1f - fall) * (1f - fall);
            if (m_Zombie.IsCrawler)
            {
                // El reptante se queda tumbado y se desploma de lado
                rig.localRotation = Quaternion.Euler(CrawlPitch, 0f, Mathf.Lerp(0f, 80f, ease));
                rig.localPosition = new Vector3(0f, Mathf.Lerp(0.1f, 0.2f, ease), CrawlShift);
            }
            else
            {
                rig.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -88f, ease), 0f, 0f);
                rig.localPosition = new Vector3(0f, Mathf.Lerp(0f, 0.12f, ease), 0f);
            }
            float shrink = Mathf.InverseLerp(0.75f, 1f, t);
            rig.localScale = Vector3.one * (1f - shrink * shrink);

            Set(armL, Mathf.Lerp(armsForward, -150f, ease), 10f);
            Set(armR, Mathf.Lerp(armsForward, -130f, ease), -10f);
            Set(legL, Mathf.Lerp(0f, 12f, ease), 0f);
            Set(legR, Mathf.Lerp(0f, -8f, ease), 0f);
            Set(torso, 0f, 0f);
            Set(head, Mathf.Lerp(0f, 20f, ease), 0f);
        }

        static float GameSettingsSpeed() => Mathf.Max(0.5f, SGI.Shared.GameSettings.Instance.zombieSpeed);

        static void Set(Transform t, float x, float z)
        {
            if (t != null) t.localRotation = Quaternion.Euler(x, 0f, z);
        }
    }
}
