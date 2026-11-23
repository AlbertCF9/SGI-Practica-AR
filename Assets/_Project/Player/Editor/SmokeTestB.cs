using System.Collections.Generic;
using System.Linq;
using SGI.Player;
using SGI.Shared;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Prueba automática de la parte B en modo Play (sin gafas ni teclado).
    /// Menú: SGI › B · Prueba automática (Play). Por línea de comandos: -executeMethod SGI.EditorTools.SmokeTestB.RunBatch
    /// Simula las manos escribiendo directamente en HandTracker y comprueba:
    /// disparo rápido, gore y manchas, rayo cargado, menú, daño al jugador y limpiar sala.
    /// </summary>
    [InitializeOnLoad]
    public static class SmokeTestB
    {
        const string Key = "SGI_SMOKE_B";
        const string BatchKey = "SGI_SMOKE_B_BATCH";
        const string ScenePath = "Assets/_Project/Player/Scenes/Sandbox_B.unity";

        static readonly List<string> s_Errors = new List<string>();
        static readonly List<string> s_Results = new List<string>();
        static int s_Step;
        static double s_StepStart;
        static int s_Shots, s_Beams;
        static bool s_Failed;

        static SmokeTestB()
        {
            if (SessionState.GetBool(Key, false))
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("SGI/B · Prueba automática (Play)", priority = 21)]
        public static void RunFromMenu() => Start(false);

        public static void RunBatch() => Start(true);

        static void Start(bool batch)
        {
            SessionState.SetBool(Key, true);
            SessionState.SetBool(BatchKey, batch);
            EditorSceneManager.OpenScene(ScenePath);
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            EditorApplication.EnterPlaymode();
        }

        static void OnPlayModeChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode && SessionState.GetBool(Key, false))
            {
                s_Errors.Clear(); s_Results.Clear();
                s_Step = 0; s_Shots = 0; s_Beams = 0; s_Failed = false;
                s_StepStart = EditorApplication.timeSinceStartup;
                Application.logMessageReceived += OnLog;
                EditorApplication.update += Tick;
            }
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type == LogType.Exception || type == LogType.Error)
                s_Errors.Add(msg.Split('\n')[0]);
        }

        static double Elapsed => EditorApplication.timeSinceStartup - s_StepStart;

        static void Next()
        {
            s_Step++;
            s_StepStart = EditorApplication.timeSinceStartup;
        }

        static void Check(string name, bool ok)
        {
            s_Results.Add((ok ? "OK    " : "FALLO ") + name);
            if (!ok) s_Failed = true;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            var tracker = HandTracker.Instance;
            var detector = GestureDetector.Instance;
            var cam = Camera.main;
            var settings = GameSettings.Instance;

            // Las manos las escribe la prueba, no el simulador de teclado.
            var sim = Object.FindFirstObjectByType<HandSimulator>();
            if (sim != null) sim.enabled = false;
            if (tracker == null || detector == null || cam == null)
            {
                if (Elapsed > 5) { Check("Escena con HandTracker, GestureDetector y cámara", false); Finish(); }
                return;
            }

            Transform head = cam.transform;
            switch (s_Step)
            {
                case 0: // preparar
                    Object.FindFirstObjectByType<QuickShot>().Fired += (_, __, ___) => s_Shots++;
                    Object.FindFirstObjectByType<ChargedBeam>().Fired += (_, __, ___) => s_Beams++;
                    settings.goreLevel = 3;
                    settings.quickShotAutoFire = false;
                    Next();
                    break;

                case 1: // pistola con el pulgar arriba
                    Gun(tracker.Right, head, thumbDown: false);
                    Relaxed(tracker.Left, head);
                    // En modo batch hay pocos frames por segundo: esperar al gesto (máximo 3 s).
                    bool gun = detector.GetPose(HandSide.Right) == HandPose.FingerGun;
                    if (gun || Elapsed > 3) { Check("Detecta la pistola", gun); Next(); }
                    break;

                case 2: // bajar el pulgar = disparo
                    Gun(tracker.Right, head, thumbDown: true);
                    if (Elapsed > 0.3) { Check("El pulgar dispara una bola", s_Shots >= 1); Next(); }
                    break;

                case 3: // matar una diana con gore 3
                {
                    Relaxed(tracker.Right, head);
                    var dummy = Object.FindObjectsByType<TargetDummy>(FindObjectsSortMode.None).First();
                    dummy.TakeDamage(new DamageInfo(9999, dummy.transform.position + Vector3.up, Vector3.forward, DamageSource.Debug));
                    Next();
                    break;
                }

                case 4:
                    Relaxed(tracker.Right, head);
                    if (Elapsed > 2.5)
                    {
                        int n = DecalManager.Instance != null ? DecalManager.Instance.ActiveCount : 0;
                        Check($"La sangre deja manchas en las superficies ({n} manchas, {GoreSystem.Instance.SplatsQueued} salpicaduras)", n >= 5);
                        Next();
                    }
                    break;

                case 5: // cargar el rayo
                    Charge(tracker.Left, head, -1, 0);
                    Charge(tracker.Right, head, 1, 0);
                    if (Elapsed > 1.0) { Check("Carga el rayo con las manos juntas", Object.FindFirstObjectByType<ChargedBeam>().IsCharging); Next(); }
                    break;

                case 6: // empujar
                {
                    float push = Mathf.Clamp01((float)Elapsed / 0.2f);
                    Charge(tracker.Left, head, -1, push);
                    Charge(tracker.Right, head, 1, push);
                    if (Elapsed > 0.5) { Check("Empujar dispara el rayo", s_Beams >= 1); Next(); }
                    break;
                }

                case 7: // abrir el menú mirando la palma izquierda
                {
                    Relaxed(tracker.Right, head);
                    PalmToFace(tracker.Left, head);
                    var menu = Object.FindFirstObjectByType<WristMenu>();
                    if (Elapsed > 0.8)
                    {
                        Check("El menú se abre al mirar la palma", menu.IsOpen);
                        // Pulsar todos los botones visibles una vez (tabs incluidas) para buscar errores
                        foreach (var b in Object.FindObjectsByType<MenuButton>(FindObjectsSortMode.None)) b.Press();
                        Next();
                    }
                    break;
                }

                case 8: // daño al jugador
                {
                    Relaxed(tracker.Left, head);
                    Time.timeScale = 1f;
                    var ph = PlayerHealth.Instance;
                    float before = ph.Health;
                    ph.TakeDamage(new DamageInfo(20, head.position, Vector3.back, DamageSource.Debug));
                    Check("El jugador recibe daño", ph.Health < before);
                    GoreSystem.Instance.ClearRoom();
                    Next();
                    break;
                }

                case 9:
                    if (Elapsed > 1.5)
                    {
                        Check("Limpiar sala borra las manchas", DecalManager.Instance.ActiveCount == 0);
                        Finish();
                    }
                    break;
            }
        }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            Check($"Sin errores en consola ({s_Errors.Count})", s_Errors.Count == 0);
            string report = "[SGI] Prueba automática B:\n" + string.Join("\n", s_Results)
                            + (s_Errors.Count > 0 ? "\nErrores:\n" + string.Join("\n", s_Errors.Distinct().Take(15)) : "");
            Debug.Log(report);

            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.SetBool(Key, false);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.delayCall += () => EditorApplication.Exit(s_Failed ? 1 : 0);
            else EditorUtility.DisplayDialog("SGI · Prueba automática B", string.Join("\n", s_Results), "OK");
        }

        // ---------------------------------------------------------------- poses simuladas

        static void Base(HandState s, Vector3 palm, Vector3 normal, Vector3 fingerDir)
        {
            s.isTracked = true;
            s.hasJoints = false;
            s.palmPosition = palm;
            s.palmNormal = normal;
            s.palmRotation = Quaternion.LookRotation(fingerDir, -normal);
            s.wristPosition = palm - fingerDir * 0.07f;
            s.indexDirection = fingerDir;
            s.indexKnuckle = palm + fingerDir * 0.05f;
            s.indexTip = palm + fingerDir * 0.12f;
            s.pinchDistance = 0.09f;
            s.thumbToIndexDistance = 0.08f;
        }

        static void Ext(HandState s, float th, float ix, float mi, float ri, float li)
        {
            s.extension[0] = th; s.extension[1] = ix; s.extension[2] = mi; s.extension[3] = ri; s.extension[4] = li;
        }

        static void Gun(HandState s, Transform head, bool thumbDown)
        {
            Base(s, head.TransformPoint(0.18f, -0.22f, 0.45f), -head.up, head.forward);
            Ext(s, 0.8f, 1f, 0f, 0f, 0f);
            s.thumbToIndexDistance = thumbDown ? 0.02f : 0.07f;
        }

        static void Relaxed(HandState s, Transform head)
        {
            float side = s.side == HandSide.Left ? -1f : 1f;
            Base(s, head.TransformPoint(0.18f * side, -0.3f, 0.35f), -head.up, head.forward);
            Ext(s, 0.5f, 0.5f, 0.5f, 0.5f, 0.5f);
        }

        static void Charge(HandState s, Transform head, float side, float push)
        {
            Base(s, head.TransformPoint(0.045f * side, -0.18f, 0.32f + push * 0.35f), head.forward, head.up);
            Ext(s, 1f, 1f, 1f, 1f, 1f);
        }

        static void PalmToFace(HandState s, Transform head)
        {
            Vector3 palm = head.TransformPoint(-0.13f, -0.1f, 0.35f);
            Base(s, palm, (head.position - palm).normalized, head.up);
            Ext(s, 1f, 1f, 1f, 1f, 1f);
        }
    }
}
