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

## Semana 2 (A3, A4, A5, A7) — hecha por Henry en la rama `henry`

| Tarea | Scripts |
|---|---|
| A7 Rutas por la sala | `Scripts/Navigation/RoomNavMesh.cs` (NavMesh en tiempo real y `NavPathFollower`) |
| A3 Puerta y puntos de aparición, portales a mano | `Scripts/Portals/PortalManager.cs` |
| A4 Portales | `Scripts/Portals/Portal.cs`, recorte `_ClipPlane` en `Shaders/SGI_OccludableLit.shader` |
| A5 Avisos | `Portal.cs`: grieta, luz roja, gruñido 3D y `GameEvents.PortalOpening` |
| Pruebas | `Editor/SmokeTestW2.cs` (menú **SGI › A · Prueba semana 2**) |

- **NavMesh**: se genera de forma asíncrona con los colisionadores de las capas SceneMesh, Furniture y Default
  (agente de radio 0,22 m y altura 1,3 m). Se rehace 1,5 s después de que cambie la sala.
- **Zombi**: `Zombie.ActivateEmerging(dentro, dirección, plano, distancia)` lo hace salir de la pared. Mientras
  está en el estado `Emerging`, el shader descarta lo que queda detrás del plano. Al andar sigue la ruta
  (`NavPathFollower`); sin NavMesh va en línea recta. `ApplyDifficulty(velocidad, vida)` lo usan las oleadas.
- **Puntos de aparición**: la puerta más grande, más puntos cada 1,3 m en las paredes, a más de 1 m de puertas
  y ventanas. Se descartan los que tienen un mueble delante (`Physics.CheckBox`) o quedan fuera de la NavMesh.
- **Portales activos**: `GameSettings.activePortals` en las paredes (los colocados a mano primero; después, los
  más separados entre sí), más la puerta si `doorActive`. `PortalManager.RequestSpawn(max)` empieza el aviso de
  3 s y después sale el zombi. `CloseAll(segundos)` los cierra; el ataque definitivo los cierra 5 s.
- **Portales a mano**: menú › Depurar › *Colocar portales (pellizco)* y pellizcar con la mano derecha apuntando a
  una pared (se ve una vista previa). *Quitar* los elimina.
- Si la sala no tiene paredes detectadas, los zombis aparecen delante del jugador levantándose del suelo.

## Semana 3 (A8, A9, A10)

| Tarea | Scripts |
|---|---|
| A9 Cuatro tipos de zombi | `Scripts/Zombies/ZombieTraits.cs` (números y color de cada tipo), `Zombie.SetType`, `ZombieSpawner.Spawn(pos, tipo)` |
| A8 Muebles | `ZombieTraits.cs` (`FurnitureCrossing`: geometría) y `Zombie.cs` (estados `Crossing` y `Hiding`), poses en `ZombieAnimator.cs` |
| A10 Cercanía y contorno | `Shaders/SGI_OccludableLit.shader` (transparencia de cerca y pase `OccludedOutline`) |
| Pruebas | `Editor/SmokeTestW3.cs` (menú **SGI › A · Prueba semana 3**) |

**Tipos** (el menú de B los activa con `GameSettings.allowedTypes`; cada zombi que aparece elige uno al azar entre los permitidos):

| Tipo | Vida | Velocidad | Con los muebles | Contorno |
|---|---|---|---|---|
| Caminante | 50 | ×1,0 | Rodea por la NavMesh | verde |
| Trepador | 60 | ×0,9 | Se sube a muebles de hasta 1,15 m y los cruza por encima | naranja |
| Saltador | 35 | ×1,2 | Salta los muebles de hasta 1 m (máx. 2,2 m de ancho) y da saltos en el suelo | rojo |
| Reptante | 40 | ×0,75 | Va tumbado a ras de suelo y pasa por debajo de las mesas (hueco libre ≥ 0,4 m) | violeta |

- **Cruzar muebles**: el trepador, el saltador y el reptante miran si la línea recta hacia el jugador corta un mueble
  (`FurnitureCrossing.TryFind`). Si pueden cruzarlo, van derechos a él en vez de rodearlo y lo cruzan.
- **Esconderse**: cuando el jugador mira a un zombi (menos de 35°) a entre 2,5 y 7 m, un caminante, trepador o reptante puede
  ir detrás de un mueble que lo tape de la vista, se agacha 1,6–3,2 s y vuelve a salir. El saltador no se esconde.
  `Zombie.HidingEnabled` lo apaga y `Zombie.HideChance` ajusta la probabilidad.
- **Transparencia de cerca (A10)**: lo que se acerca a menos de 0,9 m de la cámara se hace transparente hasta un 25 % a 0,35 m,
  para que nunca tape la vista (parámetros `_NearStart`, `_NearEnd`, `_NearMinAlpha` del material).
- **Contorno tapado (A10)**: cuando un mueble o una pared (la malla oclusora) tapa a un zombi, se dibuja su silueta con el color
  de su tipo (`_OutlineAlpha`). Usa el buffer de plantilla para no pintarse encima del propio zombi.
- Teclas de prueba: **Mayús + 1** caminante, **Mayús + 2** trepador, **Mayús + 3** saltador, **Mayús + 4** reptante
  (delante de la cámara, a 3 m). Sin Mayús, 1–4 son las posturas de la mano del simulador de B.
- `SmokeTestA` pide caminantes explícitamente (`Spawn(pos, ZombieTypes.Walker)`): con tipos al azar, un trepador
  (60 de vida) no moría con dos disparos y la prueba fallaba en cadena.
- Los muebles se toman de las cajas de Meta, que son macizas: para el reptante solo cuentan las de tipo mesa, y se supone un
  tablero de 10 cm sobre patas.

Pendiente: A13 (jefe), A14 (rendimiento).

## Pendiente / limitaciones conocidas

- **Oclusión por profundidad de los zombis**: AR Foundation solo ocluye materiales con un *shader de oclusión*
  (palabras clave `XR_HARD_OCCLUSION` / `XR_SOFT_OCCLUSION`; ejemplos en el repositorio `arfoundation-samples`,
  carpeta `Assets/Shaders/Occlusion`). Los zombis usan ahora URP/Lit, así que **la oclusión por sensor aún no los
  afecta**. La oclusión por malla (muebles y paredes) sí funciona con cualquier material. Hay que cambiar el
  material de los zombis cuando se pruebe en las gafas.
- **Sin probar en las gafas**: planos, cajas y malla de Meta, el permiso `com.oculus.permission.USE_SCENE` y el
  rendimiento solo se han verificado por compilación y en el editor con la sala falsa.
- Subirse, saltar, pasar por debajo y esconderse (A8) y los tipos (A9) se han probado solo en la sala falsa del editor.
- **Movimiento natural (26/11, revisión de B):** `ZombieAnimator` mide la velocidad real y la usa para el ciclo de
  pasos (sin patinar), funde las posturas al cambiar de estado (~0,1 s) y da a cada zombi una cojera, una
  inclinación de cabeza y unos brazos propios. `Zombie` avanza a tirones al ritmo del paso (`ZombieAnimator.Gait`),
  arranca poco a poco al volver a andar y se separa de los demás zombis (`Separate`, radio 0,5 m) al andar y atacar.
- Los zombis son figuras de primitivas animadas por código; se pueden cambiar por un modelo con animaciones
  manteniendo `Zombie` y los pivotes de `ZombieAnimator`.
