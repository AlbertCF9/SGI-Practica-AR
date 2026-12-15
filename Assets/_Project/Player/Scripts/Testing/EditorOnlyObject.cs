using UnityEngine;
using UnityEngine.XR;

namespace SGI.Player
{
    /// <summary>
    /// Objetos que solo sirven para probar en el editor sin gafas (por ejemplo, un suelo virtual).
    /// Se desactivan en las gafas para no tapar el passthrough.
    /// </summary>
    public class EditorOnlyObject : MonoBehaviour
    {
        void Start()
        {
            if (!Application.isEditor || XRSettings.isDeviceActive) gameObject.SetActive(false);
        }

        void Update()
        {
            // OpenXR activa el visor durante BeforeRender, después de Start().
            if (XRSettings.isDeviceActive) gameObject.SetActive(false);
        }
    }
}
