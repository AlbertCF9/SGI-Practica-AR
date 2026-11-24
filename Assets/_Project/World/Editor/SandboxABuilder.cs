using System.IO;
using System.Linq;
using SGI.Player;
using SGI.Shared;
using SGI.World;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Rendering.Universal.ShaderGUI;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR.ARFoundation;

namespace SGI.EditorTools
{
    /// <summary>
    /// Persona A · Crea materiales, prefabs y la escena de pruebas Sandbox_A de la semana 1:
    /// escena real (A1), oclusión híbrida (A2) y zombi base (A6), con una sala falsa para el editor.
    /// Se puede ejecutar varias veces: vuelve a generar todo.
    /// </summary>
    public static class SandboxABuilder
    {
        const string Root = "Assets/_Project/World";
        const string MatDir = Root + "/Materials";
        const string PrefabDir = Root + "/Prefabs";
        const string SceneDir = Root + "/Scenes";
        const string ScenePath = SceneDir + "/Sandbox_A.unity";
        const string PlayerPrefabDir = "Assets/_Project/Player/Prefabs";

        [MenuItem("SGI/A · Montar escena Sandbox_A", priority = 10)]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorUtility.DisplayDialog("SGI · Sandbox_A",
                "Escena creada en " + ScenePath + ".\n\nEn el editor: Z crea un zombi, B le dispara, V muestra la sala, O cambia la oclusión.", "OK");
        }

        /// <summary>Para la línea de comandos: configura el proyecto y monta la escena.</summary>
        public static void RunAllBatch()
        {
            try
            {
                ProjectSetup.Run();
                Build();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            foreach (var d in new[] { MatDir, PrefabDir, SceneDir }) Directory.CreateDirectory(d);

            // ------------------------------------------------------------ materiales
            var occluder = Custom(MatDir + "/M_DepthOccluder.mat", "SGI/DepthOccluder");
            var debugSurface = Unlit(MatDir + "/M_SceneDebug.mat", new Color(1f, 1f, 1f, 0.28f), true);
            var debugMesh = Unlit(MatDir + "/M_SceneMeshDebug.mat", new Color(0.6f, 0.9f, 1f, 0.12f), true);
            // Zombis con SGI/OccludableLit: se ocultan también con la profundidad del sensor (manos, personas).
            var skin = Occludable(MatDir + "/M_ZombieSkin.mat", new Color(0.45f, 0.62f, 0.38f));
            var cloth = Occludable(MatDir + "/M_ZombieCloth.mat", new Color(0.28f, 0.22f, 0.2f));
            var eyes = Occludable(MatDir + "/M_ZombieEyes.mat", Color.black);
            eyes.SetColor("_EmissionColor", new Color(1.6f, 0.15f, 0.05f));
            eyes.SetColor("_RimColor", Color.black);
            var roomSolid = Lit(MatDir + "/M_EditorRoom.mat", new Color(0.35f, 0.35f, 0.38f));
            var roomFurniture = Lit(MatDir + "/M_EditorRoomFurniture.mat", new Color(0.55f, 0.42f, 0.3f));
            // Semana 2 · portales (A4): remolino aditivo y grieta
            var portalSwirl = Unlit(MatDir + "/M_PortalSwirl.mat", Color.white, true);
            portalSwirl.SetFloat("_Blend", 2f); // aditivo
            BaseShaderGUI.SetMaterialKeywords(portalSwirl);
            var portalCrack = Unlit(MatDir + "/M_PortalCrack.mat", new Color(1f, 0.12f, 0.05f, 1f), true);

            // ------------------------------------------------------------ prefabs
            var zombiePrefab = BuildZombiePrefab(skin, cloth, eyes);
            var planePrefab = BuildPlanePrefab(debugSurface);
            var boxPrefab = BuildBoxPrefab(debugSurface);
            var meshPrefab = BuildMeshPrefab(occluder);
            var rigPrefab = BuildWorldRigPrefab(planePrefab, boxPrefab, occluder, debugMesh);
            var systemsPrefab = BuildWorldSystemsPrefab(zombiePrefab, debugSurface, portalSwirl, portalCrack);

            // ------------------------------------------------------------ escena
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var session = new GameObject("AR Session");
            session.AddComponent<ARSession>();
            session.AddComponent<ARInputManager>();

            var originGo = new GameObject("XR Origin");
            var origin = originGo.AddComponent<XROrigin>();
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(offset.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f);
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 100f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<ARCameraManager>();
            var tpd = camGo.AddComponent<TrackedPoseDriver>();
            tpd.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            tpd.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            tpd.trackingStateInput = new InputActionProperty(new InputAction("Tracking State", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType: "Integer"));

            // A2 · oclusión: el sensor de profundidad y su copia a los shaders (modo suave).
            var occlusionManager = camGo.AddComponent<AROcclusionManager>();
            var shaderOcclusion = camGo.AddComponent<ARShaderOcclusion>();
            SetInt(shaderOcclusion, "m_OcclusionShaderMode", (int)AROcclusionShaderMode.SoftOcclusion);
            var preprocess = Shader.Find("Occlusion/Soft/DepthPreprocessing");
            if (preprocess != null) Set(shaderOcclusion, "m_SoftOcclusionPreprocessShader", preprocess);
            else Debug.LogWarning("[SGI] No se encuentra el shader Occlusion/Soft/DepthPreprocessing (oclusión suave).");

            origin.Origin = originGo;
            origin.Camera = cam;
            origin.CameraFloorOffsetObject = offset;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

            // A1/A2 · planos, cajas, malla y control de la oclusión (cuelgan del XR Origin)
            var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            rig.transform.SetParent(originGo.transform, false);

            // ARMeshManager exige tener un XR Origin como padre, así que no puede ir dentro de un prefab
            // (al importarlo se borra solo). Va como objeto de escena; ARSceneLoader lo encuentra al arrancar.
            var meshing = new GameObject("Meshing");
            meshing.transform.SetParent(originGo.transform, false);
            var meshManager = meshing.AddComponent<ARMeshManager>();
            meshManager.meshPrefab = meshPrefab;

            // Jugador, poderes y efectos de B para probar los disparos contra los zombis
            Instantiate(PlayerPrefabDir + "/P_PlayerBody.prefab", camGo.transform);
            Instantiate(PlayerPrefabDir + "/P_PlayerSystems.prefab", null);
            Instantiate(PlayerPrefabDir + "/P_EffectsSystems.prefab", null);

            // Sistemas de A: depuración de la sala, generador de zombis y teclas
            PrefabUtility.InstantiatePrefab(systemsPrefab);

            // Sala falsa solo para el editor (en las gafas se ve la sala real)
            BuildFakeRoom(roomSolid, roomFurniture);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[SGI] Sandbox_A creada en " + ScenePath);
        }

        // ================================================================ prefabs de A

        static Zombie BuildZombiePrefab(Material skin, Material cloth, Material eyes)
        {
            var root = new GameObject("P_Zombie");
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;

            var model = new GameObject("Model");
            model.transform.SetParent(root.transform, false);
            var capsule = model.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.8f, 0f);
            capsule.radius = 0.3f;
            capsule.height = 1.6f;

            var rig = new GameObject("Rig").transform;
            rig.SetParent(model.transform, false);

            // Piernas (pivote en la cadera)
            var legL = Pivot("LegL", rig, new Vector3(-0.1f, 0.8f, 0f));
            var legR = Pivot("LegR", rig, new Vector3(0.1f, 0.8f, 0f));
            Part(PrimitiveType.Capsule, "Mesh", legL, new Vector3(0f, -0.38f, 0f), new Vector3(0.16f, 0.38f, 0.16f), cloth);
            Part(PrimitiveType.Capsule, "Mesh", legR, new Vector3(0f, -0.38f, 0f), new Vector3(0.16f, 0.38f, 0.16f), cloth);

            // Tronco (pivote en la cintura)
            var torso = Pivot("Torso", rig, new Vector3(0f, 0.8f, 0f));
            Part(PrimitiveType.Cube, "Mesh", torso, new Vector3(0f, 0.28f, 0f), new Vector3(0.36f, 0.56f, 0.2f), cloth);

            // Cabeza y brazos cuelgan del tronco
            var head = Pivot("Head", torso, new Vector3(0f, 0.58f, 0f));
            var headMesh = Part(PrimitiveType.Sphere, "Mesh", head, new Vector3(0f, 0.12f, 0f), new Vector3(0.26f, 0.28f, 0.26f), skin);
            // Ojos rojos brillantes (se ven bien sobre el passthrough y dan expresión)
            Part(PrimitiveType.Sphere, "EyeL", head, new Vector3(-0.055f, 0.15f, 0.118f), new Vector3(0.05f, 0.035f, 0.03f), eyes);
            Part(PrimitiveType.Sphere, "EyeR", head, new Vector3(0.055f, 0.15f, 0.118f), new Vector3(0.05f, 0.035f, 0.03f), eyes);
            var armL = Pivot("ArmL", torso, new Vector3(-0.25f, 0.5f, 0f));
            var armR = Pivot("ArmR", torso, new Vector3(0.25f, 0.5f, 0f));
            var armLMesh = Part(PrimitiveType.Capsule, "Mesh", armL, new Vector3(0f, -0.28f, 0f), new Vector3(0.1f, 0.3f, 0.1f), skin);
            var armRMesh = Part(PrimitiveType.Capsule, "Mesh", armR, new Vector3(0f, -0.28f, 0f), new Vector3(0.1f, 0.3f, 0.1f), skin);

            var zombie = root.AddComponent<Zombie>();      // añade también el ZombieAnimator (RequireComponent)
            var anim = root.GetComponent<ZombieAnimator>();
            Set(anim, "rig", rig);
            Set(anim, "torso", torso);
            Set(anim, "head", head);
            Set(anim, "armL", armL);
            Set(anim, "armR", armR);
            Set(anim, "legL", legL);
            Set(anim, "legR", legR);

            Set(zombie, "model", model.transform);
            SetArray(zombie, "tintRenderers", new Object[]
            {
                headMesh.GetComponent<Renderer>(), armLMesh.GetComponent<Renderer>(), armRMesh.GetComponent<Renderer>(),
                torso.GetChild(0).GetComponent<Renderer>(), legL.GetChild(0).GetComponent<Renderer>(), legR.GetChild(0).GetComponent<Renderer>(),
            });

            SetLayer(root, Layers.Zombie);
            return SavePrefab(root, "P_Zombie").GetComponent<Zombie>();
        }

        static Transform Pivot(string name, Transform parent, Vector3 localPos)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.localPosition = localPos;
            return t;
        }

        static GameObject Part(PrimitiveType type, string name, Transform parent, Vector3 localPos, Vector3 scale, Material mat)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        static GameObject BuildPlanePrefab(Material debug)
        {
            var go = new GameObject("P_ARPlane");
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = debug;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.enabled = false; // lo enciende SceneDebug
            go.AddComponent<ARPlane>();
            go.AddComponent<ARPlaneMeshVisualizer>();
            go.AddComponent<MeshCollider>();
            SetLayer(go, Layers.SceneMesh);
            return SavePrefab(go, "P_ARPlane");
        }

        static GameObject BuildBoxPrefab(Material debug)
        {
            var go = new GameObject("P_ARBoundingBox");
            go.AddComponent<ARBoundingBox>();
            // El cubo unidad "Visual" lo escala SceneDebug al tamaño de la caja.
            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);
            var r = visual.GetComponent<Renderer>();
            r.sharedMaterial = debug;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.enabled = false;
            SetLayer(go, Layers.Furniture);
            return SavePrefab(go, "P_ARBoundingBox");
        }

        static MeshFilter BuildMeshPrefab(Material occluder)
        {
            var go = new GameObject("P_ARMesh");
            go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = occluder;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.AddComponent<MeshCollider>();
            SetLayer(go, Layers.SceneMesh);
            return SavePrefab(go, "P_ARMesh").GetComponent<MeshFilter>();
        }

        static GameObject BuildWorldRigPrefab(GameObject planePrefab, GameObject boxPrefab, Material occluder, Material debugMesh)
        {
            var root = new GameObject("P_WorldRig");
            var planes = root.AddComponent<ARPlaneManager>();
            planes.planePrefab = planePrefab;
            var boxes = root.AddComponent<ARBoundingBoxManager>();
            boxes.boundingBoxPrefab = boxPrefab;

            var loader = root.AddComponent<ARSceneLoader>();
            Set(loader, "planeManager", planes);
            Set(loader, "boundingBoxManager", boxes);

            var occ = root.AddComponent<OcclusionController>();
            Set(occ, "occluderMaterial", occluder);
            Set(occ, "debugMeshMaterial", debugMesh);
            // occlusionManager y shaderOcclusion: los busca solos en la cámara al arrancar.
            return SavePrefab(root, "P_WorldRig");
        }

        static GameObject BuildWorldSystemsPrefab(Zombie zombiePrefab, Material debugSurface, Material portalSwirl, Material portalCrack)
        {
            var root = new GameObject("P_WorldSystems");
            var dbg = root.AddComponent<SceneDebug>();
            Set(dbg, "surfaceMaterial", debugSurface);
            var spawner = root.AddComponent<ZombieSpawner>();
            Set(spawner, "zombiePrefab", zombiePrefab);
            // Semana 2: rutas por la sala (A7) y portales con avisos (A3-A5)
            root.AddComponent<RoomNavMesh>();
            var portals = root.AddComponent<PortalManager>();
            Set(portals, "swirlMaterial", portalSwirl);
            Set(portals, "crackMaterial", portalCrack);
            root.AddComponent<WorldDebugKeys>();
            return SavePrefab(root, "P_WorldSystems");
        }

        // ================================================================ sala falsa (editor)

        static void BuildFakeRoom(Material solid, Material furnitureMat)
        {
            var room = new GameObject("EditorRoom (se oculta en las gafas)");
            room.AddComponent<EditorOnlyObject>();

            const float w = 5f, d = 5.5f, h = 2.6f;
            const float cx = 0f, cz = 1.25f;       // centro en planta (z de -1.5 a 4)
            float hw = w / 2f, hd = d / 2f;

            // Planos: +Y es la normal hacia dentro de la sala; X = ancho; Z = alto (igual que AR Foundation).
            FakePlane(room.transform, "Floor", SurfaceType.Floor, new Vector3(cx, 0f, cz), Quaternion.identity, new Vector2(w, d), solid);
            FakePlane(room.transform, "Ceiling", SurfaceType.Ceiling, new Vector3(cx, h, cz), Quaternion.Euler(180f, 0f, 0f), new Vector2(w, d), solid);
            FakePlane(room.transform, "Wall_Front", SurfaceType.Wall, new Vector3(cx, h / 2f, cz + hd), WallRot(Vector3.back), new Vector2(w, h), solid);
            FakePlane(room.transform, "Wall_Back", SurfaceType.Wall, new Vector3(cx, h / 2f, cz - hd), WallRot(Vector3.forward), new Vector2(w, h), solid);
            FakePlane(room.transform, "Wall_Left", SurfaceType.Wall, new Vector3(cx - hw, h / 2f, cz), WallRot(Vector3.right), new Vector2(d, h), solid);
            FakePlane(room.transform, "Wall_Right", SurfaceType.Wall, new Vector3(cx + hw, h / 2f, cz), WallRot(Vector3.left), new Vector2(d, h), solid);

            // Puerta y ventana (solo se ven con la depuración de la sala)
            FakePlane(room.transform, "Door", SurfaceType.Door, new Vector3(0.8f, 1.0f, cz + hd - 0.02f), WallRot(Vector3.back), new Vector2(0.9f, 2.0f), null);
            FakePlane(room.transform, "Window", SurfaceType.Window, new Vector3(cx - hw + 0.02f, 1.5f, 2.0f), WallRot(Vector3.right), new Vector2(1.2f, 1.0f), null);

            // Muebles
            FakeBox(room.transform, "Table", SurfaceType.Table, new Vector3(-1.5f, 0.375f, 1.5f), Quaternion.identity, new Vector3(1.2f, 0.75f, 0.6f), furnitureMat);
            FakeBox(room.transform, "Sofa", SurfaceType.Seat, new Vector3(1.4f, 0.4f, 0.8f), Quaternion.identity, new Vector3(0.9f, 0.8f, 1.8f), furnitureMat);
            FakeBox(room.transform, "Shelf", SurfaceType.Storage, new Vector3(2.3f, 0.9f, 2.8f), Quaternion.identity, new Vector3(0.4f, 1.8f, 0.9f), furnitureMat);
        }

        /// <summary>Rotación de un plano vertical: normal hacia dentro, Z local hacia arriba.</summary>
        static Quaternion WallRot(Vector3 normal) => Quaternion.LookRotation(Vector3.up, normal);

        static void FakePlane(Transform parent, string name, SurfaceType type, Vector3 pos, Quaternion rot, Vector2 size, Material solid)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var s = go.AddComponent<SceneSurface>();
            s.Configure(type, SceneSurface.Shape.Plane, new Vector3(size.x, size.y, 0f), Vector3.zero);

            // Visual de depuración (Plane de Unity 10×10, con collider para los disparos)
            var visual = GameObject.CreatePrimitive(PrimitiveType.Plane);
            visual.name = "Visual";
            visual.transform.SetParent(go.transform, false);
            visual.transform.localPosition = new Vector3(0f, 0.01f, 0f);
            visual.transform.localScale = new Vector3(size.x / 10f, 1f, size.y / 10f);
            var vr = visual.GetComponent<Renderer>();
            vr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            vr.enabled = false;

            if (solid != null)
            {
                var sol = GameObject.CreatePrimitive(PrimitiveType.Plane);
                sol.name = "Solid";
                Object.DestroyImmediate(sol.GetComponent<Collider>());
                sol.transform.SetParent(go.transform, false);
                sol.transform.localScale = new Vector3(size.x / 10f, 1f, size.y / 10f);
                sol.GetComponent<Renderer>().sharedMaterial = solid;
            }
            else
            {
                // Puertas y ventanas no tapan los disparos
                Object.DestroyImmediate(visual.GetComponent<Collider>());
            }

            SetLayer(go, Layers.SceneMesh);
        }

        static void FakeBox(Transform parent, string name, SurfaceType type, Vector3 pos, Quaternion rot, Vector3 size, Material mat)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(pos, rot);
            var s = go.AddComponent<SceneSurface>();
            s.Configure(type, SceneSurface.Shape.Box, size, Vector3.zero);
            var col = go.AddComponent<BoxCollider>();
            col.size = size;

            var visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Visual";
            Object.DestroyImmediate(visual.GetComponent<Collider>());
            visual.transform.SetParent(go.transform, false);
            visual.transform.localScale = size * 1.005f;
            var vr = visual.GetComponent<Renderer>();
            vr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            vr.enabled = false;

            var sol = GameObject.CreatePrimitive(PrimitiveType.Cube);
            sol.name = "Solid";
            Object.DestroyImmediate(sol.GetComponent<Collider>());
            sol.transform.SetParent(go.transform, false);
            sol.transform.localScale = size;
            sol.GetComponent<Renderer>().sharedMaterial = mat;

            SetLayer(go, Layers.Furniture);
        }

        // ================================================================ utilidades

        static GameObject SavePrefab(GameObject root, string name)
        {
            string path = $"{PrefabDir}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        static void Instantiate(string path, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                Debug.LogWarning("[SGI] No existe " + path + " (¿falta la rama de la Persona B?). Se omite.");
                return;
            }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            if (parent != null) go.transform.SetParent(parent, false);
        }

        static Material Unlit(string path, Color color, bool transparent)
        {
            var m = LoadOrCreate(path, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Surface", transparent ? 1f : 0f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_Cull", 0f);          // doble cara
            m.SetFloat("_ZWrite", 0f);
            BaseShaderGUI.SetMaterialKeywords(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Lit(string path, Color color)
        {
            var m = LoadOrCreate(path, "Universal Render Pipeline/Lit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Smoothness", 0.2f);
            BaseShaderGUI.SetMaterialKeywords(m);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Occludable(string path, Color color)
        {
            var m = LoadOrCreate(path, "SGI/OccludableLit");
            m.SetColor("_BaseColor", color);
            m.shaderKeywords = new string[0]; // quita las palabras clave que dejó URP/Lit
            m.renderQueue = -1;               // usar la cola del shader
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Custom(string path, string shaderName)
        {
            var m = LoadOrCreate(path, shaderName);
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material LoadOrCreate(string path, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null) throw new System.Exception("No se encuentra el shader " + shaderName);
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader);
                AssetDatabase.CreateAsset(m, path);
            }
            m.shader = shader;
            return m;
        }

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) throw new System.Exception($"{target.GetType().Name} no tiene el campo '{field}'");
            p.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetInt(Object target, string field, int value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) throw new System.Exception($"{target.GetType().Name} no tiene el campo '{field}'");
            p.intValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetArray(Object target, string field, Object[] values)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            p.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetLayer(GameObject go, string layerName)
        {
            int layer = LayerMask.NameToLayer(layerName);
            if (layer < 0) return;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
        }

        static void AddSceneToBuild(string path)
        {
            // Sandbox_A es la escena integrada (A+B): siempre la primera, que es la que abre la build de las gafas.
            var scenes = EditorBuildSettings.scenes.Where(s => s.path != path).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
