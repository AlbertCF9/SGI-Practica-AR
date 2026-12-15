using System;
using SGI.Player;
using SGI.Shared;
using UnityEngine;

namespace SGI.World
{
    /// <summary>Punto de aparición en la sala real (A3): en el suelo, pegado a una pared o a la puerta.</summary>
    public struct SpawnPoint
    {
        public Vector3 position;   // en el suelo, sobre el plano de la pared
        public Vector3 normal;     // horizontal, hacia dentro de la sala
        public bool isDoor;
        public bool isManual;

        public SpawnPoint(Vector3 position, Vector3 normal, bool isDoor, bool isManual)
        {
            this.position = position;
            normal.y = 0f;
            this.normal = normal.sqrMagnitude > 0.0001f ? normal.normalized : Vector3.forward;
            this.isDoor = isDoor;
            this.isManual = isManual;
        }

        /// <summary>Plano de recorte de la pared (a, b, c, d): lo que queda detrás no se dibuja.</summary>
        public Vector4 ClipPlane => new Vector4(normal.x, normal.y, normal.z, -Vector3.Dot(normal, position) + 0.01f);
    }

    /// <summary>
    /// A4 + A5 · Portal sobre una pared real (o sobre la puerta).
    /// Aviso (A5): durante unos segundos crece una grieta roja, late una luz roja y se oye un gruñido 3D.
    /// Abierto (A4): remolino que gira mientras el zombi sale de la pared; después se cierra.
    /// Lo crea y controla PortalManager.
    /// </summary>
    public class Portal : MonoBehaviour
    {
        public enum State { Hidden, Warning, Open, Closing }

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public SpawnPoint Point { get; private set; }
        public State Current { get; private set; } = State.Hidden;
        public bool IsBusy => Current == State.Warning || Current == State.Open;
        public Vector3 Center => transform.position + Vector3.up * m_Height * 0.5f;

        Transform m_Swirl, m_Crack;
        Renderer m_SwirlR, m_CrackR;
        Light m_Light;
        AudioSource m_Audio;
        MaterialPropertyBlock m_Mpb;
        Color m_Color;
        float m_Width, m_Height, m_Time, m_Duration, m_Spin;
        Action<Portal> m_OnOpen;

        public void Init(SpawnPoint point, float width, float height, Material swirlMat, Material crackMat,
                         Texture2D swirlTex, Texture2D crackTex)
        {
            m_Mpb = new MaterialPropertyBlock();
            m_Width = width;
            m_Height = height;
            int layer = Layers.Index(Layers.Power);

            m_Swirl = MakeQuad("Swirl", swirlMat, swirlTex, out m_SwirlR, layer);
            m_Crack = MakeQuad("Crack", crackMat, crackTex, out m_CrackR, layer);

            var lightGo = new GameObject("WarningLight");
            lightGo.transform.SetParent(transform, false);
            m_Light = lightGo.AddComponent<Light>();
            m_Light.type = LightType.Point;
            m_Light.range = 2.5f;
            m_Light.color = new Color(1f, 0.15f, 0.1f);
            m_Light.shadows = LightShadows.None;
            m_Light.enabled = false;

            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.playOnAwake = false;
            m_Audio.spatialBlend = 1f;              // sonido 3D: se oye de dónde viene
            m_Audio.rolloffMode = AudioRolloffMode.Linear;
            m_Audio.minDistance = 1f;
            m_Audio.maxDistance = 15f;

            SetPoint(point);
            Hide();
        }

        Transform MakeQuad(string name, Material mat, Texture2D tex, out Renderer r, int layer)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = name;
            Destroy(go.GetComponent<Collider>());
            go.transform.SetParent(transform, false);
            if (layer >= 0) go.layer = layer;
            r = go.GetComponent<Renderer>();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sharedMaterial = mat;
            var mpb = new MaterialPropertyBlock();
            mpb.SetTexture("_BaseMap", tex);
            r.SetPropertyBlock(mpb);
            return go.transform;
        }

        public void SetPoint(SpawnPoint point)
        {
            Point = point;
            m_Color = point.isDoor ? new Color(0.35f, 1f, 0.55f) : new Color(0.75f, 0.2f, 1f);
            transform.SetPositionAndRotation(point.position, Quaternion.LookRotation(point.normal, Vector3.up));
            // Los quads miran hacia -Z: se giran para que se vean desde dentro de la sala.
            // 8 cm delante del plano de pared para que la malla oclusora (ARMesh) no tape el portal.
            Vector3 c = new Vector3(0f, m_Height * 0.5f, 0.08f);
            m_Swirl.localPosition = c;
            m_Swirl.localRotation = Quaternion.Euler(0f, 180f, 0f);
            m_Crack.localPosition = c + new Vector3(0f, 0f, 0.01f);
            m_Crack.localRotation = Quaternion.Euler(0f, 180f, 0f);
            m_Light.transform.localPosition = new Vector3(0f, m_Height * 0.5f, 0.35f);
        }

        /// <summary>A5 · Empieza el aviso; al terminar, el portal se abre y llama a onOpen (sale el zombi).</summary>
        public bool BeginWarning(float seconds, Action<Portal> onOpen)
        {
            if (IsBusy) return false;
            m_OnOpen = onOpen;
            m_Duration = Mathf.Max(0.1f, seconds);
            m_Time = 0f;
            Current = State.Warning;
            m_Swirl.gameObject.SetActive(true);
            m_Crack.gameObject.SetActive(true);
            m_Light.enabled = true;
            m_Audio.PlayOneShot(ProceduralSfx.Growl, 0.65f);
            return true;
        }

        /// <summary>Cierra el portal ya (CloseAll, ataque definitivo). Cancela el aviso pendiente.</summary>
        public void ForceClose()
        {
            if (Current == State.Hidden) return;
            m_OnOpen = null;
            Current = State.Closing;
            m_Time = 0f;
            m_Duration = 0.4f;
        }

        void Hide()
        {
            Current = State.Hidden;
            m_Swirl.gameObject.SetActive(false);
            m_Crack.gameObject.SetActive(false);
            m_Light.enabled = false;
        }

        void Update()
        {
            if (Current == State.Hidden) return;
            float dt = Time.deltaTime;
            m_Time += dt;
            float k = Mathf.Clamp01(m_Time / m_Duration);
            m_Spin += dt * (Current == State.Open ? 220f : 60f);

            switch (Current)
            {
                case State.Warning:
                {
                    // Grieta que crece, remolino tenue y luz roja que late cada vez más rápido
                    float grow = 1f - (1f - k) * (1f - k);
                    m_Crack.localScale = new Vector3(m_Width * 1.3f, m_Height * 1.1f, 1f) * Mathf.Lerp(0.15f, 1f, grow);
                    m_Swirl.localScale = new Vector3(m_Width, m_Height, 1f) * Mathf.Lerp(0.1f, 0.7f, grow);
                    float pulse = 0.5f + 0.5f * Mathf.Sin(m_Time * Mathf.Lerp(6f, 22f, k));
                    m_Light.intensity = Mathf.Lerp(0.5f, 3f, k) * (0.4f + 0.6f * pulse);
                    Tint(m_CrackR, new Color(1f, 0.12f, 0.05f, Mathf.Lerp(0.4f, 1f, pulse)));
                    Tint(m_SwirlR, new Color(m_Color.r, m_Color.g, m_Color.b, 0.35f * grow));
                    if (k >= 1f) Open();
                    break;
                }
                case State.Open:
                {
                    m_Swirl.localScale = new Vector3(m_Width, m_Height, 1f) * (1f + Mathf.Sin(m_Time * 9f) * 0.03f);
                    m_Light.intensity = 2f;
                    Tint(m_SwirlR, new Color(m_Color.r, m_Color.g, m_Color.b, 0.9f));
                    Tint(m_CrackR, new Color(1f, 0.12f, 0.05f, Mathf.Lerp(1f, 0f, k)));
                    if (k >= 1f) { Current = State.Closing; m_Time = 0f; m_Duration = 0.6f; }
                    break;
                }
                case State.Closing:
                {
                    float s = 1f - k;
                    m_Swirl.localScale = new Vector3(m_Width, m_Height, 1f) * s;
                    m_Light.intensity = 2f * s;
                    Tint(m_SwirlR, new Color(m_Color.r, m_Color.g, m_Color.b, 0.9f * s));
                    Tint(m_CrackR, new Color(1f, 0.12f, 0.05f, 0f));
                    if (k >= 1f) Hide();
                    break;
                }
            }
            m_Swirl.localRotation = Quaternion.Euler(0f, 180f, m_Spin);
        }

        void Open()
        {
            Current = State.Open;
            m_Time = 0f;
            m_Duration = 1.8f; // lo que tarda el zombi en salir
            m_Audio.PlayOneShot(ProceduralSfx.PortalOpen, 0.55f);
            var cb = m_OnOpen;
            m_OnOpen = null;
            cb?.Invoke(this);
        }

        void Tint(Renderer r, Color c)
        {
            r.GetPropertyBlock(m_Mpb);
            m_Mpb.SetColor(BaseColor, c);
            r.SetPropertyBlock(m_Mpb);
        }
    }

    /// <summary>Texturas del portal generadas por código: remolino y grieta.</summary>
    public static class PortalTextures
    {
        public static Texture2D Swirl(int size = 128)
        {
            var px = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x - c) / c, dy = (y - c) / c;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float arms = 0.5f + 0.5f * Mathf.Sin(ang * 4f + r * 12f);       // espiral de 4 brazos
                float disc = Mathf.Clamp01((1f - r) * 8f);                       // borde del óvalo
                float core = Mathf.Clamp01(1f - r * 1.2f);                        // centro oscuro y profundo
                float a = disc * Mathf.Lerp(0.35f, 1f, arms) * Mathf.Lerp(1f, 0.55f, core);
                byte l = (byte)(Mathf.Lerp(0.55f, 1f, arms) * 255);
                px[y * size + x] = new Color32(l, l, l, (byte)(Mathf.Clamp01(a) * 255));
            }
            return Make("PortalSwirl", size, px);
        }

        public static Texture2D Crack(int size = 128, int seed = 3)
        {
            var rng = new System.Random(seed);
            var a = new float[size * size];
            // Grietas: ramas que salen del centro con pasos aleatorios
            for (int b = 0; b < 9; b++)
            {
                float x = size * 0.5f, y = size * 0.5f;
                float ang = (float)(b * Math.PI * 2 / 9 + rng.NextDouble() * 0.5);
                float width = 2.2f;
                for (int step = 0; step < 60; step++)
                {
                    ang += (float)(rng.NextDouble() - 0.5) * 0.9f;
                    x += Mathf.Cos(ang) * 1.6f;
                    y += Mathf.Sin(ang) * 1.6f * 1.3f;
                    width = Mathf.Max(0.6f, width - 0.03f);
                    Stamp(a, size, x, y, width);
                    if (x < 2 || y < 2 || x > size - 3 || y > size - 3) break;
                }
            }
            var px = new Color32[size * size];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(a[i]) * 255));
            return Make("PortalCrack", size, px);
        }

        static void Stamp(float[] a, int size, float cx, float cy, float r)
        {
            int x0 = Mathf.FloorToInt(cx - r - 1), x1 = Mathf.CeilToInt(cx + r + 1);
            int y0 = Mathf.FloorToInt(cy - r - 1), y1 = Mathf.CeilToInt(cy + r + 1);
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(size - 1, y1); y++)
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(size - 1, x1); x++)
            {
                float d = Mathf.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy));
                a[y * size + x] = Mathf.Max(a[y * size + x], Mathf.Clamp01(r - d + 0.5f));
            }
        }

        static Texture2D Make(string name, int size, Color32[] px)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp };
            t.SetPixels32(px);
            t.Apply(true, true);
            return t;
        }
    }
}
