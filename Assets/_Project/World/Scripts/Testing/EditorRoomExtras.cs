using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// Más muebles en la sala de prueba del editor (Play con o sin Quest Link), para ver cómo los zombis
    /// rodean los obstáculos o se suben encima: un escritorio y una caja delante, un armario y un banco detrás.
    /// Solo al jugar en el editor; no se crean en las pruebas en modo batch (cuentan los 3 muebles de la escena)
    /// ni en las gafas (allí la sala es la real).
    /// </summary>
    public static class EditorRoomExtras
    {
        const string RoomName = "EditorRoom (se oculta en las gafas)";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (!Application.isEditor || Application.isBatchMode) return;
            var room = GameObject.Find(RoomName);
            if (room == null || room.transform.Find("Extras") != null) return;

            // Mismo material que los muebles de la escena
            Material mat = null;
            var table = room.transform.Find("Table/Solid");
            if (table != null) mat = table.GetComponent<Renderer>().sharedMaterial;

            var root = new GameObject("Extras").transform;
            root.SetParent(room.transform, false);

            // Tamaños y posiciones dejan pasillos de más de 0,45 m (el zombi tiene 0,22 m de radio)
            Box(root, "Desk", SurfaceType.Table, new Vector3(0.2f, 0.375f, 2.6f), 0f, new Vector3(1.2f, 0.75f, 0.6f), mat);
            Box(root, "Crate", SurfaceType.Other, new Vector3(-1.2f, 0.2f, 3.3f), 20f, new Vector3(0.5f, 0.4f, 0.5f), mat);
            Box(root, "Cabinet", SurfaceType.Storage, new Vector3(-2.2f, 0.5f, -0.6f), 0f, new Vector3(0.5f, 1.0f, 0.8f), mat);
            Box(root, "Bench", SurfaceType.Seat, new Vector3(0.9f, 0.225f, -1.0f), 0f, new Vector3(1.2f, 0.45f, 0.4f), mat);
        }

        static void Box(Transform parent, string name, SurfaceType type, Vector3 pos, float yaw, Vector3 size, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetLocalPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
            go.AddComponent<BoxCollider>().size = size;

            var solid = GameObject.CreatePrimitive(PrimitiveType.Cube);
            solid.name = "Solid";
            Object.Destroy(solid.GetComponent<Collider>());
            solid.transform.SetParent(go.transform, false);
            solid.transform.localScale = size;
            if (mat != null) solid.GetComponent<Renderer>().sharedMaterial = mat;

            int layer = LayerMask.NameToLayer(Layers.Furniture);
            if (layer >= 0) { go.layer = layer; solid.layer = layer; }

            // Al final: al registrarse en RoomModel, la NavMesh se rehace con el mueble ya completo
            go.AddComponent<SceneSurface>().Configure(type, SceneSurface.Shape.Box, size, Vector3.zero);
        }
    }
}
