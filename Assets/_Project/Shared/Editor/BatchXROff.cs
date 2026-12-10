using UnityEditor;
using UnityEditor.XR.Management;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Play en el editor arranca XR (PC / Standalone: «Initialize XR on Startup») para ver el juego en las gafas
    /// por Link. Las pruebas automáticas (-batchmode) no deben arrancar XR: sin ventana, OpenXR hace que Unity
    /// se cierre con un fallo. En batchmode se apaga solo en memoria y se restaura al salir (no se guarda).
    /// </summary>
    [InitializeOnLoad]
    static class BatchXROff
    {
        static BatchXROff()
        {
            if (!Application.isBatchMode) return;
            var settings = XRGeneralSettingsPerBuildTarget.XRGeneralSettingsForBuildTarget(BuildTargetGroup.Standalone);
            if (settings == null || !settings.InitManagerOnStart) return;
            settings.InitManagerOnStart = false;
            EditorApplication.quitting += () => settings.InitManagerOnStart = true;
        }
    }
}
