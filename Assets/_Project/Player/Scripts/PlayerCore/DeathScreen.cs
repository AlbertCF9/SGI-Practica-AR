using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// B6 · Texto "HAS CAÍDO" con la cuenta atrás de reaparición, delante de la vista.
    /// Provisional: en B10 (flujo de juego) se sustituirá por la pantalla de game over.
    /// </summary>
    public class DeathScreen : MonoBehaviour
    {
        [SerializeField] PlayerHealth health;
        [SerializeField] float distance = 1.2f;
        [SerializeField] float followSpeed = 4f;

        TextMesh m_Text;
        Transform m_Root;
        bool m_Showing;

        public bool IsShowing => m_Showing;

        void Start()
        {
            if (health == null) health = PlayerHealth.Instance;

            m_Root = new GameObject("DeathScreenText").transform;
            m_Root.SetParent(transform, false);
            m_Text = m_Root.gameObject.AddComponent<TextMesh>();
            m_Text.font = UiText.Font;
            m_Root.GetComponent<MeshRenderer>().sharedMaterial = m_Text.font.material;
            m_Text.fontSize = 96;
            m_Text.characterSize = 0.006f;
            m_Text.anchor = TextAnchor.MiddleCenter;
            m_Text.alignment = TextAlignment.Center;
            m_Text.color = new Color(1f, 0.25f, 0.2f);
            m_Root.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            GameEvents.PlayerDied += Show;
            GameEvents.PlayerRespawned += Hide;
        }

        void OnDisable()
        {
            GameEvents.PlayerDied -= Show;
            GameEvents.PlayerRespawned -= Hide;
        }

        void Show()
        {
            if (m_Root == null) return;
            if (health == null) health = PlayerHealth.Instance;
            // Solo si hay cuenta atrás de reaparición (en el fin de partida, los resultados los muestra GameFlow)
            if (health != null && health.RespawnRemaining <= 0f) return;
            m_Showing = true;
            m_Root.gameObject.SetActive(true);
            Place(true);
        }

        void Hide()
        {
            m_Showing = false;
            if (m_Root != null) m_Root.gameObject.SetActive(false);
        }

        void LateUpdate()
        {
            if (!m_Showing) return;
            if (health == null) health = PlayerHealth.Instance;
            float t = health != null ? Mathf.Max(0f, health.RespawnRemaining) : 0f;
            m_Text.text = $"HAS CAÍDO\n<size=48>Reapareces en {Mathf.CeilToInt(t)}</size>";
            Place(false);
        }

        void Place(bool snap)
        {
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (fwd.sqrMagnitude < 0.01f) fwd = cam.transform.forward;
            Vector3 target = cam.transform.position + fwd.normalized * distance;
            m_Root.position = snap ? target : Vector3.Lerp(m_Root.position, target, followSpeed * Time.deltaTime);
            m_Root.rotation = Quaternion.LookRotation(m_Root.position - cam.transform.position);
        }
    }
}
