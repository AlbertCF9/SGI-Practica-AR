using SGI.Shared;
using UnityEngine;
using UnityEngine.XR.Hands;

namespace SGI.Player
{
    /// <summary>
    /// Dibuja las manos reales como un esqueleto de líneas cuando se juega con Play por Quest Link.
    /// En las gafas (APK) no hace falta: las manos se ven de verdad a través del passthrough.
    /// Por Link no llega la imagen de las cámaras, así que sin esto las manos son invisibles.
    /// </summary>
    public class HandSkeletonView : MonoBehaviour
    {
        // Cadena de articulaciones de cada dedo, empezando por la muñeca
        static readonly XRHandJointID[][] Chains =
        {
            new[] { XRHandJointID.Wrist, XRHandJointID.ThumbMetacarpal, XRHandJointID.ThumbProximal, XRHandJointID.ThumbDistal, XRHandJointID.ThumbTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.IndexMetacarpal, XRHandJointID.IndexProximal, XRHandJointID.IndexIntermediate, XRHandJointID.IndexDistal, XRHandJointID.IndexTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.MiddleMetacarpal, XRHandJointID.MiddleProximal, XRHandJointID.MiddleIntermediate, XRHandJointID.MiddleDistal, XRHandJointID.MiddleTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.RingMetacarpal, XRHandJointID.RingProximal, XRHandJointID.RingIntermediate, XRHandJointID.RingDistal, XRHandJointID.RingTip },
            new[] { XRHandJointID.Wrist, XRHandJointID.LittleMetacarpal, XRHandJointID.LittleProximal, XRHandJointID.LittleIntermediate, XRHandJointID.LittleDistal, XRHandJointID.LittleTip },
            // Nudillos: cierra la palma
            new[] { XRHandJointID.IndexProximal, XRHandJointID.MiddleProximal, XRHandJointID.RingProximal, XRHandJointID.LittleProximal },
        };

        static readonly Color Tint = new Color(0.55f, 0.9f, 1f, 0.85f);

        readonly LineRenderer[,] m_Lines = new LineRenderer[2, 6];

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoCreate()
        {
            if (!Application.isEditor) return; // en las gafas se ven las manos reales
            if (FindAnyObjectByType<HandSkeletonView>() != null) return;
            var go = new GameObject("HandSkeletonView");
            go.AddComponent<HandSkeletonView>();
        }

        void Awake()
        {
            var mat = new Material(Shader.Find("Sprites/Default")) { renderQueue = 3000, color = Tint };
            for (int h = 0; h < 2; h++)
                for (int c = 0; c < Chains.Length; c++)
                {
                    var go = new GameObject($"HandLine_{(HandSide)h}_{c}");
                    go.transform.SetParent(transform, false);
                    var lr = go.AddComponent<LineRenderer>();
                    lr.sharedMaterial = mat;
                    lr.useWorldSpace = true;
                    lr.positionCount = Chains[c].Length;
                    lr.startWidth = lr.endWidth = c == 0 || c == Chains.Length - 1 ? 0.012f : 0.009f;
                    lr.numCapVertices = 3;
                    lr.numCornerVertices = 2;
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    lr.receiveShadows = false;
                    lr.enabled = false;
                    m_Lines[h, c] = lr;
                }
        }

        void LateUpdate()
        {
            var tracker = HandTracker.Instance;
            bool real = tracker != null && tracker.HasRealHands;
            for (int h = 0; h < 2; h++)
            {
                var state = real ? tracker.Get((HandSide)h) : null;
                bool show = GameSettings.Instance.showHandDebug && state != null && state.isTracked && state.hasJoints;
                for (int c = 0; c < Chains.Length; c++)
                {
                    var lr = m_Lines[h, c];
                    lr.enabled = show;
                    if (!show) continue;
                    var chain = Chains[c];
                    for (int j = 0; j < chain.Length; j++)
                        lr.SetPosition(j, state.joints[chain[j].ToIndex()]);
                }
            }
        }
    }
}
