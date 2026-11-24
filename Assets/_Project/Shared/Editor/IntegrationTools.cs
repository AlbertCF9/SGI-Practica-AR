using UnityEditor;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Herramientas de integración A+B.
    /// </summary>
    public static class IntegrationTools
    {
        static readonly string[] ZombieMaterials =
        {
            "Assets/_Project/World/Materials/M_ZombieSkin.mat",
            "Assets/_Project/World/Materials/M_ZombieCloth.mat",
        };

        /// <summary>
        /// Pasa los materiales de los zombis a SGI/OccludableLit (oclusión con el sensor) sin regenerar Sandbox_A.
        /// SandboxABuilder ya los crea así; esto sirve para actualizar los materiales existentes.
        /// </summary>
        [MenuItem("SGI/A+B · Zombis con oclusión del sensor", priority = 41)]
        public static void ApplyZombieOcclusionMaterials()
        {
            var shader = Shader.Find("SGI/OccludableLit");
            if (shader == null) { Debug.LogError("[SGI] No se encuentra el shader SGI/OccludableLit"); return; }
            foreach (var path in ZombieMaterials)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (m == null) { Debug.LogWarning("[SGI] No existe " + path); continue; }
                Color c = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
                m.shader = shader;
                m.shaderKeywords = new string[0];
                m.renderQueue = -1;
                m.SetColor("_BaseColor", c);
                EditorUtility.SetDirty(m);
                Debug.Log("[SGI] Material con oclusión: " + path);
            }
            AssetDatabase.SaveAssets();
        }

        /// <summary>
        /// Compila las variantes del shader de oclusión para Quest 3 (Android/Vulkan), con las palabras clave
        /// que activa ARShaderOcclusion en las gafas y en estéreo (multiview). Así se detectan errores
        /// que en el editor no aparecen porque ahí no hay sensor.
        /// </summary>
        public static void CheckOccludableShaderBatch()
        {
            var shader = Shader.Find("SGI/OccludableLit");
            bool ok = shader != null;
            if (ok)
            {
                var data = ShaderUtil.GetShaderData(shader);
                var pass = data.GetSerializedSubshader(0).GetPass(0);
                string[][] sets =
                {
                    new string[0],
                    new[] { "XR_HARD_OCCLUSION" },
                    new[] { "XR_SOFT_OCCLUSION" },
                    new[] { "XR_SOFT_OCCLUSION", "XR_LINEAR_DEPTH" },
                    new[] { "XR_HARD_OCCLUSION", "STEREO_MULTIVIEW_ON" },
                    new[] { "XR_SOFT_OCCLUSION", "STEREO_MULTIVIEW_ON" },
                };
                foreach (var kw in sets)
                foreach (var stage in new[] { UnityEditor.Rendering.ShaderType.Vertex, UnityEditor.Rendering.ShaderType.Fragment })
                {
                    var r = pass.CompileVariant(stage, kw, UnityEditor.Rendering.ShaderCompilerPlatform.Vulkan, BuildTarget.Android);
                    string name = $"{stage} [{string.Join(" ", kw)}]";
                    if (!r.Success) ok = false;
                    Debug.Log($"[SGI] Shader {(r.Success ? "OK" : "ERROR")} {name}");
                    foreach (var m in r.Messages) Debug.Log($"[SGI]   {m.severity}: {m.message} (línea {m.line})");
                }
            }
            Debug.Log("[SGI] Comprobación del shader de oclusión: " + (ok ? "OK" : "CON ERRORES"));
            EditorApplication.Exit(ok ? 0 : 1);
        }

        /// <summary>Línea de comandos: regenera la parte de B y después Sandbox_A (que usa los prefabs de B).</summary>
        public static void RebuildAllBatch()
        {
            try
            {
                ProjectSetup.Run(); // capas, OpenXR, Android y gráficos de Quest
                SandboxBBuilder.Build();
                SandboxABuilder.Build();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        /// <summary>Línea de comandos: materiales de los zombis + regenerar la parte de B.</summary>
        public static void RunBatch()
        {
            try
            {
                ApplyZombieOcclusionMaterials();
                SandboxBBuilder.Build();
                EditorApplication.Exit(0);
            }
            catch (System.Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }
    }
}
