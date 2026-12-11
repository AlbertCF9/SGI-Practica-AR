# Persona B · Jugador, Poderes, Efectos y Control

## Qué hay hecho

| Semana | Tarea | Scripts |
|---|---|---|
| 1 | B1 Gestos | `Hands/HandTracker.cs`, `Hands/HandSimulator.cs`, `Gestures/GestureDetector.cs`, `Gestures/GestureDebugView.cs` |
| 1 | B2 Disparo rápido | `Powers/QuickShot.cs`, `Powers/EnergyBolt.cs`, `Powers/ImpactFx.cs` |
| 1 | B6 Jugador | `PlayerCore/PlayerHealth.cs`, `PlayerCore/DamageVignette.cs`, `PlayerCore/DeathScreen.cs` |
| 2 | B12 Manchas | `Effects/DecalManager.cs`, `Effects/DecalTextures.cs` |
| 2 | B13 GORE | `Effects/GoreSystem.cs` |
| 2 | B3 Rayo cargado | `Powers/ChargedBeam.cs` |
| 2 | B7a Menú (+ B7b) | `UI/WristMenu.cs`, `UI/MenuButton.cs`, `UI/TextBinding.cs` |
| 3 | B4 Escudo | `Powers/EnergyShield.cs` |
| 3 | B5 Ataque definitivo | `Powers/UltimateAttack.cs` |
| 3 | B8 Director de oleadas | `Game/WaveDirector.cs` |
| 4 | B9 HUD | `UI/GameHud.cs`, `Game/ScoreKeeper.cs` |
| 4 | B10 Flujo de juego | `Game/GameFlow.cs`, `UI/PokePanel.cs`, `UI/UiText.cs` |
| 4 | B11 Sonido y efectos | `Common/ProceduralSfx.cs`, `Common/SfxPool.cs`, `Effects/FxTextures.cs` |
| — | Pruebas | `Testing/*`, `Editor/SmokeTestB.cs` |

Contratos compartidos con A: `Assets/_Project/Shared/Scripts` (`IDamageable`, `GameEvents`, `PlayerRef`, `GameSettings`, `Layers`).

## Prefabs para la escena principal (mix)

| Prefab | Dónde va |
|---|---|
| `P_PlayerBody` | Hijo de la cámara (vida, viñeta de daño) |
| `P_PlayerSystems` | En la raíz de la escena (manos, gestos, poderes, menú, pantalla de muerte) |
| `P_EffectsSystems` | En la raíz de la escena (manchas y GORE) |

## Menús del editor

- **SGI › Configurar proyecto (capas, XR y ajustes)**: capas comunes, OpenXR para Quest 3, Android y `GameSettings`.
- **SGI › B · Regenerar materiales y prefabs**: vuelve a generar los materiales y prefabs del jugador (no hay escena propia).
- **SGI › B · Prueba automática (Play)**: en `Sandbox_A` coloca tres dianas, simula las manos y comprueba disparo, gore, rayo, menú, daño y limpiar sala.
- **SGI › A+B · Prueba de integración (Play)**: en `Sandbox_A`, los poderes de B matan a los zombis de A, el GORE mancha
  la sala falsa y `KillAll` (reiniciar) no deja sangre ni cuenta como eliminación.

## Probar en el editor (sin gafas)

Abrir `World/Scenes/Sandbox_A` (la única escena del proyecto) y pulsar Play.

| Tecla | Acción |
|---|---|
| Botón derecho del ratón + mover | Mirar |
| WASD | Moverse |
| 1 / 2 / 3 / 4 / 0 | Mano derecha: pistola / puño / abierta / pellizco / relajada |
| Espacio | Bajar el pulgar (dispara si la mano está en pistola) |
| C (mantener) y soltar | Cargar el rayo con las dos manos y, al soltar, empujar y disparar |
| G (mantener) | Puño izquierdo levantado: escudo (la derecha puede seguir disparando) |
| 2 + U y después 3 | Ataque definitivo: puño con la palma arriba (acumular) y abrir (explotar). Antes: Menú › Poderes › Cargar al 100 % |
| Q (mantener) | Palma izquierda hacia la cara (abre el menú) |
| M | Fijar o soltar el menú (para usarlo con el ratón) |
| Clic izquierdo | Pulsar botones del menú |
| U / E | Palma derecha arriba / mano izquierda abierta |
| F | Disparo automático on/off |
| K / L | Recibir 15 de daño / morir |
| H | Depuración de manos on/off |

## Gestos en las gafas

| Gesto | Acción |
|---|---|
| Índice estirado y el resto cerrados | Pistola: aparece un brillo en la punta del dedo |
| Bajar el pulgar hacia el lateral del índice | Disparo rápido |
| Juntar las manos abiertas, con las palmas hacia delante | Cargar el rayo (esfera entre las manos) |
| Empujar las manos hacia delante | Disparar el rayo (mínimo 35 % de carga) |
| Separar las manos sin empujar | Cancelar la carga |
| Puño izquierdo levantado delante del pecho | Escudo: bloquea los golpes que vienen de delante; dura 4 s y se recarga. Con la derecha se puede disparar a la vez |
| Puño con la palma al cielo (barra llena) y abrir la mano | Ataque definitivo: explosión de 4 m, quemaduras alrededor y aviso a A para cerrar los portales |
| Mirarse la palma izquierda | Abrir el menú; se pulsa con la punta del índice derecho |

Si la flecha amarilla (normal de la palma) sale del dorso, marcar `Invert Palm Normal` en `HandTracker`.
Los umbrales se ajustan en el menú (Poderes › Sensibilidad), en `GestureDetector` y en `ChargedBeam`.

## Menú (pestañas)

- **Modo**: libre u oleadas, duración de la oleada, descanso y dificultad inicial.
- **Zombis**: zombis por segundo, portales activos, puerta, máximo a la vez, tipos, tamaño y velocidad.
  Botones **Aparecer zombi** (delante, sin meterlo en una pared) y **Eliminar zombis**, para probar en las gafas sin teclado.
- **Gore**: nivel 0–3, color de la sangre, límite de manchas y "Limpiar sala".
- **Poderes**: color de la energía, ayuda para apuntar, sensibilidad de los gestos, disparo automático, modo de carga del
  ataque definitivo (tiempo, eliminaciones o mixta) y "Cargar al 100 %".
- **Depurar**: ver manos, ver malla y planos, modo de oclusión, pausa y reiniciar (elimina zombis, limpia la sala y reaparece).

## GORE

| Nivel | Qué pasa al morir un zombi |
|---|---|
| 0 | Se desintegra en ceniza; sin manchas. A consulta `GoreSystem.Disintegrate` para la animación de muerte |
| 1 | Pocas gotas y manchas pequeñas que desaparecen a los 10 s |
| 2 | Salpicaduras normales; las manchas se borran al empezar la siguiente oleada |
| 3 | Chorros grandes, manchas permanentes, charco en el suelo, goteo en paredes y gotas que caen del techo |

Las manchas se colocan lanzando rayos contra la sala real en la dirección del golpe y aparecen
sincronizadas con las gotas visibles. Es más fiable y más barato en Quest 3 que las colisiones de partículas.

## Ciclo de juego (B9, B10, B11)

- **Inicio**: panel delante con el estado de la sala (o cómo configurarla), los gestos y los botones **Modo libre** y
  **Oleadas** (se tocan con el índice derecho; en el editor, clic o **Intro**).
- **HUD** (solo con partida): oleada y tiempo, puntos y combo, vida y zombis vivos, a la altura del horizonte. Flechas
  rojas en el borde de la vista hacia los portales que avisan fuera del campo de visión. "+puntos" donde muere cada zombi.
- **Puntos**: 100 × dificultad × combo (hasta ×5 si se elimina otro zombi en menos de 3 s). Récord por modo en PlayerPrefs.
- **Fin** (modo oleadas): al caer se acaba la partida y aparecen los resultados (oleada, puntos, récord, eliminaciones,
  precisión) con **Reintentar** e **Inicio**. En el modo libre se reaparece a los 3 s.
- Los textos de la interfaz usan `UiText.Font` (cola 3102) y los paneles la cola 3100: siempre por encima de las manchas.
- Prueba: **SGI › B · Prueba del ciclo de juego (Play)** (19 comprobaciones).

## Director de oleadas (B8)

- Menú › Modo › **Partida en marcha** la empieza o la para (al parar se eliminan los zombis).
- **Modo libre**: `zombiesPerSecond` zombis por segundo hasta `maxZombies`, por los portales de A.
- **Modo oleadas**: oleadas de `waveDuration` segundos con descanso de `waveBreak`, anunciadas con texto y bocina,
  y con `GameEvents.WaveStarted`. Dificultad = `startDifficulty` + oleada − 1. Por cada nivel: +25 % de ritmo,
  +8 % de velocidad, +15 % de vida y +1 zombi a la vez; cada 2 niveles, un portal más.
- Mientras el jugador está caído no aparecen zombis nuevos. Cambiar el modo durante la partida la reinicia.

## Ataque definitivo

- La barra está sobre la muñeca izquierda y late cuando está llena.
- Se carga con el tiempo (90 s) y con cada eliminación (15). Las eliminaciones de la propia explosión no cuentan.
- Al estallar lanza `GameEvents.UltimateTriggered(centro, radio)` (contrato nuevo): A cierra ahí los portales.

## Notas

- Con las manos no hay vibración: el aviso de daño es la viñeta roja y el sonido.
- **Volumen:** `GameSettings.sfxVolume` (60 % por defecto, Menú › Modo › Volumen) se aplica a `AudioListener.volume`.
  `SfxPool` atenúa las copias de un mismo sonido que suenan a la vez y no pasa de 4.
- `DeathScreen` y la reaparición automática son provisionales hasta B10 (flujo de juego).
- Los poderes lanzan `GameEvents.PowerImpacted` al chocar con superficies, y `DecalManager` deja la quemadura.
- `TargetDummy` lanza `GameEvents.ZombieKilled` al morir, para probar el GORE sin los zombis de A.
- A puede usar `DecalManager.Instance.Spawn(...)` para marcas de garras o pisadas.
