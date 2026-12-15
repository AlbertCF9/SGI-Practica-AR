using System.Collections.Generic;
using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// CONTRATO con B: ZombieSpawner.Spawn(posición). Crea zombis reutilizando los que ya han muerto
    /// (sin Instantiate/Destroy en plena partida, para cuidar el rendimiento en Quest 3).
    /// Respeta GameSettings.maxZombies. Los portales (A4) y el director de oleadas (B8) lo llamarán.
    /// </summary>
    public class ZombieSpawner : MonoBehaviour
    {
        [SerializeField] Zombie zombiePrefab;
        [SerializeField] int prewarm = 6;

        public static ZombieSpawner Instance { get; private set; }

        readonly List<Zombie> m_All = new List<Zombie>();
        readonly Stack<Zombie> m_Free = new Stack<Zombie>();

        /// <summary>Zombis vivos o muriendo (los que cuentan para el máximo).</summary>
        public int ActiveCount => m_All.Count - m_Free.Count;
        public IReadOnlyList<Zombie> All => m_All;

        void Awake()
        {
            Instance = this;
            for (int i = 0; i < prewarm && zombiePrefab != null; i++) Create(false);
        }

        void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        /// <summary>Hace aparecer un zombi en esa posición. Devuelve null si se ha llegado al máximo.</summary>
        public static Zombie Spawn(Vector3 position)
        {
            return Instance != null ? Instance.SpawnInternal(position) : null;
        }

        /// <summary>Como Spawn(posición) pero con un tipo concreto (A9) en vez de uno al azar.</summary>
        public static Zombie Spawn(Vector3 position, ZombieTypes type)
        {
            var z = Spawn(position);
            if (z != null) z.SetType(type);
            return z;
        }

        /// <summary>
        /// A13 · Hace aparecer el jefe a cierta distancia delante del jugador (para probarlo sin esperar a la
        /// quinta oleada: menú de la muñeca o Mayús + 5 en el editor). Devuelve null si no cabe.
        /// </summary>
        public static Zombie SpawnBossInFront(float distance = 3f)
        {
            var cam = Camera.main;
            if (cam == null) return null;
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 pos = cam.transform.position + fwd.normalized * distance;
            pos.y = RoomModel.HasData ? RoomModel.FloorY : 0f;
            if (RoomNavMesh.TrySample(pos, 1.5f, out Vector3 nav)) pos = nav;
            var z = Spawn(pos, ZombieTypes.Walker);
            if (z != null) z.MakeBoss();
            return z;
        }

        /// <summary>
        /// A4 · Hace aparecer un zombi que sale de un portal o de la puerta (ver Zombie.ActivateEmerging).
        /// Devuelve null si se ha llegado al máximo (maxAlive &lt;= 0: GameSettings.maxZombies).
        /// </summary>
        public static Zombie SpawnEmerging(Vector3 inside, Vector3 outDir, Vector4 clipPlane, float distance, int maxAlive = 0)
        {
            if (Instance == null) return null;
            if (!RoomModel.IsEditorRoom) return Spawn(inside + outDir * distance);
            int max = PerformanceMonitor.CapZombies(maxAlive > 0 ? maxAlive : GameSettings.Instance.maxZombies);
            if (Instance.ActiveCount >= max) return null;
            var z = Instance.m_Free.Count > 0 ? Instance.m_Free.Pop() : Instance.Create(true);
            if (z == null) return null;
            z.ActivateEmerging(inside, outDir, clipPlane, distance);
            GameEvents.RaiseZombieSpawned(z.gameObject);
            return z;
        }

        /// <summary>Elimina todos los zombis (al reiniciar o al cerrar los portales).</summary>
        public static void KillAll()
        {
            if (Instance == null) return;
            foreach (var z in Instance.m_All)
                if (z != null && z.IsAlive) z.Kill();
        }

        Zombie SpawnInternal(Vector3 position)
        {
            if (ActiveCount >= PerformanceMonitor.CapZombies(GameSettings.Instance.maxZombies)) return null;
            if (!RoomModel.IsEditorRoom)
            {
                if (!RoomNavMesh.CanPlay || !RoomNavMesh.TrySample(position, 0.4f, out var valid)) return null;
                var head = Camera.main;
                if (head == null || !RoomNavMesh.TrySample(new Vector3(head.transform.position.x, RoomModel.FloorY, head.transform.position.z), 1f, out var target)) return null;
                var path = new UnityEngine.AI.NavMeshPath();
                if (!UnityEngine.AI.NavMesh.CalculatePath(valid, target, UnityEngine.AI.NavMesh.AllAreas, path) || path.status != UnityEngine.AI.NavMeshPathStatus.PathComplete) return null;
                position = valid;
            }

            var z = m_Free.Count > 0 ? m_Free.Pop() : Create(true);
            if (z == null) return null;
            z.Activate(position);
            GameEvents.RaiseZombieSpawned(z.gameObject);
            return z;
        }

        Zombie Create(bool inUse)
        {
            if (zombiePrefab == null) return null;
            var z = Instantiate(zombiePrefab, transform);
            z.name = "Zombie";
            z.Finished += OnFinished;
            m_All.Add(z);
            if (!inUse)
            {
                z.gameObject.SetActive(false);
                m_Free.Push(z);
            }
            return z;
        }

        void OnFinished(Zombie z)
        {
            if (z != null && !m_Free.Contains(z)) m_Free.Push(z);
        }
    }
}
