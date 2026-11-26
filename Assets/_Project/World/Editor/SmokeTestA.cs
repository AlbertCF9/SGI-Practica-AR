using System.Collections.Generic;
using System.Linq;
using SGI.Shared;
using SGI.World;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

namespace SGI.EditorTools
{
    /// <summary>
    /// Prueba automática de la parte A en modo Play (sin gafas ni teclado).
    /// Menú: SGI › A · Prueba automática (Play). Por línea de comandos: -executeMethod SGI.EditorTools.SmokeTestA.RunBatch
    /// Comprueba la sala (A1), la oclusión (A2) y el zombi base (A6): escala, vida, muerte, reutilización,
    /// máximo de zombis y ataque al jugador.
    /// </summary>
    [InitializeOnLoad]
    public static class SmokeTestA
    {
        const string Key = "SGI_SMOKE_A";
        const string BatchKey = "SGI_SMOKE_A_BATCH";
        const string ScenePath = "Assets/_Project/World/Scenes/Sandbox_A.unity";

        static readonly List<string> s_Errors = new List<string>();
        static readonly List<string> s_Results = new List<string>();
        static int s_Step, s_Killed, s_Spawned, s_PlayerHits;
        static double s_StepStart;
        static bool s_Failed;
        static Zombie s_Zombie;
        static float s_StartDistance;
        static int s_PrevMax;

        static SmokeTestA()
        {
            if (SessionState.GetBool(Key, false))
                EditorApplication.playModeStateChanged += OnPlayModeChanged;
        }

        [MenuItem("SGI/A · Prueba automática (Play)", priority = 11)]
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
                s_Step = 0; s_Killed = 0; s_Spawned = 0; s_PlayerHits = 0; s_Failed = false;
                s_StepStart = EditorApplication.timeSinceStartup;
                Application.logMessageReceived += OnLog;
                GameEvents.ZombieKilled += (_, __) => s_Killed++;
                GameEvents.ZombieSpawned += _ => s_Spawned++;
                GameEvents.PlayerHit += _ => s_PlayerHits++;
                EditorApplication.update += Tick;
            }
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (stack != null && stack.Contains("UnityEditor.Search")) return; // ruido del propio editor de Unity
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
            var settings = GameSettings.Instance;
            var cam = Camera.main;
            var spawner = ZombieSpawner.Instance;

            if (cam == null || spawner == null)
            {
                if (Elapsed > 5) { Check("Escena con cámara y ZombieSpawner", false); Finish(); }
                return;
            }

            switch (s_Step)
            {
                case 0: // A1 · la sala falsa se registra en RoomModel
                {
                    Check("Sala: 6 planos + puerta + ventana + 3 muebles", RoomModel.Surfaces.Count == 11);
                    Check("Sala: suelo en y=0", Mathf.Abs(RoomModel.FloorY) < 0.01f);
                    Check("Sala: altura libre 2,6 m", Mathf.Abs(RoomModel.CeilingHeight - 2.6f) < 0.05f);
                    Check("Sala: área del suelo 27,5 m²", Mathf.Abs(RoomModel.FloorArea - 27.5f) < 0.1f);
                    Check("Sala: detecta la puerta", RoomModel.MainDoor() != null);
                    Check("Sala: 3 muebles", RoomModel.Furniture().Count() == 3);
                    bool boundsOk = RoomModel.TryGetRoomBounds(out var b) && b.size.x > 4.9f && b.size.y > 2.5f;
                    Check("Sala: caja envolvente razonable", boundsOk);

                    // Mesa: caja de 1,2×0,75×0,6 con capa Furniture
                    var table = RoomModel.Of(SurfaceType.Table).FirstOrDefault();
                    Check("Mesa: tipo y capa Furniture",
                        table != null && table.gameObject.layer == LayerMask.NameToLayer(Layers.Furniture));
                    Check("Mesa: tamaño", table != null && Mathf.Abs(table.Size.x - 1.2f) < 0.01f);
                    Next();
                    break;
                }

                case 1: // A1 · depuración de la sala
                {
                    SceneDebug.Show(true);
                    var table = RoomModel.Of(SurfaceType.Table).First();
                    var vis = table.transform.Find("Visual").GetComponent<Renderer>();
                    var solid = table.transform.Find("Solid").GetComponent<Renderer>();
                    Check("Depuración: se ve la caja de la mesa", vis.enabled);
                    SceneDebug.Show(false);
                    Check("Depuración: se oculta, la sala sólida se sigue viendo", !vis.enabled && solid.enabled);
                    Next();
                    break;
                }

                case 2: // A2 · modos de oclusión
                {
                    var om = Object.FindFirstObjectByType<AROcclusionManager>();
                    var so = Object.FindFirstObjectByType<ARShaderOcclusion>();
                    Check("Oclusión: el controlador encuentra el AROcclusionManager", om != null && so != null);
                    Occlusion.SetMode(OcclusionMode.Mesh);
                    Check("Oclusión Mesh: el sensor de profundidad está apagado", om != null && om.requestedEnvironmentDepthMode == EnvironmentDepthMode.Disabled);
                    Occlusion.SetMode(OcclusionMode.Off);
                    Check("Oclusión Off: sensor apagado", om != null && om.requestedEnvironmentDepthMode == EnvironmentDepthMode.Disabled);
                    Occlusion.SetMode(OcclusionMode.Hybrid);
                    Check("Oclusión Hybrid: sensor encendido y modo suave",
                        om != null && om.requestedEnvironmentDepthMode != EnvironmentDepthMode.Disabled && so != null && so.occlusionShaderMode == AROcclusionShaderMode.SoftOcclusion);
                    Occlusion.SetMode(OcclusionMode.Depth);
                    Check("Oclusión Depth: modo duro",
                        so != null && so.occlusionShaderMode == AROcclusionShaderMode.HardOcclusion);
                    Occlusion.SetMode(OcclusionMode.Mesh);   // en el editor no hay sensor
                    Next();
                    break;
                }

                case 3: // A6 · aparece un zombi
                {
                    settings.goreLevel = 2;
                    s_Zombie = ZombieSpawner.Spawn(cam.transform.position + Vector3.forward * 3f, ZombieTypes.Walker);
                    Check("Zombi: Spawn devuelve un zombi", s_Zombie != null);
                    if (s_Zombie == null) { Finish(); return; }
                    Check("Zombi: lanza ZombieSpawned", s_Spawned == 1);
                    Check("Zombi: altura 1,2–1,4 m", s_Zombie.Height >= 1.2f && s_Zombie.Height <= 1.4f);
                    Check("Zombi: capa Zombie", s_Zombie.gameObject.layer == LayerMask.NameToLayer(Layers.Zombie));
                    Check("Zombi: empieza levantándose", s_Zombie.Current == Zombie.State.Rising);
                    Check("Zombi: IsAlive", s_Zombie.IsAlive);
                    s_StartDistance = Vector3.Distance(Flat(s_Zombie.transform.position), Flat(cam.transform.position));
                    Next();
                    break;
                }

                case 4: // A6 · camina hacia el jugador
                {
                    float d = Vector3.Distance(Flat(s_Zombie.transform.position), Flat(cam.transform.position));
                    if (d < s_StartDistance - 0.5f || Elapsed > 6)
                    {
                        Check("Zombi: camina hacia el jugador", d < s_StartDistance - 0.5f);
                        Next();
                    }
                    break;
                }

                case 5: // A6 · se detiene a 1 m y ataca al jugador
                {
                    float d = Vector3.Distance(Flat(s_Zombie.transform.position), Flat(cam.transform.position));
                    if (s_PlayerHits >= 1 || Elapsed > 20)
                    {
                        Check("Zombi: ataca al jugador (PlayerHit)", s_PlayerHits >= 1);
                        Check("Zombi: se detiene a ~1 m", d > 0.8f && d < 1.4f);
                        Next();
                    }
                    break;
                }

                case 6: // A6 · daño y muerte
                {
                    var p = s_Zombie.transform.position + Vector3.up;
                    s_Zombie.TakeDamage(new DamageInfo(25f, p, Vector3.forward, DamageSource.QuickShot));
                    Check("Zombi: un disparo no lo mata", s_Zombie.IsAlive && s_Zombie.Health > 0f);
                    s_Zombie.TakeDamage(new DamageInfo(25f, p, Vector3.forward, DamageSource.QuickShot));
                    Check("Zombi: dos disparos lo matan", !s_Zombie.IsAlive);
                    Check("Zombi: lanza ZombieKilled", s_Killed == 1);
                    Next();
                    break;
                }

                case 7: // A6 · vuelve al grupo para reutilizarse
                {
                    if (!s_Zombie.gameObject.activeSelf || Elapsed > 6)
                    {
                        Check("Zombi: desaparece tras morir", !s_Zombie.gameObject.activeSelf);
                        Check("Spawner: ningún zombi activo", spawner.ActiveCount == 0);
                        int total = spawner.All.Count;
                        var again = ZombieSpawner.Spawn(cam.transform.position + Vector3.forward * 3f, ZombieTypes.Walker);
                        Check("Spawner: reutiliza el zombi (sin crear otro)", again == s_Zombie && spawner.All.Count == total);
                        Next();
                    }
                    break;
                }

                case 8: // máximo de zombis
                {
                    s_PrevMax = settings.maxZombies;
                    settings.maxZombies = 1;
                    var extra = ZombieSpawner.Spawn(cam.transform.position + Vector3.forward * 3f, ZombieTypes.Walker);
                    Check("Spawner: respeta maxZombies", extra == null);
                    settings.maxZombies = s_PrevMax;
                    Next();
                    break;
                }

                case 9: // GORE 0: desintegrar, sin errores
                {
                    settings.goreLevel = 0;
                    ZombieSpawner.KillAll();
                    Check("Zombi: KillAll lo mata (GORE 0, desintegración)", !s_Zombie.IsAlive);
                    Next();
                    break;
                }

                case 10:
                    if (Elapsed > 3) { settings.goreLevel = 2; Finish(); }
                    break;
            }
        }

        static Vector3 Flat(Vector3 v) { v.y = 0f; return v; }

        static void Finish()
        {
            EditorApplication.update -= Tick;
            Application.logMessageReceived -= OnLog;
            Check($"Sin errores en consola ({s_Errors.Count})", s_Errors.Count == 0);
            string report = "[SGI] Prueba automática A:\n" + string.Join("\n", s_Results)
                            + (s_Errors.Count > 0 ? "\nErrores:\n" + string.Join("\n", s_Errors.Distinct().Take(15)) : "");
            Debug.Log(report);

            bool batch = SessionState.GetBool(BatchKey, false);
            SessionState.SetBool(Key, false);
            EditorApplication.ExitPlaymode();
            if (batch) EditorApplication.delayCall += () => EditorApplication.Exit(s_Failed ? 1 : 0);
            else EditorUtility.DisplayDialog("SGI · Prueba automática A", string.Join("\n", s_Results), "OK");
        }
    }
}
