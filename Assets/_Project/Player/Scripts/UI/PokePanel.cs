using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SGI.Player
{
    /// <summary>
    /// Panel flotante con textos y dos botones que se eligen apuntando con la mano derecha y pellizcando
    /// (PinchPointer), o con el ratón en el editor. Lo usan la pantalla de inicio y la de resultados (B10).
    /// Aparece delante del jugador y, si este gira mucho la cabeza, se vuelve a colocar delante con suavidad.
    /// </summary>
    public class PokePanel : MonoBehaviour
    {
        const int FontSize = 48;
        // Altura de una línea con escala 1: unos 2,8 cm (≈1,5° a 1,1 m), legible en las gafas
        const float CharSize = 0.0058f;

        Material m_ButtonMat;
        Font m_Font;
        Transform m_Bg;
        float m_Width;
        float m_Distance = 1.1f;
        readonly List<MenuButton> m_Buttons = new List<MenuButton>();
        bool m_Placed;

        public bool Visible => gameObject.activeSelf;

        /// <summary>
        /// Pulsar también tocando con la punta del índice. Apagado: al acercar la mano para pellizcar se pulsaban
        /// opciones sin querer, y con solo dos opciones el pellizco a distancia es más cómodo (como en la muñeca).
        /// </summary>
        public static bool PokeEnabled = false;

        /// <summary>Paneles a la vista (inicio, resultados).</summary>
        public static int VisibleCount => s_Visible.Count;
        static readonly List<PokePanel> s_Visible = new List<PokePanel>();

        /// <summary>Paneles a la vista ahora mismo (para que el pellizco elija entre sus botones).</summary>
        public static IReadOnlyList<PokePanel> VisiblePanels => s_Visible;
        public IReadOnlyList<MenuButton> Buttons => m_Buttons;

        void OnEnable() { if (!s_Visible.Contains(this)) s_Visible.Add(this); }
        void OnDisable() => s_Visible.Remove(this);

        /// <summary>
        /// La mano está cerca de un panel visible (pulsando sus botones): mientras tanto la pistola no dispara.
        /// Lejos del panel sí se puede disparar.
        /// </summary>
        public static bool IsNear(Vector3 point, float distance = 0.2f)
        {
            foreach (var p in s_Visible)
            {
                if (p == null) continue;
                Vector3 l = p.transform.InverseTransformPoint(point); // panel: x ancho, y alto, z grosor
                if (Mathf.Abs(l.z) < distance && Mathf.Abs(l.x) < p.m_Width * 0.5f + 0.1f && Mathf.Abs(l.y) < 0.5f) return true;
            }
            return false;
        }

        public static PokePanel Create(string name, Transform parent, Material panelMat, Material buttonMat, float width, float height)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var p = go.AddComponent<PokePanel>();
            p.m_ButtonMat = buttonMat;
            p.m_Width = width;
            p.m_Font = UiText.Font;

            var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bg.name = "Background";
            Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(go.transform, false);
            var r = bg.GetComponent<Renderer>();
            r.sharedMaterial = panelMat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.m_Bg = bg.transform;
            p.SetHeight(height);
            go.SetActive(false);
            return p;
        }

        public void SetHeight(float h)
        {
            m_Bg.localScale = new Vector3(m_Width, h, 1f);
            m_Bg.localPosition = new Vector3(0f, 0f, 0.001f);
        }

        /// <summary>Texto centrado en la altura y (desde el centro del panel, en metros).</summary>
        public TextMesh AddText(string text, float y, float scale, Color color, TextAnchor anchor = TextAnchor.MiddleCenter, float x = 0f)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(x, y, -0.002f);
            int ui = LayerMask.NameToLayer("UI");
            if (ui >= 0) go.layer = ui;
            var tm = go.AddComponent<TextMesh>();
            tm.font = m_Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = m_Font.material;
            tm.fontSize = FontSize;
            tm.characterSize = CharSize * scale;
            tm.anchor = anchor;
            tm.alignment = anchor == TextAnchor.MiddleLeft ? TextAlignment.Left : TextAlignment.Center;
            tm.color = color;
            tm.text = text;
            return tm;
        }

        public MenuButton AddButton(string label, float x, float y, float w, float h, System.Action onPress)
        {
            var b = MenuButton.Create(transform, "Button_" + label, new Vector3(x, y, -0.003f), new Vector2(w, h),
                                      m_ButtonMat, m_Font, FontSize, CharSize * 0.85f);
            b.getLabel = () => label;
            b.onPress = onPress;
            m_Buttons.Add(b);
            return b;
        }

        public void Show(float distance = 1.1f)
        {
            m_Distance = distance;
            gameObject.SetActive(true);
            m_Placed = false;
            Place(true);
        }

        public void Hide() => gameObject.SetActive(false);

        void Place(bool snap)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();

            // Solo se recoloca si el jugador ha girado mucho o se ha alejado (para que no "persiga" la vista)
            if (!snap && m_Placed)
            {
                Vector3 toPanel = Vector3.ProjectOnPlane(transform.position - cam.transform.position, Vector3.up);
                bool turned = Vector3.Angle(fwd, toPanel) >= 45f;
                bool far = toPanel.magnitude > m_Distance + 0.5f;
                // Al arrancar, la cámara puede estar aún en el origen (y = 0, el suelo) mientras se pide el permiso
                // de la sala y empieza el seguimiento: si luego la cabeza sube, el panel sube con ella
                float dy = Mathf.Abs(transform.position.y - (cam.transform.position.y - 0.1f));
                bool wrongHeight = dy > 0.3f;
                if (!turned && !far && !wrongHeight) return;
            }

            Vector3 target = cam.transform.position + fwd * m_Distance - Vector3.up * 0.1f;
            Quaternion rot = Quaternion.LookRotation(target - cam.transform.position, Vector3.up);
            float k = snap ? 1f : 1f - Mathf.Exp(-5f * Time.unscaledDeltaTime);
            transform.position = Vector3.Lerp(transform.position, target, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, rot, k);
            if (Vector3.Distance(transform.position, target) < 0.02f) m_Placed = true;
        }

        void Update()
        {
            Place(false);

            // Dedo índice derecho (solo si se admite tocar)
            if (PokeEnabled)
            {
                var det = GestureDetector.Instance;
                var r = det != null ? det.GetState(HandSide.Right) : null;
                bool hasTip = r != null && r.isTracked && det.GetPose(HandSide.Right) != HandPose.Fist;
                Vector3 tip = hasTip ? transform.InverseTransformPoint(r.indexTip) : Vector3.zero;
                foreach (var b in m_Buttons)
                    if (b != null && b.UpdateTouch(tip, hasTip)) break;
            }

            // Ratón (editor)
            var mouse = Mouse.current;
            var cam = Camera.main;
            if (mouse != null && cam != null && mouse.leftButton.wasPressedThisFrame)
            {
                int ui = LayerMask.NameToLayer("UI");
                Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());
                if (Physics.Raycast(ray, out RaycastHit hit, 5f, ui >= 0 ? 1 << ui : ~0, QueryTriggerInteraction.Collide))
                {
                    var b = hit.collider.GetComponent<MenuButton>();
                    if (b != null && m_Buttons.Contains(b)) b.Press();
                }
            }
        }
    }
}
