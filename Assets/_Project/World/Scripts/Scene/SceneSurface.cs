using UnityEngine;

namespace SGI.World
{
    /// <summary>Tipo de superficie de la sala real (Space Setup de Meta).</summary>
    public enum SurfaceType
    {
        Other,
        Floor,
        Wall,
        Ceiling,
        Table,
        Seat,       // sofá / silla
        Door,
        Window,
        Storage,    // armarios, estanterías
        Bed,
        Screen,
        Lamp,
        Plant,
    }

    public static class SurfaceTypeUtil
    {
        /// <summary>
        /// Convierte las clasificaciones de AR Foundation (PlaneClassifications o BoundingBoxClassifications,
        /// que son enumerados con banderas) en un SurfaceType. Se compara por nombre para no depender
        /// de los miembros exactos de cada enumerado.
        /// </summary>
        public static SurfaceType FromClassification(object classification)
        {
            if (classification == null) return SurfaceType.Other;
            string s = classification.ToString();
            // Decoración y paredes virtuales de Meta: no son paredes reales.
            if (s.Contains("WallArt") || s.Contains("InvisibleWallFace")) return SurfaceType.Other;
            if (s.Contains("Floor")) return SurfaceType.Floor;
            if (s.Contains("Ceiling")) return SurfaceType.Ceiling;
            if (s.Contains("Door")) return SurfaceType.Door;
            if (s.Contains("Window")) return SurfaceType.Window;
            if (s.Contains("Wall")) return SurfaceType.Wall;
            if (s.Contains("Table")) return SurfaceType.Table;
            if (s.Contains("Seat") || s.Contains("Couch") || s.Contains("Chair")) return SurfaceType.Seat;
            if (s.Contains("Storage")) return SurfaceType.Storage;
            if (s.Contains("Bed")) return SurfaceType.Bed;
            if (s.Contains("Screen")) return SurfaceType.Screen;
            if (s.Contains("Lamp")) return SurfaceType.Lamp;
            if (s.Contains("Plant")) return SurfaceType.Plant;
            return SurfaceType.Other;
        }

        /// <summary>Mueble real con volumen (los zombis lo rodean, se suben o se esconden detrás).</summary>
        public static bool IsFurniture(this SurfaceType t) =>
            t == SurfaceType.Table || t == SurfaceType.Seat || t == SurfaceType.Storage ||
            t == SurfaceType.Bed || t == SurfaceType.Screen || t == SurfaceType.Lamp || t == SurfaceType.Plant ||
            t == SurfaceType.Other;

        /// <summary>Color de depuración de cada tipo.</summary>
        public static Color DebugColor(this SurfaceType t)
        {
            switch (t)
            {
                case SurfaceType.Floor: return new Color(0.20f, 0.85f, 0.35f);
                case SurfaceType.Wall: return new Color(0.25f, 0.55f, 1.00f);
                case SurfaceType.Ceiling: return new Color(0.70f, 0.40f, 1.00f);
                case SurfaceType.Table: return new Color(1.00f, 0.60f, 0.15f);
                case SurfaceType.Seat: return new Color(1.00f, 0.30f, 0.30f);
                case SurfaceType.Door: return new Color(1.00f, 0.95f, 0.20f);
                case SurfaceType.Window: return new Color(0.30f, 0.95f, 0.95f);
                case SurfaceType.Storage: return new Color(0.75f, 0.50f, 0.30f);
                case SurfaceType.Bed: return new Color(1.00f, 0.50f, 0.80f);
                default: return new Color(0.75f, 0.75f, 0.75f);
            }
        }

        public static string Label(this SurfaceType t)
        {
            switch (t)
            {
                case SurfaceType.Floor: return "Suelo";
                case SurfaceType.Wall: return "Pared";
                case SurfaceType.Ceiling: return "Techo";
                case SurfaceType.Table: return "Mesa";
                case SurfaceType.Seat: return "Sofá/silla";
                case SurfaceType.Door: return "Puerta";
                case SurfaceType.Window: return "Ventana";
                case SurfaceType.Storage: return "Armario";
                case SurfaceType.Bed: return "Cama";
                case SurfaceType.Screen: return "Pantalla";
                case SurfaceType.Lamp: return "Lámpara";
                case SurfaceType.Plant: return "Planta";
                default: return "Otro";
            }
        }
    }

    /// <summary>
    /// Una superficie o un mueble de la sala real (plano o caja de Meta Space Setup).
    /// Mismas convenciones que AR Foundation:
    ///  - Plano: el transform está en el origen del plano; +Y es la normal (hacia el interior de la sala) y
    ///    el plano se extiende en X (ancho) y Z (alto). El centro está desplazado por localCenter.
    ///  - Caja: el transform está en el centro y size es el tamaño completo en metros.
    /// </summary>
    public class SceneSurface : MonoBehaviour
    {
        public enum Shape { Plane, Box }

        [SerializeField] SurfaceType type = SurfaceType.Other;
        [SerializeField] Shape shape = Shape.Plane;
        [SerializeField] Vector3 size = Vector3.one;        // Plano: (ancho, alto, 0). Caja: (x, y, z).
        [SerializeField] Vector3 localCenter = Vector3.zero; // Plano: centro respecto al origen del plano

        public SurfaceType Type => type;
        public Shape Kind => shape;
        /// <summary>Tamaño en metros. Plano: (ancho, alto, 0). Caja: (x, y, z).</summary>
        public Vector3 Size => size;
        /// <summary>Centro de la superficie en el mundo.</summary>
        public Vector3 Center => transform.TransformPoint(localCenter);
        /// <summary>Plano: normal hacia el interior de la sala. Caja: arriba de la caja.</summary>
        public Vector3 Normal => transform.up;
        /// <summary>Plano: dirección del ancho (X). Caja: eje X.</summary>
        public Vector3 Right => transform.right;
        /// <summary>Plano: dirección del alto (Z). Caja: eje Z.</summary>
        public Vector3 Forward => transform.forward;

        /// <summary>Medio tamaño en ejes locales (los planos no tienen grosor).</summary>
        Vector3 LocalHalfExtents => shape == Shape.Plane
            ? new Vector3(size.x * 0.5f, 0f, size.y * 0.5f)
            : size * 0.5f;

        /// <summary>Caja alineada con el mundo que contiene la superficie.</summary>
        public Bounds WorldBounds
        {
            get
            {
                var b = new Bounds(Center, Vector3.zero);
                var half = LocalHalfExtents;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -half.x : half.x, (i & 2) == 0 ? -half.y : half.y, (i & 4) == 0 ? -half.z : half.z);
                    b.Encapsulate(transform.TransformPoint(localCenter + corner));
                }
                return b;
            }
        }

        public void Configure(SurfaceType newType, Shape newShape, Vector3 newSize, Vector3 newLocalCenter)
        {
            const float EpsSq = 0.0004f; // 2 cm de tolerancia para evitar jitter por frame
            bool changed = newType != type || newShape != shape
                || (newSize - size).sqrMagnitude > EpsSq
                || (newLocalCenter - localCenter).sqrMagnitude > EpsSq;
            if (!changed) return;
            type = newType;
            shape = newShape;
            size = newSize;
            localCenter = newLocalCenter;
            RoomModel.NotifySurfaceChanged(this);
        }

        void OnEnable() => RoomModel.Register(this);
        void OnDisable() => RoomModel.Unregister(this);
    }
}
