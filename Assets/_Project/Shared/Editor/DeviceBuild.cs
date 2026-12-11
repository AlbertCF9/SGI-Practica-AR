using System.Diagnostics;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SGI.EditorTools
{
    /// <summary>
    /// Compila el APK para las gafas sin abrir el editor (para instalarlo con adb).
    /// Línea de comandos: Unity -batchmode -quit -projectPath ... -executeMethod SGI.EditorTools.DeviceBuild.BuildApkBatch
    /// Menú: SGI › Compilar APK para las gafas. Escenas: las activas de Build Settings. Salida: Builds/AulaZero.apk
    /// SGI › Compilar, instalar y abrir en las gafas: lo mismo (Development) y además lo instala por USB con adb y lo abre.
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

        [MenuItem("SGI/Compilar, instalar y abrir en las gafas", priority = 0)]
        public static void BuildAndRunOnHeadset()
        {
            const string title = "Instalar en las gafas";
            // 1) Antes de compilar: ¿están las gafas conectadas y autorizadas?
            string devices = Adb("devices", out _);
            var lines = devices.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("List of")).ToArray();
            if (lines.Any(l => l.EndsWith("unauthorized")))
            {
                EditorUtility.DisplayDialog(title, "Las gafas están conectadas pero sin autorizar.\n\nPonte las gafas y acepta \"¿Permitir depuración USB?\" " +
                    "(marca \"Permitir siempre desde este ordenador\"). Si no aparece, sal de Quest Link y desconecta y vuelve a conectar el cable.", "Vale");
                return;
            }
            if (!lines.Any(l => l.EndsWith("device")))
            {
                EditorUtility.DisplayDialog(title, "No se encuentran las gafas.\n\n· Conéctalas por USB a este ordenador.\n· Deben tener activado el modo desarrollador.\n" +
                    "· Si está activo Quest Link, sal de él para que aparezca el aviso de depuración USB.", "Vale");
                return;
            }

            // 2) Compilar (Development: si no, las gafas no le dan la sala escaneada)
            if (!Build(false, true)) { EditorUtility.DisplayDialog(title, "La compilación ha fallado. Mira la consola.", "Vale"); return; }

            // 3) Instalar y abrir
            try
            {
                EditorUtility.DisplayProgressBar(title, "Instalando en las gafas…", 0.5f);
                string apk = Path.GetFullPath(Output);
                string install = Adb($"install -r \"{apk}\"", out int code);
                if (code != 0 || !install.Contains("Success"))
                {
                    EditorUtility.ClearProgressBar();
                    Debug.LogError("[SGI] adb install: " + install);
                    EditorUtility.DisplayDialog(title, "No se ha podido instalar:\n\n" + install.Trim(), "Vale");
                    return;
                }
                EditorUtility.DisplayProgressBar(title, "Abriendo el juego…", 0.9f);
                string package = PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
                Adb($"shell monkey -p {package} -c android.intent.category.LAUNCHER 1", out _);
            }
            finally { EditorUtility.ClearProgressBar(); }
            Debug.Log("[SGI] Instalado y abierto en las gafas.");
            EditorUtility.DisplayDialog(title, "Instalado y abierto en las gafas.\n\nPonte las gafas; la primera vez acepta el permiso de datos espaciales " +
                "(si no, no ve la sala). También está en Biblioteca › Aplicaciones › Orígenes desconocidos.", "Vale");
        }

        public static void BuildApkBatch() => Build(true, false);

        public static void BuildApkDevelopmentBatch() => Build(true, true);

        static bool Build(bool batch, bool development)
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
            bool ok = s.result == BuildResult.Succeeded;
            if (batch) EditorApplication.Exit(ok ? 0 : 1);
            return ok;
        }

        /// <summary>adb del SDK de Android que trae Unity (o el del PATH si no está).</summary>
        static string AdbPath()
        {
            string bundled = Path.Combine(EditorApplication.applicationContentsPath,
                "PlaybackEngines/AndroidPlayer/SDK/platform-tools/adb" + (Application.platform == RuntimePlatform.WindowsEditor ? ".exe" : ""));
            return File.Exists(bundled) ? bundled : "adb";
        }

        static string Adb(string args, out int exitCode)
        {
            exitCode = -1;
            try
            {
                var psi = new ProcessStartInfo(AdbPath(), args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                };
                using var p = Process.Start(psi);
                string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(180000);
                exitCode = p.HasExited ? p.ExitCode : -1;
                return output;
            }
            catch (System.Exception e)
            {
                return "No se pudo ejecutar adb: " + e.Message;
            }
        }
    }
}
