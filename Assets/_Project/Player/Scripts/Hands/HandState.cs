using UnityEngine;

namespace SGI.Player
{
    public enum HandSide { Left = 0, Right = 1 }

    public enum Finger { Thumb = 0, Index = 1, Middle = 2, Ring = 3, Little = 4 }

    /// <summary>
    /// Estado de una mano en coordenadas de mundo, ya procesado.
    /// Lo rellena HandTracker (manos reales) o HandSimulator (teclado en el editor).
    /// </summary>
    public class HandState
    {
        public const int JointCount = 26;

        public readonly HandSide side;
        public bool isTracked;

        /// <summary>Centro de la palma.</summary>
        public Vector3 palmPosition;
        public Quaternion palmRotation = Quaternion.identity;
        /// <summary>Hacia dónde mira la palma (sale de la palma, hacia fuera).</summary>
        public Vector3 palmNormal = Vector3.forward;
        public Vector3 wristPosition;

        /// <summary>Punta del índice y dirección en la que apunta (para disparar).</summary>
        public Vector3 indexTip;
        public Vector3 indexDirection = Vector3.forward;
        /// <summary>Nudillo del índice (base del dedo).</summary>
        public Vector3 indexKnuckle;
        public Vector3 thumbTip;

        /// <summary>Extensión de cada dedo: 0 = cerrado, 1 = estirado.</summary>
        public readonly float[] extension = new float[5];

        /// <summary>Distancia entre las puntas del pulgar y el índice (pellizco).</summary>
        public float pinchDistance = 1f;
        /// <summary>
        /// Pellizco según el sistema de Meta (extensión Hand Tracking Aim, la misma que usan los menús de las gafas):
        /// 0 = abierto, 1 = pellizco completo; -1 si no está disponible (editor sin gafas o simulador).
        /// </summary>
        public float systemPinch = -1f;
        /// <summary>Distancia de la punta del pulgar al lateral del índice (gatillo de la pistola).</summary>
        public float thumbToIndexDistance = 1f;

        /// <summary>Posiciones de las 26 articulaciones (solo con manos reales; para depuración).</summary>
        public readonly Vector3[] joints = new Vector3[JointCount];
        public bool hasJoints;

        public HandState(HandSide side) { this.side = side; }

        public float Extension(Finger f) => extension[(int)f];
    }
}
