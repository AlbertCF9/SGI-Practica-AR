using System.Collections;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;

namespace SGI.World
{
    /// <summary>
    /// Solo en el editor con gafas (Link): escribe en la consola el estado del passthrough (sesión AR, cámara AR,
    /// fondo de la cámara) unas cuantas veces tras empezar el Play, para saber por qué no se ve la sala real.
    /// </summary>
    public class PassthroughDiagnostic : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Create()
        {
            if (!Application.isEditor || Application.isBatchMode) return;
            new GameObject("PassthroughDiagnostic").AddComponent<PassthroughDiagnostic>();
        }

        IEnumerator Start()
        {
            for (int i = 0; i < 4; i++)
            {
                yield return new WaitForSecondsRealtime(i == 0 ? 3f : 6f);
                Report();
            }
            Destroy(gameObject);
        }

        static void Report()
        {
            var cam = Camera.main;
            var cm = cam != null ? cam.GetComponent<ARCameraManager>() : null;
            var session = FindFirstObjectByType<ARSession>();
            var msg = "[SGI][Passthrough] dispositivo=" + XRSettings.loadedDeviceName + " activo=" + XRSettings.isDeviceActive
                + " | AR Session: " + (session == null ? "NO HAY" : session.enabled + " estado=" + ARSession.state)
                + " | ARCameraManager: " + (cm == null ? "NO HAY" : "enabled=" + cm.enabled + " subsistema=" + (cm.subsystem == null ? "NULL" : "running=" + cm.subsystem.running))
                + " | cámara: " + (cam == null ? "NO HAY" : cam.clearFlags + " fondo=" + cam.backgroundColor);
            Debug.Log(msg);
        }
    }
}
