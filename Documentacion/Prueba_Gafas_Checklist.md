# Prueba con las Meta Quest 3: lista de comprobación

Objetivo: comprobar en las gafas todo lo que en el editor no se puede ver y **apuntar valores** para
ajustarlos después. Rellenad la columna de resultado (✅ / ⚠️ / ❌) con notas.

**Duración:** unos 90 minutos. Si hay poco tiempo, haced primero las filas marcadas con ⭐: son las que
más pesan en la nota (sala real 30 %, manos y gestos 30 %, controles 20 %).

**Reparto:** una persona lleva las gafas y la otra apunta. Cambiad a mitad de la prueba: así cada uno
prueba su parte y se ve qué le cuesta a alguien que no la ha programado.

## 0. Preparación (10 min)

| # | Paso | Resultado |
|---|---|---|
| 0.1 | Gafas en **modo desarrollador** y cable USB-C, o Meta Horizon Link activo en el PC | |
| 0.2 | ⭐ En las gafas: **Ajustes › Entorno físico › Configuración del espacio**. Marcar paredes, **puerta**, **ventana** y los muebles (mesa, sofá, estantería) | |
| 0.3 | Activar el **seguimiento de manos** (Ajustes › Movimientos › Seguimiento de manos) y dejar los mandos | |
| 0.4 | Volumen de las gafas a la mitad (el juego ya tiene su propio volumen en el menú) | |
| 0.5 | En Unity, abrir `Sandbox_A` (la escena integrada, la primera de la build) | |
| 0.6 | **Para probar rápido:** Play con Link. **Para medir el rendimiento y la oclusión:** build desde File › Build Profiles › Meta Quest › Build | |
| 0.7 | Aceptar el permiso de **escena** si lo pide la aplicación | |
| 0.8 | Grabar la sesión: botón Meta › Cámara › Grabar vídeo. Sirve para el vídeo de la demo y para revisar fallos | |

## 1. Pantalla de inicio (B10)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 1.1 | ⭐ Al arrancar aparece el panel **AULA ZERO** delante, a la altura de los ojos | Mirar al frente | ¿Altura cómoda? ¿Demasiado cerca o lejos? |
| 1.2 | El panel dice **"Sala detectada"** con el número de superficies y muebles, y si hay puerta | Leer el texto | Si dice "Buscando la sala...", repetir el paso 0.2 |
| 1.3 | ⭐ Los textos se leen sin esfuerzo (título, gestos y botones) | Leer desde la posición normal | ¿Algún texto pequeño o borroso? |
| 1.4 | ⭐ Los botones **Modo libre** y **Oleadas** se pulsan con la punta del índice derecho | Tocar uno | ¿Hace falta empujar mucho? ¿Se pulsa sin querer? |
| 1.5 | Al girarse más de 45° el panel se vuelve a colocar delante, con suavidad | Girar la cabeza y el cuerpo | |

## 2. Passthrough y sala real (A1)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 2.1 | ⭐ Se ve la sala real (passthrough), sin fondo negro | Al arrancar | |
| 2.2 | El suelo virtual del editor **no** aparece | Mirar al suelo | |
| 2.3 | ⭐ Se detectan los planos, la puerta y los muebles | Menú › Depurar › **Ver malla y planos** | ¿Cuántos? ¿Coinciden con lo real? |
| 2.4 | La caja de la mesa coincide con la mesa real | Con la depuración activa | Desfase aproximado: ___ cm |
| 2.5 | La puerta está detectada | La caja de la puerta es amarilla | |

## 3. Manos y gestos (B1–B5)

Activar **Ver manos** en Menú › Depurar: sobre cada mano salen su postura y 5 números (la extensión de
cada dedo, de 0 a 1). Apuntad los números cuando un gesto falle.

| # | Gesto | Qué apuntar | Resultado / notas |
|---|---|---|---|
| 3.1 | La **flecha amarilla** sale de la **palma** (no del dorso) | Si sale del dorso: `HandTracker › Invert Palm Normal` | |
| 3.2 | ⭐ **Pistola**: índice estirado y el resto de dedos cerrados. Aparece "PISTOLA" y el dedo brilla | Extensión del índice con la mano estirada: ___ · con el puño: ___ | |
| 3.3 | ⭐ **Disparo**: bajar el pulgar | ¿Se dispara cada vez? ¿Se dispara sin querer? Precisión al final de la partida: ___ % | |
| 3.4 | ⭐ **Rayo cargado**: juntar las manos abiertas con las palmas hacia delante y empujar | ¿Se ve la esfera? ¿Cuesta disparar? Tiempo hasta cargarlo: ___ s | |
| 3.5 | ⭐ **Escudo**: cruzar los brazos con las palmas hacia fuera | ¿Aparece el arco? ¿Se confunde con el rayo? | |
| 3.6 | **Ataque definitivo**: Menú › Poderes › *Cargar al 100 %*. Puño con la palma hacia arriba y abrir la mano | ¿Se ve la barra en la muñeca y el anillo en el suelo? ¿Explota al abrir? | |
| 3.7 | ⭐ **Menú**: mirarse la palma izquierda y pulsar con el índice derecho | ¿Altura cómoda? ¿Responden los botones? ¿Pulsaciones sin querer? | |
| 3.8 | Si un gesto falla mucho: Menú › Poderes › **Sensibilidad gestos** | Valor que funciona mejor: ___ % | |
| 3.9 | Probar con luz baja y con las manos cerca del cuerpo | ¿Se pierde el seguimiento? | |

## 4. Portales, puerta y avisos (A3–A5, A7)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 4.1 | ⭐ Antes de cada zombi se abre una **grieta roja** en una pared real, con luz y gruñido | Modo libre a 0,5 zombis/s | ¿Se ve bien la grieta en la pared? ¿Queda pegada o flota? |
| 4.2 | ⭐ El zombi **sale de la pared** (se ve cortado por el plano de la pared mientras sale) | Mirar el portal | ¿Se nota el corte o queda raro? |
| 4.3 | Los zombis también entran **por la puerta real** | Menú › Zombis › *Entran por la puerta* | |
| 4.4 | No se abren portales delante de los muebles ni de la ventana | Observar varias apariciones | |
| 4.5 | ⭐ El sonido indica de qué lado viene el portal | Con los ojos cerrados, señalar el portal | ¿Acierta? |
| 4.6 | **Colocar portales a mano**: Menú › Depurar › *Colocar portales (pellizco)*; pellizcar sobre una pared | Después, *Quitar* | |
| 4.7 | Los zombis **rodean los muebles** reales para llegar al jugador (no los atraviesan) | Ponerse detrás de una mesa | ¿Se quedan atascados en algún sitio? Dónde: ___ |

## 5. Zombis: aspecto, movimiento y oclusión (A6, A8–A10)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 5.1 | ⭐ Aparece un zombi | Menú › Zombis › **Aparecer zombi** | |
| 5.2 | ⭐ El tamaño es adecuado (no ocupa toda la vista) | Dejar que se acerque | Tamaño ideal en el menú: ___ % |
| 5.3 | ⭐ El andar parece natural: los pies no patinan, avanzan a tirones y algunos cojean | Observar a 3 o 4 zombis a la vez | ¿Algo robótico? ¿Qué? |
| 5.4 | Al pasar de andar a atacar (o al esconderse) no hay saltos bruscos de postura | Dejar que se acerquen y alejarse | |
| 5.5 | Varios zombis atacando **no se superponen**: se reparten alrededor | *Máximo a la vez* 6, quedarse quieto | |
| 5.6 | ⭐ Los 4 tipos se distinguen por el contorno: caminante verde, trepador naranja, saltador rojo y reptante violeta | Menú › Zombis › *Tipos* › Todos | |
| 5.7 | **Trepador** se sube a una mesa o caja real y la cruza por encima | *Tipos* › + Trepadores, ponerse detrás de una mesa | ¿Los pies quedan sobre la superficie real? |
| 5.8 | **Saltador** salta un mueble bajo y da saltos por el suelo | *Tipos* › + Saltadores | |
| 5.9 | **Reptante** pasa por debajo de una mesa | *Tipos* › + Reptantes | ¿Atraviesa las patas de la mesa? |
| 5.10 | Los zombis se **esconden detrás de un mueble** al mirarlos (a 2,5–7 m) y vuelven a salir | Mirar fijamente a uno lejano | |
| 5.11 | ⭐ El zombi queda **tapado por los muebles reales** y se ve su **contorno** a través de ellos | Una mesa delante. Oclusión: *Malla* | ¿Se ve bien la silueta? |
| 5.12 | ⭐ El zombi queda **tapado por la mano** al ponerla delante | Oclusión: *Híbrida*. Comparar con *Sin oclusión* | ¿Bordes limpios o parpadeo? |
| 5.13 | Si la mano no tapa o lo corta todo | Ajustar `M_ZombieSkin` y `M_ZombieCloth`: *Margen de profundidad* y *Borde suave* | Valores que funcionan: ___ |
| 5.14 | Un zombi muy cerca de la cara **se vuelve transparente** | Acercarse mucho | ¿Molesta o ayuda? |

## 6. Poderes contra zombis, gore y vida (B2–B6, B12, B13)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 6.1 | ⭐ Matar zombis con la pistola y con el rayo | Gore en el nivel 2 | ¿La ayuda para apuntar se nota? ¿Demasiado? |
| 6.2 | ⭐ La sangre se queda **pegada a las paredes y al suelo reales** | Mirar de lado | ¿Flota? ¿Se mete dentro de la pared? |
| 6.3 | Gore 0 (ceniza), gore 3 (goteo en la pared) y los colores de la sangre | Menú › Gore | |
| 6.4 | El zombi reacciona a cada golpe (se echa hacia atrás y parpadea) | Disparar sin matar | |
| 6.5 | El zombi ataca: aparece la **viñeta roja** y suena el golpe. El **escudo** lo bloquea | Dejar que se acerque y cruzar los brazos | |
| 6.6 | Modo libre: al caer, "HAS CAÍDO", cuenta atrás y reaparición a los 3 s | Dejarse atacar | |
| 6.7 | El ataque definitivo mata a los zombis cercanos y deja una quemadura en el suelo | Con 4 o 5 zombis cerca | |
| 6.8 | *Limpiar sala* y *Reiniciar* no dejan sangre | Menú › Gore y Menú › Depurar | |

## 7. Partida completa en modo oleadas (B8–B11)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 7.1 | ⭐ Al pulsar **Oleadas** suena la bocina y aparece "OLEADA 1" | Panel de inicio | |
| 7.2 | ⭐ El **HUD** (oleada, tiempo, puntos, vida y zombis) se lee bien y no molesta | Jugar una oleada | ¿Altura buena? ¿Tapa algo? |
| 7.3 | Las **flechas rojas** en el borde señalan los portales que están fuera de la vista | Dar la espalda a una pared | |
| 7.4 | Los **puntos** salen donde muere el zombi; con dos seguidos sale el combo en amarillo y la campanita sube de tono | Matar rápido a 2 o 3 | |
| 7.5 | "OLEADA 1 SUPERADA", descanso con cuenta atrás y la oleada 2 es más difícil | Aguantar la oleada (bajar *Duración oleada* a 30 s) | |
| 7.6 | ⭐ Al caer en oleadas: melodía de fin y **panel de resultados** (oleada, puntos, récord, eliminados y precisión), **sin** "Reapareces en" | Dejarse matar | |
| 7.7 | **Reintentar** empieza de cero e **Inicio** vuelve al panel de inicio | Tocar los botones | |
| 7.8 | Parar con *Partida en marcha* (Menú › Modo) vuelve al inicio | Durante una partida | |
| 7.9 | El récord se conserva al cerrar y abrir la aplicación (solo en la build) | Cerrar y abrir | |

## 8. Sonido

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 8.1 | ⭐ El volumen general es cómodo durante una oleada entera (disparos, impactos, manchas y gruñidos a la vez) | Menú › Modo › **Volumen** (60 % por defecto) | Volumen ideal: ___ % |
| 8.2 | Una ráfaga de disparos o muchas manchas a la vez no saturan el sonido | Disparar seguido junto a 4 o 5 zombis | |
| 8.3 | Ningún sonido es molesto o agudo (disparo, clic, campanita, bocina) | Escuchar cada uno | ¿Cuál bajarías? ___ |
| 8.4 | El zumbido del rayo y del ataque definitivo no cansa al cargarlos | Cargar el rayo varias veces | |

## 9. Rendimiento y comodidad (solo con la build)

| # | Qué comprobar | Cómo | Resultado / notas |
|---|---|---|---|
| 9.1 | ⭐ FPS estables con 10 zombis y manchas. Objetivo: 72 FPS o más, sin bajar de 60 | Meta Quest Developer Hub › Performance, o OVR Metrics Tool | Con 5 zombis: ___ · con 10: ___ · con 20: ___ |
| 9.2 | FPS con muchas manchas (gore 3, más de 100 manchas) | Menú › Gore › *Límite de manchas* 300 | FPS: ___ |
| 9.3 | FPS durante el ataque definitivo y el rayo | Lanzarlos con varios zombis | ¿Hay tirones? |
| 9.4 | Las gafas no se calientan ni avisan de rendimiento tras 10 min de juego | Jugar seguido | |
| 9.5 | No marea: viñeta, explosión y escudo delante de la cara | Probar con alguien que no lo haya usado | |

## 10. Si algo falla: arreglos rápidos

| Síntoma | Qué tocar |
|---|---|
| El panel de inicio dice "Buscando la sala..." | Repetir la configuración del espacio (0.2) y aceptar el permiso de escena |
| Los gestos no se detectan o se detectan sin querer | Menú › Poderes › *Sensibilidad gestos*; apuntar los números de *Ver manos* |
| La flecha de la palma sale del dorso | `HandTracker › Invert Palm Normal` |
| Los zombis se ven demasiado grandes | Menú › Zombis › *Tamaño* |
| La mano no tapa al zombi | Oclusión *Híbrida*; ajustar el margen de profundidad de los materiales |
| Los zombis atraviesan un mueble | Comprobar con *Ver malla y planos* que el mueble está marcado en la configuración del espacio |
| Va lento | Bajar *Máximo a la vez* y *Límite de manchas*; apuntar los FPS |
| El sonido molesta | Menú › Modo › *Volumen* |

## 11. Después de la prueba

- Enviar las notas a quien corresponda: A para la sala, la oclusión, los portales y los zombis; B para los
  gestos, el menú, los poderes, el gore, el HUD y el sonido.
- Los valores apuntados (umbrales, sensibilidad, márgenes, tamaño, volumen) se pasan a `GameSettings`,
  a los componentes (`GestureDetector`, `ChargedBeam`, `EnergyShield`) o a los materiales.
- Guardar los mejores trozos de la grabación para el vídeo de la demo.
