# Planificación del equipo (uso interno)

Guía para seguir el avance. **No forma parte de la entrega**: la documentación oficial es
`SGI-Practica-AR - Documentacion.docx/.pdf`.

Estado a 11/12/2026 (todo integrado en `main`). Leyenda: ✅ hecho · 🧪 hecho, falta probar en las gafas · ⏳ pendiente.

## Roles

| | Persona A: Mundo, Zombis y Oclusión | Persona B: Jugador, Poderes, Efectos y Control |
|---|---|---|
| Responsable | Albert Casamitjana Formiga | Henry Javier Pebe Reyes |
| Rama | `albert` | `henry` |
| Rúbrica principal | Escena real (30 %) y passthrough (10 %) | Manos (30 %), controles (20 %) y efectos sobre la escena |
| Entrega final | Vídeo de la demo | Documento y guion de la presentación |

## Tareas de la Persona A (37 puntos)

| # | Tarea | Pts | Semana | Estado |
|---|---|---|---|---|
| A1 | Cargar la escena (planos, cajas, malla) y depuración | 2 | S1 | ✅ Permiso de escena antes de los gestores; sala medida con el sensor si Meta no la comparte |
| A2 | Oclusión híbrida con modos | 4 | S1 | 🧪 Shader `SGI/OccludableLit` para los zombis añadido en la revisión |
| A6 | Zombi base (escala según la sala, vida, muerte, reutilización) | 3 | S1 | ✅ |
| A3 | Puerta, ventanas, puntos de aparición, portales a mano | 3 | S2 | 🧪 Hecho por Henry (`PortalManager`) |
| A4 | Portales (efecto, salida enmascarada, `CloseAll`) | 3 | S2 | 🧪 Hecho por Henry (`Portal`, recorte en el shader; se cierran con `UltimateTriggered`) |
| A5 | Avisos en el portal (luz, grieta, sonido 3D, `PortalOpening`) | 1 | S2 | 🧪 Hecho por Henry |
| A7 | Rutas por la sala (NavMesh) | 4 | S2 | 🧪 Hecho por Henry (`RoomNavMesh`, `NavPathFollower`) |
| A8 | Interacción con los muebles (rodear, subirse, esconderse, pasar por debajo) | 5 | S3 | 🧪 Hecho. Desde la oleada 4 saltan los muebles (también en las gafas, validado con la NavMesh); trepar, reptar y esconderse, solo en el editor |
| A9 | Cuatro tipos de zombi | 4 | S3 | 🧪 Hecho en `albert` |
| A10 | Cercanía y visibilidad (transparencia de cerca, contorno tapado) | 3 | S3 | 🧪 Hecho en `albert` (en el shader; falta verlo en las gafas) |
| A13 | Jefe final | 3 | S4 | ✅ `Zombie.MakeBoss` y `BossHealthBar`: cada 3 oleadas, x10 vida, barra de vida, +1000 puntos |
| A14 | Rendimiento (profiler en las gafas) | 2 | S4 | 🧪 `PerformanceMonitor` (FPS, resumen en el log, ahorro adaptativo) y `PerformanceOverlay` (Depurar › Ver rendimiento) |

## Tareas de la Persona B (37 puntos)

| # | Tarea | Pts | Semana | Estado |
|---|---|---|---|---|
| B1 | Sistema de gestos (XR Hands) | 4 | S1 | 🧪 |
| B2 | Disparo rápido (pistola con los dedos) | 2 | S1 | 🧪 |
| B6 | Jugador: vida, viñeta, muerte y reaparición | 2 | S1 | ✅ |
| B12 | Manchas sobre las superficies reales | 4 | S2 | 🧪 |
| B13 | Sistema de GORE | 2 | S2 | ✅ |
| B3 | Rayo cargado | 3 | S2 | 🧪 |
| B7a | Menú en la muñeca (base) | 2 | S2 | ✅ Pellizco deliberado de la mano derecha (sin toques accidentales) |
| B5 | Ataque definitivo | 4 | S3 | 🧪 Adelantado |
| B4 | Escudo | 2 | S3 | 🧪 Adelantado |
| B7b | Menú completo (Zombis, Gore, Poderes) | 2 | S3 | ✅ Adelantado |
| B8 | Director de oleadas (modo libre y modo juego) | 3 | S3 | 🧪 `WaveDirector` (pide zombis a `PortalManager.RequestSpawn`) |
| B9 | HUD (oleada, tiempo, vida, puntos, barra, flechas a los portales) | 3 | S4 | 🧪 Adelantado (`GameHud`, `ScoreKeeper`) |
| B10 | Flujo de juego (inicio, sala escaneada, pausa, game over) | 2 | S4 | ✅ Inicio con dos opciones (Modo libre y Oleadas) elegidas con pellizco (`PinchPointer`) |
| B11 | Sonido y efectos de los poderes | 2 | S4 | 🧪 Adelantado (sonidos sintetizados, confirmación con combo, efectos revisados con capturas, volumen general en el menú) |

## Calendario

| Fecha | Hito | Estado |
|---|---|---|
| 22/11 | Mix 1: escena real y zombi básico con el disparo rápido | ✅ (en `main`, 23/11) |
| 26/11 | **Primera prueba con las gafas** (`Prueba_Gafas_Checklist.md`) | ✅ |
| 29/11 | Mix 2: portales, rutas, sangre, rayo y menú | ✅ |
| 06/12 | Mix 3: muebles, tipos de zombi, oleadas, escudo y ataque definitivo | ✅ |
| 10/12 | Mix final y congelación de funcionalidades | ✅ `henry` fusionada en `main` el 11/12 |
| 11–16/12 | Prueba en el aula, rendimiento, vídeo, documento y ensayo | ⏳ Documento actualizado. Falta verificar en las gafas el Meta XR SDK 210 |
| 17/12 | Entrega en el Racó y presentación | ⏳ |

## Contratos compartidos (`Assets/_Project/Shared`)

- `IDamageable` / `DamageInfo`: todo lo que se puede herir.
- `GameSettings`: todos los parámetros; el menú de B escribe y los sistemas de A leen.
- `GameEvents`: `PortalOpening`, `ZombieSpawned`, `ZombieKilled`, `PlayerHit`, `PlayerDied`,
  `PlayerRespawned`, `WaveStarted`, `PowerImpacted` y `UltimateTriggered` (añadido el 24/11).
- `PlayerRef`: cabeza y vida del jugador para los zombis.
- Ofrece A: `ZombieSpawner.Spawn/SpawnEmerging/KillAll`, `PortalManager.RequestSpawn/CloseAll/PlacePortal`,
  `RoomNavMesh`, `Occlusion.SetMode`, `SceneDebug.Show`, `RoomModel`. `Zombie.ApplyDifficulty` para las oleadas.
  `Zombie.Kill()` es silencioso (no lanza `ZombieKilled`).
- Ofrece B: `DecalManager.Spawn`, `GoreSystem.Disintegrate`, `PlayerHealth.DamageFilter`.

## Flujo de trabajo en GitHub

- Cada uno trabaja en su rama (`albert`, `henry`) y se integra en `main` con pull request.
- Antes de tocar archivos del otro, avisar. Antes de seguir trabajando, traer la rama del otro:
  `git pull origin henry` o `git pull origin albert`.
- La primera escena de la build es `Sandbox_A` (escena integrada).
- Después de cada integración, pasar las seis pruebas del menú SGI: A, A semana 2, A semana 3, B, ciclo de juego y A+B
  (134 comprobaciones el 26/11). Las capturas de aspecto (SGI › A+B · Capturas de aspecto) sirven para revisar cómo se ve.
- En el editor, las teclas 1–4 son las posturas de la mano; Mayús + 1–4 hacen aparecer zombis de cada tipo.

## Riesgos que se confirman con las gafas

| Riesgo | Plan B |
|---|---|
| La puerta no está marcada en Space Setup | Colocar los portales a mano |
| El gesto del rayo (manos juntas) se detecta mal | Palmas hacia delante algo separadas |
| La oclusión del sensor corta mal a los zombis | Ajustar margen y borde suave del material, o usar solo la malla |
| Las manchas flotan o se meten en la pared | Ajustar la separación de `DecalManager` |
| Las rutas por la malla real fallan | Línea recta por el suelo esquivando las cajas |
| Bajan los FPS | Menos zombis y manchas a la vez, y efectos más simples |

## Pendiente

- Verificar en las gafas que el Meta XR SDK 210 (actualizado desde el 209 de `henry`) funciona: passthrough, manos,
  sala de Meta (permiso de datos espaciales) y que la build se instala con SGI › Compilar, instalar y abrir en las gafas.
  Para instalar por USB, las gafas deben tener autorizado este PC (adb devices debe decir `device`, no `unauthorized`).
- Ver en las gafas que desde la oleada 4 los zombis saltan los muebles sin salirse de la sala.
- Ver en las gafas el monitor de rendimiento (Depurar › Ver rendimiento) durante una partida de oleadas.
