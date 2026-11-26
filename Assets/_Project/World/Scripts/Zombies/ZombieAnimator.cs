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
        // Articulaciones del modelo detallado (opcionales: si faltan, se ignoran)
        [SerializeField] Transform forearmL;
        [SerializeField] Transform forearmR;
        [SerializeField] Transform shinL;
        [SerializeField] Transform shinR;
        [SerializeField] Transform jaw;

        [SerializeField] float walkCycleSpeed = 5.5f;   // rad/s a velocidad 1
        [SerializeField] float legSwing = 30f;
        [SerializeField] float armsForward = -80f;      // brazos estirados hacia delante (zombi clásico)

        Zombie m_Zombie;
        float m_Phase, m_AttackKick, m_HitKick;
        bool m_Disintegrate;

        // Naturalidad: el paso sigue la velocidad real (sin "patinar"), las poses se funden al cambiar de estado
        // y cada zombi tiene su forma de andar (cojera, cabeza ladeada, brazos desiguales).
        Vector3 m_LastPos;
        float m_MoveSpeed;   // m/s medidos, suavizados
        float m_Blend = 1f;  // factor de mezcla de este fotograma (1 = pose directa)
        float m_Limp, m_HeadTilt, m_ArmOffset, m_CycleVariation = 1f;
        const float RefSpeed = 0.8f; // velocidad (m/s) a la que el ciclo de paso va a walkCycleSpeed

        /// <summary>0,7-1,15 según el momento del paso: el zombi avanza a tirones (lo usa Zombie al andar).</summary>
        public float Gait => 0.7f + 0.45f * Mathf.Abs(Mathf.Sin(m_Phase));

        void Awake() => m_Zombie = GetComponent<Zombie>();

        /// <summary>Lo llama Zombie al cambiar de estado.</summary>
        public void OnStateChanged(Zombie.State state)
        {
            // Al reiniciar (Kill silencioso) también se desintegra: no hay golpe ni sangre.
            if (state == Zombie.State.Dying) m_Disintegrate = GoreSystem.Disintegrate || m_Zombie.KilledSilently;
            if (state == Zombie.State.Rising || state == Zombie.State.Emerging) ResetPose();
        }

        public void TriggerAttack() => m_AttackKick = 1f;

        /// <summary>Reacción a un golpe: el tronco y la cabeza se van hacia atrás un instante.</summary>
        public void TriggerHit() => m_HitKick = 1f;

        void ResetPose()
        {
            m_Phase = Random.value * Mathf.PI * 2f;
            m_AttackKick = 0f;
            m_HitKick = 0f;
            m_MoveSpeed = 0f;
            m_LastPos = transform.position;
            m_Limp = Random.value < 0.5f ? Random.Range(0.3f, 0.6f) : Random.Range(0f, 0.15f);
            if (Random.value < 0.5f) m_Limp = -m_Limp;   // cojea de una pierna o de la otra
            m_HeadTilt = Random.Range(-14f, 14f);
            m_ArmOffset = Random.Range(-14f, 14f);
            m_CycleVariation = Random.Range(0.85f, 1.15f);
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

            Vector3 delta = transform.position - m_LastPos;
            m_LastPos = transform.position;
            delta.y = 0f;
            if (dt > 0f)
            {
                float v = Mathf.Min(delta.magnitude / dt, 4f);
                m_MoveSpeed = Mathf.Lerp(m_MoveSpeed, v, 1f - Mathf.Exp(-10f * dt));
            }

            // Al levantarse la pose es directa; en el resto se funde con la anterior (~0,1 s)
            var st = m_Zombie.Current;
            m_Blend = st == Zombie.State.Rising ? 1f : 1f - Mathf.Exp(-(st == Zombie.State.Dying ? 30f : 14f) * dt);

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
            PoseJoints(st);
        }

        // ------------------------------------------------------------------ codos, rodillas y mandíbula

        /// <summary>
        /// Rodillas que se doblan al adelantar la pierna, codos algo flexionados que se mueven con el paso y
        /// mandíbula que se abre y se cierra (más al atacar). Rodilla positiva = la espinilla va hacia atrás;
        /// codo negativo = el antebrazo sube hacia delante; mandíbula positiva = se abre.
        /// </summary>
        void PoseJoints(Zombie.State st)
        {
            float s = Mathf.Sin(m_Phase), c = Mathf.Cos(m_Phase);
            float move = Mathf.Clamp01(m_MoveSpeed / 0.25f);
            float kneeL = 8f, kneeR = 8f, elbowL = -18f, elbowR = -18f;
            float jawOpen = 10f + 8f * (0.5f + 0.5f * Mathf.Sin(m_Phase * 0.37f + m_HeadTilt));

            bool crawling = m_Zombie.IsCrawler || (st == Zombie.State.Crossing && m_Zombie.Cross == CrossKind.Under);
            switch (st)
            {
                case Zombie.State.Rising:
                {
                    float t = m_Zombie.RiseProgress, e = 1f - (1f - t) * (1f - t);
                    kneeL = kneeR = Mathf.Lerp(80f, 8f, e);
                    elbowL = elbowR = Mathf.Lerp(-70f, -18f, e);
                    jawOpen = 24f;
                    break;
                }
                case Zombie.State.Walking:
                case Zombie.State.Emerging:
                    if (crawling) { elbowL = -45f + s * 30f; elbowR = -45f - s * 30f; jawOpen = 16f; break; }
                    // La rodilla se dobla mientras la pierna va hacia delante (fase de balanceo)
                    kneeL = 8f + 45f * Mathf.Max(0f, -c) * move;
                    kneeR = 8f + 45f * Mathf.Max(0f, c) * move;
                    elbowL = -18f + Mathf.Sin(m_Phase * 0.5f) * 8f;
                    elbowR = -18f - Mathf.Sin(m_Phase * 0.5f) * 8f;
                    break;
                case Zombie.State.Attacking:
                    if (crawling) { elbowL = -30f + s * 25f; elbowR = -30f - s * 25f; jawOpen = 30f + 10f * Mathf.Abs(Mathf.Sin(m_Phase * 1.3f)); break; }
                    kneeL = kneeR = 14f;
                    elbowL = -12f + s * 18f - m_AttackKick * 25f;
                    elbowR = -12f - s * 18f - m_AttackKick * 25f;
                    jawOpen = 22f + 14f * Mathf.Abs(Mathf.Sin(m_Phase * 1.3f)) + m_AttackKick * 10f;   // muerde
                    break;
                case Zombie.State.Crossing:
                {
                    float t = m_Zombie.CrossProgress, tuck = Mathf.Sin(t * Mathf.PI);
                    if (crawling) { elbowL = -45f + s * 30f; elbowR = -45f - s * 30f; break; }
                    if (m_Zombie.Cross == CrossKind.Climb) { kneeL = 55f + s * 20f; kneeR = 55f - s * 20f; elbowL = elbowR = -35f; }
                    else { kneeL = kneeR = 15f + 75f * tuck; elbowL = elbowR = -20f - 40f * tuck; jawOpen = 28f; }
                    break;
                }
                case Zombie.State.Hiding:
                    if (m_Zombie.HideWaiting) { kneeL = kneeR = 60f; elbowL = elbowR = -75f; jawOpen = 6f; }
                    else goto case Zombie.State.Walking;
                    break;
                case Zombie.State.Dying:
                {
                    float fall = Mathf.Clamp01(m_Zombie.DeathProgress / 0.22f);
                    kneeL = Mathf.Lerp(8f, 30f, fall);
                    kneeR = Mathf.Lerp(8f, 12f, fall);
                    elbowL = elbowR = Mathf.Lerp(-18f, -5f, fall);
                    jawOpen = Mathf.Lerp(15f, 38f, fall);
                    break;
                }
            }
            Set(shinL, kneeL, 0f);
            Set(shinR, kneeR, 0f);
            Set(forearmL, elbowL, 0f);
            Set(forearmR, elbowR, 0f);
            Set(jaw, jawOpen, 0f);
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
            // El ciclo sigue la velocidad real: si está parado o bloqueado, las piernas se quedan quietas
            float move = Mathf.Clamp01(m_MoveSpeed / 0.25f);
            m_Phase += dt * walkCycleSpeed * m_CycleVariation * Mathf.Max(0.15f, m_MoveSpeed / RefSpeed);
            float s = Mathf.Sin(m_Phase);
            float amp = legSwing * move;

            // Cojera: una pierna avanza menos y el cuerpo se balancea más hacia los lados
            float limpL = m_Limp > 0f ? 1f - m_Limp : 1f;
            float limpR = m_Limp < 0f ? 1f + m_Limp : 1f;
            float sway = s * (3f + Mathf.Abs(m_Limp) * 10f) * move;
            float dip = Mathf.Abs(m_Limp) * 0.02f * Mathf.Max(0f, s * Mathf.Sign(m_Limp));

            SetRig(Vector3.one, Quaternion.Euler(0f, 0f, sway),
                   new Vector3(0f, Mathf.Abs(s) * 0.025f * move - dip * move, 0f));

            Set(legL, s * amp * limpL, 0f);
            Set(legR, -s * amp * limpR, 0f);
            Set(armL, armsForward + m_ArmOffset + Mathf.Sin(m_Phase * 0.5f) * 8f, 6f);
            Set(armR, armsForward - m_ArmOffset - Mathf.Sin(m_Phase * 0.5f) * 8f, -6f);
            Set(torso, 8f + m_AttackKick * 10f - m_HitKick * 22f, s * 4f * move);
            Set(head, 4f - m_HitKick * 25f, m_HeadTilt + Mathf.Sin(m_Phase * 0.5f) * 10f);
        }

        void PoseAttacking(float dt)
        {
            if (m_Zombie.IsCrawler) { PoseCrawling(dt, true); return; }
            m_Phase += dt * 8f * m_CycleVariation;
            SetRig(Vector3.one, Quaternion.identity, Vector3.zero);

            float swing = Mathf.Sin(m_Phase) * 25f;
            Set(legL, 6f, 0f);
            Set(legR, -6f, 0f);
            Set(armL, armsForward + swing - m_AttackKick * 25f, 8f);
            Set(armR, armsForward - swing - m_AttackKick * 25f, -8f);
            Set(torso, 14f + m_AttackKick * 22f - m_HitKick * 22f, 0f);
            Set(head, 10f - m_HitKick * 25f, m_HeadTilt + Mathf.Sin(m_Phase * 0.7f) * 8f);
        }


        // ------------------------------------------------------------------ A8/A9 · poses nuevas

        const float CrawlPitch = 78f;     // el cuerpo se tumba hacia delante
        const float CrawlShift = -0.95f;  // y se echa atrás para que la cabeza quede cerca del pivote

        /// <summary>Reptante: tumbado boca abajo, arrastrándose con los brazos.</summary>
        void PoseCrawling(float dt, bool attacking)
        {
            float rate = attacking ? 9f : 7f * Mathf.Max(0.15f, m_MoveSpeed / (RefSpeed * 0.75f));
            m_Phase += dt * rate * m_CycleVariation;
            float s = Mathf.Sin(m_Phase);
            SetRig(Vector3.one, Quaternion.Euler(CrawlPitch - m_HitKick * 10f, 0f, 0f),
                   new Vector3(0f, 0.1f + Mathf.Abs(s) * 0.015f, CrawlShift));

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
                    SetRig(Vector3.one, Quaternion.identity, Vector3.zero);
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
                    SetRig(Vector3.one, Quaternion.Euler(Mathf.Lerp(-10f, 14f, t), 0f, 0f), Vector3.zero);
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
            SetRig(new Vector3(1f, 0.72f, 1f), Quaternion.identity, Vector3.zero);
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

        void Set(Transform t, float x, float z)
        {
            if (t == null) return;
            var q = Quaternion.Euler(x, 0f, z);
            t.localRotation = m_Blend >= 1f ? q : Quaternion.Slerp(t.localRotation, q, m_Blend);
        }

        void SetRig(Vector3 scale, Quaternion rot, Vector3 pos)
        {
            if (m_Blend >= 1f)
            {
                rig.localScale = scale; rig.localRotation = rot; rig.localPosition = pos;
                return;
            }
            rig.localScale = Vector3.Lerp(rig.localScale, scale, m_Blend);
            rig.localRotation = Quaternion.Slerp(rig.localRotation, rot, m_Blend);
            rig.localPosition = Vector3.Lerp(rig.localPosition, pos, m_Blend);
        }
    }
}
