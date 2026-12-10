using SGI.Shared;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SGI.World
{
    /// <summary>
    /// Teclas de prueba de la Persona A en el editor:
    ///   Z: aparece un zombi a 3 m delante de la cámara · X: elimina todos los zombis
    ///   V: depuración de la sala on/off · O: cambia el modo de oclusión (Off/Depth/Mesh/Hybrid)
    ///   Mayús + 1-4: aparece un zombi de cada tipo (caminante, trepador, saltador, reptante). Mayús + 5: el jefe (A13).
    ///   (Sin Mayús, 1-4 son las posturas de la mano del simulador de B.)
    ///   B: un zombi recibe el daño de un disparo (útil para ver la muerte sin las manos)
    /// </summary>
    public class WorldDebugKeys : MonoBehaviour
    {
        [SerializeField] float spawnDistance = 3f;
        [SerializeField] float debugDamage = 25f;

        void Update()
        {
            var kb = Keyboard.current;
            if (kb == null) return;

            if (kb.zKey.wasPressedThisFrame) SpawnInFront();
            if (kb.xKey.wasPressedThisFrame) ZombieSpawner.KillAll();
            if (kb.vKey.wasPressedThisFrame) SceneDebug.Show(!SceneDebug.Visible);
            if (kb.oKey.wasPressedThisFrame)
            {
                var next = (OcclusionMode)(((int)Occlusion.Mode + 1) % 4);
                Occlusion.SetMode(next);
                Debug.Log($"[A] Modo de oclusión: {next}");
            }
            if (kb.bKey.wasPressedThisFrame) HitFirst();
            // Mayús + 1 caminante · 2 trepador · 3 saltador · 4 reptante (a 3 m, delante de la cámara)
            if (kb.shiftKey.isPressed)
            {
                if (kb.digit1Key.wasPressedThisFrame) SpawnInFront(ZombieTypes.Walker);
                if (kb.digit2Key.wasPressedThisFrame) SpawnInFront(ZombieTypes.Climber);
                if (kb.digit3Key.wasPressedThisFrame) SpawnInFront(ZombieTypes.Jumper);
                if (kb.digit4Key.wasPressedThisFrame) SpawnInFront(ZombieTypes.Crawler);
                if (kb.digit5Key.wasPressedThisFrame) SpawnBossInFront();
            }
        }

        void SpawnInFront(ZombieTypes? type = null)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 fwd = cam.transform.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            Vector3 pos = cam.transform.position + fwd.normalized * spawnDistance;
            var z = type.HasValue ? ZombieSpawner.Spawn(pos, type.Value) : ZombieSpawner.Spawn(pos);
            if (z == null) Debug.Log("[A] No se puede crear otro zombi (máximo alcanzado).");
        }

        void SpawnBossInFront()
        {
            if (ZombieSpawner.SpawnBossInFront(spawnDistance) == null) Debug.Log("[A] No se puede crear el jefe (máximo alcanzado).");
        }

        void HitFirst()
        {
            if (ZombieSpawner.Instance == null) return;
            foreach (var z in ZombieSpawner.Instance.All)
            {
                if (z == null || !z.gameObject.activeSelf || !z.IsAlive) continue;
                z.TakeDamage(new DamageInfo(debugDamage, z.transform.position + Vector3.up, z.transform.forward, DamageSource.Debug));
                break;
            }
        }
    }
}
