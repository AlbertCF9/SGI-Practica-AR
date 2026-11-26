using System.IO;
using System.Linq;
using SGI.Player;
using SGI.Shared;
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
    /// Persona B · Crea los materiales, los prefabs y la escena de pruebas Sandbox_B de la semana 1:
    /// gestos (B1), disparo rápido (B2) y vida del jugador (B6), con dianas de prueba.
    /// Se puede ejecutar varias veces: vuelve a generar todo.
    /// </summary>
    public static class SandboxBBuilder
    {
        const string Root = "Assets/_Project/Player";
        const string MatDir = Root + "/Materials";
        const string PrefabDir = Root + "/Prefabs";
        const string SceneDir = Root + "/Scenes";
        const string ScenePath = SceneDir + "/Sandbox_B.unity";
        /// <summary>Cola de dibujo de la interfaz (los textos van en UiQueue + 2, ver UiText).</summary>
        public const int UiQueue = 3100;

        [MenuItem("SGI/B · Montar escena Sandbox_B", priority = 20)]
        public static void BuildFromMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            EditorUtility.DisplayDialog("SGI · Sandbox_B",
                "Escena creada en " + ScenePath + ".\n\nEn el editor: 1 pistola, Espacio dispara, botón derecho del ratón para mirar, K recibe daño.", "OK");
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
            var energy = Unlit(MatDir + "/M_Energy.mat", new Color(0.4f, 0.9f, 1f), false, false);
            var trail = Particle(MatDir + "/M_EnergyTrail.mat", true);
            var sparks = Particle(MatDir + "/M_ImpactSparks.mat", true);
            var beamGlow = Particle(MatDir + "/M_BeamGlow.mat", true);
            var vignette = Unlit(MatDir + "/M_DamageVignette.mat", Color.red, true, false);
            var debug = Unlit(MatDir + "/M_HandDebug.mat", Color.white, false, false);
            var dummy = Lit(MatDir + "/M_TargetDummy.mat", new Color(0.55f, 0.75f, 0.45f));
            var floor = Lit(MatDir + "/M_EditorFloor.mat", new Color(0.35f, 0.35f, 0.38f));
            var furniture = Lit(MatDir + "/M_EditorFurniture.mat", new Color(0.55f, 0.42f, 0.3f));
            // Semana 2
            var blood = Unlit(MatDir + "/M_Blood.mat", new Color(0.42f, 0f, 0f, 0.95f), true, false, cullOff: true);
            var scorch = Unlit(MatDir + "/M_Scorch.mat", new Color(0.06f, 0.045f, 0.035f, 0.92f), true, false, cullOff: true);
            var bloodParticle = Particle(MatDir + "/M_BloodParticle.mat", false);
            var ash = Particle(MatDir + "/M_Ash.mat", false);
            // La interfaz se dibuja después de las manchas (colas 3000-3002) para que no queden por encima
            var menuPanel = Unlit(MatDir + "/M_MenuPanel.mat", new Color(0.04f, 0.06f, 0.09f, 0.88f), true, false, queue: UiQueue);
            var menuButton = Unlit(MatDir + "/M_MenuButton.mat", new Color(0.16f, 0.22f, 0.3f, 0.95f), true, false, queue: UiQueue + 1);
            // Semana 3
            var shield = Unlit(MatDir + "/M_Shield.mat", new Color(0.2f, 0.8f, 1f, 0.25f), true, true, cullOff: true); // aditivo: brilla como energía
            var shockwave = Unlit(MatDir + "/M_Shockwave.mat", new Color(0.2f, 0.8f, 1f, 0.6f), true, true, cullOff: true);
            var bar = Unlit(MatDir + "/M_UltimateBar.mat", Color.white, true, false, queue: UiQueue + 1);

            // ------------------------------------------------------------ prefabs
            var boltPrefab = BuildBoltPrefab(energy, trail);
            var impactPrefab = BuildImpactPrefab(sparks);
            var dummyPrefab = BuildDummyPrefab(dummy);
            var effectsPrefab = BuildEffectsPrefab(blood, scorch, bloodParticle, ash);
            var bodyPrefab = BuildPlayerBodyPrefab(vignette);
            var systemsPrefab = BuildPlayerSystemsPrefab(boltPrefab, impactPrefab, energy, debug, beamGlow, menuPanel, menuButton,
                                                         shield, shockwave, bar);

            // ------------------------------------------------------------ escena
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var light = new GameObject("Directional Light").AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1f;
            light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            var session = new GameObject("AR Session");
            session.AddComponent<ARSession>();
            session.AddComponent<ARInputManager>();

            // XR Origin + cámara con passthrough
            var originGo = new GameObject("XR Origin");
            var origin = originGo.AddComponent<XROrigin>();
            var offset = new GameObject("Camera Offset");
            offset.transform.SetParent(originGo.transform, false);
            var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
            camGo.transform.SetParent(offset.transform, false);
            camGo.transform.localPosition = new Vector3(0f, 1.6f, 0f); // altura en el editor; en las gafas la pone el seguimiento
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // alfa 0 = se ve el passthrough
            cam.nearClipPlane = 0.03f;
            cam.farClipPlane = 100f;
            camGo.AddComponent<AudioListener>();
            camGo.AddComponent<ARCameraManager>();
            var tpd = camGo.AddComponent<TrackedPoseDriver>();
            tpd.positionInput = new InputActionProperty(new InputAction("Position", InputActionType.Value, "<XRHMD>/centerEyePosition", expectedControlType: "Vector3"));
            tpd.rotationInput = new InputActionProperty(new InputAction("Rotation", InputActionType.Value, "<XRHMD>/centerEyeRotation", expectedControlType: "Quaternion"));
            tpd.trackingStateInput = new InputActionProperty(new InputAction("Tracking State", InputActionType.Value, "<XRHMD>/trackingState", expectedControlType: "Integer"));

            origin.Origin = originGo;
            origin.Camera = cam;
            origin.CameraFloorOffsetObject = offset;
            origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;

            // Prefabs del jugador (lo que se lleva a la escena principal en el mix)
            var body = (GameObject)PrefabUtility.InstantiatePrefab(bodyPrefab);
            body.transform.SetParent(camGo.transform, false);
            PrefabUtility.InstantiatePrefab(systemsPrefab);
            PrefabUtility.InstantiatePrefab(effectsPrefab);

            // Dianas de prueba
            var targets = new GameObject("TargetDummies");
            Vector3[] spots = { new Vector3(-1f, 0f, 2.5f), new Vector3(0.4f, 0f, 3.5f), new Vector3(1.6f, 0f, 2.2f) };
            foreach (var p in spots)
            {
                var d = (GameObject)PrefabUtility.InstantiatePrefab(dummyPrefab);
                d.transform.SetParent(targets.transform, false);
                d.transform.position = p;
            }

            // Sala de pruebas solo para el editor (en las gafas se ve la sala real)
            var editorOnly = new GameObject("EditorOnly (se oculta en las gafas)");
            editorOnly.AddComponent<EditorOnlyObject>();
            var plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            plane.name = "EditorFloor";
            plane.transform.SetParent(editorOnly.transform, false);
            plane.GetComponent<Renderer>().sharedMaterial = floor;
            SetLayer(plane, Layers.SceneMesh);
            Box(editorOnly.transform, "EditorWall_Front", new Vector3(0f, 1.35f, 5f), new Vector3(8f, 2.7f, 0.1f), floor, Layers.SceneMesh);
            Box(editorOnly.transform, "EditorWall_Left", new Vector3(-3f, 1.35f, 2f), new Vector3(0.1f, 2.7f, 6f), floor, Layers.SceneMesh);
            Box(editorOnly.transform, "EditorCeiling", new Vector3(0f, 2.7f, 2f), new Vector3(8f, 0.05f, 6f), floor, Layers.SceneMesh);
            Box(editorOnly.transform, "EditorTable", new Vector3(-1.9f, 0.375f, 1.6f), new Vector3(1.2f, 0.75f, 0.6f), furniture, Layers.Furniture);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddSceneToBuild(ScenePath);
            AssetDatabase.SaveAssets();
            Debug.Log("[SGI] Sandbox_B creada en " + ScenePath);
        }

        static void Box(Transform parent, string name, Vector3 pos, Vector3 scale, Material mat, string layer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = pos;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            SetLayer(go, layer);
        }

        // ================================================================ prefabs de sistemas

        static GameObject BuildPlayerBodyPrefab(Material vignette)
        {
            var body = new GameObject("P_PlayerBody");
            var capsule = body.AddComponent<CapsuleCollider>();
            capsule.isTrigger = true;
            capsule.center = new Vector3(0f, -0.6f, 0f);
            capsule.height = 1.5f;
            capsule.radius = 0.22f;
            var rb = body.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
            var health = body.AddComponent<PlayerHealth>();
            var vig = body.AddComponent<DamageVignette>();
            Set(vig, "health", health);
            Set(vig, "vignetteMaterial", vignette);
            SetLayer(body, Layers.Player);
            return SavePrefab(body, "P_PlayerBody");
        }

        static GameObject BuildPlayerSystemsPrefab(EnergyBolt boltPrefab, ImpactFx impactPrefab, Material energy, Material debug,
                                                   Material beamGlow, Material menuPanel, Material menuButton,
                                                   Material shieldMat, Material shockwaveMat, Material barMat)
        {
            var sys = new GameObject("P_PlayerSystems");
            var tracker = sys.AddComponent<HandTracker>();
            var sim = sys.AddComponent<HandSimulator>();
            Set(sim, "tracker", tracker);
            var detector = sys.AddComponent<GestureDetector>();
            Set(detector, "tracker", tracker);
            var dbg = sys.AddComponent<GestureDebugView>();
            Set(dbg, "detector", detector);
            Set(dbg, "debugMaterial", debug);
            var qs = sys.AddComponent<QuickShot>();
            Set(qs, "detector", detector);
            Set(qs, "boltPrefab", boltPrefab);
            Set(qs, "impactPrefab", impactPrefab);
            Set(qs, "muzzleMaterial", energy);
            var beam = sys.AddComponent<ChargedBeam>();
            Set(beam, "detector", detector);
            Set(beam, "orbMaterial", energy);
            Set(beam, "beamMaterial", beamGlow);
            Set(beam, "impactPrefab", impactPrefab);
            var shieldC = sys.AddComponent<EnergyShield>();
            Set(shieldC, "detector", detector);
            Set(shieldC, "shieldMaterial", shieldMat);
            var ult = sys.AddComponent<UltimateAttack>();
            Set(ult, "detector", detector);
            Set(ult, "orbMaterial", energy);
            Set(ult, "shockwaveMaterial", shockwaveMat);
            Set(ult, "barMaterial", barMat);
            var menu = sys.AddComponent<WristMenu>();
            Set(menu, "detector", detector);
            Set(menu, "panelMaterial", menuPanel);
            Set(menu, "buttonMaterial", menuButton);
            sys.AddComponent<DeathScreen>();
            sys.AddComponent<WaveDirector>();
            sys.AddComponent<ScoreKeeper>();
            var hud = sys.AddComponent<GameHud>();
            Set(hud, "barMaterial", barMat);
            var flow = sys.AddComponent<GameFlow>();
            Set(flow, "panelMaterial", menuPanel);
            Set(flow, "buttonMaterial", menuButton);
            sys.AddComponent<PlayerDebugKeys>();
            return SavePrefab(sys, "P_PlayerSystems");
        }

        static GameObject BuildEffectsPrefab(Material blood, Material scorch, Material bloodParticle, Material ash)
        {
            var root = new GameObject("P_EffectsSystems");
            var decals = root.AddComponent<DecalManager>();
            Set(decals, "bloodMaterial", blood);
            Set(decals, "scorchMaterial", scorch);

            var gore = root.AddComponent<GoreSystem>();
            Set(gore, "decals", decals);
            Set(gore, "dropMaterial", blood);

            // Sangre: partículas que chocan con la escena
            var sprayGo = new GameObject("BloodSpray");
            sprayGo.transform.SetParent(root.transform, false);
            var spray = sprayGo.AddComponent<ParticleSystem>();
            spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = spray.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
            main.gravityModifier = 1f;
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(0.42f, 0f, 0f);
            var em = spray.emission;
            em.rateOverTime = 0f;
            var shape = spray.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 40f;
            shape.radius = 0.06f;
            var col = spray.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.quality = ParticleSystemCollisionQuality.Medium; // solo visual: las gotas se paran en las superficies
            col.collidesWith = PowerMaskForEditor();
            col.lifetimeLoss = 1f;
            col.dampen = 1f;
            col.bounce = 0f;
            col.sendCollisionMessages = false;
            col.maxCollisionShapes = 64;
            var pr = sprayGo.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = bloodParticle;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Set(gore, "bloodSpray", spray);

            // Ceniza (gore 0)
            var ashGo = new GameObject("AshBurst");
            ashGo.transform.SetParent(root.transform, false);
            var ashPs = ashGo.AddComponent<ParticleSystem>();
            ashPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var am = ashPs.main;
            am.loop = false;
            am.playOnAwake = false;
            am.startLifetime = new ParticleSystem.MinMaxCurve(1f, 2.2f);
            am.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.6f);
            am.startSize = new ParticleSystem.MinMaxCurve(0.01f, 0.04f);
            am.gravityModifier = -0.12f;
            am.maxParticles = 300;
            am.simulationSpace = ParticleSystemSimulationSpace.World;
            am.startColor = new ParticleSystem.MinMaxGradient(new Color(0.25f, 0.25f, 0.25f), new Color(1f, 0.45f, 0.1f));
            var aem = ashPs.emission;
            aem.rateOverTime = 0f;
            var ash1 = ashPs.shape;
            ash1.shapeType = ParticleSystemShapeType.Sphere;
            ash1.radius = 0.35f;
            var asol = ashPs.sizeOverLifetime;
            asol.enabled = true;
            asol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var noise = ashPs.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 1.5f;
            var apr = ashGo.GetComponent<ParticleSystemRenderer>();
            apr.sharedMaterial = ash;
            apr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Set(gore, "ashBurst", ashPs);

            SetLayer(root, Layers.Power);
            return SavePrefab(root, "P_EffectsSystems");
        }

        /// <summary>Capas con las que chocan la sangre y los poderes (todas menos jugador, poderes, UI e Ignore Raycast).</summary>
        static LayerMask PowerMaskForEditor() => Layers.PowerHitMask;

        // ================================================================ prefabs

        static EnergyBolt BuildBoltPrefab(Material energy, Material trailMat)
        {
            var root = new GameObject("P_EnergyBolt");
            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            core.name = "Core";
            Object.DestroyImmediate(core.GetComponent<Collider>());
            core.transform.SetParent(root.transform, false);
            core.transform.localScale = Vector3.one * 0.05f;
            var r = core.GetComponent<Renderer>();
            r.sharedMaterial = energy;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Halo aditivo alrededor del núcleo
            var glow = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            glow.name = "Glow";
            Object.DestroyImmediate(glow.GetComponent<Collider>());
            glow.transform.SetParent(root.transform, false);
            glow.transform.localScale = Vector3.one * 0.13f;
            var gr = glow.GetComponent<Renderer>();
            gr.sharedMaterial = trailMat;
            gr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.12f;
            trail.widthMultiplier = 0.035f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.minVertexDistance = 0.02f;
            trail.sharedMaterial = trailMat;
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var bolt = root.AddComponent<EnergyBolt>();
            SetArray(bolt, "tintRenderers", new Object[] { r });
            Set(bolt, "trail", trail);
            Set(bolt, "glow", gr);
            SetLayer(root, Layers.Power);
            return SavePrefab(root, "P_EnergyBolt").GetComponent<EnergyBolt>();
        }

        static ImpactFx BuildImpactPrefab(Material sparks)
        {
            var root = new GameObject("P_ImpactFx");
            var ps = root.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 3f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.008f, 0.025f);
            main.gravityModifier = 0.4f;
            main.maxParticles = 40;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 25) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 0.01f;

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            var pr = root.GetComponent<ParticleSystemRenderer>();
            pr.sharedMaterial = sparks;
            pr.renderMode = ParticleSystemRenderMode.Stretch;
            pr.velocityScale = 0.04f;
            pr.lengthScale = 1f;
            pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            root.AddComponent<ImpactFx>();
            SetLayer(root, Layers.Power);
            return SavePrefab(root, "P_ImpactFx").GetComponent<ImpactFx>();
        }

        static GameObject BuildDummyPrefab(Material mat)
        {
            var root = new GameObject("P_TargetDummy");
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(root.transform, false);
            body.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            body.transform.localScale = new Vector3(0.45f, 0.6f, 0.45f);
            var r = body.GetComponent<Renderer>();
            r.sharedMaterial = mat;

            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, 1.45f, 0f);
            var label = labelGo.AddComponent<TextMesh>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            labelGo.GetComponent<MeshRenderer>().sharedMaterial = label.font.material;
            label.fontSize = 64;
            label.characterSize = 0.01f;
            label.anchor = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.text = "100";

            var td = root.AddComponent<TargetDummy>();
            Set(td, "body", r);
            Set(td, "label", label);
            SetLayer(root, Layers.Zombie);
            return SavePrefab(root, "P_TargetDummy");
        }

        static GameObject SavePrefab(GameObject root, string name)
        {
            string path = $"{PrefabDir}/{name}.prefab";
            var prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ================================================================ materiales

        static Material Unlit(string path, Color color, bool transparent, bool additive, bool cullOff = false, int queue = -1)
        {
            var m = LoadOrCreate(path, "Universal Render Pipeline/Unlit");
            m.SetColor("_BaseColor", color);
            m.SetFloat("_Surface", transparent ? 1f : 0f);
            m.SetFloat("_Blend", additive ? 2f : 0f);
            m.SetFloat("_Cull", cullOff ? 0f : 2f);
            BaseShaderGUI.SetMaterialKeywords(m);
            if (queue > 0) m.renderQueue = queue;
            EditorUtility.SetDirty(m);
            return m;
        }

        static Material Particle(string path, bool additive)
        {
            var m = LoadOrCreate(path, "Universal Render Pipeline/Particles/Unlit");
            m.SetColor("_BaseColor", Color.white);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", additive ? 2f : 0f); // 2 = aditivo, 0 = alfa
            BaseShaderGUI.SetMaterialKeywords(m);
            ParticleGUI.SetMaterialKeywords(m);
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

        // ================================================================ utilidades

        static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            var p = so.FindProperty(field);
            if (p == null) throw new System.Exception($"{target.GetType().Name} no tiene el campo '{field}'");
            p.objectReferenceValue = value;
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
            // No se reordena: la primera escena es la que abre la build de las gafas (la integrada).
            if (EditorBuildSettings.scenes.Any(s => s.path == path)) return;
            var scenes = EditorBuildSettings.scenes.ToList();
            scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
