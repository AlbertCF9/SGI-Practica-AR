using System.Collections.Generic;
using System.Linq;
using SGI.Player;
using SGI.Shared;
using SGI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace SGI.EditorTools
{
    /// <summary>
    /// Prueba automática del ciclo de juego de B (B9 HUD, B10 flujo, puntuación) en Sandbox_A:
    /// inicio → oleadas → HUD y flecha hacia un portal fuera de la vista → puntos con combo →
    /// caer → resultados (sin reaparecer solo) → reintentar → parar y volver al inicio.
    /// Menú: SGI › B · Prueba del ciclo de juego (Play). Línea de comandos: SGI.EditorTools.SmokeTestFlow.RunBatch
    /// </summary>
    [InitializeOnLoad]
    public static class SmokeTestFlow
    {
        const string Key = "SGI_SMOKE_FLOW";
        const string BatchKey = "SGI_SMOKE_FLOW_BATCH";

        static readonly List<string> s_Errors = new List<string>();
        static readonly List<string> s_Results = new List<string>();
        static int s_Step, s_Openings;
        static double s_Start;
        static bool s_Failed;
        static Vector3 s_PortalPos;
        static Zombie s_PairA, s_PairB;
        static GameMode s_Mode; static float s_WaveDur; static float s_Rate; static int s_PrevBest;

        static SmokeTestFlow()
        {
            if (SessionState.GetBool(Key, false)) EditorApplication.playModeStateChanged += OnPlay;
        }

        [MenuItem("SGI/B · Prueba del ciclo de juego (Play)", priority = 22)]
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
            s_Errors.Clear(); s_Results.Clear();
            s_Step = 0; s_Openings = 0; s_Failed = false;
            s_Start = EditorApplication.timeSinceStartup;
            var s = GameSettings.Instance;
            s_Mode = s.mode; s_WaveDur = s.waveDuration; s_Rate = s.zombiesPerSecond;
            s_PrevBest = PlayerPrefs.GetInt("SGI_Best_Waves", 0);
            Application.logMessageReceived += OnLog;
            GameEvents.PortalOpening += OnOpening;
            EditorApplication.update += Tick;
        }

        static void OnLog(string m, string st, LogType t)
        {
            if (t == LogType.Exception || t == LogType.Error) s_Errors.Add(m.Split('\n')[0]);
        }

        static void OnOpening(Vector3 p) { s_Openings++; s_PortalPos = p; }
        static double T => EditorApplication.timeSinceStartup - s_Start;
        static void Next() { s_Step++; s_Start = EditorApplication.timeSinceStartup; }
        static void Check(string n, bool ok) { s_Results.Add((ok ? "OK    " : "FALLO ") + n); if (!ok) s_Failed = true; }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            var flow = GameFlow.Instance;
            var dir = WaveDirector.Instance;
            var hud = Object.FindFirstObjectByType<GameHud>();
            var sk = ScoreKeeper.Instance;
            var cam = Camera.main;
            var sim = Object.FindFirstObjectByType<HandSimulator>();
            if (sim != null) sim.enabled = false;

            switch (s_Step)
            {
                case 0: // inicio
                    if (flow == null || dir == null || hud == null || sk == null)
                    {
                        if (T > 5) { Check("Escena con GameFlow, WaveDirector, GameHud y ScoreKeeper", false); Finish(); }
                        return;
                    }
                    if (RoomNavMesh.IsReady && T > 1.0)
                    {
                        Check("B10: el panel de inicio aparece al arrancar", flow.StartPanel.Visible && flow.Current == GameFlow.Phase.Start);
                        Check("B10: con el panel de inicio los poderes están desactivados (solo pellizco)", !GameFlow.PowersEnabled);
                        Check($"B10: el panel informa de la sala ({flow.RoomStatus.Split('\n')[0]})", flow.RoomStatus.StartsWith("Sala Meta"));
                        bool dims = RoomModel.TryGetDimensions(out float rw, out float rl, out float rh);
                        Check($"A1: se calculan las medidas de la sala ({rw:0.00} × {rl:0.00} × {rh:0.00} m)", dims && rw > 1f && rl >= rw && rh > 1.5f && rh < 5f);
                        Check($"A1: el panel enseña las medidas ({RoomModel.DimensionsText()})", flow.RoomStatus.Contains("Medidas") && flow.RoomStatus.Contains(" × "));
                        Check("B9: el HUD está oculto sin partida", !hud.Visible);
                        Check($"B10: el panel de inicio tiene solo dos opciones ({flow.StartPanel.Buttons.Count})", flow.StartPanel.Buttons.Count == 2);
                        Check("B10: las opciones del panel se eligen con pellizco (tocar con el dedo, apagado)", !PokePanel.PokeEnabled);
                        {
                            // Reglas del pellizco: distancia de las puntas o pellizco del sistema de Meta
                            var h = new HandState(HandSide.Right) { pinchDistance = 0.034f, systemPinch = -1f };
                            bool byDistance = PinchPointer.Pinched(h, false);
                            h.pinchDistance = 0.045f; h.systemPinch = 1f;
                            bool bySystem = PinchPointer.Pinched(h, false);
                            h.systemPinch = 0.7f;
                            bool holds = PinchPointer.Pinched(h, true) && !PinchPointer.Pinched(h, false);
                            h.pinchDistance = 0.06f; h.systemPinch = 0.1f;
                            bool released = !PinchPointer.Pinched(h, true) && PinchPointer.FingersOpen(h);
                            Check("B10: la pinza cuenta con 3,5 cm entre las puntas o con el pellizco del sistema, y se suelta al abrir",
                                byDistance && bySystem && holds && released);
                        }
                        Check("A14: el monitor de rendimiento está activo", PerformanceMonitor.Instance != null);
                        Check("A14: sin ahorro no se limita el máximo de zombis",
                              PerformanceMonitor.Level > 0 || PerformanceMonitor.CapZombies(10) == 10);
                        Check($"B11: volumen general aplicado ({AudioListener.volume:0.00})",
                              Mathf.Approximately(AudioListener.volume, GameSettings.Instance.sfxVolume));
                        var s = GameSettings.Instance;
                        s.waveDuration = 60f; s.zombiesPerSecond = 0.5f;
                        flow.WavesButton.Press();
                        Next();
                    }
                    break;

                case 1: // empieza la partida
                    if (T > 0.3)
                    {
                        Check("B10: el botón Oleadas empieza la partida", dir.Running && dir.Mode == GameMode.Waves && flow.Current == GameFlow.Phase.Playing);
                        Check("B10: el panel de inicio se oculta", !flow.StartPanel.Visible);
                        Check("A8: en la primera oleada los zombis no saltan los muebles (solo los rodean)", !Zombie.JumpingAllowed);
                        Check("B10: en partida los poderes vuelven a funcionar", GameFlow.PowersEnabled);
                        Check($"B9: el HUD muestra la oleada ({hud.TopText})", hud.Visible && hud.TopText.StartsWith("OLEADA 1"));
                        Check("B10: en oleadas no se reaparece solo", !PlayerHealth.Instance.AutoRespawn);
                        Next();
                    }
                    break;

                case 2: // esperar un aviso de portal y mirar hacia el lado contrario
                    if (s_Openings > 0)
                    {
                        Vector3 away = cam.transform.position - (s_PortalPos - cam.transform.position);
                        away.y = cam.transform.position.y;
                        cam.transform.rotation = Quaternion.LookRotation(away - cam.transform.position);
                        Next();
                    }
                    else if (T > 8) { Check("A5: llega un aviso de portal", false); Next(); }
                    break;

                case 3:
                    if (T > 0.3)
                    {
                        Check($"B9: flecha hacia el portal que avisa fuera de la vista ({hud.VisibleArrows})", hud.VisibleArrows >= 1);
                        // Dos zombis en el mismo punto: deben separarse en vez de quedar superpuestos
                        Vector3 p = cam.transform.position + Flat(cam.transform.forward) * 2.6f;
                        p.y = 0f;
                        // Sobre suelo caminable: a 2,6 m puede caer fuera de la sala o dentro de un mueble
                        if (RoomNavMesh.TrySample(p, 3f, out Vector3 navP)) p = navP;
                        s_PairA = ZombieSpawner.Spawn(p, ZombieTypes.Walker);
                        s_PairB = ZombieSpawner.Spawn(p, ZombieTypes.Walker);
                        s_Step = 30; s_Start = EditorApplication.timeSinceStartup;
                    }
                    break;

                case 30:
                    if (T > 2.5)
                    {
                        float sep = s_PairA != null && s_PairB != null
                            ? Vector3.Distance(Flat3(s_PairA.transform.position), Flat3(s_PairB.transform.position)) : 0f;
                        Check($"A6: dos zombis en el mismo punto se separan ({sep:0.00} m)", sep > 0.3f);
                        ZombieSpawner.KillAll();
                        s_Step = 4; s_Start = EditorApplication.timeSinceStartup;
                    }
                    break;

                case 4: // puntos y combo: dos zombis seguidos
                {
                    var a = ZombieSpawner.Spawn(cam.transform.position + Flat(cam.transform.forward) * 2.5f, ZombieTypes.Walker);
                    var b = ZombieSpawner.Spawn(cam.transform.position + Flat(cam.transform.forward) * 3f, ZombieTypes.Walker);
                    int before = sk.Score;
                    a.TakeDamage(new DamageInfo(999, a.transform.position + Vector3.up, Vector3.forward, DamageSource.QuickShot));
                    int first = sk.Score - before;
                    b.TakeDamage(new DamageInfo(999, b.transform.position + Vector3.up, Vector3.forward, DamageSource.QuickShot));
                    int second = sk.Score - before - first;
                    Check($"Puntos: eliminar da puntos ({first})", first == 100);
                    Check($"Puntos: combo x2 si se elimina otro enseguida ({second})", second == 200 && sk.Combo == 2);
                    Next();
                    break;
                }

                case 5: // caer
                    PlayerHealth.Instance.TakeDamage(new DamageInfo(9999, cam.transform.position, Vector3.back, DamageSource.Zombie));
                    Next();
                    break;

                case 6:
                    if (T > 4.0)
                    {
                        Check("B10: al caer en oleadas se acaba la partida", !dir.Running && flow.Current == GameFlow.Phase.GameOver);
                        Check("B10: se muestran los resultados", flow.ResultsPanel.Visible && flow.ResultsText.Contains("oleada 1") && flow.ResultsText.Contains("Zombis eliminados: 2"));
                        Check("B10: no se reaparece solo (espera a Reintentar)", !PlayerHealth.Instance.IsAlive);
                        var ds = Object.FindFirstObjectByType<DeathScreen>();
                        Check("B10: sin el aviso \"Reapareces en\" junto a los resultados", ds == null || !ds.IsShowing);
                        Check($"Récord guardado ({sk.BestScore})", sk.BestScore >= sk.Score && sk.Score >= 300);
                        flow.RetryButton.Press();
                        Next();
                    }
                    break;

                case 7:
                    if (T > 0.5)
                    {
                        Check("B10: Reintentar revive y empieza de nuevo", PlayerHealth.Instance.IsAlive && dir.Running && dir.Wave == 1 && sk.Score == 0);
                        Check("B10: los resultados se ocultan", !flow.ResultsPanel.Visible);
                        dir.SetRunning(false); // como el interruptor del menú
                        Next();
                    }
                    break;

                case 8:
                    if (T > 0.5)
                    {
                        Check("B10: parar desde el menú vuelve al inicio", flow.StartPanel.Visible && flow.Current == GameFlow.Phase.Start && !hud.Visible);
                        Check("A8: fuera de la partida de oleadas se vuelve a poder saltar", Zombie.JumpingAllowed);
                        Finish();
                    }
                    break;
            }
        }

        static Vector3 Flat3(Vector3 v) { v.y = 0f; return v; }
        static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.001f ? v.normalized : Vector3.forward; }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            GameEvents.PortalOpening -= OnOpening;
            var s = GameSettings.Instance;
            s.mode = s_Mode; s.waveDuration = s_WaveDur; s.zombiesPerSecond = s_Rate;
            PlayerPrefs.SetInt("SGI_Best_Waves", s_PrevBest); // restaurar el récord de antes de la prueba
            Check($"Sin errores en consola ({s_Errors.Count})", s_Errors.Count == 0);
            Debug.Log("[SGI] Prueba del ciclo de juego:\n" + string.Join("\n", s_Results)
                      + (s_Errors.Count > 0 ? "\nErrores:\n" + string.Join("\n", s_Errors.Distinct().Take(15)) : ""));
            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.SetBool(Key, false);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.delayCall += () => EditorApplication.Exit(s_Failed ? 1 : 0);
            else EditorUtility.DisplayDialog("SGI · Ciclo de juego", string.Join("\n", s_Results), "OK");
        }
    }
}
