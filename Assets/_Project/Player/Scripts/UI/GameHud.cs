using System.Collections.Generic;
using SGI.Shared;
using SGI.World;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B9 · HUD de la partida. Sigue a la cabeza con suavidad, a la altura del horizonte (no pegado a la vista,
    /// para no marear), y solo aparece mientras hay partida:
    ///  - Oleada y tiempo (o descanso / modo libre), puntos con el combo, vida y zombis vivos.
    ///  - Flechas en el borde de la vista hacia los portales que avisan fuera del campo de visión (A5).
    ///  - "+puntos" flotando donde muere cada zombi.
    /// La barra del ataque definitivo sigue en la muñeca izquierda (UltimateAttack).
    /// </summary>
    public class GameHud : MonoBehaviour
    {
        [Tooltip("Material transparente para barras y flechas (URP Unlit).")]
        [SerializeField] Material barMaterial;
        [SerializeField] float distance = 1.5f;
        [SerializeField] float heightOffset = 0.36f;
        [SerializeField] float followSpeed = 3f;
        [Tooltip("Ángulo a partir del cual un portal se considera fuera de la vista.")]
        [SerializeField] float offscreenAngle = 32f;
        [SerializeField] float warningSeconds = 3.2f;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        const float LifeW = 0.25f;

        Transform m_Root;
        TextMesh m_Top, m_Score, m_Zombies;
        Transform m_LifeFill;
        Renderer m_LifeFillR;
        MaterialPropertyBlock m_Mpb;
        Font m_Font;

        struct Warning { public Vector3 pos; public float until; }
        readonly List<Warning> m_Warnings = new List<Warning>();
        readonly List<Transform> m_Arrows = new List<Transform>();
        readonly List<Renderer> m_ArrowR = new List<Renderer>();

        class Popup { public TextMesh text; public float t; public Vector3 pos; }
        readonly List<Popup> m_Popups = new List<Popup>();

        /// <summary>Flechas visibles ahora mismo (para las pruebas).</summary>
        public int VisibleArrows { get; private set; }
        public string TopText => m_Top != null ? m_Top.text : "";
        public bool Visible => m_Root != null && m_Root.gameObject.activeSelf;

        void Awake()
        {
            m_Mpb = new MaterialPropertyBlock();
            m_Font = UiText.Font;
            m_Root = new GameObject("HUD").transform;
            m_Root.SetParent(transform, false);

            m_Top = MakeText(m_Root, new Vector3(0f, 0.065f, 0f), 1f, TextAnchor.MiddleCenter);
            m_Score = MakeText(m_Root, new Vector3(0f, 0.015f, 0f), 0.8f, TextAnchor.MiddleCenter);
            m_Zombies = MakeText(m_Root, new Vector3(0.11f, -0.04f, 0f), 0.6f, TextAnchor.MiddleLeft);

            // Barra de vida
            MakeQuad(m_Root, "LifeBg", new Vector3(-0.06f, -0.04f, 0.001f), new Vector2(LifeW + 0.006f, 0.024f), new Color(0.05f, 0.05f, 0.07f, 0.75f), null);
            m_LifeFill = MakeQuad(m_Root, "LifeFill", new Vector3(-0.06f, -0.04f, 0f), new Vector2(LifeW, 0.018f), Color.green, null);
            m_LifeFillR = m_LifeFill.GetComponent<Renderer>();
            m_Root.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            Instance = this;
            GameEvents.PortalOpening += OnPortalOpening;
            var sk = ScoreKeeper.Instance;
            if (sk != null) sk.PointsScored += OnPoints;
        }

        void OnDisable()
        {
            if (Instance == this) Instance = null;
            GameEvents.PortalOpening -= OnPortalOpening;
            var sk = ScoreKeeper.Instance;
            if (sk != null) sk.PointsScored -= OnPoints;
        }

        bool m_ScoreHooked;

        void OnPortalOpening(Vector3 pos) => m_Warnings.Add(new Warning { pos = pos, until = Time.time + warningSeconds });

        public static GameHud Instance { get; private set; }

        /// <summary>Texto flotante en el mundo que sube y se desvanece (puntos, "¡BLOQUEADO!", "ESCUDO"...).</summary>
        public void ShowPopup(Vector3 pos, string text, Color color, float scale = 1.1f)
        {
            Popup p = null;
            foreach (var x in m_Popups) if (x.t <= 0f) { p = x; break; }
            if (p == null)
            {
                p = new Popup { text = MakeText(transform, Vector3.zero, 1.1f, TextAnchor.MiddleCenter) };
                m_Popups.Add(p);
            }
            p.t = 1.2f;
            p.pos = pos;
            p.text.text = text;
            p.text.color = color;
            p.text.transform.localScale = Vector3.one * (scale / 1.1f);
            p.text.gameObject.SetActive(true);
        }

        void OnPoints(Vector3 pos, int points, int combo)
        {
            Popup p = null;
            foreach (var x in m_Popups) if (x.t <= 0f) { p = x; break; }
            if (p == null)
            {
                p = new Popup { text = MakeText(transform, Vector3.zero, 1.1f, TextAnchor.MiddleCenter) };
                m_Popups.Add(p);
            }
            p.t = 1.2f;
            p.pos = pos + Vector3.up * 0.3f;
            p.text.transform.localScale = Vector3.one;
            p.text.text = combo > 1 ? $"+{points}  x{combo}" : $"+{points}";
            p.text.color = combo > 1 ? new Color(1f, 0.85f, 0.2f) : Color.white;
            p.text.gameObject.SetActive(true);
        }

        void LateUpdate()
        {
            if (!m_ScoreHooked && ScoreKeeper.Instance != null) { ScoreKeeper.Instance.PointsScored -= OnPoints; ScoreKeeper.Instance.PointsScored += OnPoints; m_ScoreHooked = true; }
            var cam = Camera.main;
            var dir = WaveDirector.Instance;
            bool show = cam != null && dir != null && dir.Running;
            m_Root.gameObject.SetActive(show);
            UpdatePopups(cam);
            if (!show) { HideArrows(); m_Warnings.Clear(); return; }

            Transform head = cam.transform;
            Vector3 fwd = Vector3.ProjectOnPlane(head.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = head.forward;
            fwd.Normalize();
            Vector3 target = head.position + fwd * distance + Vector3.up * heightOffset;
            m_Root.position = Vector3.Lerp(m_Root.position, target, 1f - Mathf.Exp(-followSpeed * Time.deltaTime));
            m_Root.rotation = Quaternion.LookRotation(m_Root.position - head.position, Vector3.up);

            // Textos
            if (dir.Mode == GameMode.Waves)
            {
                int t = Mathf.CeilToInt(Mathf.Max(0f, dir.TimeLeft));
                string time = $"{t / 60}:{t % 60:00}";
                m_Top.text = dir.InBreak ? $"DESCANSO  {time}" : $"OLEADA {dir.Wave}  ·  {time}";
                m_Top.color = !dir.InBreak && t <= 10 ? new Color(1f, 0.35f, 0.3f) : GameSettings.Instance.energyColor;
            }
            else
            {
                m_Top.text = "MODO LIBRE";
                m_Top.color = GameSettings.Instance.energyColor;
            }
            var sk = ScoreKeeper.Instance;
            if (sk != null)
                m_Score.text = sk.Combo > 1 && sk.ComboTimeLeft > 0f ? $"{sk.Score:N0} PUNTOS   x{sk.Combo}" : $"{sk.Score:N0} PUNTOS";
            int alive = ZombieSpawner.Instance != null ? ZombieSpawner.Instance.ActiveCount : 0;
            m_Zombies.text = $"ZOMBIS {alive}";

            // Vida
            var ph = PlayerHealth.Instance;
            float life = ph != null ? ph.Normalized : 1f;
            m_LifeFill.localScale = new Vector3(Mathf.Max(0.0001f, LifeW * life), 0.018f, 1f);
            m_LifeFill.localPosition = new Vector3(-0.06f - LifeW * 0.5f + LifeW * 0.5f * life, -0.04f, 0f);
            Color lc = life > 0.5f ? new Color(0.3f, 0.9f, 0.4f) : life > 0.3f ? new Color(1f, 0.8f, 0.2f) : new Color(1f, 0.25f, 0.2f);
            Tint(m_LifeFillR, lc);

            UpdateArrows(head);
        }

        // ---------------------------------------------------------------- flechas hacia los portales

        void UpdateArrows(Transform head)
        {
            float now = Time.time;
            m_Warnings.RemoveAll(w => w.until < now);
            int used = 0;
            foreach (var w in m_Warnings)
            {
                Vector3 to = w.pos - head.position;
                if (Vector3.Angle(head.forward, to) < offscreenAngle) continue; // se ve: no hace falta flecha

                // Dirección del portal proyectada sobre el plano de la vista
                Vector3 local = head.InverseTransformDirection(to);
                Vector2 d2 = new Vector2(local.x, local.y);
                // Detrás del jugador: la flecha va al lado por el que hay que girarse
                if (local.z < 0f) d2 = new Vector2(local.x >= 0f ? 1f : -1f, 0f);
                if (d2.sqrMagnitude < 0.0001f) d2 = Vector2.right;
                d2.Normalize();

                var arrow = GetArrow(used++);
                arrow.gameObject.SetActive(true);
                Vector3 center = head.position + head.forward * 0.9f;
                arrow.position = center + (head.right * d2.x + head.up * d2.y) * 0.28f;
                float ang = Mathf.Atan2(d2.y, d2.x) * Mathf.Rad2Deg - 90f;
                arrow.rotation = Quaternion.LookRotation(head.forward, head.up) * Quaternion.Euler(0f, 0f, ang);
                float pulse = 0.6f + 0.4f * Mathf.Sin(now * 12f);
                float s = 0.07f * (0.9f + 0.2f * pulse);
                arrow.localScale = new Vector3(s, s, 1f);
                Tint(m_ArrowR[used - 1], new Color(1f, 0.2f, 0.15f, pulse));
            }
            VisibleArrows = used;
            for (int i = used; i < m_Arrows.Count; i++) m_Arrows[i].gameObject.SetActive(false);
        }

        void HideArrows()
        {
            VisibleArrows = 0;
            foreach (var a in m_Arrows) a.gameObject.SetActive(false);
        }

        Transform GetArrow(int i)
        {
            while (m_Arrows.Count <= i)
            {
                var t = MakeQuad(transform, "PortalArrow", Vector3.zero, Vector2.one, Color.red, FxTextures.Arrow);
                m_Arrows.Add(t);
                m_ArrowR.Add(t.GetComponent<Renderer>());
            }
            return m_Arrows[i];
        }

        // ---------------------------------------------------------------- "+puntos"

        void UpdatePopups(Camera cam)
        {
            foreach (var p in m_Popups)
            {
                if (p.t <= 0f) continue;
                p.t -= Time.deltaTime;
                if (p.t <= 0f) { p.text.gameObject.SetActive(false); continue; }
                p.pos += Vector3.up * Time.deltaTime * 0.35f;
                var tr = p.text.transform;
                tr.position = p.pos;
                if (cam != null) tr.rotation = Quaternion.LookRotation(tr.position - cam.transform.position);
                Color c = p.text.color; c.a = Mathf.Clamp01(p.t / 0.4f); p.text.color = c;
            }
        }

        // ---------------------------------------------------------------- utilidades

        TextMesh MakeText(Transform parent, Vector3 pos, float scale, TextAnchor anchor)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            var tm = go.AddComponent<TextMesh>();
            tm.font = m_Font;
            go.GetComponent<MeshRenderer>().sharedMaterial = m_Font.material;
            tm.fontSize = 48;
            tm.characterSize = 0.0072f * scale; // ≈3,5 cm a 1,5 m: legible en las gafas
            tm.anchor = anchor;
            tm.alignment = TextAlignment.Center;
            tm.color = Color.white;
            return tm;
        }

        Transform MakeQuad(Transform parent, string name, Vector3 pos, Vector2 size, Color c, Texture2D tex)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = new Vector3(size.x, size.y, 1f);
            var r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            if (barMaterial) r.sharedMaterial = barMaterial;
            var mpb = new MaterialPropertyBlock();
            if (tex != null) mpb.SetTexture(BaseMap, tex);
            mpb.SetColor(BaseColor, c);
            r.SetPropertyBlock(mpb);
            return go.transform;
        }

        void Tint(Renderer r, Color c)
        {
            r.GetPropertyBlock(m_Mpb);
            m_Mpb.SetColor(BaseColor, c);
            r.SetPropertyBlock(m_Mpb);
        }
    }
}
