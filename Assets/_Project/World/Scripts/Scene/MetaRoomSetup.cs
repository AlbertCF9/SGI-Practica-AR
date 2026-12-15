using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.OpenXR.Features.Meta;

namespace SGI.World
{
    /// <summary>
    /// (Ya no hay botón en el menú: se pulsaba sin querer y abría el escaneo. La sala se escanea en Ajustes.)
    /// Abre desde el juego el escaneo de la sala de Meta (Space Setup / scene capture), sin tener que salir a
    /// Ajustes. Antes se asegura de que la app tiene el permiso de datos espaciales (USE_SCENE): sin él las gafas
    /// no comparten la sala aunque esté escaneada. Al volver al juego, FallbackRoom vuelve a pedir la sala.
    /// </summary>
    public static class MetaRoomSetup
    {
        const string ScenePermission = "com.oculus.permission.USE_SCENE";

        /// <summary>Último resultado, para enseñarlo en el panel de inicio.</summary>
        public static string LastMessage { get; private set; } = "";

        public static void Request()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!UnityEngine.Android.Permission.HasUserAuthorizedPermission(ScenePermission))
            {
                var callbacks = new UnityEngine.Android.PermissionCallbacks();
                callbacks.PermissionGranted += _ => { LastMessage = "Permiso concedido: abriendo el escaneo..."; Capture(); };
                callbacks.PermissionDenied += _ => LastMessage = PermissionHelp;
                callbacks.PermissionDeniedAndDontAskAgain += _ => LastMessage = PermissionHelp;
                UnityEngine.Android.Permission.RequestUserPermission(ScenePermission, callbacks);
                LastMessage = "Acepta el permiso de datos espaciales en la ventana de las gafas.";
                return;
            }
#endif
            Capture();
        }

        const string PermissionHelp =
            "Sin permiso de datos espaciales. Ajustes › Privacidad y seguridad › Permisos de apps ›\n" +
            "Datos espaciales › activa Aula Zero y vuelve a abrir el juego.";

        static void Capture()
        {
            var session = Object.FindAnyObjectByType<ARSession>();
            var meta = session != null ? session.subsystem as MetaOpenXRSessionSubsystem : null;
            if (meta == null)
            {
                LastMessage = Application.isEditor ? "El escaneo de Meta solo funciona en las gafas." : "No se ha podido abrir el escaneo de Meta.";
                return;
            }
            bool ok = meta.TryRequestSceneCapture();
            LastMessage = ok
                ? "Escanea la sala con las gafas (paredes, puerta y muebles) y al terminar vuelve al juego."
                : "Las gafas no han abierto el escaneo. Ciérralo todo y hazlo en Ajustes › Entorno físico › Configuración del espacio.";
            Debug.Log("[SGI] Escaneo de la sala de Meta: " + (ok ? "abierto" : "rechazado"));
        }
    }
}
