using System.Collections.Generic;
using System.IO;
using SGI.Shared;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.XR.OpenXR;

namespace SGI.EditorTools
{
    /// <summary>
    /// FASE 0 (compartido) · Deja el proyecto listo para Meta Quest 3:
    ///  - Capas comunes (SceneMesh, Furniture, Zombie, Player, Power).
    ///  - Funciones de OpenXR: Meta Quest, passthrough, planos, cajas, malla, oclusión y manos.
    ///  - Ajustes de Android (IL2CPP, ARM64, API 32).
    ///  - Asset GameSettings en Resources.
    /// Se puede ejecutar varias veces sin problema.
    /// </summary>
    public static class ProjectSetup
    {
        const string SettingsPath = "Assets/_Project/Shared/Resources/GameSettings.asset";

        // Nombres de las clases de las funciones de OpenXR que se activan.
        static readonly HashSet<string> AndroidFeatures = new HashSet<string>
        {
            "MetaQuestFeature",              // Meta Quest Support
            "ARSessionFeature",              // Meta Quest: Session
            // Sin capas de composición no se crea la capa de passthrough (la sala se ve negra en las gafas)
            "OpenXRCompositionLayersFeature",
            "ARCameraFeature",               // Meta Quest: Camera (Passthrough)
            "ARPlaneFeature",                // Meta Quest: Planes
            "ARBoundingBoxFeature",          // Meta Quest: Bounding Boxes
            "ARMeshFeature",                 // Meta Quest: Meshing
            "AROcclusionFeature",            // Meta Quest: Occlusion
            "ARRaycastFeature",              // Meta Quest: Raycasts
            "ARAnchorFeature",               // Meta Quest: Anchors
            "DisplayUtilitiesFeature",       // Meta Quest: Display Utilities
            "HandTracking",                  // Hand Tracking Subsystem (XR Hands)
            "MetaHandTrackingAim",           // Meta Hand Tracking Aim
            "HandInteractionProfile",
            "OculusTouchControllerProfile",
            "MetaQuestTouchPlusControllerProfile",
        };

        static readonly HashSet<string> StandaloneFeatures = new HashSet<string>
        {
            "ARSessionFeature",
            "OpenXRCompositionLayersFeature",
            "ARCameraFeature",
            "ARPlaneFeature",
            "ARBoundingBoxFeature",
            "ARMeshFeature",
            "AROcclusionFeature",
            "ARRaycastFeature",
            "ARAnchorFeature",
            "HandTracking",
            "MetaHandTrackingAim",
            "HandInteractionProfile",
            "OculusTouchControllerProfile",
            "MetaQuestTouchPlusControllerProfile",
        };

        [MenuItem("SGI/Configurar proyecto (capas, XR y ajustes)", priority = 0)]
        public static void RunFromMenu()
        {
            var log = Run();
            EditorUtility.DisplayDialog("SGI · Configurar proyecto", log, "OK");
        }

        public static string Run()
        {
            var log = new System.Text.StringBuilder();
            SetupLayers(log);
            SetupOpenXR(BuildTargetGroup.Android, AndroidFeatures, log);
            SetupOpenXR(BuildTargetGroup.Standalone, StandaloneFeatures, log);
            DisableStandaloneXRAutoStart(log);
            SetupAndroid(log);
            SetupRendering(log);
            EnsureGameSettings(log);
            AssetDatabase.SaveAssets();
            Debug.Log("[SGI] Configurar proyecto:\n" + log);
            return log.ToString();
        }

        static void SetupLayers(System.Text.StringBuilder log)
        {
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            foreach (var (index, name) in Layers.Defaults)
            {
                var p = layers.GetArrayElementAtIndex(index);
                if (p.stringValue == name) continue;
                if (!string.IsNullOrEmpty(p.stringValue))
                {
                    log.AppendLine($"⚠ La capa {index} ya se llama '{p.stringValue}'; no se cambia a '{name}'.");
                    continue;
                }
                p.stringValue = name;
                log.AppendLine($"Capa {index} = {name}");
            }
            tagManager.ApplyModifiedPropertiesWithoutUndo();
        }

        static void SetupOpenXR(BuildTargetGroup group, HashSet<string> wanted, System.Text.StringBuilder log)
        {
            var settings = OpenXRSettings.GetSettingsForBuildTargetGroup(group);
            if (settings == null)
            {
                log.AppendLine($"⚠ No hay ajustes de OpenXR para {group}. Abrid Project Settings › XR Plug-in Management una vez y repetid.");
                return;
            }

            var found = new HashSet<string>();
            foreach (var f in settings.GetFeatures())
            {
                if (f == null) continue;
                string type = f.GetType().Name;
                if (!wanted.Contains(type)) continue;
                found.Add(type);
                if (!f.enabled)
                {
                    f.enabled = true;
                    EditorUtility.SetDirty(f);
                }
            }
            EditorUtility.SetDirty(settings);

            log.AppendLine($"OpenXR {group}: {found.Count}/{wanted.Count} funciones activadas.");
            foreach (var w in wanted)
                if (!found.Contains(w)) log.AppendLine($"  · No encontrada: {w}");
        }

        /// <summary>
        /// En Windows (Play en el editor) XR no arranca solo: con el casco conectado por Link, Unity 6.5 se
        /// cerraba al iniciar la sesión de OpenXR, y por Link no hay passthrough ni datos de la sala. Así Play
        /// usa siempre el simulador de manos; el juego real se prueba con la build de Android en el casco.
        /// </summary>
        static void DisableStandaloneXRAutoStart(System.Text.StringBuilder log)
        {
            var general = UnityEditor.XR.Management.XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (general == null) return;
            if (general.InitManagerOnStart)
            {
                general.InitManagerOnStart = false;
                EditorUtility.SetDirty(general);
            }
            log.AppendLine("XR en Windows: no arranca al pulsar Play (se usa el simulador).");
        }

        static void SetupAndroid(System.Text.StringBuilder log)
        {
            // Identificador propio: con el de la plantilla de Unity (com.UnityTechnologies.com.unity.template.urpblank)
            // Horizon OS marca la app como "no fiable" y le niega la sala (ERROR_PACKAGE_UNTRUSTED).
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.upc.sgi.aulazero");
            PlayerSettings.companyName = "UPC SGI";
            PlayerSettings.productName = "Aula Zero";
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            if (PlayerSettings.Android.minSdkVersion < AndroidSdkVersions.AndroidApiLevel32)
                PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel32;
            log.AppendLine("Android: IL2CPP, ARM64, API mínima 32.");
        }

        /// <summary>
        /// Gráficos recomendados para Quest 3 (y para Link): MSAA 4x (bordes sin dientes de sierra, casi gratis
        /// en la GPU de Quest), resolución al 100 %, sin HDR (no hay bloom: solo gastaría ancho de banda) y sin
        /// sombras (ningún objeto del juego las proyecta).
        /// </summary>
        public static void SetupRendering(System.Text.StringBuilder log)
        {
            foreach (var path in new[] { "Assets/Settings/Mobile_RPAsset.asset", "Assets/Settings/PC_RPAsset.asset" })
            {
                var asset = AssetDatabase.LoadMainAssetAtPath(path);
                if (asset == null) { log.AppendLine("⚠ No existe " + path); continue; }
                var so = new SerializedObject(asset);
                void SetInt(string prop, int v) { var p = so.FindProperty(prop); if (p != null) p.intValue = v; }
                void SetBool(string prop, bool v) { var p = so.FindProperty(prop); if (p != null) p.boolValue = v; }
                void SetFloat(string prop, float v) { var p = so.FindProperty(prop); if (p != null) p.floatValue = v; }
                SetBool("m_SupportsHDR", false);
                SetInt("m_MSAA", 4);
                SetFloat("m_RenderScale", 1f);
                SetBool("m_MainLightShadowsSupported", false);
                SetBool("m_AdditionalLightShadowsSupported", false);
                SetBool("m_SoftShadowsSupported", false);
                so.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(asset);
                log.AppendLine($"URP {System.IO.Path.GetFileNameWithoutExtension(path)}: MSAA 4x, escala 1, sin HDR ni sombras.");
            }
        }

        static void EnsureGameSettings(System.Text.StringBuilder log)
        {
            if (AssetDatabase.LoadAssetAtPath<GameSettings>(SettingsPath) != null) return;
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            var s = ScriptableObject.CreateInstance<GameSettings>();
            AssetDatabase.CreateAsset(s, SettingsPath);
            log.AppendLine("Creado " + SettingsPath);
        }
    }
}
