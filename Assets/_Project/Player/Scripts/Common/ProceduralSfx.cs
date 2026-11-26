using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Sonidos generados por código (sin archivos de audio), provisionales hasta B11.
    /// </summary>
    public static class ProceduralSfx
    {
        const int Rate = 44100;
        static AudioClip s_Zap, s_Impact, s_Hurt, s_Death, s_Respawn;

        public static AudioClip Zap => s_Zap ??= Make("Zap", 0.16f, (t, d) =>
            Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(1100f, 260f, t / d) * t) * Env(t, d, 0.006f) * 0.5f);

        public static AudioClip Impact => s_Impact ??= Make("Impact", 0.22f, (t, d) =>
            (Random.value * 2f - 1f) * Env(t, d, 0.002f) * Mathf.Exp(-t * 18f) * 0.8f
            + Mathf.Sin(2 * Mathf.PI * 90f * t) * Mathf.Exp(-t * 14f) * 0.5f);

        public static AudioClip Hurt => s_Hurt ??= Make("Hurt", 0.3f, (t, d) =>
            Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(120f, 55f, t / d) * t) * Mathf.Exp(-t * 9f) * 0.9f);

        public static AudioClip Death => s_Death ??= Make("Death", 1.2f, (t, d) =>
            Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(330f, 60f, t / d) * t) * Env(t, d, 0.02f) * 0.6f);

        public static AudioClip Respawn => s_Respawn ??= Make("Respawn", 0.6f, (t, d) =>
            Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(200f, 880f, t / d) * t) * Env(t, d, 0.02f) * 0.4f);

        static AudioClip s_Click, s_Splat, s_Blast, s_Hum, s_Ash;

        public static AudioClip Click => s_Click ??= Make("Click", 0.05f, (t, d) =>
            Mathf.Sin(2 * Mathf.PI * 1800f * t) * Mathf.Exp(-t * 90f) * 0.5f);

        public static AudioClip Splat => s_Splat ??= Make("Splat", 0.35f, (t, d) =>
            (Random.value * 2f - 1f) * Mathf.Exp(-t * 11f) * 0.7f
            + Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(160f, 60f, t / d) * t) * Mathf.Exp(-t * 8f) * 0.6f);

        public static AudioClip Blast => s_Blast ??= Make("Blast", 0.9f, (t, d) =>
            ((Random.value * 2f - 1f) * 0.6f + Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(420f, 70f, t / d) * t) * 0.7f)
            * Env(t, d, 0.01f) * Mathf.Exp(-t * 2.5f));

        /// <summary>Zumbido de carga en bucle (1 s exacto: 110 ciclos a 110 Hz, sin chasquidos al repetir).</summary>
        public static AudioClip Hum => s_Hum ??= Make("Hum", 1f, (t, d) =>
            (Mathf.Sin(2 * Mathf.PI * 110f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 220f * t) * 0.25f
             + Mathf.Sin(2 * Mathf.PI * 330f * t) * 0.12f) * 0.6f);

        public static AudioClip Ash => s_Ash ??= Make("Ash", 0.8f, (t, d) =>
            (Random.value * 2f - 1f) * Env(t, d, 0.05f) * 0.35f);

        static AudioClip s_Growl, s_PortalOpen, s_Horn;

        /// <summary>Gruñido grave con vibrato (aviso de portal).</summary>
        public static AudioClip Growl => s_Growl ??= Make("Growl", 1.4f, (t, d) =>
        {
            float f = 70f + 18f * Mathf.Sin(2 * Mathf.PI * 5f * t);
            float tone = Mathf.Sin(2 * Mathf.PI * f * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * f * 2.02f * t);
            float rasp = (Random.value * 2f - 1f) * (0.5f + 0.5f * Mathf.Sin(2 * Mathf.PI * 9f * t));
            return (tone * 0.45f + rasp * 0.25f) * Env(t, d, 0.15f);
        });

        /// <summary>Remolino que se abre (portal).</summary>
        public static AudioClip PortalOpen => s_PortalOpen ??= Make("PortalOpen", 0.9f, (t, d) =>
            ((Random.value * 2f - 1f) * 0.4f + Mathf.Sin(2 * Mathf.PI * Mathf.Lerp(90f, 420f, t / d) * t) * 0.4f) * Env(t, d, 0.2f));

        /// <summary>Bocina de inicio de oleada (dos notas).</summary>
        public static AudioClip Horn => s_Horn ??= Make("Horn", 1.1f, (t, d) =>
        {
            float f = t < 0.45f ? 196f : 262f;
            float saw = 2f * (t * f - Mathf.Floor(t * f + 0.5f));
            return saw * 0.35f * Env(t, d, 0.03f);
        });

        static AudioClip s_Ding, s_GameOver;

        /// <summary>Confirmación de eliminación (B11): campanita corta y brillante.</summary>
        public static AudioClip Ding => s_Ding ??= Make("Ding", 0.35f, (t, d) =>
            (Mathf.Sin(2 * Mathf.PI * 1320f * t) * 0.5f + Mathf.Sin(2 * Mathf.PI * 1980f * t) * 0.25f) * Mathf.Exp(-t * 11f));

        /// <summary>Fin de partida: tres notas que bajan.</summary>
        public static AudioClip GameOver => s_GameOver ??= Make("GameOver", 1.6f, (t, d) =>
        {
            float f = t < 0.4f ? 330f : t < 0.8f ? 262f : 196f;
            return Mathf.Sin(2 * Mathf.PI * f * t) * 0.45f * Env(t, d, 0.02f);
        });

        public static void Play(AudioClip clip, Vector3 position, float volume, float pitch) =>
            SfxPool.Play(clip, position, volume, pitch);

        public static void Play(AudioClip clip, Vector3 position, float volume = 1f)
        {
            SfxPool.Play(clip, position, volume);
        }

        static float Env(float t, float d, float attack) =>
            Mathf.Clamp01(t / attack) * Mathf.Clamp01((d - t) / (d * 0.5f));

        static AudioClip Make(string name, float duration, System.Func<float, float, float> f)
        {
            int n = Mathf.CeilToInt(duration * Rate);
            var data = new float[n];
            for (int i = 0; i < n; i++)
                data[i] = Mathf.Clamp(f(i / (float)Rate, duration), -1f, 1f);
            var clip = AudioClip.Create(name, n, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
