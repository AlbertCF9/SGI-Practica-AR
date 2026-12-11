using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace SGI.Player
{
    /// <summary>
    /// B1 · Lee las manos reales (XR Hands) y las convierte en HandState en coordenadas de mundo.
    /// Si no hay seguimiento de manos (por ejemplo, en el editor sin gafas), deja paso a HandSimulator.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public class HandTracker : MonoBehaviour
    {
        public static HandTracker Instance { get; private set; }

        [Tooltip("Espacio de seguimiento (padre de la cámara). Si está vacío, se usa el padre de la cámara principal.")]
        [SerializeField] Transform trackingSpace;
        [Tooltip("Invierte la normal de la palma si en las gafas sale al revés (ver la flecha de depuración).")]
        [SerializeField] bool invertPalmNormal;
        [Tooltip("Suavizado de la dirección del índice (0 = sin suavizar).")]
        [Range(0f, 0.95f)] [SerializeField] float directionSmoothing = 0.5f;

        public HandState Left { get; } = new HandState(HandSide.Left);
        public HandState Right { get; } = new HandState(HandSide.Right);

        /// <summary>True si los datos vienen de las manos reales.</summary>
        public bool HasRealHands { get; private set; }

        public HandState Get(HandSide side) => side == HandSide.Left ? Left : Right;

        XRHandSubsystem m_Subsystem;
        static readonly List<XRHandSubsystem> s_Subsystems = new List<XRHandSubsystem>();

        void Awake()
        {
            Instance = this;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (m_Subsystem == null || !m_Subsystem.running)
            {
                m_Subsystem = null;
                s_Subsystems.Clear();
                SubsystemManager.GetSubsystems(s_Subsystems);
                foreach (var s in s_Subsystems)
                {
                    if (s.running) { m_Subsystem = s; break; }
                }
            }

            if (trackingSpace == null && Camera.main != null)
                trackingSpace = Camera.main.transform.parent;

            if (m_Subsystem == null)
            {
                HasRealHands = false;
                return; // HandSimulator rellena los estados.
            }

            HasRealHands = true;
            Fill(m_Subsystem.leftHand, Left);
            Fill(m_Subsystem.rightHand, Right);
        }

        void Fill(XRHand hand, HandState state)
        {
            state.isTracked = hand.isTracked;
            if (!hand.isTracked)
            {
                state.hasJoints = false;
                state.systemPinch = -1f;
                return;
            }

            for (int i = 0; i < HandState.JointCount; i++)
            {
                var joint = hand.GetJoint(XRHandJointIDUtility.FromIndex(i));
                if (joint.TryGetPose(out Pose p))
                    state.joints[i] = ToWorld(p.position);
            }
            state.hasJoints = true;

            if (hand.GetJoint(XRHandJointID.Palm).TryGetPose(out Pose palm))
            {
                state.palmPosition = ToWorld(palm.position);
                state.palmRotation = ToWorld(palm.rotation);
                Vector3 n = -(state.palmRotation * Vector3.up);
                state.palmNormal = invertPalmNormal ? -n : n;
            }

            state.wristPosition = J(state, XRHandJointID.Wrist);
            state.indexTip = J(state, XRHandJointID.IndexTip);
            state.indexKnuckle = J(state, XRHandJointID.IndexProximal);
            state.thumbTip = J(state, XRHandJointID.ThumbTip);

            Vector3 dir = (state.indexTip - J(state, XRHandJointID.IndexProximal)).normalized;
            state.indexDirection = directionSmoothing > 0f
                ? Vector3.Slerp(dir, state.indexDirection, directionSmoothing).normalized
                : dir;

            state.extension[(int)Finger.Thumb] = Ext(state, XRHandJointID.ThumbMetacarpal, XRHandJointID.ThumbProximal, XRHandJointID.ThumbTip);
            state.extension[(int)Finger.Index] = Ext(state, XRHandJointID.IndexMetacarpal, XRHandJointID.IndexProximal, XRHandJointID.IndexTip);
            state.extension[(int)Finger.Middle] = Ext(state, XRHandJointID.MiddleMetacarpal, XRHandJointID.MiddleProximal, XRHandJointID.MiddleTip);
            state.extension[(int)Finger.Ring] = Ext(state, XRHandJointID.RingMetacarpal, XRHandJointID.RingProximal, XRHandJointID.RingTip);
            state.extension[(int)Finger.Little] = Ext(state, XRHandJointID.LittleMetacarpal, XRHandJointID.LittleProximal, XRHandJointID.LittleTip);

            state.pinchDistance = Vector3.Distance(state.thumbTip, state.indexTip);
            state.systemPinch = SystemPinch(state == Left ? MetaAimHand.left : MetaAimHand.right);
            // Gatillo: el pulgar baja hacia el lateral del índice (entre el nudillo y la falange media).
            Vector3 indexSide = Vector3.Lerp(J(state, XRHandJointID.IndexProximal), J(state, XRHandJointID.IndexIntermediate), 0.5f);
            state.thumbToIndexDistance = Vector3.Distance(state.thumbTip, indexSide);
        }

        static Vector3 J(HandState s, XRHandJointID id) => s.joints[id.ToIndex()];

        /// <summary>
        /// Fuerza del pellizco índice-pulgar que calcula el propio sistema de Meta (0–1), o -1 si las gafas no la dan.
        /// Es más fiable que la distancia entre las puntas: no depende de dónde coloca el seguimiento cada punta.
        /// </summary>
        static float SystemPinch(MetaAimHand aim)
        {
            if (aim == null || !aim.added) return -1f;
            var flags = (MetaAimFlags)(ulong)(uint)aim.aimFlags.ReadValue();
            if ((flags & MetaAimFlags.Valid) == 0) return -1f;
            return (flags & MetaAimFlags.IndexPinching) != 0 ? 1f : aim.pinchStrengthIndex.ReadValue();
        }

        /// <summary>0 = dedo cerrado, 1 = dedo estirado (compara la dirección del dedo con la de su base).</summary>
        static float Ext(HandState s, XRHandJointID baseId, XRHandJointID knuckleId, XRHandJointID tipId)
        {
            Vector3 b = J(s, baseId), k = J(s, knuckleId), t = J(s, tipId);
            float d = Vector3.Dot((k - b).normalized, (t - k).normalized);
            return Mathf.InverseLerp(-0.2f, 0.9f, d);
        }

        Vector3 ToWorld(Vector3 p) => trackingSpace ? trackingSpace.TransformPoint(p) : p;
        Quaternion ToWorld(Quaternion q) => trackingSpace ? trackingSpace.rotation * q : q;
    }
}
