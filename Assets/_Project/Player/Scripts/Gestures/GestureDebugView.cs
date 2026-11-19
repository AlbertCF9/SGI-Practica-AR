using System.Text;
using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B1 · Depuración de los gestos: muestra sobre cada mano la postura detectada, la extensión
    /// de los dedos, las articulaciones y una flecha con la normal de la palma.
    /// Se activa o desactiva con GameSettings.showHandDebug (tecla H en el editor).
    /// </summary>
    public class GestureDebugView : MonoBehaviour
    {
        [SerializeField] GestureDetector detector;
        [SerializeField] Material debugMaterial;
        [SerializeField] float jointSize = 0.012f;

        class View
        {
            public GameObject root;
            public TextMesh label;
            public Transform[] joints;
            public LineRenderer normal, aim;
        }

        readonly View[] m_Views = new View[2];
        readonly StringBuilder m_Sb = new StringBuilder();

        void Reset() => detector = GetComponent<GestureDetector>();

        void Start()
        {
            for (int i = 0; i < 2; i++) m_Views[i] = Build((HandSide)i);
        }

        View Build(HandSide side)
        {
            var v = new View();
            v.root = new GameObject($"HandDebug_{side}");
            v.root.transform.SetParent(transform, false);

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(v.root.transform, false);
            v.label = labelGo.AddComponent<TextMesh>();
            v.label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelGo.GetComponent<MeshRenderer>().sharedMaterial = v.label.font.material;
            v.label.fontSize = 48;
            v.label.characterSize = 0.0025f;
            v.label.anchor = TextAnchor.LowerCenter;
            v.label.color = side == HandSide.Left ? new Color(1f, 0.8f, 0.3f) : new Color(0.4f, 0.9f, 1f);

            v.joints = new Transform[HandState.JointCount];
            for (int j = 0; j < HandState.JointCount; j++)
            {
                var s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(s.GetComponent<Collider>());
                s.name = $"J{j}";
                s.transform.SetParent(v.root.transform, false);
                s.transform.localScale = Vector3.one * jointSize;
                if (debugMaterial) s.GetComponent<Renderer>().sharedMaterial = debugMaterial;
                v.joints[j] = s.transform;
            }

            v.normal = MakeLine(v.root.transform, "PalmNormal", Color.yellow);
            v.aim = MakeLine(v.root.transform, "IndexAim", Color.cyan);
            return v;
        }

        LineRenderer MakeLine(Transform parent, string name, Color c)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.positionCount = 2;
            lr.widthMultiplier = 0.004f;
            lr.useWorldSpace = true;
            if (debugMaterial) lr.sharedMaterial = debugMaterial;
            lr.startColor = lr.endColor = c;
            return lr;
        }

        void LateUpdate()
        {
            if (detector == null) detector = GestureDetector.Instance;
            bool show = GameSettings.Instance.showHandDebug && detector != null;
            var cam = Camera.main;

            for (int i = 0; i < 2; i++)
            {
                var v = m_Views[i];
                if (v == null) continue;
                var side = (HandSide)i;
                var s = show ? detector.GetState(side) : null;
                bool visible = s != null && s.isTracked;
                v.root.SetActive(visible);
                if (!visible) continue;

                for (int j = 0; j < v.joints.Length; j++)
                {
                    v.joints[j].gameObject.SetActive(s.hasJoints);
                    if (s.hasJoints) v.joints[j].position = s.joints[j];
                }

                v.normal.SetPosition(0, s.palmPosition);
                v.normal.SetPosition(1, s.palmPosition + s.palmNormal * 0.08f);
                v.aim.SetPosition(0, s.indexTip);
                v.aim.SetPosition(1, s.indexTip + s.indexDirection * 0.25f);

                m_Sb.Clear();
                m_Sb.Append(side == HandSide.Left ? "IZQ: " : "DER: ").Append(PoseName(detector.GetPose(side)));
                if (detector.IsThumbDown(side)) m_Sb.Append(" · pulgar abajo");
                if (detector.IsPalmUp(side)) m_Sb.Append(" · palma arriba");
                if (detector.IsPalmTowardHead(side)) m_Sb.Append(" · palma a la cara");
                m_Sb.Append('\n');
                for (int f = 0; f < 5; f++) m_Sb.Append(s.extension[f].ToString("0.0")).Append(f < 4 ? " " : "");
                v.label.text = m_Sb.ToString();

                var lt = v.label.transform;
                lt.position = s.palmPosition + Vector3.up * 0.1f;
                if (cam != null) lt.rotation = Quaternion.LookRotation(lt.position - cam.transform.position);
            }
        }

        static string PoseName(HandPose p)
        {
            switch (p)
            {
                case HandPose.Open: return "ABIERTA";
                case HandPose.Fist: return "PUÑO";
                case HandPose.FingerGun: return "PISTOLA";
                case HandPose.Pinch: return "PELLIZCO";
                case HandPose.Relaxed: return "relajada";
                default: return "-";
            }
        }
    }
}
