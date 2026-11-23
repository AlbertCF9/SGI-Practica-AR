using SGI.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SGI.Player
{
    /// <summary>
    /// Teclas de prueba en el editor:
    ///   K: el jugador recibe 15 de daño · L: el jugador muere · H: depuración de manos on/off
    ///   F: alterna el disparo automático
    /// </summary>
    public class PlayerDebugKeys : MonoBehaviour
    {
        [SerializeField] float damagePerHit = 15f;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;
            var settings = GameSettings.Instance;

            if (kb.kKey.wasPressedThisFrame) Hit(damagePerHit);
            if (kb.lKey.wasPressedThisFrame) Hit(9999f);
            if (kb.hKey.wasPressedThisFrame)
            {
                settings.showHandDebug = !settings.showHandDebug;
                settings.NotifyChanged();
            }
            if (kb.fKey.wasPressedThisFrame)
            {
                settings.quickShotAutoFire = !settings.quickShotAutoFire;
                settings.NotifyChanged();
                Debug.Log($"[Debug] Disparo automático: {settings.quickShotAutoFire}");
            }
        }

        void Hit(float amount)
        {
            var p = PlayerRef.Damageable;
            if (p == null) return;
            Vector3 pos = PlayerRef.Head ? PlayerRef.Head.position : Vector3.zero;
            p.TakeDamage(new DamageInfo(amount, pos, Vector3.back, DamageSource.Debug));
        }
    }
}
