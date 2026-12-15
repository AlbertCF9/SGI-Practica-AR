# Aula Zero - modo sala real (Meta Quest 3)

Proyecto modificado a partir del ZIP original. Unity 6000.5.0f1; se mantienen los paquetes originales.

## Ejecutar
1. Descomprimir en una carpeta nueva y abrirla con Unity Hub.
2. Abrir Assets/_Project/World/Scenes/Sandbox_A.unity.
3. Seleccionar Android en Build Profiles. OpenXR Android ya tiene Session, Planes, Bounding Boxes, Meshing, Passthrough y Occlusion activados.
4. Conectar Quest 3 por USB, activar modo desarrollador y aceptar depuracion USB. Usar `SGI > Compilar, instalar y abrir en las gafas` (o activar **Development Build** en Build Profiles si usas Build And Run; las builds de release reciben `ERROR_PACKAGE_UNTRUSTED` y no reciben la sala).
5. En el visor, entrar en la habitacion que ya tiene Space Setup y aceptar el permiso de datos espaciales. No es necesario volver a escanear si los datos se recuperan correctamente.
6. Esperar al mensaje Sala Meta y comenzar. Si no carga, revisar permisos de la app y usar Escanear sala solo si hace falta. Volver a abrir la aplicacion si persiste.
7. Para probar con Play desde Unity (Meta Quest Link), activar "Passthrough over Meta Quest Link" en la app de Meta Quest Link del PC (Ajustes > Beta > Funciones de tiempo de ejecucion para desarrolladores).

## Importante: no activar los Building Blocks de Meta
La sala se lee con AR Foundation (XR Origin + AR Session, script ARSceneLoader). Los Building Blocks `[BuildingBlock] Camera Rig`, `MR Utility Kit` y `EffectMesh` estan en Sandbox_A pero desactivados: si se activan hay dos camaras y dos espacios de seguimiento, y MRUK puede cargar una sala de ejemplo en lugar del aula real, con lo que el juego no reconoce las dimensiones. No anadir otros bloques de camara o de escena.

## Cambios
- No se crea sala artificial en el visor. Se requiere suelo y al menos tres paredes del modelo AR de Meta, y NavMesh con area positiva.
- Se solicitan permisos antes de habilitar los gestores cuando no hay autorizacion. Se reintenta al recuperar foco.
- NavMesh acotada al suelo, sin capa Default; muebles con proyeccion no transitable. Los puntos muestreados se validan contra el poligono real del suelo.
- Movimiento normal, separacion y retroceso validados por NavMesh y CapsuleCast; sin avance recto cuando falla el camino.
- Portales orientados hacia dentro, aparicion en suelo transitable y con camino completo hasta el jugador. En visor se usa la animacion de levantarse en lugar de salir atravesando la pared.
- Temporalmente se desactivan saltos, trepar, reptar bajo muebles y esconderse como maniobras especiales en visor. Se conservan tipos, animaciones, oleadas y demas sistemas.

## Pruebas necesarias (no ejecutadas aqui)
- Permiso denegado: la partida no debe iniciar.
- Comparar dimensiones/area mostradas con el salon real y comprobar puerta, mesas y sillas.
- Probar al menos dos habitaciones de diferente tamano y un pasillo estrecho.
- Comprobar que los zombies no crucen muebles, no aparezcan encima de ellos ni fuera del suelo, y se detengan si no hay ruta.
- Si faltan obstaculos, revisar que Space Setup y la malla de Meta los representen. No todos los objetos tienen una etiqueta individual.
- Diagnostico PowerShell: adb logcat | Select-String -Pattern 'SGI|A1|OpenXR|USE_SCENE|UNTRUSTED|NavMesh'

Limitaciones: no se ha compilado ni probado con Unity o un Quest fisico. La calidad depende del Scene Model almacenado. La NavMesh y las colisiones requieren validacion en dispositivo; no constituyen un sistema de seguridad fisica. Mantener el limite de seguridad del visor activo.
