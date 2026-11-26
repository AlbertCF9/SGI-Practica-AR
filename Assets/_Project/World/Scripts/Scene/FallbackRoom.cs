using System.Collections.Generic;
using SGI.Shared;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace SGI.World
{
    /// <summary>
    /// Sala medida con el sensor de profundidad, para cuando las gafas no comparten la sala con la app
    /// (cascos gestionados por una organización: la petición de planos y muebles devuelve ERROR_PACKAGE_UNTRUSTED).
    ///
    /// Tras unos segundos sin sala crea una sala provisional de 5 × 5 m y, mientras el jugador mira alrededor,
    /// lanza rayos contra la profundidad real (XR_META_environment_raycast, vía ARRaycastManager) y ajusta:
    ///  - el suelo (puntos horizontales más bajos),
    ///  - las cuatro paredes (orientación dominante de las normales verticales y distancia a cada lado),
    ///  - los muebles (cimas horizontales entre 25 cm y 1,3 m agrupadas en una rejilla de 20 cm).
    /// Así los portales salen de las paredes reales, los zombis rodean o trepan los muebles reales y las manchas
    /// se pegan donde toca. Solo en las gafas. Si después llega la sala de Meta, esta se quita.
    /// </summary>
    public class FallbackRoom : MonoBehaviour
    {
        const float Wait = 6f;
        const float DefaultHalf = 2.5f, Height = 2.6f;
        const int RaysPerFrame = 8;
        const int MaxPoints = 4000;
        const float Cell = 0.2f;

        public static bool IsActive { get; private set; }
        /// <summary>Paredes medidas de verdad (0–4) y muebles encontrados, para el panel de inicio.</summary>
        public static int MeasuredWalls { get; private set; }
        public static int FurnitureFound { get; private set; }
        public static int PointCount { get; private set; }

        struct Sample { public Vector3 p, n; }

        readonly Sample[] m_Points = new Sample[MaxPoints];
        int m_Count, m_Next;
        readonly List<ARRaycastHit> m_Hits = new List<ARRaycastHit>();
        ARRaycastManager m_Raycaster;

        float m_Start, m_NextSolve;
        GameObject m_Room;
        Transform m_Frame;                 // orientación de la sala (y = suelo, giro = paredes)
        SceneSurface m_Floor, m_Ceiling, m_Door;
        readonly SceneSurface[] m_Walls = new SceneSurface[4]; // +X, -X, +Z, -Z
        readonly float[] m_WallDist = { DefaultHalf, DefaultHalf, DefaultHalf, DefaultHalf };
        readonly List<GameObject> m_Furniture = new List<GameObject>();
        Vector3 m_Center;
        float m_FloorY, m_Yaw;
        string m_FurnitureKey = "";
        float m_NextFurniture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            IsActive = false; MeasuredWalls = 0; FurnitureFound = 0; PointCount = 0;
            if (Application.isEditor) return;
            new GameObject("FallbackRoom").AddComponent<FallbackRoom>();
        }

        void Start() => m_Start = Time.time;

        float m_RetryUntil;

        /// <summary>
        /// Al volver a la app (por ejemplo, tras hacer la configuración del espacio de Meta) se vuelve a pedir la
        /// sala real durante unos segundos. Si llega, la sala medida se quita sola.
        /// </summary>
        void OnApplicationFocus(bool focus)
        {
            if (!focus || m_Room == null) return;
            SetMetaManagers(true);
            m_RetryUntil = Time.unscaledTime + 10f;
        }

        static void SetMetaManagers(bool on)
        {
            foreach (var m in FindObjectsByType<ARPlaneManager>(FindObjectsInactive.Include, FindObjectsSortMode.None)) m.enabled = on;
            foreach (var m in FindObjectsByType<ARBoundingBoxManager>(FindObjectsInactive.Include, FindObjectsSortMode.None)) m.enabled = on;
        }

        void Update()
        {
            if (m_Room == null)
            {
                if (Time.time - m_Start < Wait || HasRealRoom()) return;
                Build();
                return;
            }
            if (HasRealRoom())
            {
                Destroy(m_Room);
                m_Room = null;
                IsActive = false;
                enabled = false;
                return;
            }

            // Fin del reintento sin sala de Meta: se vuelven a apagar sus gestores (reintentan sin parar)
            if (m_RetryUntil > 0f && Time.unscaledTime > m_RetryUntil)
            {
                m_RetryUntil = 0f;
                SetMetaManagers(false);
            }

            Scan();
            if (Time.time >= m_NextSolve)
            {
                m_NextSolve = Time.time + 1f;
                Solve();
            }
        }

        static bool HasRealRoom()
        {
            foreach (var s in RoomModel.Surfaces)
                if (s != null && (s.Type == SurfaceType.Floor || s.Type == SurfaceType.Wall)
                    && s.GetComponentInParent<FallbackRoom>() == null)
                    return true;
            return false;
        }

        // ================================================================ escaneo

        void Scan()
        {
            if (m_Raycaster == null)
            {
                var origin = FindFirstObjectByType<XROrigin>();
                if (origin == null) return;
                m_Raycaster = origin.GetComponent<ARRaycastManager>();
                if (m_Raycaster == null) m_Raycaster = origin.gameObject.AddComponent<ARRaycastManager>();
            }
            var cam = Camera.main;
            if (cam == null) return;
            Transform head = cam.transform;

            for (int i = 0; i < RaysPerFrame; i++)
            {
                // Dentro del campo de visión del sensor (la profundidad solo existe donde se mira)
                float yaw = Random.Range(-35f, 35f);
                float pitch = Random.Range(-40f, 25f);
                Vector3 dir = head.rotation * (Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward);
                m_Hits.Clear();
                if (!m_Raycaster.Raycast(new Ray(head.position, dir), m_Hits, TrackableType.Depth)) continue;
                var hit = m_Hits[0];
                if (hit.distance < 0.25f || hit.distance > 8f) continue;
                Vector3 n = hit.pose.rotation * Vector3.up;
                if (Vector3.Dot(n, -dir) < 0f) n = -n;      // la normal mira hacia el jugador
                m_Points[m_Next] = new Sample { p = hit.pose.position, n = n };
                m_Next = (m_Next + 1) % MaxPoints;
                if (m_Count < MaxPoints) m_Count++;
            }
            PointCount = m_Count;
        }

        // ================================================================ ajuste de la sala

        void Solve()
        {
            if (m_Count < 30) return;
            bool changed = false;

            // ---- suelo: percentil bajo de los puntos horizontales que miran hacia arriba
            var ys = new List<float>();
            for (int i = 0; i < m_Count; i++)
                if (m_Points[i].n.y > 0.85f) ys.Add(m_Points[i].p.y);
            if (ys.Count >= 15)
            {
                ys.Sort();
                float floor = ys[Mathf.FloorToInt(ys.Count * 0.1f)];
                if (Mathf.Abs(floor - m_FloorY) > 0.03f) { m_FloorY = floor; changed = true; }
            }

            // ---- orientación de las paredes: media circular de 4·ángulo de las normales horizontales
            float sx = 0f, sz = 0f; int wallPts = 0;
            for (int i = 0; i < m_Count; i++)
            {
                var s = m_Points[i];
                if (Mathf.Abs(s.n.y) > 0.3f) continue;
                float h = s.p.y - m_FloorY;
                if (h < 0.9f || h > 2.3f) continue;              // por encima de los muebles
                float a = Mathf.Atan2(s.n.x, s.n.z) * 4f;
                sx += Mathf.Sin(a); sz += Mathf.Cos(a); wallPts++;
            }
            if (wallPts >= 20 && sx * sx + sz * sz > wallPts * wallPts * 0.04f)
            {
                float yaw = Mathf.Atan2(sx, sz) * 0.25f * Mathf.Rad2Deg;
                if (Mathf.Abs(Mathf.DeltaAngle(yaw, m_Yaw)) > 2f) { m_Yaw = yaw; changed = true; }
            }
            Quaternion rot = Quaternion.Euler(0f, m_Yaw, 0f);
            Quaternion inv = Quaternion.Inverse(rot);

            // ---- distancia a cada pared, con los puntos cuya normal apunta hacia dentro desde ese lado
            var sides = new List<float>[4] { new List<float>(), new List<float>(), new List<float>(), new List<float>() };
            for (int i = 0; i < m_Count; i++)
            {
                var s = m_Points[i];
                if (Mathf.Abs(s.n.y) > 0.3f) continue;
                float h = s.p.y - m_FloorY;
                if (h < 0.9f || h > 2.3f) continue;
                Vector3 lp = inv * (s.p - m_Center);
                Vector3 ln = inv * s.n;
                if (ln.x < -0.8f) sides[0].Add(lp.x);      // pared en +X (normal hacia -X)
                else if (ln.x > 0.8f) sides[1].Add(-lp.x); // pared en -X
                else if (ln.z < -0.8f) sides[2].Add(lp.z); // pared en +Z
                else if (ln.z > 0.8f) sides[3].Add(-lp.z); // pared en -Z
            }
            int measured = 0;
            for (int k = 0; k < 4; k++)
            {
                if (sides[k].Count < 8) continue;
                measured++;
                sides[k].Sort();
                // Percentil alto: lo más lejano es la pared; lo cercano pueden ser muebles altos o personas
                float d = Mathf.Clamp(sides[k][Mathf.FloorToInt(sides[k].Count * 0.75f)], 0.8f, 8f);
                if (Mathf.Abs(d - m_WallDist[k]) > 0.05f) { m_WallDist[k] = d; changed = true; }
            }
            MeasuredWalls = measured;

            if (changed) LayoutRoom(rot);
            // Los muebles cambian la NavMesh: como mucho cada 3 s
            if (Time.time >= m_NextFurniture)
            {
                m_NextFurniture = Time.time + 3f;
                SolveFurniture(rot, inv);
            }
        }

        void LayoutRoom(Quaternion rot)
        {
            m_Frame.SetPositionAndRotation(new Vector3(m_Center.x, m_FloorY, m_Center.z), rot);
            float px = m_WallDist[0], nx = m_WallDist[1], pz = m_WallDist[2], nz = m_WallDist[3];
            float cx = (px - nx) * 0.5f, cz = (pz - nz) * 0.5f;
            float w = px + nx, d = pz + nz;

            Place(m_Floor, new Vector3(cx, 0f, cz), Quaternion.identity, new Vector2(w, d));
            Place(m_Ceiling, new Vector3(cx, Height, cz), Quaternion.Euler(180f, 0f, 0f), new Vector2(w, d));
            Place(m_Walls[0], new Vector3(px, Height / 2f, cz), WallRot(Vector3.left), new Vector2(d, Height));
            Place(m_Walls[1], new Vector3(-nx, Height / 2f, cz), WallRot(Vector3.right), new Vector2(d, Height));
            Place(m_Walls[2], new Vector3(cx, Height / 2f, pz), WallRot(Vector3.back), new Vector2(w, Height));
            Place(m_Walls[3], new Vector3(cx, Height / 2f, -nz), WallRot(Vector3.forward), new Vector2(w, Height));
            // Puerta provisional en la pared de enfrente (con la profundidad no se sabe dónde está la real)
            Place(m_Door, new Vector3(cx + Mathf.Min(1.2f, w * 0.3f), 1.0f, pz - 0.02f), WallRot(Vector3.back), new Vector2(0.9f, 2.0f));
        }

        static void Place(SceneSurface s, Vector3 localPos, Quaternion localRot, Vector2 size)
        {
            s.transform.localPosition = localPos;
            s.transform.localRotation = localRot;
            var col = s.GetComponent<BoxCollider>();
            if (col != null) col.size = new Vector3(size.x, 0.02f, size.y);
            s.Configure(s.Type, SceneSurface.Shape.Plane, new Vector3(size.x, size.y, 0f), Vector3.zero);
            RoomModel.NotifySurfaceChanged(s); // también cuando solo se mueve
        }

        // ---- muebles: cimas horizontales agrupadas en una rejilla
        void SolveFurniture(Quaternion rot, Quaternion inv)
        {
            var top = new Dictionary<Vector2Int, float>();
            var hits = new Dictionary<Vector2Int, int>();
            for (int i = 0; i < m_Count; i++)
            {
                var s = m_Points[i];
                if (s.n.y < 0.85f) continue;
                float h = s.p.y - m_FloorY;
                if (h < 0.25f || h > 1.3f) continue;
                Vector3 lp = inv * (s.p - m_Center);
                var c = new Vector2Int(Mathf.FloorToInt(lp.x / Cell), Mathf.FloorToInt(lp.z / Cell));
                top[c] = top.TryGetValue(c, out float t) ? Mathf.Max(t, h) : h;
                hits[c] = hits.TryGetValue(c, out int k) ? k + 1 : 1;
            }

            // Agrupar celdas vecinas de altura parecida (con al menos 2 impactos cada una)
            var seen = new HashSet<Vector2Int>();
            var boxes = new List<(Vector2 min, Vector2 max, float h)>();
            foreach (var kv in top)
            {
                if (seen.Contains(kv.Key) || hits[kv.Key] < 2) continue;
                var stack = new Stack<Vector2Int>();
                stack.Push(kv.Key); seen.Add(kv.Key);
                Vector2 min = new Vector2(kv.Key.x, kv.Key.y), max = min;
                float hSum = 0f; int n = 0;
                while (stack.Count > 0)
                {
                    var c = stack.Pop();
                    hSum += top[c]; n++;
                    min = Vector2.Min(min, new Vector2(c.x, c.y));
                    max = Vector2.Max(max, new Vector2(c.x, c.y));
                    for (int dx = -1; dx <= 1; dx++)
                        for (int dz = -1; dz <= 1; dz++)
                        {
                            var nb = new Vector2Int(c.x + dx, c.y + dz);
                            if (seen.Contains(nb) || !top.TryGetValue(nb, out float nh) || hits[nb] < 2) continue;
                            if (Mathf.Abs(nh - top[c]) > 0.12f) continue;
                            seen.Add(nb); stack.Push(nb);
                        }
                }
                if (n < 3) continue;                              // menos de ~0,12 m²: ruido
                boxes.Add((min * Cell, (max + Vector2.one) * Cell, hSum / n));
            }

            // Solo se rehace si ha cambiado algo de verdad (cada cambio recalcula la NavMesh)
            var key = new System.Text.StringBuilder();
            foreach (var b in boxes) key.Append($"{b.min.x:0.0},{b.min.y:0.0},{b.max.x:0.0},{b.max.y:0.0},{b.h:0.0};");
            if (key.ToString() == m_FurnitureKey) return;
            m_FurnitureKey = key.ToString();

            foreach (var go in m_Furniture) Destroy(go);
            m_Furniture.Clear();
            int layer = LayerMask.NameToLayer(Layers.Furniture);
            foreach (var b in boxes)
            {
                Vector2 size2 = b.max - b.min, mid = (b.min + b.max) * 0.5f;
                var size = new Vector3(size2.x, b.h, size2.y);
                var go = new GameObject("Mueble");
                go.transform.SetParent(m_Room.transform, false);
                go.transform.SetPositionAndRotation(
                    m_Center + rot * new Vector3(mid.x, 0f, mid.y) + Vector3.up * (m_FloorY + b.h * 0.5f), rot);
                if (layer >= 0) go.layer = layer;
                go.AddComponent<BoxCollider>().size = size;
                var type = b.h < 0.55f ? SurfaceType.Seat : b.h < 0.95f ? SurfaceType.Table : SurfaceType.Storage;
                go.AddComponent<SceneSurface>().Configure(type, SceneSurface.Shape.Box, size, Vector3.zero);
                m_Furniture.Add(go);
            }
            FurnitureFound = m_Furniture.Count;
        }

        // ================================================================ sala provisional

        void Build()
        {
            var cam = Camera.main;
            Vector3 c = cam != null ? cam.transform.position : Vector3.zero;
            Vector3 fwd = cam != null ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up) : Vector3.forward;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            m_Yaw = Quaternion.LookRotation(fwd.normalized, Vector3.up).eulerAngles.y;
            m_Center = new Vector3(c.x, 0f, c.z);
            // XR Origin en modo suelo: y = 0 es el suelo real y la cabeza está a ~1,6 m. Si el casco no da el suelo
            // (la cabeza sale cerca de y = 0), se supone 1,6 m por debajo de los ojos hasta medirlo.
            m_FloorY = c.y > 1.0f ? 0f : c.y - 1.6f;

            m_Room = new GameObject("FallbackRoomGeometry");
            m_Room.transform.SetParent(transform, false);
            m_Frame = new GameObject("Frame").transform;
            m_Frame.SetParent(m_Room.transform, false);

            m_Floor = MakePlane("Floor", SurfaceType.Floor, true);
            m_Ceiling = MakePlane("Ceiling", SurfaceType.Ceiling, true);
            m_Walls[0] = MakePlane("Wall_PosX", SurfaceType.Wall, true);
            m_Walls[1] = MakePlane("Wall_NegX", SurfaceType.Wall, true);
            m_Walls[2] = MakePlane("Wall_PosZ", SurfaceType.Wall, true);
            m_Walls[3] = MakePlane("Wall_NegZ", SurfaceType.Wall, true);
            m_Door = MakePlane("Door", SurfaceType.Door, false);
            LayoutRoom(Quaternion.Euler(0f, m_Yaw, 0f));

            // Los gestores de la sala de Meta reintentan sin parar cuando el casco les niega la sala (miles de
            // errores por segundo en el registro): se apagan, la sala la da ahora el sensor de profundidad
            SetMetaManagers(false);

            IsActive = true;
            Debug.Log("[SGI] Sala medida con el sensor: las gafas no han compartido la sala; se escanea con la profundidad.");
        }

        // Plano: +Y local = normal hacia dentro, X = ancho, Z = alto (como AR Foundation y la sala del editor)
        static Quaternion WallRot(Vector3 normal) => Quaternion.LookRotation(Vector3.up, normal);

        SceneSurface MakePlane(string name, SurfaceType type, bool solid)
        {
            var go = new GameObject(name);
            go.transform.SetParent(m_Frame, false);
            int layer = LayerMask.NameToLayer(Layers.SceneMesh);
            if (layer >= 0) go.layer = layer;
            if (solid)
            {
                // Colisión fina para los disparos, las manchas y la NavMesh (no se ve)
                var col = go.AddComponent<BoxCollider>();
                col.center = new Vector3(0f, -0.01f, 0f);
            }
            var s = go.AddComponent<SceneSurface>();
            s.Configure(type, SceneSurface.Shape.Plane, new Vector3(1f, 1f, 0f), Vector3.zero);
            return s;
        }
    }
}
