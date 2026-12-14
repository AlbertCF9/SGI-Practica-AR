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
    /// Tras unos segundos sin sala crea una sala provisional (8 × 8 m hasta medirla) y, mientras el jugador mira alrededor,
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
        const float DefaultHalf = 4f, Height = 2.8f;
        // El suelo está al menos a esta distancia por debajo de los ojos (sentado ~1,2 m; de pie ~1,6 m).
        // Así una mesa, una silla o una carpeta encima de la mesa nunca se toman por el suelo.
        const float MinEyeAboveFloor = 1.0f, MaxEyeAboveFloor = 2.1f;
        const int RaysPerFrame = 8, ScanRaysPerFrame = 16; // más rayos mientras se escanea en el inicio
        const int MaxPoints = 4000;
        const float Cell = 0.2f;

        public static bool IsActive { get; private set; }
        /// <summary>Paredes medidas de verdad (0–4) y muebles encontrados, para el panel de inicio.</summary>
        public static int MeasuredWalls { get; private set; }
        public static int FurnitureFound { get; private set; }
        public static int PointCount { get; private set; }
        /// <summary>Se ven los puntos medidos (mientras se está en el panel de inicio).</summary>
        public static bool ShowScan { get; set; }
        /// <summary>El suelo ya se ha medido con el sensor (no es una suposición).</summary>
        public static bool FloorMeasured { get; private set; }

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
        readonly bool[] m_WallMeasured = new bool[4];
        readonly LineRenderer[] m_WallLines = new LineRenderer[4];
        LineRenderer m_FloorLine;
        readonly List<LineRenderer> m_FurnitureLines = new List<LineRenderer>();
        Material m_LineMat;
        readonly List<GameObject> m_Furniture = new List<GameObject>();
        Vector3 m_Center;
        float m_FloorY, m_Yaw;
        bool m_TrackedFloor;               // el casco da el suelo real en y = 0
        float m_NextLog;
        string m_FurnitureKey = "";
        float m_NextFurniture;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            IsActive = false; MeasuredWalls = 0; FurnitureFound = 0; PointCount = 0; FloorMeasured = false;
            // Solo en las gafas (el editor ya tiene su sala de prueba). Si la sala de Meta llega, esta no se crea.
            if (!Application.isEditor) new GameObject("FallbackRoom").AddComponent<FallbackRoom>();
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
            UpdateLinesVisibility();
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

            int rays = ShowScan ? ScanRaysPerFrame : RaysPerFrame;
            for (int i = 0; i < rays; i++)
            {
                // Dentro del campo de visión del sensor (la profundidad solo existe donde se mira)
                float yaw = Random.Range(-35f, 35f);
                // La mitad de los rayos van a la parte baja de la vista: sin suelo medido todo lo demás falla
                float pitch = i % 2 == 0 ? Random.Range(15f, 45f) : Random.Range(-30f, 15f); // + = hacia abajo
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
            UpdateScanView();
        }

        // ================================================================ ajuste de la sala

        void Solve()
        {
            if (m_Count < 30) return;
            bool changed = false;

            // ---- suelo: la capa horizontal más baja con bastantes puntos, y siempre bien por debajo de los ojos.
            // Antes se cogía un percentil de todos los puntos horizontales: si se miraban más las mesas que el
            // suelo, el "suelo" quedaba a la altura de la mesa y los zombis andaban por encima del jugador.
            if (FindFloor(out float floor))
            {
                if (!FloorMeasured) changed = true; // primera medida: hay que rehacer las rutas
                FloorMeasured = true;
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
            var seen = new List<float>[4] { new List<float>(), new List<float>(), new List<float>(), new List<float>() };
            for (int i = 0; i < m_Count; i++)
            {
                var s = m_Points[i];
                float h = s.p.y - m_FloorY;
                if (h < 0.1f || h > 2.4f) continue;
                Vector3 lp = inv * (s.p - m_Center);
                if (lp.x > 0f) seen[0].Add(lp.x); else seen[1].Add(-lp.x);
                if (lp.z > 0f) seen[2].Add(lp.z); else seen[3].Add(-lp.z);
            }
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
                if (sides[k].Count < 8)
                {
                    // Pared aún sin ver: se pone justo detrás de lo más lejano que se ha visto por ese lado
                    m_WallMeasured[k] = false;
                    if (seen[k].Count >= 10)
                    {
                        seen[k].Sort();
                        float far = Mathf.Clamp(seen[k][Mathf.FloorToInt(seen[k].Count * 0.95f)] + 0.15f, 1f, 8f);
                        if (Mathf.Abs(far - m_WallDist[k]) > 0.15f) { m_WallDist[k] = far; changed = true; }
                    }
                    continue;
                }
                if (!m_WallMeasured[k]) changed = true;
                m_WallMeasured[k] = true;
                measured++;
                sides[k].Sort();
                // Percentil alto: lo más lejano es la pared; lo cercano pueden ser muebles altos o personas
                float d = Mathf.Clamp(sides[k][Mathf.FloorToInt(sides[k].Count * 0.75f)], 0.8f, 8f);
                if (Mathf.Abs(d - m_WallDist[k]) > 0.05f) { m_WallDist[k] = d; changed = true; }
            }
            MeasuredWalls = measured;

            if (changed) LayoutRoom(rot);

            // Diagnóstico en el registro de las gafas (adb logcat -s Unity) cada 3 s
            if (Time.unscaledTime >= m_NextLog)
            {
                m_NextLog = Time.unscaledTime + 3f;
                var cam = Camera.main;
                float eye = cam != null ? cam.transform.position.y : 0f;
                int up = 0;
                for (int i = 0; i < m_Count; i++) if (m_Points[i].n.y > 0.85f) up++;
                Debug.Log($"[SGI] Sala sensor: ojos y={eye:0.00} suelo y={m_FloorY:0.00} ({(FloorMeasured ? "medido" : "supuesto")}, " +
                          $"origen suelo={m_TrackedFloor}) ojos-suelo={eye - m_FloorY:0.00} m · puntos {m_Count} (horiz {up}) · " +
                          $"paredes {measured}/4 dist +X {m_WallDist[0]:0.0} -X {m_WallDist[1]:0.0} +Z {m_WallDist[2]:0.0} -Z {m_WallDist[3]:0.0} · " +
                          $"muebles {FurnitureFound}");
            }
            // Los muebles cambian la NavMesh: como mucho cada 3 s
            if (Time.time >= m_NextFurniture)
            {
                m_NextFurniture = Time.time + 3f;
                SolveFurniture(rot, inv);
            }
        }

        /// <summary>
        /// Histograma de alturas (5 cm) de los puntos que miran hacia arriba, entre MaxEyeAboveFloor y
        /// MinEyeAboveFloor por debajo de los ojos. El suelo es la franja más baja con suficientes puntos.
        /// Si el casco ya da el suelo (XR Origin en modo suelo, y = 0), solo se acepta una medida cercana.
        /// </summary>
        bool FindFloor(out float floor)
        {
            floor = m_FloorY;
            var cam = Camera.main;
            if (cam == null) return false;
            float eye = cam.transform.position.y;
            float lo = eye - MaxEyeAboveFloor, hi = eye - MinEyeAboveFloor;
            const float Bin = 0.05f;
            int bins = Mathf.CeilToInt((hi - lo) / Bin) + 1;
            var count = new int[bins];
            int total = 0;
            for (int i = 0; i < m_Count; i++)
            {
                var s = m_Points[i];
                if (s.n.y < 0.85f || s.p.y < lo || s.p.y > hi) continue;
                count[Mathf.Clamp(Mathf.FloorToInt((s.p.y - lo) / Bin), 0, bins - 1)]++;
                total++;
            }
            if (total < 12) return false;
            int need = Mathf.Max(6, Mathf.RoundToInt(total * 0.08f));
            for (int b = 0; b < bins; b++)
            {
                // Franja de 15 cm (esta y sus vecinas) para no partir el suelo entre dos casillas
                int n = count[b] + (b + 1 < bins ? count[b + 1] : 0) + (b > 0 ? count[b - 1] : 0);
                if (n < need) continue;
                float sum = 0f; int k = 0;
                float y0 = lo + (b - 1) * Bin, y1 = lo + (b + 2) * Bin;
                for (int i = 0; i < m_Count; i++)
                {
                    var s = m_Points[i];
                    if (s.n.y < 0.85f || s.p.y < y0 || s.p.y > y1) continue;
                    sum += s.p.y; k++;
                }
                if (k == 0) continue;
                floor = sum / k;
                // Con el suelo del casco (y = 0) la medida solo lo afina un poco
                if (m_TrackedFloor && Mathf.Abs(floor) > 0.25f) { floor = 0f; return false; }
                return true;
            }
            return false;
        }

        // ---- puntos medidos, para ver qué parte de la sala falta por mirar
        ParticleSystem m_ScanFx;
        readonly ParticleSystem.Particle[] m_ScanParticles = new ParticleSystem.Particle[MaxPoints];
        float m_NextScanView;

        void UpdateScanView()
        {
            if (!ShowScan)
            {
                if (m_ScanFx != null && m_ScanFx.particleCount > 0) m_ScanFx.Clear();
                return;
            }
            if (Time.unscaledTime < m_NextScanView) return;
            m_NextScanView = Time.unscaledTime + 0.25f;
            if (m_ScanFx == null) m_ScanFx = MakeScanFx();
            for (int i = 0; i < m_Count; i++)
            {
                var s = m_Points[i];
                // Color según lo que es: suelo (verde), muebles (naranja), paredes (azul), resto (gris)
                float h = s.p.y - m_FloorY;
                Color c = s.n.y > 0.85f ? (h < 0.12f ? new Color(0.3f, 1f, 0.4f) : new Color(1f, 0.6f, 0.2f))
                        : Mathf.Abs(s.n.y) < 0.3f && h > 0.9f ? new Color(0.35f, 0.7f, 1f) : new Color(0.75f, 0.75f, 0.75f);
                c.a = 0.75f;
                m_ScanParticles[i].position = s.p + s.n * 0.005f;
                m_ScanParticles[i].startColor = c;
                m_ScanParticles[i].startSize = 0.025f;
                m_ScanParticles[i].startLifetime = 10f;
                m_ScanParticles[i].remainingLifetime = 10f;
            }
            m_ScanFx.SetParticles(m_ScanParticles, m_Count);
        }

        ParticleSystem MakeScanFx()
        {
            var go = new GameObject("ScanPoints");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.maxParticles = MaxPoints;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.startSpeed = 0f;
            main.gravityModifier = 0f;
            var emission = ps.emission;
            emission.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = new Material(Shader.Find("Sprites/Default")); // siempre incluido en la build
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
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
            DrawRoom(px, nx, pz, nz);
        }

        // ================================================================ sala dibujada (solo en el inicio)

        static readonly Color FloorColor = new Color(0.3f, 1f, 0.4f, 0.9f);
        static readonly Color WallColor = new Color(0.35f, 0.7f, 1f, 0.9f);
        static readonly Color GuessColor = new Color(0.7f, 0.7f, 0.7f, 0.3f);
        static readonly Color FurnitureColor = new Color(1f, 0.6f, 0.2f, 0.95f);

        LineRenderer MakeLine(string name, Transform parent, Color color)
        {
            if (m_LineMat == null) m_LineMat = new Material(Shader.Find("Sprites/Default")) { renderQueue = 3050 };
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = m_LineMat;
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.widthMultiplier = 0.01f;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.startColor = lr.endColor = color;
            lr.enabled = ShowScan;
            return lr;
        }

        void SetLoop(LineRenderer lr, Color color, params Vector3[] local)
        {
            lr.startColor = lr.endColor = color;
            lr.positionCount = local.Length;
            for (int i = 0; i < local.Length; i++) lr.SetPosition(i, m_Frame.TransformPoint(local[i]));
        }

        void DrawRoom(float px, float nx, float pz, float nz)
        {
            if (m_FloorLine == null)
            {
                m_FloorLine = MakeLine("FloorOutline", m_Room.transform, FloorColor);
                for (int k = 0; k < 4; k++) m_WallLines[k] = MakeLine("WallOutline" + k, m_Room.transform, WallColor);
            }
            const float y = 0.01f, top = 2.0f;
            SetLoop(m_FloorLine, FloorMeasured ? FloorColor : GuessColor,
                new Vector3(px, y, pz), new Vector3(-nx, y, pz), new Vector3(-nx, y, -nz), new Vector3(px, y, -nz));
            SetLoop(m_WallLines[0], m_WallMeasured[0] ? WallColor : GuessColor,
                new Vector3(px, y, -nz), new Vector3(px, y, pz), new Vector3(px, top, pz), new Vector3(px, top, -nz));
            SetLoop(m_WallLines[1], m_WallMeasured[1] ? WallColor : GuessColor,
                new Vector3(-nx, y, -nz), new Vector3(-nx, y, pz), new Vector3(-nx, top, pz), new Vector3(-nx, top, -nz));
            SetLoop(m_WallLines[2], m_WallMeasured[2] ? WallColor : GuessColor,
                new Vector3(-nx, y, pz), new Vector3(px, y, pz), new Vector3(px, top, pz), new Vector3(-nx, top, pz));
            SetLoop(m_WallLines[3], m_WallMeasured[3] ? WallColor : GuessColor,
                new Vector3(-nx, y, -nz), new Vector3(px, y, -nz), new Vector3(px, top, -nz), new Vector3(-nx, top, -nz));
        }

        bool m_LinesShown;

        void UpdateLinesVisibility()
        {
            if (m_LinesShown == ShowScan) return;
            m_LinesShown = ShowScan;
            if (m_FloorLine != null) m_FloorLine.enabled = ShowScan;
            foreach (var lr in m_WallLines) if (lr != null) lr.enabled = ShowScan;
            foreach (var lr in m_FurnitureLines) if (lr != null) lr.enabled = ShowScan;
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
            m_FurnitureLines.Clear();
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

                // Contorno de la cima y del pie del mueble (se ve en el inicio, mientras se escanea)
                var hx = size2.x * 0.5f; var hz = size2.y * 0.5f; var hy = b.h * 0.5f;
                var topLine = MakeLine("Outline", go.transform, FurnitureColor);
                var footLine = MakeLine("OutlineFoot", go.transform, FurnitureColor);
                var gt = go.transform;
                topLine.positionCount = footLine.positionCount = 4;
                Vector3[] c = { new Vector3(hx, 0f, hz), new Vector3(-hx, 0f, hz), new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz) };
                for (int j = 0; j < 4; j++)
                {
                    topLine.SetPosition(j, gt.TransformPoint(c[j] + Vector3.up * hy));
                    footLine.SetPosition(j, gt.TransformPoint(c[j] - Vector3.up * (hy - 0.01f)));
                }
                m_FurnitureLines.Add(topLine);
                m_FurnitureLines.Add(footLine);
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
            m_TrackedFloor = c.y > 1.0f;
            m_FloorY = m_TrackedFloor ? 0f : c.y - 1.6f;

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
