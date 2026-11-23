using System;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>Actualiza un TextMesh con un valor cada frame (valores del menú).</summary>
    public class TextBinding : MonoBehaviour
    {
        public TextMesh text;
        public Func<string> get;

        void LateUpdate()
        {
            if (text != null && get != null) text.text = get();
        }
    }
}
