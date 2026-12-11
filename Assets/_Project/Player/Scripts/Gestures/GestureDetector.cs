using System;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>Postura de una mano.</summary>
    public enum HandPose
    {
        None,       // Mano no detectada
        Relaxed,    // Ninguna postura clara
        Open,       // Todos los dedos estirados
        Fist,       // Puño
        FingerGun,  // Índice estirado y el resto cerrados
        Pinch,      // Pulgar e índice juntos
    }

    /// <summary>
    /// B1 · Clasifica la postura de cada mano y lanza eventos.
    /// Los poderes se suscriben a estos eventos en vez de leer las articulaciones.
    /// Los umbrales se ajustan con GameSettings.gestureSensitivity.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    public class GestureDetector : MonoBehaviour
    {
        public static GestureDetector Instance { get; private set; }

        [SerializeField] HandTracker tracker;
        [Tooltip("Tiempo que una postura debe mantenerse para aceptarla (evita parpadeos).")]
        [SerializeField] float confirmTime = 0.06f;
        [Tooltip("Pulgar 'abajo' (gatillo) por debajo de esta distancia al índice, en metros.")]
        [SerializeField] float thumbDownDistance = 0.035f;
        [Tooltip("Pulgar 'arriba' por encima de esta distancia (histéresis).")]
        [SerializeField] float thumbUpDistance = 0.05f;
        [SerializeField] float pinchDistance = 0.025f;

        /// <summary>(mano, postura anterior, postura nueva)</summary>
        public event Action<HandSide, HandPose, HandPose> PoseChanged;
        /// <summary>El pulgar ha bajado (gatillo) estando la mano en pistola.</summary>
        public event Action<HandSide> ThumbTriggered;

        class HandRuntime
        {
            public HandPose pose = HandPose.None;
            public HandPose candidate = HandPose.None;
            public float candidateTime;
            public bool thumbDown;
            public bool palmUp, palmToHead;
        }

        readonly HandRuntime[] m_Hands = { new HandRuntime(), new HandRuntime() };

        public HandPose GetPose(HandSide side) => m_Hands[(int)side].pose;
        public bool IsThumbDown(HandSide side) => m_Hands[(int)side].thumbDown;
        public bool IsPalmUp(HandSide side) => m_Hands[(int)side].palmUp;
        public bool IsPalmTowardHead(HandSide side) => m_Hands[(int)side].palmToHead;
        public HandState GetState(HandSide side) => tracker != null ? tracker.Get(side) : null;

        void Reset() => tracker = GetComponent<HandTracker>();

        void Awake() => Instance = this;

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Update()
        {
            if (tracker == null) tracker = HandTracker.Instance;
            if (tracker == null) return;
            Process(HandSide.Left);
            Process(HandSide.Right);
        }

        void Process(HandSide side)
        {
            var s = tracker.Get(side);
            var h = m_Hands[(int)side];

            HandPose raw = Classify(s);

            // Confirmación temporal
            if (raw != h.candidate)
            {
                h.candidate = raw;
                h.candidateTime = 0f;
            }
            else
            {
                h.candidateTime += Time.unscaledDeltaTime; // también con el juego en pausa (menú abierto)
            }

            if (h.candidate != h.pose && (h.candidateTime >= confirmTime || h.candidate == HandPose.None))
            {
                var old = h.pose;
                h.pose = h.candidate;
                PoseChanged?.Invoke(side, old, h.pose);
            }

            // Orientación de la palma
            if (s.isTracked)
            {
                h.palmUp = Vector3.Dot(s.palmNormal, Vector3.up) > 0.6f;
                var cam = Camera.main;
                h.palmToHead = cam != null &&
                               Vector3.Dot(s.palmNormal, (cam.transform.position - s.palmPosition).normalized) > 0.6f;
            }
            else
            {
                h.palmUp = h.palmToHead = false;
            }

            // Gatillo del pulgar (con histéresis)
            bool wasDown = h.thumbDown;
            if (!s.isTracked) h.thumbDown = false;
            else if (s.thumbToIndexDistance < thumbDownDistance) h.thumbDown = true;
            else if (s.thumbToIndexDistance > thumbUpDistance) h.thumbDown = false;

            if (h.thumbDown && !wasDown && h.pose == HandPose.FingerGun)
                ThumbTriggered?.Invoke(side);
        }

        HandPose Classify(HandState s)
        {
            if (s == null || !s.isTracked) return HandPose.None;

            float sens = GameSettings.Instance.gestureSensitivity;
            float hi = Mathf.Lerp(0.8f, 0.55f, sens);   // "estirado"
            float lo = Mathf.Lerp(0.3f, 0.5f, sens);    // "cerrado"

            float ix = s.Extension(Finger.Index);
            float mi = s.Extension(Finger.Middle);
            float ri = s.Extension(Finger.Ring);
            float li = s.Extension(Finger.Little);

            bool othersClosed = mi < lo && ri < lo && li < lo;

            if (s.pinchDistance < pinchDistance && !othersClosed) return HandPose.Pinch;
            if (ix > hi && othersClosed) return HandPose.FingerGun;
            if (ix < lo && othersClosed) return HandPose.Fist;
            if (ix > hi && mi > hi && ri > hi && li > hi) return HandPose.Open;
            return HandPose.Relaxed;
        }
    }
}
