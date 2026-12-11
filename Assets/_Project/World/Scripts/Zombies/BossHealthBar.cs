using UnityEngine;

namespace SGI.World
{
    /// <summary>
    /// A13 · Barra de vida flotando sobre la cabeza del jefe, siempre mirando al jugador. Fondo oscuro y relleno
    /// rojo que se vacía con el daño. Vive fuera del zombi (no hereda su escala) y se oculta al morir.
    /// </summary>
    [RequireComponent(typeof(Zombie))]
    public class BossHealthBar : MonoBehaviour
    {
        const float Width = 0.6f, BarHeight = 0.06f, Above = 0.18f;

        Zombie m_Zombie;
        Transform m_Root, m_Fill;
        static Material s_Back, s_Front;

        void Awake()
        {
            m_Zombie = GetComponent<Zombie>();
            var shader = Shader.Find("Sprites/Default"); // siempre incluido en la build
            if (s_Back == null) s_Back = new Material(shader) { color = new Color(0f, 0f, 0f, 0.6f), renderQueue = 3100 };
            if (s_Front == null) s_Front = new Material(shader) { color = new Color(1f, 0.15f, 0.1f, 0.95f), renderQueue = 3101 };

            m_Root = new GameObject("BossHealthBar").transform;
            Quad("Back", m_Root, s_Back, new Vector3(Width + 0.02f, BarHeight + 0.02f, 1f), 0f);
            var pivot = new GameObject("FillPivot").transform; // el relleno se encoge hacia la izquierda
            pivot.SetParent(m_Root, false);
            pivot.localPosition = new Vector3(-Width * 0.5f, 0f, -0.002f);
            m_Fill = pivot;
            var fill = Quad("Fill", pivot, s_Front, new Vector3(Width, BarHeight, 1f), 0f);
            fill.localPosition = new Vector3(Width * 0.5f, 0f, 0f);
            m_Root.gameObject.SetActive(false);
        }

        static Transform Quad(string name, Transform parent, Material mat, Vector3 scale, float z)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            q.name = name;
            Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(parent, false);
            q.transform.localScale = scale;
            q.transform.localPosition = new Vector3(0f, 0f, z);
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            return q.transform;
        }

        void OnDisable()
        {
            if (m_Root != null) m_Root.gameObject.SetActive(false);
        }

        void OnDestroy()
        {
            if (m_Root != null) Destroy(m_Root.gameObject);
        }

        void LateUpdate()
        {
            bool show = m_Zombie != null && m_Zombie.IsBoss && m_Zombie.IsAlive;
            if (m_Root.gameObject.activeSelf != show) m_Root.gameObject.SetActive(show);
            if (!show) return;

            m_Root.position = transform.position + Vector3.up * (m_Zombie.Height + Above);
            var cam = Camera.main;
            if (cam != null)
            {
                Vector3 toCam = m_Root.position - cam.transform.position;
                if (toCam.sqrMagnitude > 0.0001f) m_Root.rotation = Quaternion.LookRotation(toCam, Vector3.up);
            }
            float k = m_Zombie.MaxHealth > 0f ? Mathf.Clamp01(m_Zombie.Health / m_Zombie.MaxHealth) : 0f;
            m_Fill.localScale = new Vector3(k, 1f, 1f);
        }
    }
}
