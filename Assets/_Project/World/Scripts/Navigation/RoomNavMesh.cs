using System;
using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;
using UnityEngine.AI;

namespace SGI.World
{
    /// <summary>
    /// A7 · Rutas por la sala real. Genera una NavMesh en tiempo real con los colisionadores de la sala
    /// (suelo, paredes, cajas de muebles y malla) y la rehace cuando la sala cambia (con un pequeño retraso,
    /// porque en las gafas los planos y la malla llegan poco a poco).
    /// El radio del agente separa a los zombis de paredes y muebles; la altura impide que pasen por debajo
    /// de las mesas (eso será el reptante, A8/A9).
    /// </summary>
    public class RoomNavMesh : MonoBehaviour
    {
        public static RoomNavMesh Instance { get; private set; }
        /// <summary>Hay NavMesh lista para calcular rutas.</summary>
        public static bool IsReady { get; private set; }
        /// <summary>Área caminable de la última construcción (m²); -1 si aún no ha terminado ninguna.</summary>
        public static float LastWalkable { get; private set; } = -1f;
        public static bool CanPlay => IsReady && (Application.isEditor || RoomModel.HasPlayableLayout);
        /// <summary>Se avisa cada vez que termina una construcción (PortalManager recalcula los puntos).</summary>
        public static event Action Built;

        [Header("Agente (zombi)")]
        [SerializeField] float agentRadius = 0.22f;
        [SerializeField] float agentHeight = 1.3f;
        [SerializeField] float agentClimb = 0.2f;
        [SerializeField] float maxSlope = 35f;
        [Header("Construcción")]
        [Tooltip("Tamaño de celda: más pequeño = más preciso alrededor de los muebles, más lento de generar.")]
        [SerializeField] float voxelSize = 0.05f;
        [SerializeField] float rebuildDelay = 1.5f;

        NavMeshData m_Data;
        NavMeshDataInstance m_Instance;
        AsyncOperation m_Op;
        float m_PendingAt = -1f;
        readonly List<NavMeshBuildSource> m_Sources = new List<NavMeshBuildSource>();
        readonly List<NavMeshBuildMarkup> m_Markups = new List<NavMeshBuildMarkup>();

        public int BuildCount { get; private set; }

        void Awake() => Instance = this;

        void OnEnable()
        {
            RoomModel.SurfaceAdded += OnRoomChanged;
            RoomModel.SurfaceChanged += OnRoomChanged;
            RoomModel.SurfaceRemoved += OnRoomChanged;
            RoomModel.MeshAdded += OnMeshAdded;
            Schedule(0.1f);
        }

        void OnDisable()
        {
            RoomModel.SurfaceAdded -= OnRoomChanged;
            RoomModel.SurfaceChanged -= OnRoomChanged;
            RoomModel.SurfaceRemoved -= OnRoomChanged;
            RoomModel.MeshAdded -= OnMeshAdded;
            if (m_Instance.valid) m_Instance.Remove();
            IsReady = false;
            if (Instance == this) Instance = null;
        }

        void OnRoomChanged(SceneSurface _) => Schedule(rebuildDelay);
        void OnMeshAdded(MeshRenderer _) => Schedule(rebuildDelay);

        /// <summary>Pide reconstruir dentro de unos segundos (varias peticiones seguidas se juntan).</summary>
        public void Schedule(float delay) { m_PendingAt = Time.time + delay; IsReady = false; }

        void Update()
        {
            if (m_Op != null)
            {
                if (!m_Op.isDone) return;
                m_Op = null;
                LastWalkable = WalkableArea();
                IsReady = m_PendingAt < 0f && LastWalkable > 0.1f;
                Debug.Log($"[SGI] NavMesh: ready={IsReady}, floor={RoomModel.FloorArea:0.0} m2, walkable={LastWalkable:0.0} m2");
                BuildCount++;
                Built?.Invoke();
            }
            if (m_PendingAt >= 0f && Time.time >= m_PendingAt)
            {
                m_PendingAt = -1f;
                StartBuild();
            }
        }

        void StartBuild()
        {
            if (!Application.isEditor && !RoomModel.HasPlayableLayout) return;
            Bounds bounds = default;
            bool found = false;
            foreach (var floor in RoomModel.Of(SurfaceType.Floor))
            {
                if (!found) { bounds = floor.WorldBounds; found = true; }
                else bounds.Encapsulate(floor.WorldBounds);
            }
            if (!found) return;
            bounds.Expand(new Vector3(0.1f, 4f, 0.1f));

            // Solo la sala: ni zombis, ni jugador, ni efectos.
            int mask = 0;
            foreach (var n in new[] { Layers.SceneMesh, Layers.Furniture })
            {
                int i = LayerMask.NameToLayer(n);
                if (i >= 0) mask |= 1 << i;
            }
            m_Sources.Clear();
            NavMeshBuilder.CollectSources(bounds, mask, NavMeshCollectGeometry.PhysicsColliders, 0, m_Markups, m_Sources);
            // Prevent walking on top of furniture; project its full footprint down to the floor.
            foreach (var s in RoomModel.Surfaces)
            {
                if (s == null || !s.Type.IsFurniture()) continue;
                if (s.Kind == SceneSurface.Shape.Plane && s.Type == SurfaceType.Other) continue;
                var b = s.WorldBounds;
                if (b.size.x < 0.02f || b.size.z < 0.02f) continue;
                float height = Mathf.Max(0.1f, b.max.y - RoomModel.FloorY + 0.1f);
                var center = new Vector3(b.center.x, RoomModel.FloorY + height * 0.5f, b.center.z);
                m_Sources.Add(new NavMeshBuildSource {
                    shape = NavMeshBuildSourceShape.ModifierBox, area = 1,
                    transform = Matrix4x4.TRS(center, Quaternion.identity, Vector3.one),
                    size = new Vector3(b.size.x, height, b.size.z)
                });
            }

            var settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = agentRadius;
            settings.agentHeight = agentHeight;
            settings.agentClimb = agentClimb;
            settings.agentSlope = maxSlope;
            settings.overrideVoxelSize = true;
            settings.voxelSize = voxelSize;
            settings.minRegionArea = 0.25f;

            if (m_Data == null)
            {
                m_Data = new NavMeshData(settings.agentTypeID) { name = "RoomNavMesh" };
                m_Instance = NavMesh.AddNavMeshData(m_Data);
            }
            m_Op = NavMeshBuilder.UpdateNavMeshDataAsync(m_Data, settings, m_Sources, bounds);
        }

        // ---------------------------------------------------------------- consultas

        /// <summary>Punto de la NavMesh más cercano (en el suelo de la sala).</summary>
        public static bool TrySample(Vector3 p, float maxDistance, out Vector3 result)
        {
            result = p;
            if (!IsReady) return false;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, maxDistance, NavMesh.AllAreas) && Mathf.Abs(hit.position.y - RoomModel.FloorY) < 0.15f && InsideFloor(hit.position))
            {
                result = hit.position;
                return true;
            }
            return false;
        }

        /// <summary>Área total caminable (m²), para la depuración y las pruebas.</summary>
        static bool InsideFloor(Vector3 point)
        {
            if (Application.isEditor) return true;
            foreach (var f in RoomModel.Of(SurfaceType.Floor))
            {
                var plane = f.GetComponent<UnityEngine.XR.ARFoundation.ARPlane>();
                if (plane == null)
                {
                    // Suelo medido con el sensor: un rectángulo, sin polígono de Meta
                    if (f.GetComponentInParent<FallbackRoom>() == null) continue;
                    var p = f.transform.InverseTransformPoint(point);
                    if (Mathf.Abs(p.x) <= f.Size.x * 0.5f && Mathf.Abs(p.z) <= f.Size.y * 0.5f) return true;
                    continue;
                }
                var boundary = plane.boundary;
                if (!boundary.IsCreated || boundary.Length < 3) continue;
                var local = plane.transform.InverseTransformPoint(point);
                bool inside = false;
                for (int i = 0, j = boundary.Length - 1; i < boundary.Length; j = i++)
                {
                    var a = boundary[i]; var b = boundary[j];
                    if ((a.y > local.z) != (b.y > local.z) && local.x < (b.x-a.x)*(local.z-a.y)/(b.y-a.y)+a.x) inside = !inside;
                }
                if (inside) return true;
            }
            return false;
        }

        public static bool TryMove(Vector3 from, Vector3 delta, out Vector3 result)
        {
            result = from;
            if (!TrySample(from, 0.15f, out var start))
            {
                // Fuera de la zona caminable (junto a un mueble o una pared, o recién aparecido): solo puede
                // moverse si se acerca a ella; así nunca se queda congelado ni se aleja más
                if (!TrySample(from, 0.8f, out var nearest)) return false;
                Vector3 toMesh = nearest - from; toMesh.y = 0f;
                if (Vector3.Dot(toMesh, new Vector3(delta.x, 0f, delta.z)) <= 0f) return false;
                result = from + new Vector3(delta.x, 0f, delta.z);
                result.y = nearest.y;
                return true;
            }
            var end = start + delta;
            if (!TrySample(end, 0.1f, out var finish)) return false;
            if (NavMesh.Raycast(start, finish, out _, NavMesh.AllAreas)) return false;
            int mask = LayerMask.GetMask(Layers.Furniture, Layers.SceneMesh);
            Vector3 direction = finish - start;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.000001f && Physics.CapsuleCast(start + Vector3.up * 0.35f,
                start + Vector3.up * 1.05f, 0.20f, direction.normalized, direction.magnitude, mask, QueryTriggerInteraction.Ignore)) return false;
            result = finish;
            return true;
        }

        public static float WalkableArea()
        {
            var t = NavMesh.CalculateTriangulation();
            float area = 0f;
            for (int i = 0; i + 2 < t.indices.Length; i += 3)
            {
                Vector3 a = t.vertices[t.indices[i]], b = t.vertices[t.indices[i + 1]], c = t.vertices[t.indices[i + 2]];
                area += Vector3.Cross(b - a, c - a).magnitude * 0.5f;
            }
            return area;
        }
    }

    /// <summary>
    /// A7 · Sigue una ruta de la NavMesh hacia un objetivo que se mueve (el jugador).
    /// Recalcula la ruta cada poco o si el objetivo se ha desplazado. Sin NavMesh, línea recta.
    /// </summary>
    public class NavPathFollower
    {
        NavMeshPath m_Path; // se crea al usarse: Unity no deja crearlo en el constructor de un MonoBehaviour
        readonly Vector3[] m_Corners = new Vector3[32];
        int m_Count, m_Index;
        float m_NextRepath;
        Vector3 m_LastTarget = new Vector3(9999f, 0f, 0f);

        public bool HasPath => m_Count >= 2;
        public int CornerCount => m_Count;

        public void Reset()
        {
            m_Count = 0;
            m_NextRepath = 0f;
            m_LastTarget = new Vector3(9999f, 0f, 0f);
        }

        /// <summary>Dirección horizontal (normalizada) en la que debe andar el zombi.</summary>
        public Vector3 Steer(Vector3 position, Vector3 target)
        {
            if (!RoomNavMesh.IsReady) { Reset(); return Vector3.zero; }

            if (Time.time >= m_NextRepath || (Flat3(target) - Flat3(m_LastTarget)).sqrMagnitude > 0.25f)
                Repath(position, target);

            if (m_Count < 2) return Vector3.zero;

            while (m_Index < m_Count - 1 && Flat3(m_Corners[m_Index] - position).sqrMagnitude < 0.15f * 0.15f)
                m_Index++;
            Vector3 dir = Flat(m_Corners[m_Index] - position);
            return dir;
        }

        void Repath(Vector3 position, Vector3 target)
        {
            m_NextRepath = Time.time + 0.4f;
            m_LastTarget = target;
            m_Count = 0;

            Vector3 goal = new Vector3(target.x, position.y, target.z);
            if (!RoomNavMesh.TrySample(position, 1.0f, out Vector3 from)) return;
            if (!RoomNavMesh.TrySample(goal, 1.5f, out Vector3 to)) return;
            m_Path ??= new NavMeshPath();
            // Ruta parcial: llega lo más cerca posible (antes se quedaba quieto)
            if (!NavMesh.CalculatePath(from, to, NavMesh.AllAreas, m_Path) || m_Path.status == NavMeshPathStatus.PathInvalid) return;

            m_Count = m_Path.GetCornersNonAlloc(m_Corners);
            m_Index = 1;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            float m = v.magnitude;
            return m > 0.0001f ? v / m : Vector3.zero;
        }

        static Vector3 Flat3(Vector3 v) => new Vector3(v.x, 0f, v.z);
    }
}
