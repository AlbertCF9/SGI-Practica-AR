using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// Aspecto de cada zombi: elige al azar entre varias cabezas y torsos (pelo, heridas, ropa rota) para que
    /// no parezcan clones, y adapta el cuerpo a su tipo: el trepador tiene los brazos más largos, el saltador
    /// es más delgado y al reptante le faltan las piernas de la rodilla para abajo.
    /// Las mallas las genera ZombieModelBuilder (editor) con colores de vértice para SGI/OccludableLit.
    /// </summary>
    public class ZombieLook : MonoBehaviour
    {
        [SerializeField] MeshFilter headFilter;
        [SerializeField] Mesh[] heads;
        [SerializeField] MeshFilter torsoFilter;
        [SerializeField] Mesh[] torsos;
        [SerializeField] Transform armL, armR, shinL, shinR, torsoMesh;

        /// <summary>Cabeza y torso al azar.</summary>
        public void Randomize()
        {
            if (headFilter != null && heads != null && heads.Length > 0)
                headFilter.sharedMesh = heads[Random.Range(0, heads.Length)];
            if (torsoFilter != null && torsos != null && torsos.Length > 0)
                torsoFilter.sharedMesh = torsos[Random.Range(0, torsos.Length)];
        }

        /// <summary>Proporciones según el tipo (escalas uniformes en los pivotes, para no deformar los hijos).</summary>
        public void ApplyType(ZombieTypes type)
        {
            float arms = type == ZombieTypes.Climber ? 1.15f : 1f;
            SetScale(armL, arms);
            SetScale(armR, arms);
            float shins = type == ZombieTypes.Crawler ? 0f : 1f;
            SetScale(shinL, shins);
            SetScale(shinR, shins);
            if (torsoMesh != null)
                torsoMesh.localScale = type == ZombieTypes.Jumper ? new Vector3(0.86f, 1f, 0.88f) : Vector3.one;
        }

        static void SetScale(Transform t, float s)
        {
            if (t != null) t.localScale = Vector3.one * s;
        }
    }
}
