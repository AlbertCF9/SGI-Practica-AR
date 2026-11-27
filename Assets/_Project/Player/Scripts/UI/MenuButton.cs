using System;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Botón 3D del menú. Se pulsa con un pellizco (pulgar + índice) cerca de él o apuntándolo con el rayo de la
    /// mano, tocándolo con la punta del índice en los paneles, o con el ratón en el editor.
    /// El eje -Z del botón mira al usuario.
    /// </summary>
    public class MenuButton : MonoBehaviour
    {
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public Vector2 size;
        public Action onPress;
        public Func<string> getLabel;
        public Func<bool> isSelected;

        public Color normalColor = new Color(0.16f, 0.22f, 0.3f, 0.95f);
        public Color hoverColor = new Color(0.25f, 0.38f, 0.52f, 1f);
        public Color selectedColor = new Color(0.1f, 0.55f, 0.75f, 1f);
        public Color pressColor = new Color(0.9f, 0.95f, 1f, 1f);
        /// <summary>Color al tenerlo elegido para el pellizco: más vivo que el hover, para saber qué se va a pulsar.</summary>
        public Color pinchColor = new Color(0.35f, 0.75f, 1f, 1f);

        const float Debounce = 0.35f; // un toque y un pellizco casi a la vez cuentan como una sola pulsación
        float m_LastPress = -10f;

        TextMesh m_Label;
        Renderer m_Bg;
        MaterialPropertyBlock m_Mpb;
        float m_PressFlash;
        bool m_Touching, m_Armed;

        public bool Hover { get; set; }
        /// <summary>Lo apunta el rayo de la mano (PinchPointer).</summary>
        public bool RayHover { get; set; }
        /// <summary>Es el botón que pulsará el pellizco de la mano derecha (menú de la muñeca).</summary>
        public bool PinchHover { get; set; }

        public static MenuButton Create(Transform parent, string name, Vector3 localPos, Vector2 size,
                                        Material material, Font font, int fontSize, float charSize)
        {
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            int uiLayer = LayerMask.NameToLayer("UI");
            if (uiLayer >= 0) root.layer = uiLayer;

            var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
            bg.name = "Bg";
            UnityEngine.Object.Destroy(bg.GetComponent<Collider>());
            bg.transform.SetParent(root.transform, false);
            bg.transform.localScale = new Vector3(size.x, size.y, 1f);
            bg.layer = root.layer;
            var r = bg.GetComponent<Renderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var col = root.AddComponent<BoxCollider>();
            col.size = new Vector3(size.x, size.y, 0.01f);

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 0f, -0.002f);
            labelGo.layer = root.layer;
            var tm = labelGo.AddComponent<TextMesh>();
            tm.font = font;
            labelGo.GetComponent<MeshRenderer>().sharedMaterial = font.material;
            tm.fontSize = fontSize;
            tm.characterSize = charSize;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;

            var b = root.AddComponent<MenuButton>();
            b.size = size;
            b.m_Label = tm;
            b.m_Bg = r;
            b.m_Mpb = new MaterialPropertyBlock();
            return b;
        }

        /// <summary>
        /// Procesa el dedo. tipLocal = punta del índice en el espacio del panel (z negativa = delante, hacia el usuario).
        /// Devuelve true si se ha pulsado este frame.
        /// </summary>
        public bool UpdateTouch(Vector3 tipInPanel, bool hasTip)
        {
            Hover = false;
            if (!hasTip) { m_Touching = false; m_Armed = false; return false; }

            Vector3 d = tipInPanel - transform.localPosition;
            bool inside = Mathf.Abs(d.x) < size.x * 0.5f && Mathf.Abs(d.y) < size.y * 0.5f;
            float front = -d.z; // distancia por delante del botón

            if (!inside || front > 0.04f) { m_Touching = false; m_Armed = inside && front > 0.012f; Hover = inside && front < 0.06f; return false; }

            Hover = true;
            if (front > 0.012f) { m_Armed = true; m_Touching = false; return false; }

            // El dedo ha llegado al botón viniendo desde delante
            if (m_Armed && !m_Touching && front < 0.006f)
            {
                m_Touching = true;
                m_Armed = false;
                Press();
                return true;
            }
            return false;
        }

        public void Press()
        {
            if (Time.unscaledTime - m_LastPress < Debounce) return;
            m_LastPress = Time.unscaledTime;
            m_PressFlash = 1f;
            ProceduralSfx.Play(ProceduralSfx.Click, transform.position, 0.4f);
            onPress?.Invoke();
        }

        void LateUpdate()
        {
            if (m_Label != null && getLabel != null) m_Label.text = getLabel();
            m_PressFlash = Mathf.MoveTowards(m_PressFlash, 0f, Time.unscaledDeltaTime * 5f);
            bool aimed = RayHover || PinchHover;
            Color baseC = isSelected != null && isSelected() ? selectedColor : (aimed ? pinchColor : Hover ? hoverColor : normalColor);
            if (aimed && isSelected != null && isSelected()) baseC = Color.Lerp(selectedColor, Color.white, 0.25f);
            // El botón apuntado crece un poco: se ve claro cuál se va a pulsar
            float target = aimed ? 1.1f : 1f;
            float sc = Mathf.MoveTowards(transform.localScale.x, target, Time.unscaledDeltaTime * 2f);
            transform.localScale = new Vector3(sc, sc, 1f);
            if (m_Bg != null)
            {
                m_Mpb.SetColor(BaseColor, Color.Lerp(baseC, pressColor, m_PressFlash));
                m_Bg.SetPropertyBlock(m_Mpb);
            }
        }
    }
}
