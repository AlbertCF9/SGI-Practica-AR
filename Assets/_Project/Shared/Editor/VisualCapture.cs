using System.IO;
using SGI.Player;
using SGI.Shared;
using SGI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Capturas de la cámara en Sandbox_A para revisar el aspecto sin gafas (portal, zombi, escudo, rayo, gore).
    /// Menú: SGI › A+B · Capturas de aspecto. Las imágenes se guardan en la carpeta temporal del sistema (SGI_Capturas), fuera del repositorio.
    /// </summary>
    [InitializeOnLoad]
    public static class VisualCapture
    {
        const string Key = "SGI_CAPTURE";
        const string BatchKey = "SGI_CAPTURE_BATCH";
        static int s_Step;
        static double s_Start;
        static Zombie s_Zombie;
        static Vector3 s_Death;

        static VisualCapture()
        {
            if (SessionState.GetBool(Key, false)) EditorApplication.playModeStateChanged += OnPlay;
        }

        [MenuItem("SGI/A+B · Capturas de aspecto", priority = 42)]
        public static void RunFromMenu() => Begin(false);
        public static void RunBatch() => Begin(true);

        static void Begin(bool batch)
        {
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            EditorSceneManager.OpenScene("Assets/_Project/World/Scenes/Sandbox_A.unity");
            EditorApplication.playModeStateChanged -= OnPlay;
            EditorApplication.playModeStateChanged += OnPlay;
            EditorApplication.EnterPlaymode();
        }

        static void OnPlay(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Key, false)) return;
            s_Step = 0;
            s_Start = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
        }

        static double T => EditorApplication.timeSinceStartup - s_Start;
        static void Next() { s_Step++; s_Start = EditorApplication.timeSinceStartup; }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            var cam = Camera.main;
            var sim = Object.FindFirstObjectByType<HandSimulator>();
            if (sim != null) sim.enabled = false;
            if (cam == null || PortalManager.Instance == null) return;
            var head = cam.transform;
            // Fondo gris (en las gafas sería el passthrough)
            cam.backgroundColor = new Color(0.32f, 0.33f, 0.35f, 1f);
            var tracker = HandTracker.Instance;
            if (s_Step != 4) { Relaxed(tracker.Left, head); Relaxed(tracker.Right, head); }

            switch (s_Step)
            {
                case 0:
                    if (!RoomNavMesh.IsReady || T < 1.5) return;
                    // Pantalla de inicio (B10) y empezar en modo oleadas para ver el HUD
                    if (GameFlow.Instance != null && GameFlow.Instance.StartPanel.Visible)
                    {
                        Shot(cam, "0_inicio");
                        GameSettings.Instance.zombiesPerSecond = 0.05f; // casi sin zombis del director
                        GameFlow.Instance.WavesButton.Press();
                    }
                    GameSettings.Instance.goreLevel = 3;
                    head.position = new Vector3(0f, 1.6f, 0.5f);
                    head.rotation = Quaternion.LookRotation(new Vector3(0.25f, -0.15f, 1f)); // hacia la puerta
                    PortalManager.RequestSpawn();
                    Next();
                    break;
                case 1: // aviso del portal: mirar al portal que avisa (y antes, el HUD mirando al frente)
                {
                    foreach (var p in PortalManager.Instance.ActivePortals)
                        if (p.Current == Portal.State.Warning)
                        {
                            head.position = p.Point.position + p.Point.normal * 2.2f + Vector3.up * 1.5f;
                            head.rotation = Quaternion.LookRotation(p.Center - head.position);
                        }
                    if (T > 1.0 && T < 1.1)
                    {
                        var hp = head.position; var hr = head.rotation;
                        head.position = new Vector3(0f, 1.6f, 0f);
                        head.rotation = Quaternion.LookRotation(Vector3.forward);
                        var hud = Object.FindFirstObjectByType<GameHud>();
                        if (hud != null) { hud.transform.Find("HUD").position = head.position + Vector3.forward * 1.5f + Vector3.up * 0.36f;
                                           hud.transform.Find("HUD").rotation = Quaternion.LookRotation(Vector3.forward); }
                        Shot(cam, "0b_hud");
                        head.position = hp; head.rotation = hr;
                    }
                    if (T > 2.0) { Shot(cam, "1_aviso_portal"); Next(); }
                    break;
                }
                case 2: // el zombi sale de la pared
                    if (T > 1.6) { Shot(cam, "2_zombi_saliendo"); Next(); }
                    break;
                case 3: // zombi de cerca
                    s_Zombie = FindZombie();
                    if (s_Zombie == null) { if (T > 6) Finish(); break; }
                    if (T > 3.0)
                    {
                        Vector3 chest = s_Zombie.transform.position + Vector3.up * s_Zombie.Height * 0.75f;
                        head.rotation = Quaternion.LookRotation(chest - head.position);
                        var anim = s_Zombie.GetComponent<ZombieAnimator>();
                        var arm = s_Zombie.transform.Find("Model/Rig/Torso/ArmL");
                        Debug.Log($"[SGI] Zombi: estado {s_Zombie.Current}, brazo {(arm ? arm.localEulerAngles.ToString() : "?")}, animador {(anim && anim.enabled)}");
                        Shot(cam, "3_zombi_cerca");
                        Next();
                    }
                    break;
                case 4: // escudo con los brazos cruzados
                    Crossed(tracker.Left, head, -1f);
                    Crossed(tracker.Right, head, 1f);
                    if (T > 0.6) { Shot(cam, "4_escudo"); Next(); }
                    break;
                case 5: // gore 3 en la pared del fondo
                    Relaxed(tracker.Left, head); Relaxed(tracker.Right, head);
                    if (s_Zombie != null && s_Zombie.IsAlive)
                    {
                        s_Death = s_Zombie.transform.position;
                        s_Zombie.TakeDamage(new DamageInfo(999, s_Zombie.transform.position + Vector3.up, head.forward, DamageSource.QuickShot));
                    }
                    Next();
                    break;
                case 6:
                    if (T > 3.0)
                    {
                        // Mirar desde atrás y arriba a donde murió el zombi
                        Vector3 back = Vector3.ProjectOnPlane(head.forward, Vector3.up).normalized;
                        head.position = s_Death - back * 1.4f + Vector3.up * 1.7f;
                        head.rotation = Quaternion.LookRotation(s_Death + back * 0.8f - head.position);
                        Shot(cam, "5_gore_manchas");
                        // Fin de partida (B10): caer en el modo oleadas (mirando a la sala, a la altura de los ojos)
                        head.position = new Vector3(0f, 1.6f, 0.5f);
                        head.rotation = Quaternion.LookRotation(Vector3.forward);
                        if (PlayerHealth.Instance != null)
                            PlayerHealth.Instance.TakeDamage(new DamageInfo(9999, head.position, Vector3.back, DamageSource.Zombie));
                        Next();
                    }
                    break;
                case 7:
                    if (T > 4.5)
                    {
                        if (GameFlow.Instance != null && GameFlow.Instance.ResultsPanel.Visible)
                            head.rotation = Quaternion.LookRotation(GameFlow.Instance.ResultsPanel.transform.position - head.position);
                        Shot(cam, "6_resultados");
                        Finish();
                    }
                    break;
            }
        }

        static Zombie FindZombie()
        {
            foreach (var z in Object.FindObjectsByType<Zombie>(FindObjectsSortMode.None))
                if (z.gameObject.activeInHierarchy && z.IsAlive) return z;
            return null;
        }

        static void Shot(Camera cam, string name)
        {
            const int w = 1280, h = 960;
            var rt = new RenderTexture(w, h, 24) { antiAliasing = 4 };
            var prev = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            cam.targetTexture = prev;
            RenderTexture.active = null;
            string dir = Path.Combine(Path.GetTempPath(), "SGI_Capturas");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            rt.Release();
            Debug.Log("[SGI] Captura " + name);
        }

        static void Base(HandState s, Vector3 palm, Vector3 normal, Vector3 fingerDir, float ext)
        {
            s.isTracked = true; s.hasJoints = false;
            s.palmPosition = palm; s.palmNormal = normal;
            s.palmRotation = Quaternion.LookRotation(fingerDir, -normal);
            s.wristPosition = palm - fingerDir * 0.07f;
            s.indexDirection = fingerDir;
            s.indexKnuckle = palm + fingerDir * 0.05f;
            s.indexTip = palm + fingerDir * 0.12f;
            s.pinchDistance = 0.09f; s.thumbToIndexDistance = 0.08f;
            for (int i = 0; i < 5; i++) s.extension[i] = ext;
        }

        static void Crossed(HandState s, Transform head, float side) =>
            Base(s, head.TransformPoint(-0.07f * side, -0.22f, 0.3f), head.forward, head.up, 1f);

        static void Relaxed(HandState s, Transform head) =>
            Base(s, head.TransformPoint(0.18f * (s.side == HandSide.Left ? -1 : 1), -0.3f, 0.35f), -head.up, head.forward, 0.5f);

        static void Finish()
        {
            EditorApplication.update -= Tick;
            GameSettings.Instance.goreLevel = 2;
            GameSettings.Instance.zombiesPerSecond = 0.5f;
            GameSettings.Instance.mode = GameMode.Sandbox;
            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.SetBool(Key, false);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.delayCall += () => EditorApplication.Exit(0);
        }
    }
}
