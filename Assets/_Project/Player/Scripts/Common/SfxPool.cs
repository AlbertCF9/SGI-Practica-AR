using SGI.Shared;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>
    /// Fuentes de sonido 3D reutilizables. AudioSource.PlayClipAtPoint crea y destruye un objeto por sonido
    /// (basura para el recolector en cada disparo); aquí hay 16 fuentes fijas que se van turnando.
    /// </summary>
    public static class SfxPool
    {
        const int Size = 16;
        const int MaxSameClip = 4;
        static AudioSource[] s_Sources;
        static int s_Next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Sources = null;
            s_Next = 0;
        }

        // Volumen general del menú (GameSettings.sfxVolume) aplicado a todo el audio, también a los zumbidos y a los portales
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void ApplyMasterVolume()
        {
            var s = GameSettings.Instance;
            AudioListener.volume = s.sfxVolume;
            s.Changed -= OnSettingsChanged;
            s.Changed += OnSettingsChanged;
        }

        static void OnSettingsChanged() => AudioListener.volume = GameSettings.Instance.sfxVolume;

        public static void Play(AudioClip clip, Vector3 position, float volume) => Play(clip, position, volume, 1f);

        public static void Play(AudioClip clip, Vector3 position, float volume, float pitch)
        {
            if (clip == null) return;
            if (s_Sources == null || s_Sources[0] == null) Create();

            // Si el mismo sonido ya suena varias veces (ráfaga de disparos, muchas manchas a la vez), se atenúa
            // para que no se sume en un ruido fuerte; a partir de 4 copias no se reproduce otra.
            int same = 0;
            for (int i = 0; i < Size; i++)
                if (s_Sources[i].isPlaying && s_Sources[i].clip == clip) same++;
            if (same >= MaxSameClip) return;
            volume /= 1f + 0.45f * same;

            // La siguiente libre; si todas suenan, la más antigua
            AudioSource src = null;
            for (int i = 0; i < Size; i++)
            {
                var s = s_Sources[(s_Next + i) % Size];
                if (!s.isPlaying) { src = s; s_Next = (s_Next + i + 1) % Size; break; }
            }
            if (src == null) { src = s_Sources[s_Next]; s_Next = (s_Next + 1) % Size; }

            src.transform.position = position;
            src.clip = clip;
            src.volume = volume;
            src.pitch = pitch;
            src.Play();
        }

        static void Create()
        {
            var root = new GameObject("SfxPool");
            Object.DontDestroyOnLoad(root);
            root.hideFlags = HideFlags.HideInHierarchy;
            s_Sources = new AudioSource[Size];
            for (int i = 0; i < Size; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(root.transform, false);
                var a = go.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.spatialBlend = 1f;
                a.rolloffMode = AudioRolloffMode.Logarithmic;
                a.minDistance = 1f;
                a.maxDistance = 20f;
                a.dopplerLevel = 0f;
                s_Sources[i] = a;
            }
        }
    }
}
