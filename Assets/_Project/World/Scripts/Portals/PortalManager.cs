using System.Collections.Generic;
using SGI.Player;
using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// A3 + A4 + A5 · Puertas, portales y avisos.
    /// - A3: calcula los puntos de aparición en la sala real: la puerta (entrada principal) y puntos repartidos
    ///   por las paredes, descartando los que tienen un mueble delante o quedan fuera de la NavMesh.
    ///   Con el modo "Colocar portales" del menú se añaden puntos a mano con un pellizco sobre una pared.
    /// - A4: mantiene activos GameSettings.activePortals portales (más la puerta si doorActive) y hace salir
    ///   a los zombis de ellos. CloseAll(segundos) los cierra (lo llama el ataque definitivo de B).
    /// - A5: antes de cada zombi, el portal avisa durante warningTime segundos (grieta, luz, sonido 3D) y
    ///   lanza GameEvents.PortalOpening para las flechas del HUD.
    /// Si la sala no tiene paredes detectadas, los zombis aparecen delante del jugador levantándose del suelo.
    /// </summary>
    public class PortalManager : MonoBehaviour
    {
        public static PortalManager Instance { get; private set; }

        /// <summary>Modo "Colocar portales": un pellizco con la mano derecha sobre una pared añade un portal.</summary>
        public static bool PlacementMode { get; set; }

        [SerializeField] Material swirlMaterial;
        [SerializeField] Material crackMaterial;
        [Header("Aviso y salida")]
        [SerializeField] float warningTime = 3f;
        [Tooltip("Distancia que anda el zombi al salir (empieza detrás de la pared).")]
        [SerializeField] float emergeDistance = 0.95f;
        [SerializeField] float insideOffset = 0.55f;
        [Header("Puntos de aparición (A3)")]
        [SerializeField] float wallSpacing = 1.3f;
        [SerializeField] float wallMargin = 0.6f;
        [SerializeField] float doorWindowClearance = 1.0f;
        [SerializeField] float portalWidth = 0.85f;
        [Tooltip("Segundos que los portales quedan cerrados con el ataque definitivo.")]
        [SerializeField] float ultimateCloseSeconds = 5f;

        readonly List<SpawnPoint> m_Candidates = new List<SpawnPoint>();
        readonly List<SpawnPoint> m_Manual = new List<SpawnPoint>();
        readonly List<Portal> m_Portals = new List<Portal>();
        int m_ActiveCount;
        float m_ClosedUntil;
        int m_ActiveOverride = -1;
        Texture2D m_SwirlTex, m_CrackTex;
        bool m_WasPinching;
        Transform m_Preview;

        public IReadOnlyList<SpawnPoint> Candidates => m_Candidates;
        public int ManualCount => m_Manual.Count;
        public int ActivePortalCount => m_ActiveCount;
        public bool HasDoor { get; private set; }
        public bool IsClosed => Time.time < m_ClosedUntil;
        public int PendingCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < m_ActiveCount; i++) if (m_Portals[i].Current == Portal.State.Warning) n++;
                if (m_FallbackPortal != null && m_FallbackPortal.Current == Portal.State.Warning) n++;
                return n;
            }
        }
        public IEnumerable<Portal> ActivePortals
        {
            get { for (int i = 0; i < m_ActiveCount; i++) yield return m_Portals[i]; }
        }

        void Awake()
        {
            Instance = this;
            m_SwirlTex = PortalTextures.Swirl();
            m_CrackTex = PortalTextures.Crack();
        }

        void OnEnable()
        {
            RoomNavMesh.Built += Rebuild;
            GameSettings.Instance.Changed += SyncActive;
            GameEvents.UltimateTriggered += OnUltimate;
        }

        void OnDisable()
        {
            RoomNavMesh.Built -= Rebuild;
            GameSettings.Instance.Changed -= SyncActive;
            GameEvents.UltimateTriggered -= OnUltimate;
            PlacementMode = false;
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        void Start() => Rebuild();

        void OnUltimate(Vector3 center, float radius) => CloseAll(ultimateCloseSeconds);

        // ================================================================ A3 · puntos de aparición

        /// <summary>Recalcula los puntos de aparición con la sala actual (se llama al terminar la NavMesh).</summary>
        public void Rebuild()
        {
            m_Candidates.Clear();
            HasDoor = false;
            if (!RoomModel.HasData || (!RoomModel.IsEditorRoom && !RoomNavMesh.CanPlay)) { SyncActive(); return; }
            float floorY = RoomModel.FloorY;

            var door = RoomModel.MainDoor();
            Vector3? doorPos = null;
            if (door != null)
            {
                var c = door.Center;
                var p = new SpawnPoint(new Vector3(c.x, floorY, c.z), Inward(c, door.Normal), true, false);
                if (IsClear(p, 0.5f)) { m_Candidates.Add(p); HasDoor = true; }
                doorPos = p.position;
            }

            var windows = new List<Vector3>();
            foreach (var w in RoomModel.Of(SurfaceType.Window)) windows.Add(w.Center);

            foreach (var wall in RoomModel.Of(SurfaceType.Wall))
            {
                Vector3 n = wall.Normal; n.y = 0f;
                if (n.sqrMagnitude < 0.5f) continue;            // no es vertical
                Vector3 axis = wall.Right;
                float wallWidth = wall.Size.x;
                if (Mathf.Abs(axis.y) > 0.5f) { axis = wall.Forward; wallWidth = wall.Size.y; }
                axis.y = 0f;
                if (axis.sqrMagnitude < 0.01f) continue;
                axis.Normalize();
                float half = wallWidth * 0.5f - wallMargin;
                if (half < 0f) continue;
                int count = Mathf.Max(1, Mathf.FloorToInt(half * 2f / wallSpacing) + 1);
                for (int i = 0; i < count; i++)
                {
                    float t = count == 1 ? 0f : Mathf.Lerp(-half, half, i / (float)(count - 1));
                    Vector3 pos = wall.Center + axis * t;
                    pos.y = floorY;
                    if (doorPos.HasValue && Flat(pos - doorPos.Value).magnitude < doorWindowClearance) continue;
                    bool nearWindow = false;
                    foreach (var wc in windows) if (Flat(pos - wc).magnitude < doorWindowClearance) nearWindow = true;
                    if (nearWindow) continue;
                    var sp = new SpawnPoint(pos, Inward(pos, n), false, false);
                    if (IsClear(sp, 0.4f)) m_Candidates.Add(sp);
                }
            }
            SyncActive();
        }

        /// <summary>El zombi cabe delante: no hay muebles y (si ya hay NavMesh) se puede llegar andando.</summary>
        Vector3 Inward(Vector3 pos, Vector3 normal)
        {
            normal.y = 0f;
            normal.Normalize();
            foreach (var floor in RoomModel.Of(SurfaceType.Floor))
                if (Vector3.Dot(normal, floor.Center - pos) < 0f) return -normal;
            return normal;
        }

        bool IsClear(SpawnPoint p, float navTolerance)
        {
            if (!RoomModel.IsEditorRoom && !RoomNavMesh.CanPlay) return false;
            if (RoomNavMesh.IsReady)
            {
                float tol = RoomModel.IsEditorRoom ? navTolerance : Mathf.Max(navTolerance, 1.2f);
                if (!RoomNavMesh.TrySample(p.position + p.normal * (insideOffset + 0.4f), tol, out var nav))
                    return false;
                if (!RoomModel.IsEditorRoom && !HasPathToPlayer(nav))
                    return false;
                return true;
            }
            int furniture = 1 << Mathf.Max(0, Layers.Index(Layers.Furniture));
            Vector3 front = p.position + p.normal * 0.55f + Vector3.up * 0.75f;
            var rot = Quaternion.LookRotation(p.normal, Vector3.up);
            if (Physics.CheckBox(front, new Vector3(0.35f, 0.65f, 0.4f), rot, furniture, QueryTriggerInteraction.Ignore))
                return false;
            return true;
        }

        static bool HasPathToPlayer(Vector3 from)
        {
            var head = PlayerRef.Head != null ? PlayerRef.Head : (Camera.main != null ? Camera.main.transform : null);
            if (head == null) return true;
            Vector3 goal = new Vector3(head.position.x, RoomModel.FloorY, head.position.z);
            if (!RoomNavMesh.TrySample(goal, 1.5f, out var target)) return true;
            var path = new UnityEngine.AI.NavMeshPath();
            return UnityEngine.AI.NavMesh.CalculatePath(from, target, UnityEngine.AI.NavMesh.AllAreas, path)
                && path.status == UnityEngine.AI.NavMeshPathStatus.PathComplete;
        }

        // ================================================================ A4 · portales activos

        /// <summary>El director de oleadas (B8) puede pedir más portales según la dificultad (-1 = ajustes).</summary>
        public void SetActiveOverride(int count)
        {
            m_ActiveOverride = count;
            SyncActive();
        }

        void SyncActive()
        {
            var s = GameSettings.Instance;
            int wanted = Mathf.Clamp(m_ActiveOverride > 0 ? m_ActiveOverride : s.activePortals, 1, 6);

            var chosen = new List<SpawnPoint>();
            if (s.doorActive)
                foreach (var c in m_Candidates) if (c.isDoor) { chosen.Add(c); break; }

            // Primero los colocados a mano; después, paredes lo más separadas posible entre sí.
            int walls = 0;
            foreach (var m in m_Manual) { if (walls >= wanted) break; chosen.Add(m); walls++; }
            var pool = new List<SpawnPoint>();
            foreach (var c in m_Candidates) if (!c.isDoor) pool.Add(c);
            while (walls < wanted && pool.Count > 0)
            {
                int best = 0; float bestD = -1f;
                for (int i = 0; i < pool.Count; i++)
                {
                    float d = float.MaxValue;
                    foreach (var c in chosen) d = Mathf.Min(d, Flat(pool[i].position - c.position).sqrMagnitude);
                    if (chosen.Count == 0) d = Flat(pool[i].position - PlayerPos()).sqrMagnitude; // empezar por el más lejano
                    if (d > bestD) { bestD = d; best = i; }
                }
                chosen.Add(pool[best]);
                pool.RemoveAt(best);
                walls++;
            }

            // Reutilizar los objetos Portal
            while (m_Portals.Count < chosen.Count) m_Portals.Add(CreatePortal(chosen[m_Portals.Count]));
            for (int i = 0; i < m_Portals.Count; i++)
            {
                bool active = i < chosen.Count;
                if (active)
                {
                    if (!m_Portals[i].IsBusy) m_Portals[i].SetPoint(chosen[i]);
                }
                else m_Portals[i].ForceClose();
            }
            m_ActiveCount = chosen.Count;
            if (RoomModel.HasData) Debug.Log($"[SGI] Portales: candidatos={m_Candidates.Count}, activos={m_ActiveCount}");
        }

        Portal CreatePortal(SpawnPoint p)
        {
            var go = new GameObject(p.isDoor ? "Portal_Puerta" : "Portal");
            go.transform.SetParent(transform, false);
            var portal = go.AddComponent<Portal>();
            float height = Mathf.Clamp(ZombieSizing.ComputeHeight() * 1.25f, 1.3f, 2.0f);
            portal.Init(p, p.isDoor ? 0.95f : portalWidth, height, swirlMaterial, crackMaterial, m_SwirlTex, m_CrackTex);
            return portal;
        }

        // ================================================================ aparición de zombis

        /// <summary>
        /// Pide un zombi: un portal libre avisa durante unos segundos y después sale el zombi.
        /// Devuelve false si los portales están cerrados, si no hay ninguno libre o si se llegaría al máximo.
        /// maxAlive &lt;= 0: GameSettings.maxZombies.
        /// </summary>
        public static bool RequestSpawn(int maxAlive = 0) => Instance != null && Instance.RequestInternal(maxAlive);

        bool RequestInternal(int maxAlive)
        {
            if (IsClosed || ZombieSpawner.Instance == null || (!RoomModel.IsEditorRoom && !RoomNavMesh.CanPlay)) return false;
            int max = PerformanceMonitor.CapZombies(maxAlive > 0 ? maxAlive : GameSettings.Instance.maxZombies);
            if (ZombieSpawner.Instance.ActiveCount + PendingCount >= max) return false;

            if (m_ActiveCount == 0) return SpawnFallback(max);

            // Un portal libre al azar
            int start = Random.Range(0, m_ActiveCount);
            for (int k = 0; k < m_ActiveCount; k++)
            {
                var p = m_Portals[(start + k) % m_ActiveCount];
                if (p.IsBusy) continue;
                int maxForThis = max;
                if (!p.BeginWarning(warningTime, portal => OnPortalOpened(portal, maxForThis))) continue;
                GameEvents.RaisePortalOpening(p.Center);
                return true;
            }
            return false;
        }

        void OnPortalOpened(Portal p, int max)
        {
            var sp = p.Point;
            if (!RoomModel.IsEditorRoom)
            {
                if (!RoomNavMesh.CanPlay) return;
                Vector3 entry = sp.position + sp.normal * (insideOffset + 0.4f);
                if (RoomNavMesh.TrySample(entry, 1.2f, out var nav)) ZombieSpawner.Spawn(nav);
                return;
            }
            Vector3 inside = sp.position - sp.normal * insideOffset;
            ZombieSpawner.SpawnEmerging(inside, sp.normal, sp.ClipPlane, emergeDistance + insideOffset * 0.5f, max);
        }

        Portal m_FallbackPortal;

        /// <summary>Sala sin paredes libres: abre un portal en un punto caminable al azar (preferiblemente lejos).</summary>
        bool SpawnFallback(int max)
        {
            if (ZombieSpawner.Instance.ActiveCount >= max) return false;
            var head = PlayerRef.Head != null ? PlayerRef.Head : (Camera.main != null ? Camera.main.transform : null);
            if (head == null) return false;
            Vector3 fwd = Flat(head.forward).normalized;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            float[] dists = { 6.0f, 4.8f, 3.8f, 2.8f, 2.0f };
            var farSpots = new List<Vector3>();
            Vector3 fallbackSpot = default;
            float bestDistSq = -1f;
            for (int attempt = 0; attempt < 20; attempt++)
            {
                float angle = Random.Range(-180f, 180f);
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * fwd;
                Vector3 pos = head.position + dir * dists[attempt % dists.Length];
                if (RoomNavMesh.TrySample(new Vector3(pos.x, RoomModel.FloorY, pos.z), 1.5f, out Vector3 nav))
                {
                    if (!RoomModel.IsEditorRoom && !HasPathToPlayer(nav)) continue;
                    float dSq = Flat(nav - head.position).sqrMagnitude;
                    if (dSq >= 2.2f * 2.2f) farSpots.Add(nav);
                    if (dSq > bestDistSq) { bestDistSq = dSq; fallbackSpot = nav; }
                }
                else if (RoomModel.IsEditorRoom && bestDistSq < 0f)
                {
                    fallbackSpot = pos;
                    bestDistSq = Flat(pos - head.position).sqrMagnitude;
                }
            }
            if (bestDistSq < 0f) return false;
            Vector3 chosen = farSpots.Count > 0 ? farSpots[Random.Range(0, farSpots.Count)] : fallbackSpot;
            Vector3 toPlayer = Flat(head.position - chosen);
            var sp = new SpawnPoint(chosen, toPlayer.sqrMagnitude > 0.01f ? toPlayer : Vector3.forward, false, false);
            if (m_FallbackPortal == null) m_FallbackPortal = CreatePortal(sp);
            else if (m_FallbackPortal.IsBusy) return false;
            else m_FallbackPortal.SetPoint(sp);
            if (!m_FallbackPortal.BeginWarning(warningTime, _ => ZombieSpawner.Spawn(chosen))) return false;
            GameEvents.RaisePortalOpening(m_FallbackPortal.Center);
            return true;
        }

        /// <summary>Cierra los portales que estaban avisando sin que salga su zombi (al parar la partida).</summary>
        public static void CancelPending()
        {
            if (Instance == null) return;
            foreach (var p in Instance.m_Portals) p.ForceClose();
            if (Instance.m_FallbackPortal != null) Instance.m_FallbackPortal.ForceClose();
        }

        /// <summary>Cierra todos los portales durante unos segundos (contrato con B: ataque definitivo).</summary>
        public static void CloseAll(float seconds)
        {
            if (Instance == null) return;
            Instance.m_ClosedUntil = Time.time + seconds;
            foreach (var p in Instance.m_Portals) p.ForceClose();
            if (Instance.m_FallbackPortal != null) Instance.m_FallbackPortal.ForceClose();
        }

        // ================================================================ A3 · portales a mano

        /// <summary>Añade un portal en esa pared (pose.position en la pared, pose.forward hacia dentro de la sala).</summary>
        public static void PlacePortal(Pose pose)
        {
            if (Instance == null) return;
            var p = pose.position;
            p.y = RoomModel.HasData ? RoomModel.FloorY : p.y;
            Instance.m_Manual.Insert(0, new SpawnPoint(p, pose.forward, false, true));
            if (Instance.m_Manual.Count > 6) Instance.m_Manual.RemoveAt(Instance.m_Manual.Count - 1);
            Instance.SyncActive();
            ProceduralSfx.Play(ProceduralSfx.Click, pose.position, 0.5f);
        }

        /// <summary>Quita los portales colocados a mano.</summary>
        public static void ClearManual()
        {
            if (Instance == null) return;
            Instance.m_Manual.Clear();
            Instance.SyncActive();
        }

        void Update()
        {
            UpdatePlacement();
        }

        void UpdatePlacement()
        {
            var detector = GestureDetector.Instance;
            bool on = PlacementMode && detector != null && Camera.main != null;
            bool hasTarget = false;
            Pose target = default;

            if (on)
            {
                var r = detector.GetState(HandSide.Right);
                if (r != null && r.isTracked)
                {
                    // Apuntar con la mano: del ojo a la punta del índice
                    Vector3 eye = Camera.main.transform.position;
                    Vector3 dir = (r.indexTip - eye).normalized;
                    int mask = 1 << Mathf.Max(0, Layers.Index(Layers.SceneMesh));
                    if (Physics.Raycast(eye, dir, out RaycastHit hit, 8f, mask, QueryTriggerInteraction.Ignore)
                        && Mathf.Abs(hit.normal.y) < 0.35f)
                    {
                        hasTarget = true;
                        target = new Pose(hit.point, Quaternion.LookRotation(Flat(hit.normal).normalized, Vector3.up));
                    }
                }
                bool pinch = detector.GetPose(HandSide.Right) == HandPose.Pinch;
                if (pinch && !m_WasPinching && hasTarget) PlacePortal(target);
                m_WasPinching = pinch;
            }
            else m_WasPinching = false;

            UpdatePreview(hasTarget, target);
        }

        void UpdatePreview(bool show, Pose pose)
        {
            if (m_Preview == null)
            {
                if (!show) return;
                var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
                go.name = "PortalPreview";
                Destroy(go.GetComponent<Collider>());
                go.transform.SetParent(transform, false);
                var r = go.GetComponent<Renderer>();
                r.sharedMaterial = swirlMaterial;
                var mpb = new MaterialPropertyBlock();
                mpb.SetTexture("_BaseMap", m_SwirlTex);
                mpb.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.5f));
                r.SetPropertyBlock(mpb);
                m_Preview = go.transform;
            }
            m_Preview.gameObject.SetActive(show);
            if (!show) return;
            Vector3 fwd = pose.forward;
            m_Preview.position = pose.position + fwd * 0.02f;
            m_Preview.rotation = Quaternion.LookRotation(-fwd, Vector3.up);
            m_Preview.localScale = new Vector3(0.5f, 0.8f, 1f);
        }

        static Vector3 PlayerPos()
        {
            if (PlayerRef.Head != null) return PlayerRef.Head.position;
            return Camera.main != null ? Camera.main.transform.position : Vector3.zero;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }
    }
}
