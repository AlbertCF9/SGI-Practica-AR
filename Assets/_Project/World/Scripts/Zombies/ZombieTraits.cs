using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// A9 · Los cuatro tipos de zombi (GameSettings.allowedTypes los activa desde el menú de B).
    /// Cada zombi es una instancia de la misma prefab con otros números y otro comportamiento con los muebles:
    ///  · Caminante: rodea los muebles por la NavMesh (el básico).
    ///  · Trepador: se sube a los muebles bajos y los cruza por encima.
    ///  · Saltador: rápido y frágil; da saltos en el suelo y salta por encima de los muebles.
    ///  · Reptante: anda a ras de suelo y pasa por debajo de las mesas.
    /// El color del contorno lo distingue de lejos.
    /// </summary>
    public readonly struct ZombieTraits
    {
        public readonly string label;
        public readonly float speed;          // × velocidad base
        public readonly float health;         // × vida base
        public readonly Color rim;             // contorno y silueta tapada
        public readonly float weight;          // probabilidad relativa al elegir al azar

        ZombieTraits(string label, float speed, float health, Color rim, float weight)
        {
            this.label = label; this.speed = speed; this.health = health; this.rim = rim; this.weight = weight;
        }

        static readonly ZombieTraits s_Walker  = new ZombieTraits("Caminante", 1.00f, 1.00f, new Color(0.45f, 0.60f, 0.35f), 4f);
        static readonly ZombieTraits s_Climber = new ZombieTraits("Trepador",  0.90f, 1.20f, new Color(0.95f, 0.55f, 0.12f), 2f);
        static readonly ZombieTraits s_Jumper  = new ZombieTraits("Saltador",  1.05f, 0.70f, new Color(0.95f, 0.20f, 0.20f), 2f);
        static readonly ZombieTraits s_Crawler = new ZombieTraits("Reptante",  0.75f, 0.80f, new Color(0.60f, 0.40f, 0.95f), 2f);

        public static ZombieTraits For(ZombieTypes t)
        {
            switch (t)
            {
                case ZombieTypes.Climber: return s_Climber;
                case ZombieTypes.Jumper: return s_Jumper;
                case ZombieTypes.Crawler: return s_Crawler;
                default: return s_Walker;
            }
        }

        static readonly ZombieTypes[] s_All = { ZombieTypes.Walker, ZombieTypes.Climber, ZombieTypes.Jumper, ZombieTypes.Crawler };

        /// <summary>Elige un tipo al azar entre los permitidos (sin ninguno: caminante).</summary>
        public static ZombieTypes Pick(ZombieTypes allowed)
        {
            float total = 0f;
            foreach (var t in s_All) if ((allowed & t) != 0) total += For(t).weight;
            if (total <= 0f) return ZombieTypes.Walker;
            float r = Random.value * total;
            foreach (var t in s_All)
            {
                if ((allowed & t) == 0) continue;
                r -= For(t).weight;
                if (r <= 0f) return t;
            }
            return ZombieTypes.Walker;
        }
    }

    /// <summary>Cómo cruza un zombi un mueble.</summary>
    public enum CrossKind { Climb, Jump, Under, Leap }

    /// <summary>Un mueble que cruza la línea recta hacia el jugador.</summary>
    public struct FurnitureHit
    {
        public SceneSurface box;
        public Vector3 entry;     // donde la línea entra en el mueble (a la altura del suelo)
        public Vector3 exit;      // donde sale
        public float entryDist;   // metros desde el origen hasta la entrada
        public float exitDist;
        public float top;         // altura de la cara superior sobre el suelo
        public float Length => exitDist - entryDist;
    }

    /// <summary>
    /// A8 · Geometría de los muebles para el comportamiento del zombi: dónde cruza una línea un mueble,
    /// si se puede subir, saltar o pasar por debajo, y detrás de qué mueble puede esconderse.
    /// Las cajas de Meta son verticales (solo giran sobre el eje Y), así que se trabaja en 2D con la altura aparte.
    /// </summary>
    public static class FurnitureCrossing
    {
        public const float MaxClimbTop = 1.15f;     // se sube a mesas, sofás y muebles bajos
        public const float MaxJumpTop = 1.0f;
        public const float MaxJumpLength = 2.2f;
        public const float MaxUnderTop = 1.2f;      // mesa más alta: pasa por debajo
        public const float MinUnderClearance = 0.4f; // hueco mínimo bajo el tablero
        public const float TableTopThickness = 0.1f;

        /// <summary>Primer mueble que corta el segmento desde from en la dirección dir (plana), hasta maxDist.</summary>
        public static bool TryFind(Vector3 from, Vector3 dir, float maxDist, out FurnitureHit hit, SceneSurface ignore = null)
        {
            hit = default;
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return false;
            dir.Normalize();
            float best = float.MaxValue;
            float floor = RoomModel.HasData ? RoomModel.FloorY : from.y;

            foreach (var box in RoomModel.Furniture())
            {
                if (box == ignore) continue;
                if (!SegmentBox(box, from, dir, maxDist, out float t0, out float t1)) continue;
                if (t0 >= best) continue;
                best = t0;
                float top = box.Center.y + box.Size.y * 0.5f - floor;
                hit = new FurnitureHit
                {
                    box = box,
                    entryDist = t0, exitDist = t1,
                    entry = new Vector3(from.x + dir.x * t0, floor, from.z + dir.z * t0),
                    exit = new Vector3(from.x + dir.x * t1, floor, from.z + dir.z * t1),
                    top = top,
                };
            }
            return best < float.MaxValue;
        }

        /// <summary>¿Puede este tipo cruzar este mueble, y cómo?</summary>
        public static bool CanCross(ZombieTypes type, in FurnitureHit hit, out CrossKind kind)
        {
            kind = CrossKind.Climb;
            switch (type)
            {
                case ZombieTypes.Climber:
                    kind = CrossKind.Climb;
                    return hit.top <= MaxClimbTop && hit.Length <= 2.6f;
                case ZombieTypes.Jumper:
                    kind = CrossKind.Jump;
                    return hit.top <= MaxJumpTop && hit.Length <= MaxJumpLength;
                case ZombieTypes.Crawler:
                    kind = CrossKind.Under;
                    return hit.box.Type == SurfaceType.Table && hit.top <= MaxUnderTop
                           && hit.top - TableTopThickness >= MinUnderClearance && hit.Length <= 2.6f;
                default:
                    return false;
            }
        }

        /// <summary>Corte de un segmento 2D con la base de una caja (en su sistema local).</summary>
        static bool SegmentBox(SceneSurface box, Vector3 from, Vector3 dir, float maxDist, out float t0, out float t1)
        {
            t0 = 0f; t1 = 0f;
            var inv = Quaternion.Inverse(box.transform.rotation);
            Vector3 o = inv * (from - box.Center);
            Vector3 d = inv * dir;
            float hx = box.Size.x * 0.5f, hz = box.Size.z * 0.5f;

            float tmin = 0f, tmax = maxDist;
            if (!Slab(o.x, d.x, hx, ref tmin, ref tmax)) return false;
            if (!Slab(o.z, d.z, hz, ref tmin, ref tmax)) return false;
            if (tmax <= tmin + 0.05f) return false;
            // El origen está dentro del mueble (tmin sería 0): no hay entrada que cruzar.
            if (Mathf.Abs(o.x) < hx && Mathf.Abs(o.z) < hz) return false;
            t0 = tmin; t1 = tmax;
            return true;
        }

        static bool Slab(float o, float d, float half, ref float tmin, ref float tmax)
        {
            if (Mathf.Abs(d) < 1e-6f) return Mathf.Abs(o) <= half;
            float a = (-half - o) / d, b = (half - o) / d;
            if (a > b) { float s = a; a = b; b = s; }
            tmin = Mathf.Max(tmin, a);
            tmax = Mathf.Min(tmax, b);
            return tmin <= tmax;
        }

        /// <summary>Distancia desde el centro del mueble hasta su borde en la dirección dir (plana).</summary>
        public static float ExtentAlong(SceneSurface box, Vector3 dir)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f) return 0f;
            Vector3 d = Quaternion.Inverse(box.transform.rotation) * dir.normalized;
            float tx = Mathf.Abs(d.x) > 1e-5f ? box.Size.x * 0.5f / Mathf.Abs(d.x) : float.MaxValue;
            float tz = Mathf.Abs(d.z) > 1e-5f ? box.Size.z * 0.5f / Mathf.Abs(d.z) : float.MaxValue;
            return Mathf.Min(tx, tz);
        }

        /// <summary>
        /// Punto detrás de un mueble visto desde el jugador (para esconderse). Devuelve false si no hay ninguno
        /// cerca del zombi que de verdad lo tape de la vista.
        /// </summary>
        public static bool TryFindHidingSpot(Vector3 zombie, Vector3 viewer, float maxZombieDistance, out Vector3 spot)
        {
            spot = default;
            float floor = RoomModel.HasData ? RoomModel.FloorY : zombie.y;
            float bestScore = float.MaxValue;
            int furnitureMask = LayerMask.GetMask(Layers.Furniture);

            foreach (var box in RoomModel.Furniture())
            {
                Vector3 c = box.Center;
                Vector3 toBox = c - viewer; toBox.y = 0f;
                if (toBox.sqrMagnitude < 0.01f) continue;
                Vector3 away = toBox.normalized;
                float extent = ExtentAlong(box, away);
                Vector3 p = c + away * (extent + 0.55f);
                p.y = floor;

                float dz = Vector3.Distance(Flat(p), Flat(zombie));
                if (dz > maxZombieDistance || dz < 0.6f) continue;

                // El mueble tiene que tapar de verdad el punto: del jugador al punto (a la altura del pecho) choca con él.
                Vector3 chest = p + Vector3.up * 0.9f;
                if (!Physics.Linecast(viewer, chest, furnitureMask)) continue;

                if (dz < bestScore) { bestScore = dz; spot = p; }
            }
            return bestScore < float.MaxValue;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
