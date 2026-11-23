# Persona A · Mundo, Zombis y Oclusión

## Qué hay hecho (semana 1)

| Tarea | Scripts |
|---|---|
| A1 Escena real | `Scripts/Scene/SceneSurface.cs`, `RoomModel.cs`, `ARSceneLoader.cs`, `SceneDebug.cs` |
| A2 Oclusión híbrida | `Scripts/Occlusion/OcclusionController.cs`, `Shaders/SGI_DepthOccluder.shader` |
| A6 Zombi base | `Scripts/Zombies/Zombie.cs`, `ZombieAnimator.cs`, `ZombieSpawner.cs` |
| — Pruebas | `Scripts/Testing/WorldDebugKeys.cs`, `Editor/SandboxABuilder.cs`, `Editor/SmokeTestA.cs` |

## Prefabs para la escena principal (mix)

| Prefab | Dónde va |
|---|---|
| `P_WorldRig` | **Hijo del XR Origin** (planos, cajas y control de la oclusión) |
| `P_WorldSystems` | En la raíz de la escena (depuración de la sala, generador de zombis, teclas) |

Además, bajo el XR Origin hace falta un objeto con **AR Mesh Manager** (Mesh Prefab = `P_ARMesh`): no puede ir dentro
de un prefab porque exige un XR Origin como padre. Y la cámara principal necesita **AR Occlusion Manager** y **AR Shader Occlusion** (modo suave, shader
`Occlusion/Soft/DepthPreprocessing`). `Sandbox_A` ya los lleva puestos.

## Menús del editor

- **SGI › A · Montar escena Sandbox_A**: regenera materiales, prefabs y la escena `Scenes/Sandbox_A`.
- **SGI › A · Prueba automática (Play)**: comprueba sala, oclusión, zombi, muerte, reutilización y ataque.

## Probar en el editor (sin gafas)

Abrir `Scenes/Sandbox_A` y pulsar Play. La sala falsa (5 × 5,5 m, techo a 2,6 m, puerta, ventana, mesa, sofá y
estantería) solo existe en el editor. Los controles de la mano son los de B (ver `LEEME_PersonaB.md`).

| Tecla | Acción |
|---|---|
| Z | Aparece un zombi a 3 m delante de la cámara |
| B | El primer zombi vivo recibe un disparo (25) |
| X | Elimina todos los zombis |
| V | Depuración de la sala on/off (planos y cajas por colores, con nombre y tamaño) |
| O | Cambia el modo de oclusión: Off → Depth → Mesh → Hybrid |

## Contratos que ofrece A

- `ZombieSpawner.Spawn(Vector3)` → `Zombie` (o `null` si se llega a `GameSettings.maxZombies`). `ZombieSpawner.KillAll()`.
- `Occlusion.SetMode(OcclusionMode)` y `SceneDebug.Show(bool)`: escriben `GameSettings` y avisan; el menú de B hace lo mismo.
- `RoomModel`: `Surfaces`, `Of(tipo)`, `Furniture()`, `FloorY`, `CeilingHeight`, `FloorArea`, `MainDoor()`, `TryGetRoomBounds()`.
- Al morir, el zombi lanza `GameEvents.ZombieKilled(posición del pecho, dirección del golpe)`. Con GORE 0 se desintegra.
- Al aparecer, `GameEvents.ZombieSpawned`. Al atacar, `PlayerRef.Damageable.TakeDamage(... DamageSource.Zombie)`.

## Convenciones de la sala (igual que AR Foundation)

- **Plano**: el transform está en el origen del plano; `+Y` es la normal hacia el interior de la sala; el plano se
  extiende en X (ancho) y Z (alto). `SceneSurface.Center` ya aplica el desplazamiento del centro.
- **Caja de mueble**: el transform está en el centro; `Size` es el tamaño completo en metros.
- Capas: planos y malla en `SceneMesh`, cajas en `Furniture`, zombis en `Zombie`.
- Tipos: se deducen de la clasificación de Meta por nombre (`Floor` → Suelo, `WallFace` → Pared, `DoorFrame` → Puerta,
  `Couch`/`Seat`/`Chair` → Sofá/silla...). `WallArt` y `InvisibleWallFace` se tratan como "Otro".

## Tamaño del zombi

Altura = 1,55 m × `GameSettings.zombieScale` (por defecto 0,85 → 1,32 m). Se limita al 55 % de la altura libre de la
sala y se encoge hasta un 15 % si el suelo mide menos de 12 m². Mínimo 0,9 m.

## Pendiente / limitaciones conocidas

- **Oclusión por profundidad de los zombis**: AR Foundation solo ocluye materiales con un *shader de oclusión*
  (palabras clave `XR_HARD_OCCLUSION` / `XR_SOFT_OCCLUSION`; ejemplos en el repositorio `arfoundation-samples`,
  carpeta `Assets/Shaders/Occlusion`). Los zombis usan ahora URP/Lit, así que **la oclusión por sensor aún no los
  afecta**. La oclusión por malla (muebles y paredes) sí funciona con cualquier material. Hay que cambiar el
  material de los zombis cuando se pruebe en las gafas.
- **Sin probar en las gafas**: planos, cajas y malla de Meta, el permiso `com.oculus.permission.USE_SCENE` y el
  rendimiento solo se han verificado por compilación y en el editor con la sala falsa.
- El zombi camina en línea recta hacia el jugador y atraviesa los muebles hasta A7 (NavMesh) y A8 (muebles).
- Los zombis son figuras de primitivas animadas por código; se pueden cambiar por un modelo con animaciones
  manteniendo `Zombie` y los pivotes de `ZombieAnimator`.
