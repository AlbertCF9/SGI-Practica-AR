using SGI.Shared;
using UnityEngine;
using UnityEngine.XR.ARFoundation;

namespace SGI.World
{
    /// <summary>
    /// A1 · Carga la sala real desde las gafas (Meta Space Setup) y la vuelca en RoomModel:
    ///  - ARPlaneManager  → planos con su tipo de superficie (suelo, pared, techo, mesa...), capa SceneMesh.
    ///  - ARBoundingBoxManager → cajas de los muebles, capa Furniture.
    ///  - ARMeshManager   → malla de la sala (colisiones y oclusión), capa SceneMesh.
    /// En el editor (sin gafas) no hace nada: la sala falsa de Sandbox_A ya trae sus SceneSurface.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    public class ARSceneLoader : MonoBehaviour
    {
        [SerializeField] ARPlaneManager planeManager;
        [SerializeField] ARBoundingBoxManager boundingBoxManager;
        [SerializeField] ARMeshManager meshManager;

        [Tooltip("Aviso en pantalla (Debug.Log) cuando se carga o cambia algo de la sala.")]
        [SerializeField] bool verbose = false;

        const string ScenePermission = "com.oculus.permission.USE_SCENE";

        int m_LayerMesh, m_LayerFurniture;
        bool m_WaitingPermission;
        bool m_WasUnfocused;

        void Awake()
        {
            m_LayerMesh = Mathf.Max(0, LayerMask.NameToLayer(Layers.SceneMesh));
            m_LayerFurniture = Mathf.Max(0, LayerMask.NameToLayer(Layers.Furniture));
            // ARMeshManager no puede ir en un prefab (necesita un XR Origin como padre): vive en la escena.
            if (meshManager == null) meshManager = FindFirstObjectByType<ARMeshManager>(FindObjectsInactive.Include);
        }

        void OnEnable()
        {
            if (planeManager != null) planeManager.trackablesChanged.AddListener(OnPlanesChanged);
            if (boundingBoxManager != null) boundingBoxManager.trackablesChanged.AddListener(OnBoxesChanged);
            if (meshManager != null) meshManager.meshesChanged += OnMeshesChanged;
            RequestScenePermission();
#if !(UNITY_ANDROID && !UNITY_EDITOR)
            EnableOcclusionIfSupported();
#endif
        }

        /// <summary>
        /// El AROcclusionManager empieza apagado en la escena. Solo se enciende si hay subsistema de profundidad:
        /// si se enciende sin él, AR Foundation lanza un NullReferenceException al apagarlo (al salir de Play).
        /// En las gafas lo enciende EnableManagers cuando hay permiso de escena.
        /// </summary>
        static void EnableOcclusionIfSupported()
        {
            var occlusion = FindFirstObjectByType<AROcclusionManager>(FindObjectsInactive.Include);
            if (occlusion == null || occlusion.enabled) return;
            var list = new System.Collections.Generic.List<UnityEngine.XR.ARSubsystems.XROcclusionSubsystem>();
            SubsystemManager.GetSubsystems(list);
            if (list.Count > 0) occlusion.enabled = true;
        }

        void OnDisable()
        {
            if (planeManager != null) planeManager.trackablesChanged.RemoveListener(OnPlanesChanged);
            if (boundingBoxManager != null) boundingBoxManager.trackablesChanged.RemoveListener(OnBoxesChanged);
            if (meshManager != null) meshManager.meshesChanged -= OnMeshesChanged;
        }

        /// <summary>
        /// Los planos, las cajas y la malla de Meta solo llegan si la app tiene el permiso de escena. Si se
        /// concede después de arrancar, los gestores ya habían fallado al empezar: se reinician para cargar la sala.
        /// </summary>
        void RequestScenePermission()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission))
            {
                m_WaitingPermission = false;
                EnableManagers(restartRunning: false);
                return;
            }
            m_WaitingPermission = true;
            var occlusion = FindFirstObjectByType<AROcclusionManager>(FindObjectsInactive.Include);
            foreach (Behaviour b in new Behaviour[] { planeManager, boundingBoxManager, meshManager, occlusion })
                if (b != null) b.enabled = false;
            var callbacks = new UnityEngine.Android.PermissionCallbacks();
            callbacks.PermissionGranted += _ =>
            {
                m_WaitingPermission = false;
                EnableManagers(restartRunning: true);
            };
            callbacks.PermissionDenied += _ => Debug.LogWarning("[SGI] Spatial permission denied; game blocked.");
            UnityEngine.Android.Permission.RequestUserPermission(ScenePermission, callbacks);
#endif
        }

        void OnApplicationFocus(bool focus)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!focus) { m_WasUnfocused = true; return; }
            if (!m_WasUnfocused) return;
            m_WasUnfocused = false;
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission)) return;
            if (m_WaitingPermission || !RoomModel.HasRealLayout)
            {
                m_WaitingPermission = false;
                EnableManagers(restartRunning: true);
            }
#endif
        }

        void EnableManagers(bool restartRunning)
        {
            // La oclusión por profundidad también necesita el permiso de escena antes de empezar
            var occlusion = FindFirstObjectByType<AROcclusionManager>(FindObjectsInactive.Include);
            foreach (Behaviour b in new Behaviour[] { planeManager, boundingBoxManager, meshManager, occlusion })
            {
                if (b == null) continue;
                if (restartRunning && b.enabled) b.enabled = false;
                if (!b.enabled) b.enabled = true;
            }
            Debug.Log("[SGI] Permiso de escena concedido: cargando la sala.");
        }

        // ------------------------------------------------------------------ planos

        void OnPlanesChanged(ARTrackablesChangedEventArgs<ARPlane> args)
        {
            foreach (var plane in args.added) ApplyPlane(plane, true);
            foreach (var plane in args.updated) ApplyPlane(plane, false);
        }

        void ApplyPlane(ARPlane plane, bool isAdded)
        {
            if (plane == null) return;
            var surface = plane.GetComponent<SceneSurface>();
            if (surface == null) surface = plane.gameObject.AddComponent<SceneSurface>();

            var type = SurfaceTypeUtil.FromClassification(plane.classifications);
            var size = new Vector3(plane.size.x, plane.size.y, 0f);
            surface.Configure(type, SceneSurface.Shape.Plane, size,
                new Vector3(plane.centerInPlaneSpace.x, 0f, plane.centerInPlaneSpace.y));

            plane.gameObject.layer = m_LayerMesh;
            if (isAdded && (verbose || type == SurfaceType.Floor)) Debug.Log($"[A1] Plano {type} {plane.size.x:0.0}×{plane.size.y:0.0} m");
        }

        // ------------------------------------------------------------------ cajas de muebles

        void OnBoxesChanged(ARTrackablesChangedEventArgs<ARBoundingBox> args)
        {
            foreach (var box in args.added) ApplyBox(box);
            foreach (var box in args.updated) ApplyBox(box);
        }

        void ApplyBox(ARBoundingBox box)
        {
            if (box == null) return;
            var surface = box.GetComponent<SceneSurface>();
            if (surface == null) surface = box.gameObject.AddComponent<SceneSurface>();

            var type = SurfaceTypeUtil.FromClassification(box.classifications);
            surface.Configure(type, SceneSurface.Shape.Box, box.size, Vector3.zero);

            // Collider de caja del tamaño real (el transform no se escala: así los hijos no se deforman).
            var col = box.GetComponent<BoxCollider>();
            if (col == null) col = box.gameObject.AddComponent<BoxCollider>();
            col.size = box.size;
            col.center = Vector3.zero;

            box.gameObject.layer = m_LayerFurniture;
            if (verbose) Debug.Log($"[A1] Caja {type} {box.size.x:0.0}×{box.size.y:0.0}×{box.size.z:0.0} m");
        }

        // ------------------------------------------------------------------ malla de la sala

        void OnMeshesChanged(ARMeshesChangedEventArgs args)
        {
            if (args.added != null)
                foreach (var mf in args.added) ApplyMesh(mf, true);
            if (args.updated != null)
                foreach (var mf in args.updated) ApplyMesh(mf, !RoomNavMesh.IsReady);
            if (args.removed != null)
                foreach (var mf in args.removed)
                    if (mf != null && mf.TryGetComponent(out MeshRenderer r)) { RoomModel.UnregisterMesh(r); if (RoomNavMesh.Instance != null) RoomNavMesh.Instance.Schedule(1.5f); }
        }

        void ApplyMesh(MeshFilter mf, bool scheduleNavMesh)
        {
            if (mf == null) return;
            mf.gameObject.layer = m_LayerMesh;
            if (mf.TryGetComponent(out MeshRenderer r)) RoomModel.RegisterMesh(r);
            if (scheduleNavMesh && RoomNavMesh.Instance != null) RoomNavMesh.Instance.Schedule(1.5f);
        }
    }
}
