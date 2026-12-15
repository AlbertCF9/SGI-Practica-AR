using System;
using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// A1 · Visualización de depuración de la sala real: planos y cajas coloreados por tipo, con su
    /// nombre y tamaño, y la malla de la sala. Se controla con GameSettings.showSceneDebug
    /// (el menú de B lo escribe) o con SceneDebug.Show(bool).
    /// </summary>
    [DefaultExecutionOrder(-40)]
    public class SceneDebug : MonoBehaviour
    {
        [SerializeField] Material surfaceMaterial;      // URP Unlit transparente
        [SerializeField, Range(0.05f, 0.8f)] float surfaceAlpha = 0.28f;
        [SerializeField] bool showLabels = true;
        [SerializeField] float labelSize = 0.012f;

        static SceneDebug s_Instance;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        class Entry
        {
            public SceneSurface surface;
            public Renderer[] renderers;
            public Transform visual;       // hijo escalado al tamaño de la caja (solo cajas)
            public TextMesh label;
        }

        readonly Dictionary<SceneSurface, Entry> m_Entries = new Dictionary<SceneSurface, Entry>();
        MaterialPropertyBlock m_Mpb;
        Font m_Font;
        bool m_Visible;

        /// <summary>Se avisa cuando cambia si se ve la depuración (OcclusionController lo usa para la malla).</summary>
        public static event Action<bool> VisibilityChanged;

        /// <summary>¿Está activa la depuración de la sala?</summary>
        public static bool Visible => GameSettings.Instance.showSceneDebug;

        /// <summary>CONTRATO con B: muestra u oculta la depuración de la sala.</summary>
        public static void Show(bool show)
        {
            var s = GameSettings.Instance;
            if (s.showSceneDebug == show) return;
            s.showSceneDebug = show;
            s.NotifyChanged();
        }

        void Awake()
        {
            s_Instance = this;
            m_Mpb = new MaterialPropertyBlock();
            m_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        void OnEnable()
        {
            GameSettings.Instance.Changed += Apply;
            RoomModel.SurfaceAdded += OnSurfaceAdded;
            RoomModel.SurfaceRemoved += OnSurfaceRemoved;
            RoomModel.SurfaceChanged += OnSurfaceChanged;
            foreach (var s in RoomModel.Surfaces) OnSurfaceAdded(s);
            m_Visible = !Visible; // fuerza la primera aplicación
            Apply();
        }

        void OnDisable()
        {
            GameSettings.Instance.Changed -= Apply;
            RoomModel.SurfaceAdded -= OnSurfaceAdded;
            RoomModel.SurfaceRemoved -= OnSurfaceRemoved;
            RoomModel.SurfaceChanged -= OnSurfaceChanged;
            if (s_Instance == this) s_Instance = null;
        }

        // ------------------------------------------------------------------ alta y baja

        void OnSurfaceAdded(SceneSurface s)
        {
            if (s == null || m_Entries.ContainsKey(s)) return;
            var e = new Entry { surface = s };
            // En las cajas y en la sala falsa el "Visual" es un cubo/plano unidad que se escala al tamaño.
            var v = s.transform.Find("Visual");
            if (v != null) e.visual = v;
            e.renderers = FindDebugRenderers(s, v);
            m_Entries[s] = e;
            Refresh(e);
        }

        /// <summary>Solo los renderers de depuración: el del propio plano (ARPlane) y el hijo "Visual".</summary>
        static Renderer[] FindDebugRenderers(SceneSurface s, Transform visual)
        {
            var list = new List<Renderer>();
            if (s.TryGetComponent(out Renderer own)) list.Add(own);
            if (visual != null && visual.TryGetComponent(out Renderer vr)) list.Add(vr);
            return list.ToArray();
        }

        void OnSurfaceRemoved(SceneSurface s)
        {
            if (s == null || !m_Entries.TryGetValue(s, out var e)) return;
            if (e.label != null) Destroy(e.label.gameObject);
            m_Entries.Remove(s);
        }

        void OnSurfaceChanged(SceneSurface s)
        {
            if (s != null && m_Entries.TryGetValue(s, out var e)) Refresh(e);
        }

        // ------------------------------------------------------------------ aplicar

        void Apply()
        {
            bool vis = Visible;
            if (vis == m_Visible) return;
            m_Visible = vis;
            foreach (var e in m_Entries.Values) Refresh(e);
            VisibilityChanged?.Invoke(vis);
        }

        void Refresh(Entry e)
        {
            if (e.surface == null) return;
            // Los renderers pueden aparecer después (el visualizador del plano crea la malla al vuelo).
            if (e.renderers == null || e.renderers.Length == 0) e.renderers = FindDebugRenderers(e.surface, e.visual);

            var type = e.surface.Type;
            var c = type.DebugColor();
            c.a = surfaceAlpha;
            m_Mpb.SetColor(BaseColor, c);

            // Sala falsa del editor: el "Visual" es un cubo unidad (caja) o un Plane de Unity de 10×10 (plano).
            if (e.visual != null)
            {
                var sz = e.surface.Size;
                e.visual.localScale = e.surface.Kind == SceneSurface.Shape.Box
                    ? sz
                    : new Vector3(sz.x / 10f, 1f, sz.y / 10f);
            }

            foreach (var r in e.renderers)
            {
                if (r == null || r.GetComponent<TextMesh>() != null) continue;
                if (surfaceMaterial != null && r.sharedMaterial != surfaceMaterial) r.sharedMaterial = surfaceMaterial;
                r.SetPropertyBlock(m_Mpb);
                // ARPlaneMeshVisualizer reactiva MeshRenderer.enabled cada frame; forceRenderingOff lo mantiene oculto.
                r.forceRenderingOff = !m_Visible;
                r.enabled = m_Visible;
            }

            UpdateLabel(e);
        }

        void UpdateLabel(Entry e)
        {
            bool want = m_Visible && showLabels;
            if (!want)
            {
                if (e.label != null) e.label.gameObject.SetActive(false);
                return;
            }

            if (e.label == null)
            {
                var go = new GameObject("DebugLabel");
                go.transform.SetParent(e.surface.transform, false);
                e.label = go.AddComponent<TextMesh>();
                e.label.font = m_Font;
                go.GetComponent<MeshRenderer>().sharedMaterial = m_Font.material;
                e.label.fontSize = 64;
                e.label.characterSize = labelSize;
                e.label.anchor = TextAnchor.MiddleCenter;
                e.label.alignment = TextAlignment.Center;
            }

            e.label.gameObject.SetActive(true);
            var t = e.surface.Type;
            var size = e.surface.Size;
            e.label.text = e.surface.Kind == SceneSurface.Shape.Plane
                ? $"{t.Label()}\n{size.x:0.0}×{size.y:0.0} m"
                : $"{t.Label()}\n{size.x:0.0}×{size.y:0.0}×{size.z:0.0} m";
            e.label.color = t.DebugColor();
            // Se coloca un poco hacia el interior de la sala, y por encima de las cajas.
            // Las cajas llevan la etiqueta encima; los planos, junto a su centro y hacia dentro de la sala.
            e.label.transform.position = e.surface.Kind == SceneSurface.Shape.Box
                ? e.surface.Center + Vector3.up * (size.y * 0.5f + 0.12f)
                : e.surface.Center + e.surface.Normal * 0.03f;
        }

        void LateUpdate()
        {
            if (!m_Visible || !showLabels) return;
            var cam = Camera.main;
            if (cam == null) return;
            foreach (var e in m_Entries.Values)
            {
                if (e.label == null || !e.label.gameObject.activeSelf) continue;
                var dir = e.label.transform.position - cam.transform.position;
                if (dir.sqrMagnitude > 0.0001f) e.label.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            }
        }
    }
}
