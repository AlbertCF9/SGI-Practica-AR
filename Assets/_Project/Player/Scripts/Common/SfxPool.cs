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
        static AudioSource[] s_Sources;
        static int s_Next;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            s_Sources = null;
            s_Next = 0;
        }

        public static void Play(AudioClip clip, Vector3 position, float volume)
        {
            if (clip == null) return;
            if (s_Sources == null || s_Sources[0] == null) Create();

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
