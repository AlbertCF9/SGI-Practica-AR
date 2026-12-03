using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Compila el APK para las gafas sin abrir el editor (para instalarlo con adb).
    /// Línea de comandos: Unity -batchmode -quit -projectPath ... -executeMethod SGI.EditorTools.DeviceBuild.BuildApkBatch
    /// Menú: SGI › Compilar APK para las gafas. Escenas: las activas de Build Settings. Salida: Builds/AulaZero.apk
    /// </summary>
    public static class DeviceBuild
    {
        public const string Output = "Builds/AulaZero.apk";

        [MenuItem("SGI/Compilar APK para las gafas")]
        public static void BuildApk() => Build(false, false);

        /// <summary>
        /// APK depurable. Las gafas dan ERROR_PACKAGE_UNTRUSTED (-10035) a las apps de release instaladas por adb:
        /// la sala escaneada no llega al juego. Con Development Build sí se considera de confianza.
        /// </summary>
        [MenuItem("SGI/Compilar APK para las gafas (Development)")]
        public static void BuildApkDevelopment() => Build(false, true);

        public static void BuildApkBatch() => Build(true, false);

        public static void BuildApkDevelopmentBatch() => Build(true, true);

        static void Build(bool batch, bool development)
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);

            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            var options = new BuildPlayerOptions
            {
                scenes = scenes,
                locationPathName = Output,
                target = BuildTarget.Android,
                targetGroup = BuildTargetGroup.Android,
                options = development ? BuildOptions.Development : BuildOptions.None,
            };
            var report = BuildPipeline.BuildPlayer(options);
            var s = report.summary;
            Debug.Log($"[SGI] APK: {s.result} · {s.totalErrors} errores · {s.totalSize / (1024f * 1024f):0.0} MB · {Output} · escenas: {string.Join(", ", scenes)}");
            if (batch) EditorApplication.Exit(s.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
