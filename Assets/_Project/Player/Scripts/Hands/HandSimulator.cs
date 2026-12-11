using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.XR;

namespace SGI.Player
{
    /// <summary>
    /// B1 · Simulador de manos con teclado y ratón para probar en el editor sin gafas.
    /// Solo actúa cuando HandTracker no recibe manos reales.
    ///
    /// Controles:
    ///   Botón derecho del ratón (mantener) + mover: mirar.   WASD: moverse.
    ///   Mano derecha:  1 pistola · 2 puño · 3 abierta · 4 pellizco · 0 relajada
    ///                  Espacio: bajar el pulgar (disparar) · U: palma hacia arriba (on/off)
    ///   Mano izquierda: Q (mantener): palma hacia la cara · E: abierta / relajada
    ///   Las dos manos: C (mantener): cargar el rayo · soltar C: empujar y disparar
    ///                  G (mantener): puño izquierdo levantado (escudo; la derecha puede disparar)
    ///   Ataque definitivo: 2 (puño) + U (palma arriba) para acumular, y 3 (abrir) para explotar
    /// </summary>
    [DefaultExecutionOrder(-90)]
    public class HandSimulator : MonoBehaviour
    {
        public enum SimPose { Relaxed, FingerGun, Fist, Open, Pinch }

        [SerializeField] HandTracker tracker;
        [SerializeField] float lookSensitivity = 0.15f;
        [SerializeField] float moveSpeed = 1.5f;
        [SerializeField] Vector3 rightHandOffset = new Vector3(0.18f, -0.22f, 0.45f);
        [SerializeField] Vector3 leftHandOffset = new Vector3(-0.18f, -0.22f, 0.45f);

        public SimPose RightPose { get; private set; } = SimPose.FingerGun;
        public bool RightPalmUp { get; private set; }
        public bool Active { get; private set; }

        bool m_LeftOpen;
        float m_Yaw, m_Pitch;
        bool m_AnglesInit;

        void Reset() => tracker = GetComponent<HandTracker>();

        void Update()
        {
            if (tracker == null) tracker = HandTracker.Instance;
            var cam = Camera.main;
            Active = tracker != null && !tracker.HasRealHands && cam != null;
            if (!Active) return;

            var kb = Keyboard.current;
            var mouse = Mouse.current;

            if (!XRSettings.isDeviceActive)
                MoveCamera(cam.transform, kb, mouse);

            if (kb != null && !kb.shiftKey.isPressed) // Mayús + número = teclas de zombis de A
            {
                if (kb.digit1Key.wasPressedThisFrame) RightPose = SimPose.FingerGun;
                if (kb.digit2Key.wasPressedThisFrame) RightPose = SimPose.Fist;
                if (kb.digit3Key.wasPressedThisFrame) RightPose = SimPose.Open;
                if (kb.digit4Key.wasPressedThisFrame) RightPose = SimPose.Pinch;
                if (kb.digit0Key.wasPressedThisFrame) RightPose = SimPose.Relaxed;
                if (kb.uKey.wasPressedThisFrame) RightPalmUp = !RightPalmUp;
                if (kb.eKey.wasPressedThisFrame) m_LeftOpen = !m_LeftOpen;
            }

            bool thumbDown = kb != null && kb.spaceKey.isPressed;
            bool leftToFace = kb != null && kb.qKey.isPressed;
            bool charging = kb != null && kb.cKey.isPressed;
            bool shield = kb != null && kb.gKey.isPressed;

            var t = cam.transform;
            if (shield)
            {
                // Escudo: puño izquierdo levantado delante; la derecha sigue con su gesto (se puede disparar)
                FillLeftFist(tracker.Left, t);
                FillRight(tracker.Right, t, thumbDown);
            }
            else if (charging || m_PushTimer > 0f)
            {
                // Rayo cargado: manos juntas con las palmas hacia delante; al soltar C, empujón hacia delante.
                if (m_WasCharging && !charging) m_PushTimer = PushDuration;
                float push = 0f;
                if (!charging)
                {
                    m_PushTimer -= Time.deltaTime;
                    push = 1f - Mathf.Clamp01(m_PushTimer / PushDuration);
                }
                FillCharge(tracker.Left, t, -1f, push);
                FillCharge(tracker.Right, t, 1f, push);
            }
            else
            {
                FillRight(tracker.Right, t, thumbDown);
                FillLeft(tracker.Left, t, leftToFace);
            }
            m_WasCharging = charging;
        }

        const float PushDuration = 0.2f;
        float m_PushTimer;
        bool m_WasCharging;

        /// <summary>Puño izquierdo levantado delante del pecho, nudillos hacia delante (escudo).</summary>
        void FillLeftFist(HandState s, Transform cam)
        {
            s.isTracked = true;
            s.hasJoints = false;
            s.palmPosition = cam.TransformPoint(new Vector3(-0.08f, -0.25f, 0.32f));
            s.wristPosition = s.palmPosition - cam.up * 0.07f;
            s.palmNormal = cam.right; // palma hacia el centro, ni arriba ni hacia la cara
            s.palmRotation = Quaternion.LookRotation(cam.up, -s.palmNormal);
            s.indexDirection = cam.up;
            s.indexKnuckle = s.palmPosition + cam.up * 0.05f;
            s.indexTip = s.palmPosition + cam.forward * 0.03f;
            s.thumbTip = s.palmPosition + cam.forward * 0.04f;
            s.pinchDistance = 0.05f;
            s.thumbToIndexDistance = 0.03f;
            Set(s, 0.2f, 0f, 0f, 0f, 0f);
        }

        void FillCharge(HandState s, Transform cam, float sideSign, float push)
        {
            s.isTracked = true;
            s.hasJoints = false;
            s.palmPosition = cam.TransformPoint(new Vector3(0.045f * sideSign, -0.18f, 0.32f + push * 0.35f));
            s.wristPosition = s.palmPosition - cam.forward * 0.07f + cam.up * -0.03f;
            s.palmNormal = cam.forward;
            s.palmRotation = Quaternion.LookRotation(cam.up, -s.palmNormal);
            s.indexDirection = cam.up;
            s.indexKnuckle = s.palmPosition + cam.up * 0.05f;
            s.indexTip = s.palmPosition + cam.up * 0.12f;
            s.thumbTip = s.palmPosition - cam.right * sideSign * 0.06f;
            s.pinchDistance = 0.09f;
            s.thumbToIndexDistance = 0.08f;
            Set(s, 1f, 1f, 1f, 1f, 1f);
        }

        void MoveCamera(Transform cam, Keyboard kb, Mouse mouse)
        {
            // Rotación y movimiento relativos al padre (Camera Offset), como unas gafas reales:
            // si se gira o se mueve el XR Origin, la vista gira con él.
            if (!m_AnglesInit)
            {
                var e = cam.localEulerAngles;
                m_Yaw = e.y; m_Pitch = e.x > 180 ? e.x - 360 : e.x;
                m_AnglesInit = true;
            }
            if (mouse != null && mouse.rightButton.isPressed)
            {
                Vector2 d = mouse.delta.ReadValue() * lookSensitivity;
                m_Yaw += d.x;
                m_Pitch = Mathf.Clamp(m_Pitch - d.y, -80f, 80f);
            }
            cam.localRotation = Quaternion.Euler(m_Pitch, m_Yaw, 0f);

            if (kb == null) return;
            Vector3 move = Vector3.zero;
            if (kb.wKey.isPressed) move += Vector3.forward;
            if (kb.sKey.isPressed) move += Vector3.back;
            if (kb.aKey.isPressed) move += Vector3.left;
            if (kb.dKey.isPressed) move += Vector3.right;
            if (move != Vector3.zero)
            {
                Vector3 flat = Quaternion.Euler(0f, m_Yaw, 0f) * move.normalized;
                cam.localPosition += flat * moveSpeed * Time.deltaTime;
            }
        }

        void FillRight(HandState s, Transform cam, bool thumbDown)
        {
            s.isTracked = true;
            s.hasJoints = false;
            s.palmPosition = cam.TransformPoint(rightHandOffset);
            s.wristPosition = s.palmPosition - cam.forward * 0.07f;
            s.indexDirection = cam.forward;
            s.indexKnuckle = s.palmPosition + cam.forward * 0.05f;
            s.indexTip = s.palmPosition + cam.forward * 0.12f;
            s.palmNormal = RightPalmUp ? Vector3.up : -cam.up;
            s.palmRotation = Quaternion.LookRotation(cam.forward, -s.palmNormal);

            float th = 1f, ix = 0.5f, mi = 0.5f, ri = 0.5f, li = 0.5f;
            s.pinchDistance = 0.08f;
            switch (RightPose)
            {
                case SimPose.FingerGun: ix = 1f; mi = ri = li = 0f; th = 0.8f; break;
                case SimPose.Fist: ix = mi = ri = li = 0f; th = 0.2f; break;
                case SimPose.Open: ix = mi = ri = li = 1f; th = 1f; break;
                case SimPose.Pinch: ix = 0.6f; mi = ri = li = 0.7f; th = 0.6f; s.pinchDistance = 0.01f; break;
            }
            Set(s, th, ix, mi, ri, li);
            s.thumbToIndexDistance = thumbDown ? 0.02f : 0.07f;
            s.thumbTip = s.indexKnuckle + cam.up * (thumbDown ? 0.0f : 0.05f);
        }

        void FillLeft(HandState s, Transform cam, bool toFace)
        {
            s.isTracked = true;
            s.hasJoints = false;
            s.palmPosition = cam.TransformPoint(leftHandOffset + (toFace ? new Vector3(0.05f, 0.12f, -0.1f) : Vector3.zero));
            s.wristPosition = s.palmPosition - cam.forward * 0.07f;
            s.indexDirection = cam.forward;
            s.indexKnuckle = s.palmPosition + cam.forward * 0.05f;
            s.indexTip = s.palmPosition + cam.forward * 0.12f;
            s.thumbTip = s.indexKnuckle + cam.right * 0.04f;
            s.palmNormal = toFace ? (cam.position - s.palmPosition).normalized : -cam.up;
            s.palmRotation = Quaternion.LookRotation(cam.forward, -s.palmNormal);
            s.pinchDistance = 0.08f;
            s.thumbToIndexDistance = 0.07f;
            float v = m_LeftOpen || toFace ? 1f : 0.5f;
            Set(s, v, v, v, v, v);
        }

        static void Set(HandState s, float th, float ix, float mi, float ri, float li)
        {
            s.extension[0] = th; s.extension[1] = ix; s.extension[2] = mi; s.extension[3] = ri; s.extension[4] = li;
        }
    }
}
