using System;
using System.Collections.Generic;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// A1 · Modelo de la sala real. Recoge todas las SceneSurface (planos y cajas de muebles) que
    /// aparecen en la escena, venga de las gafas (ARSceneLoader) o de la sala falsa del editor.
    /// Lo usan los zombis (A6: escala), los portales (A3), las rutas (A7) y los muebles (A8).
    /// </summary>
    public static class RoomModel
    {
        static readonly List<SceneSurface> s_Surfaces = new List<SceneSurface>();
        static readonly List<MeshRenderer> s_Meshes = new List<MeshRenderer>();

        public static IReadOnlyList<SceneSurface> Surfaces => s_Surfaces;
        /// <summary>Trozos de la malla de la sala (ARMeshManager).</summary>
        public static IReadOnlyList<MeshRenderer> MeshRenderers => s_Meshes;

        public static event Action<SceneSurface> SurfaceAdded;
        public static event Action<SceneSurface> SurfaceRemoved;
        public static event Action<SceneSurface> SurfaceChanged;
        public static event Action<MeshRenderer> MeshAdded;

        // Con "Enter Play Mode sin recargar dominio" los datos estáticos sobrevivirían entre ejecuciones.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Clear();
            SurfaceAdded = null;
            SurfaceRemoved = null;
            SurfaceChanged = null;
            MeshAdded = null;
        }

        // -------------------------------------------------------------------- registro

        internal static void Register(SceneSurface s)
        {
            if (s == null || s_Surfaces.Contains(s)) return;
            s_Surfaces.Add(s);
            SurfaceAdded?.Invoke(s);
        }

        internal static void Unregister(SceneSurface s)
        {
            if (s_Surfaces.Remove(s)) SurfaceRemoved?.Invoke(s);
        }

        internal static void NotifySurfaceChanged(SceneSurface s) => SurfaceChanged?.Invoke(s);

        public static void RegisterMesh(MeshRenderer r)
        {
            if (r == null || s_Meshes.Contains(r)) return;
            s_Meshes.Add(r);
            MeshAdded?.Invoke(r);
        }

        public static void UnregisterMesh(MeshRenderer r) => s_Meshes.Remove(r);

        /// <summary>Para los tests y al reiniciar la escena en el editor.</summary>
        public static void Clear()
        {
            s_Surfaces.Clear();
            s_Meshes.Clear();
        }

        // -------------------------------------------------------------------- consultas

        public static IEnumerable<SceneSurface> Of(SurfaceType type)
        {
            for (int i = 0; i < s_Surfaces.Count; i++)
                if (s_Surfaces[i] != null && s_Surfaces[i].Type == type) yield return s_Surfaces[i];
        }

        public static IEnumerable<SceneSurface> Furniture()
        {
            for (int i = 0; i < s_Surfaces.Count; i++)
            {
                var s = s_Surfaces[i];
                if (s != null && s.Kind == SceneSurface.Shape.Box && s.Type.IsFurniture()) yield return s;
            }
        }

        public static bool HasData => s_Surfaces.Count > 0;
        public static bool HasRealLayout
        {
            get
            {
                RealLayoutStats(out float floorArea, out int walls);
                return floorArea > 0.5f && walls >= 3;
            }
        }

        /// <summary>
        /// Lo que hay de sala real (planos de Meta, no la sala medida): el terra más grande (m²) y el número de
        /// paredes. HasRealLayout pide terra &gt; 0,5 m² y 3 paredes; el panel de inicio lo enseña para saber qué falta.
        /// </summary>
        public static void RealLayoutStats(out float floorArea, out int walls)
        {
            floorArea = 0f;
            walls = 0;
            foreach (var s in s_Surfaces)
            {
                if (!IsReal(s)) continue;
                if (s.Type == SurfaceType.Floor) floorArea = Mathf.Max(floorArea, s.Size.x * s.Size.y);
                if (s.Type == SurfaceType.Wall) walls++;
            }
        }

        /// <summary>True solo cuando se prueba en el editor SIN visor conectado (sala falsa de prueba).</summary>
        public static bool IsEditorRoom => Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive;

        /// <summary>
        /// Superficie que viene de la sala del visor (en las gafas, un plano o una caja de Meta) y no de la sala
        /// medida con el sensor. En el editor cuenta la sala de prueba de Sandbox_A.
        /// </summary>
        public static bool IsReal(SceneSurface s)
        {
            if (s == null || s.GetComponentInParent<FallbackRoom>() != null) return false;
            // En el editor sin gafas cuenta la sala de prueba; con las gafas por Link solo la sala del visor
            if (IsEditorRoom) return true;
            return s.GetComponent<UnityEngine.XR.ARFoundation.ARPlane>() != null
                || s.GetComponent<UnityEngine.XR.ARFoundation.ARBoundingBox>() != null;
        }

        /// <summary>
        /// Medidas de la sala del visor: ancho y largo del suelo más grande (largo ≥ ancho) y alto del suelo al techo
        /// (sin techo: la pared más alta). Devuelve false si todavía no hay suelo.
        /// </summary>
        public static bool TryGetDimensions(out float width, out float length, out float height)
        {
            width = length = height = 0f;
            SceneSurface floor = null;
            float area = 0f;
            foreach (var f in Of(SurfaceType.Floor))
            {
                if (!IsReal(f)) continue;
                float a = Mathf.Abs(f.Size.x * f.Size.y);
                if (floor == null || a > area) { floor = f; area = a; }
            }
            if (floor == null) return false;

            float sx = Mathf.Abs(floor.Size.x), sy = Mathf.Abs(floor.Size.y);
            width = Mathf.Min(sx, sy);
            length = Mathf.Max(sx, sy);

            float floorY = floor.Center.y;
            bool ceiling = false;
            foreach (var c in Of(SurfaceType.Ceiling))
            {
                if (!IsReal(c)) continue;
                float h = c.Center.y - floorY;
                if (h > 0.5f && (!ceiling || h < height)) { height = h; ceiling = true; }
            }
            if (!ceiling)
                foreach (var w in Of(SurfaceType.Wall))
                    if (IsReal(w)) height = Mathf.Max(height, Mathf.Abs(w.Size.y));
            return true;
        }

        /// <summary>Texto con las medidas y lo detectado, para el panel de inicio y el log.</summary>
        public static string DimensionsText()
        {
            int walls = 0, furniture = 0;
            bool ceiling = false, door = false;
            foreach (var s in s_Surfaces)
            {
                if (!IsReal(s)) continue;
                if (s.Type == SurfaceType.Wall) walls++;
                else if (s.Type == SurfaceType.Ceiling) ceiling = true;
                else if (s.Type == SurfaceType.Door) door = true;
                else if (s.Kind == SceneSurface.Shape.Box && s.Type.IsFurniture()) furniture++;
            }
            string origin = (Application.isEditor && !UnityEngine.XR.XRSettings.isDeviceActive) ? "sala de prueba del editor" : "sala del visor";
            if (!TryGetDimensions(out float w, out float l, out float h))
                return $"Medidas ({origin}): sin suelo todavía · {walls} paredes, {furniture} muebles";
            string heightTxt = h > 0f ? $"{h:0.00} m de alto" + (ceiling ? "" : " (sin techo: pared más alta)") : "alto desconocido";
            return $"Medidas ({origin}): {w:0.00} × {l:0.00} m, {heightTxt} · {walls} paredes, {furniture} muebles" + (door ? ", puerta" : "");
        }

        /// <summary>Altura del suelo (Y). Si no hay suelo detectado: el del origen.</summary>
        public static float FloorY
        {
            get
            {
                float best = float.NaN;
                float area = 0f;
                foreach (var f in Of(SurfaceType.Floor))
                {
                    float a = Mathf.Abs(f.Size.x * f.Size.y);
                    if (a >= area) { area = a; best = f.Center.y; }
                }
                return float.IsNaN(best) ? 0f : best;
            }
        }

        /// <summary>Altura libre entre suelo y techo. Si no hay techo detectado: 2,6 m (valor típico).</summary>
        public static float CeilingHeight
        {
            get
            {
                float? ceiling = null;
                foreach (var c in Of(SurfaceType.Ceiling))
                    ceiling = ceiling.HasValue ? Mathf.Min(ceiling.Value, c.Center.y) : c.Center.y;
                return ceiling.HasValue ? Mathf.Max(1.5f, ceiling.Value - FloorY) : 2.6f;
            }
        }

        /// <summary>Área aproximada del suelo en m². Si no hay suelo detectado: 20 m² (sala media).</summary>
        public static float FloorArea
        {
            get
            {
                float total = 0f;
                foreach (var f in Of(SurfaceType.Floor)) total += Mathf.Abs(f.Size.x * f.Size.y);
                return total > 0.5f ? total : 20f;
            }
        }

        /// <summary>Caja que envuelve toda la sala conocida (paredes, suelo, techo y muebles).</summary>
        public static bool TryGetRoomBounds(out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            for (int i = 0; i < s_Surfaces.Count; i++)
            {
                var s = s_Surfaces[i];
                if (s == null) continue;
                if (!any) { bounds = s.WorldBounds; any = true; }
                else bounds.Encapsulate(s.WorldBounds);
            }
            return any;
        }

        /// <summary>La puerta más grande detectada (entrada principal de los zombis) o null.</summary>
        public static SceneSurface MainDoor()
        {
            SceneSurface best = null;
            float area = 0f;
            foreach (var d in Of(SurfaceType.Door))
            {
                float a = Mathf.Abs(d.Size.x * d.Size.y);
                if (best == null || a > area) { best = d; area = a; }
            }
            return best;
        }
    }
}
