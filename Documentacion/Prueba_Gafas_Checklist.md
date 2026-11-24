# Primera prueba con las Meta Quest 3: lista de comprobación

Objetivo: comprobar en ~45 minutos todo lo que en el editor no se puede ver, y **apuntar valores**
para ajustar después. Rellenad la columna "Resultado" (✅ / ⚠️ / ❌) y las notas.

## 0. Antes de empezar (10 min)

| # | Paso | Resultado |
|---|---|---|
| 0.1 | Gafas en **modo desarrollador** y cable USB-C, o Meta Horizon Link activo en el PC | |
| 0.2 | En las gafas: **Ajustes › Entorno físico › Configuración del espacio**. Marcar paredes, **puerta**, **ventana** y los muebles (mesa, sofá, estantería) | |
| 0.3 | Activar **seguimiento de manos** (Ajustes › Movimientos › Seguimiento de manos) y dejar los mandos | |
| 0.4 | En Unity: abrir `Sandbox_A` (la escena integrada, la primera de la build) | |
| 0.5 | **Rápido**: Play con Link. **Rendimiento y oclusión**: build con File › Build Profiles › Meta Quest › Build | |
| 0.6 | Aceptar el permiso de **escena** si lo pide la app | |

## 1. Passthrough y sala real (Persona A)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 1.1 | Se ve la sala real (passthrough), sin fondo negro | Al arrancar | |
| 1.2 | El suelo virtual del editor **no** aparece | Mirar al suelo | |
| 1.3 | Se detectan planos, puerta y muebles | Menú › Depurar › **Ver malla y planos** | ¿Cuántos? ¿Coinciden con lo real? |
| 1.4 | La caja de la mesa coincide con la mesa real | Con la depuración activa | Desfase aproximado: ___ cm |
| 1.5 | La puerta está detectada | La caja de la puerta es amarilla | |

## 2. Manos y gestos (Persona B)

Activar **Ver manos** en Menú › Depurar: sobre cada mano sale su postura y 5 números (extensión de los dedos, de 0 a 1).

| # | Gesto | Qué apuntar | Resultado / notas |
|---|---|---|---|
| 2.1 | La **flecha amarilla** sale de la **palma** (no del dorso) | Si sale del dorso: `HandTracker › Invert Palm Normal` | |
| 2.2 | **Pistola**: índice estirado y el resto cerrados → "PISTOLA" y brillo en el dedo | Extensión del índice con la mano estirada: ___ · con el puño: ___ | |
| 2.3 | **Disparo**: bajar el pulgar | ¿Se dispara cada vez? ¿Se dispara sin querer? | |
| 2.4 | **Rayo cargado**: juntar las manos abiertas con las palmas hacia delante; empujar | ¿Se ve la esfera? ¿Cuesta disparar? | |
| 2.5 | **Escudo**: cruzar los brazos con las palmas hacia fuera | ¿Aparece la barrera? ¿Se confunde con el rayo? | |
| 2.6 | **Ataque definitivo**: Menú › Poderes › *Cargar al 100 %*; puño con la palma al cielo; abrir la mano | ¿Se ve la barra en la muñeca? ¿Explota al abrir? | |
| 2.7 | **Menú**: mirarse la palma izquierda; pulsar con el índice derecho | ¿Altura cómoda? ¿Los botones responden? ¿Pulsaciones sin querer? | |
| 2.8 | Si algún gesto falla mucho: Menú › Poderes › **Sensibilidad de los gestos** | Valor que funciona mejor: ___ % | |

## 3. Zombis y oclusión (A y B)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 3.1 | Aparece un zombi | Menú › Zombis › **Aparecer zombi** | |
| 3.2 | El tamaño parece adecuado (no ocupa toda la vista) | Dejar que se acerque | Tamaño ideal en el menú: ___ % |
| 3.3 | El zombi queda **tapado por los muebles reales** | Ponerse de forma que una mesa quede delante. Oclusión: *Malla* | |
| 3.4 | El zombi queda **tapado por la mano** al ponerla delante | Oclusión: *Híbrida*. Comparar con *Sin oclusión* | Nuevo shader `SGI/OccludableLit`: ¿bordes limpios o parpadeo? |
| 3.5 | Si la mano no tapa o lo corta todo | Ajustar `M_ZombieSkin` y `M_ZombieCloth`: *Margen de profundidad* y *Borde suave* | Valores que funcionan: ___ |
| 3.6 | Matar zombis con la pistola y el rayo | Gore en el nivel 2 | |
| 3.7 | La sangre se queda **pegada a las paredes y al suelo reales** | Mirar de lado | ¿Flota? ¿Se mete dentro de la pared? |
| 3.8 | El zombi ataca y aparece la viñeta roja; el escudo lo bloquea | Dejar que se acerque y cruzar los brazos | |
| 3.9 | Gore 0 (ceniza) y gore 3 (goteo en la pared) | Menú › Gore | |
| 3.10 | Reiniciar no deja sangre | Menú › Depurar › Reiniciar | |

## 4. Rendimiento y comodidad (solo con build)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 4.1 | FPS estables con 5–10 zombis y manchas | Meta Quest Developer Hub › Performance, o Meta Horizon › OVR Metrics Tool | FPS: ___ |
| 4.2 | No marea: viñeta, explosión, escudo delante de la cara | Probar con alguien que no lo haya usado | |
| 4.3 | El sonido 3D indica de dónde vienen | Con los ojos cerrados | |

## 5. Después de la prueba

- Enviar las notas a quien corresponda: A para sala, oclusión y zombis; B para gestos, menú, poderes y gore.
- Los valores apuntados (umbrales, sensibilidad, márgenes) se pasan a `GameSettings`, a los componentes
  (`GestureDetector`, `ChargedBeam`, `EnergyShield`) o a los materiales.
