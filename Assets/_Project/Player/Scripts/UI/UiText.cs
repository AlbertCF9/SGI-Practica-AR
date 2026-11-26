using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Fuente de los textos de la interfaz. Su material se dibuja después de los paneles y de las manchas
    /// (cola 3102), para que ni la sangre ni las quemaduras queden por encima del texto.
    /// </summary>
    public static class UiText
    {
        public const int TextQueue = 3102;
        static Font s_Font;

        public static Font Font
        {
            get
            {
                if (s_Font == null)
                {
                    s_Font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                    s_Font.material.renderQueue = TextQueue;
                }
                return s_Font;
            }
        }
    }
}
