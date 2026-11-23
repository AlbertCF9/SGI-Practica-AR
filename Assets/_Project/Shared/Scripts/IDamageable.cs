using UnityEngine;

namespace SGI.Shared
{
    /// <summary>Origen del daño. Sirve para efectos, puntuación y estadísticas.</summary>
    public enum DamageSource
    {
        Debug,
        QuickShot,     // Disparo rápido (pistola con los dedos)
        ChargedBeam,   // Rayo cargado
        Ultimate,      // Ataque definitivo
        Zombie,        // Ataque de un zombi al jugador
    }

    /// <summary>Datos de un golpe.</summary>
    public struct DamageInfo
    {
        public float amount;
        public Vector3 point;      // Punto de impacto (mundo)
        public Vector3 direction;  // Dirección del golpe (normalizada)
        public DamageSource source;

        public DamageInfo(float amount, Vector3 point, Vector3 direction, DamageSource source)
        {
            this.amount = amount;
            this.point = point;
            this.direction = direction;
            this.source = source;
        }
    }

    /// <summary>
    /// CONTRATO COMPARTIDO (A y B).
    /// Todo lo que se puede herir: zombis (A), jugador (B) y dianas de prueba.
    /// </summary>
    public interface IDamageable
    {
        bool IsAlive { get; }
        void TakeDamage(DamageInfo info);
    }
}
