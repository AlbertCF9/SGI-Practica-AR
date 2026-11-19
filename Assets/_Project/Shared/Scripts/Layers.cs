using UnityEngine;

namespace SGI.Shared
{
    /// <summary>
    /// CONTRATO COMPARTIDO: capas comunes. Las crea el menú SGI › Configurar proyecto.
    /// </summary>
    public static class Layers
    {
        public const string SceneMesh = "SceneMesh";   // Malla y planos de la sala real
        public const string Furniture = "Furniture";   // Cajas de los muebles reales
        public const string Zombie = "Zombie";
        public const string Player = "Player";
        public const string Power = "Power";           // Proyectiles y efectos de los poderes

        /// <summary>Capas por defecto para crear (índice → nombre).</summary>
        public static readonly (int index, string name)[] Defaults =
        {
            (8, SceneMesh), (9, Furniture), (10, Zombie), (11, Player), (12, Power),
        };

        public static int Index(string name) => LayerMask.NameToLayer(name);

        /// <summary>Máscara con la que chocan los poderes: todo menos jugador, poderes e Ignore Raycast.</summary>
        public static int PowerHitMask
        {
            get
            {
                int mask = ~0;
                foreach (var n in new[] { Player, Power, "Ignore Raycast", "UI" })
                {
                    int i = LayerMask.NameToLayer(n);
                    if (i >= 0) mask &= ~(1 << i);
                }
                return mask;
            }
        }
    }
}
