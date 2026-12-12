using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using MageArena.World;

namespace MageArena.EditorTools
{
    public static class RavenSetupMenu
    {
        private const string BirdsRoot = "Assets/living birds";
        private const string AnimsDir = BirdsRoot + "/animations";
        private const string MatDir = BirdsRoot + "/Materials-Textures";
        private const string SoundsDir = BirdsRoot + "/sounds";
        private const string CrowPrefabPath = BirdsRoot + "/resources/lb_crowHQ.prefab";
        private const string ControllerPath = "Assets/Animations/RavenAnimator.controller";

        private const string ArenaScenePath = "Assets/Scenes/NordicArenaScene.unity";
        private const string MainMenuScenePath = "Assets/Scenes/MainMenuScene.unity";

        [MenuItem("MageArena/Setup Ravens (Arena + Main Menu)")]
        public static void SetupAllRavens()
        {
            Directory.CreateDirectory("Assets/Animations");

            // 1. Convert crow & feather materials to URP/Lit so birds never render pink
            ConvertCrowMaterialsToUrp();

            // 2. Ensure bird animations loop cleanly
            ConfigureClipLooping(AnimsDir + "/bird@flyStraight.FBX", true);
            ConfigureClipLooping(AnimsDir + "/bird@flyLeft.FBX", true);
            ConfigureClipLooping(AnimsDir + "/bird@flyRight.FBX", true);
            ConfigureClipLooping(AnimsDir + "/bird@watch01.FBX", true);
            ConfigureClipLooping(AnimsDir + "/bird@watch02.FBX", true);
            ConfigureClipLooping(AnimsDir + "/bird@peck.FBX", false);
            ConfigureClipLooping(AnimsDir + "/bird@preen.FBX", false);
            ConfigureClipLooping(AnimsDir + "/bird@ruffle.FBX", false);
            ConfigureClipLooping(AnimsDir + "/bird@sing.FBX", false);
            ConfigureClipLooping(AnimsDir + "/bird@worried.FBX", false);
            ConfigureClipLooping(AnimsDir + "/bird@landing.FBX", false);

            // 3. Build clean Unity 6 Raven AnimatorController
            var controller = BuildRavenAnimator();

            // 4. Populate NordicArenaScene with 10 interactive ravens (7 perched + 3 soaring)
            PopulateArenaRavens(controller);

            // 5. Populate MainMenuScene with 2 atmospheric soaring ravens in the night sky
            PopulateMainMenuRavens(controller);

            // Return to NordicArenaScene so user can immediately see/test the ravens
            EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);
            Debug.Log("Ravens setup complete in NordicArenaScene (10 ravens) and MainMenuScene (2 ravens)!");
        }

        [MenuItem("MageArena/Diagnostics/Startle All Ravens")]
        public static void DiagStartleAll()
        {
            if (RavenFlockManager.Instance != null)
            {
                var p = GameObject.Find("Player");
                Vector3 origin = p != null ? p.transform.position : Vector3.zero;
                RavenFlockManager.Instance.AlertAll(origin);
                Debug.Log($"Startled all {RavenFlockManager.Instance.Ravens.Count} ravens!");
            }
        }

        private static void ConvertCrowMaterialsToUrp()
        {
            var urpLit = Shader.Find("Universal Render Pipeline/Lit");
            if (urpLit == null) return;

            string[] matPaths = { MatDir + "/crowMaterialHQ.mat", MatDir + "/crowMaterial.mat" };
            var crowTex = AssetDatabase.LoadAssetAtPath<Texture2D>(MatDir + "/crowDiffuse.png");
            var crowAlpha = AssetDatabase.LoadAssetAtPath<Texture2D>(MatDir + "/crowDiffuseAlpha.png");

            foreach (string path in matPaths)
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat == null) continue;
                mat.shader = urpLit;
                mat.SetColor("_BaseColor", new Color(0.88f, 0.90f, 0.96f, 1f));
                if (crowTex != null) mat.SetTexture("_BaseMap", crowTex);
                else if (crowAlpha != null) mat.SetTexture("_BaseMap", crowAlpha);
                mat.SetFloat("_Smoothness", 0.34f); // Subtle raven feather sheen
                mat.SetFloat("_Metallic", 0.08f);
                mat.SetFloat("_Cull", 0f); // Render both sides of wing feathers
                EditorUtility.SetDirty(mat);
            }

            var featherMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/featherParticle.mat");
            if (featherMat != null)
            {
                var softTex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/VFX/SoftParticle.png");
                var partShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (partShader != null)
                {
                    featherMat.shader = partShader;
                    featherMat.SetColor("_BaseColor", new Color(0.10f, 0.11f, 0.14f, 0.85f));
                    if (softTex != null) featherMat.SetTexture("_BaseMap", softTex);
                    EditorUtility.SetDirty(featherMat);
                }
            }

            AssetDatabase.SaveAssets();
        }

        private static void ConfigureClipLooping(string path, bool loop)
        {
            var imp = AssetImporter.GetAtPath(path) as ModelImporter;
            if (imp == null) return;
            var clips = imp.clipAnimations;
            if (clips == null || clips.Length == 0) clips = imp.defaultClipAnimations;
            if (clips == null || clips.Length == 0) return;

            bool changed = false;
            for (int i = 0; i < clips.Length; i++)
            {
                if (clips[i].loopTime != loop)
                {
                    clips[i].loopTime = loop;
                    changed = true;
                }
            }
            if (changed)
            {
                imp.clipAnimations = clips;
                imp.SaveAndReimport();
            }
        }

        private static AnimatorController BuildRavenAnimator()
        {
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath) != null)
            {
                AssetDatabase.DeleteAsset(ControllerPath);
            }

            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            ctrl.AddParameter("IsFlying", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Turn", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("IdleAction", AnimatorControllerParameterType.Int);
            ctrl.AddParameter("Landing", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Worried", AnimatorControllerParameterType.Trigger);

            var sm = ctrl.layers[0].stateMachine;

            var cWatch1 = LoadClip(AnimsDir + "/bird@watch01.FBX");
            var cWatch2 = LoadClip(AnimsDir + "/bird@watch02.FBX");
            var cPeck = LoadClip(AnimsDir + "/bird@peck.FBX");
            var cPreen = LoadClip(AnimsDir + "/bird@preen.FBX");
            var cRuffle = LoadClip(AnimsDir + "/bird@ruffle.FBX");
            var cSing = LoadClip(AnimsDir + "/bird@sing.FBX");
            var cWorried = LoadClip(AnimsDir + "/bird@worried.FBX");
            var cFlyS = LoadClip(AnimsDir + "/bird@flyStraight.FBX");
            var cFlyL = LoadClip(AnimsDir + "/bird@flyLeft.FBX");
            var cFlyR = LoadClip(AnimsDir + "/bird@flyRight.FBX");
            var cLand = LoadClip(AnimsDir + "/bird@landing.FBX");

            var stIdle = sm.AddState("Idle");
            stIdle.motion = cWatch1;
            sm.defaultState = stIdle;

            var stWatch2 = sm.AddState("Watch2"); stWatch2.motion = cWatch2 != null ? cWatch2 : cWatch1;
            var stPeck = sm.AddState("Peck");     stPeck.motion = cPeck != null ? cPeck : cWatch1;
            var stPreen = sm.AddState("Preen");   stPreen.motion = cPreen != null ? cPreen : cWatch1;
            var stRuffle = sm.AddState("Ruffle"); stRuffle.motion = cRuffle != null ? cRuffle : cWatch1;
            var stSing = sm.AddState("Sing");     stSing.motion = cSing != null ? cSing : cWatch1;
            var stWorried = sm.AddState("Worried"); stWorried.motion = cWorried != null ? cWorried : cWatch1;

            // Idle action transitions
            AddIdleActionTransition(stIdle, stWatch2, 1);
            AddIdleActionTransition(stIdle, stPeck, 2);
            AddIdleActionTransition(stIdle, stPreen, 3);
            AddIdleActionTransition(stIdle, stRuffle, 4);
            AddIdleActionTransition(stIdle, stSing, 5);

            var toWorried = stIdle.AddTransition(stWorried);
            toWorried.hasExitTime = false;
            toWorried.duration = 0.08f;
            toWorried.AddCondition(AnimatorConditionMode.If, 0, "Worried");
            AddReturnToIdle(stWorried, stIdle);

            // Flight blend tree (left bank / straight / right bank)
            var stFlight = sm.AddState("Flight");
            var bt = new BlendTree
            {
                name = "FlightBlend",
                blendType = BlendTreeType.Simple1D,
                blendParameter = "Turn",
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(bt, ctrl);
            if (cFlyL != null) bt.AddChild(cFlyL, -1f);
            if (cFlyS != null) bt.AddChild(cFlyS, 0f);
            if (cFlyR != null) bt.AddChild(cFlyR, 1f);
            stFlight.motion = bt;

            var stLanding = sm.AddState("Landing");
            stLanding.motion = cLand != null ? cLand : cFlyS;

            // AnyState -> Flight when IsFlying becomes true
            var anyToFlight = sm.AddAnyStateTransition(stFlight);
            anyToFlight.hasExitTime = false;
            anyToFlight.canTransitionToSelf = false;
            anyToFlight.duration = 0.10f;
            anyToFlight.AddCondition(AnimatorConditionMode.If, 0, "IsFlying");

            // Flight -> Landing
            var toLand = stFlight.AddTransition(stLanding);
            toLand.hasExitTime = false;
            toLand.duration = 0.12f;
            toLand.AddCondition(AnimatorConditionMode.If, 0, "Landing");

            // Flight / Landing -> Idle
            var flightToIdle = stFlight.AddTransition(stIdle);
            flightToIdle.hasExitTime = false;
            flightToIdle.duration = 0.15f;
            flightToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsFlying");

            var landToIdle = stLanding.AddTransition(stIdle);
            landToIdle.hasExitTime = false;
            landToIdle.duration = 0.18f;
            landToIdle.AddCondition(AnimatorConditionMode.IfNot, 0, "IsFlying");

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            return ctrl;
        }

        private static void PopulateArenaRavens(AnimatorController controller)
        {
            var scene = EditorSceneManager.OpenScene(ArenaScenePath, OpenSceneMode.Single);

            var oldGroup = GameObject.Find("RavensFlock");
            if (oldGroup != null) Object.DestroyImmediate(oldGroup);

            var group = new GameObject("RavensFlock");
            var mgr = group.AddComponent<RavenFlockManager>();

            var perchesParent = new GameObject("Perches");
            perchesParent.transform.SetParent(group.transform);

            // Curated landmark perches around the courtyard (snapped precisely to geometry top via raycast!)
            Vector3[] candidateSpots =
            {
                new Vector3(-8.0f, 9f, 8.0f),   // Left ruined arch
                new Vector3(8.0f, 9f, 8.0f),    // Right ruined arch
                new Vector3(0.0f, 9f, 19.0f),   // North central arch
                new Vector3(-12.0f, 9f, -4.0f), // West pillar
                new Vector3(12.0f, 9f, -4.0f),  // East pillar
                new Vector3(-6.0f, 9f, 14.0f),  // North-West pillar
                new Vector3(6.0f, 9f, 14.0f),   // North-East pillar
                new Vector3(-15.5f, 8f, 6.0f),  // West stone wall
                new Vector3(15.5f, 8f, 6.0f),   // East stone wall
                new Vector3(-4.0f, 6f, 0.5f),   // Courtyard rock / wall
                new Vector3(4.5f, 6f, 2.0f),    // Courtyard rock / wall
            };

            var perchTransforms = new List<Transform>();
            for (int i = 0; i < candidateSpots.Length; i++)
            {
                Vector3 exactPos = SnapToTopSurface(candidateSpots[i]);
                var pGo = new GameObject($"Perch_{i:00}");
                pGo.transform.SetParent(perchesParent.transform);
                pGo.transform.position = exactPos;
                perchTransforms.Add(pGo.transform);
            }

            mgr.SetPerches(perchTransforms.ToArray());

            var soMgr = new SerializedObject(mgr);
            soMgr.FindProperty("flockCenter").vector3Value = new Vector3(0f, 11.5f, 6f);
            soMgr.FindProperty("minOrbitRadius").floatValue = 8.5f;
            soMgr.FindProperty("maxOrbitRadius").floatValue = 20.5f;
            var player = GameObject.Find("Player");
            if (player != null) soMgr.FindProperty("playerTransform").objectReferenceValue = player.transform;
            soMgr.ApplyModifiedProperties();

            var caws = LoadClips(SoundsDir + "/crow1.wav", SoundsDir + "/crow2.wav");
            var flyAways = LoadClips(SoundsDir + "/flyAway1.wav", SoundsDir + "/flyAway2.wav");

            // 7 perched ravens on the arches, pillars, and walls
            for (int i = 0; i < 7; i++)
            {
                SpawnRaven(group.transform, $"Raven_Perched_{i:00}", controller, mgr,
                    perchTransforms[i], soarOnly: false, caws, flyAways,
                    scale: Random.Range(1.55f, 1.95f),
                    heightOffset: Random.Range(-1.5f, 2.5f),
                    radiusBias: Random.Range(-2f, 2.5f));
            }

            // 3 high-circling sentinel ravens soaring above the arena courtyard & castle towers
            for (int i = 0; i < 3; i++)
            {
                var r = SpawnRaven(group.transform, $"Raven_Soaring_{i:00}", controller, mgr,
                    perch: null, soarOnly: true, caws, flyAways,
                    scale: Random.Range(1.85f, 2.25f),
                    heightOffset: i * 2.2f + 1.5f,
                    radiusBias: i * 2.0f);
                if (r != null)
                {
                    float ang = (i / 3f) * Mathf.PI * 2f;
                    r.transform.position = new Vector3(Mathf.Cos(ang) * 14f, 12.5f + i * 2f, 6f + Mathf.Sin(ang) * 14f);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ArenaScenePath);
        }

        private static void PopulateMainMenuRavens(AnimatorController controller)
        {
            var scene = EditorSceneManager.OpenScene(MainMenuScenePath, OpenSceneMode.Single);

            var oldGroup = GameObject.Find("MenuRavens");
            if (oldGroup != null) Object.DestroyImmediate(oldGroup);

            var group = new GameObject("MenuRavens");
            var mgr = group.AddComponent<RavenFlockManager>();
            var soMgr = new SerializedObject(mgr);
            soMgr.FindProperty("flockCenter").vector3Value = new Vector3(0.5f, 7.2f, 13f);
            soMgr.FindProperty("minOrbitRadius").floatValue = 6.5f;
            soMgr.FindProperty("maxOrbitRadius").floatValue = 11.5f;
            soMgr.ApplyModifiedProperties();

            var empty = new AudioClip[0];
            for (int i = 0; i < 2; i++)
            {
                var r = SpawnRaven(group.transform, $"MenuRaven_{i:00}", controller, mgr,
                    perch: null, soarOnly: true, empty, empty,
                    scale: Random.Range(1.8f, 2.15f),
                    heightOffset: i * 1.4f,
                    radiusBias: i * 1.5f);
                if (r != null)
                {
                    r.transform.position = new Vector3(-3f + i * 6f, 6.8f + i * 1.2f, 12f);
                }
            }

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, MainMenuScenePath);
        }

        private static GameObject SpawnRaven(
            Transform parent, string name, AnimatorController controller,
            RavenFlockManager mgr, Transform perch, bool soarOnly,
            AudioClip[] caws, AudioClip[] flyAways,
            float scale, float heightOffset, float radiusBias)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(CrowPrefabPath);
            if (prefab == null)
            {
                Debug.LogError("Crow prefab not found at " + CrowPrefabPath);
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.OutermostRoot, InteractionMode.AutomatedAction);
            go.name = name;
            go.transform.localScale = Vector3.one * scale;
            if (perch != null) go.transform.position = perch.position;

            var anim = go.GetComponent<Animator>();
            if (anim == null) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.enabled = true;

            // Remove old collider/rigidbody/legacy missing scripts & scareCollider child from Unity 4 prefab
            GameObjectUtility.RemoveMonoBehavioursWithMissingScript(go);
            var scareChild = go.transform.Find("scareCollider");
            if (scareChild != null) Object.DestroyImmediate(scareChild.gameObject);
            var col = go.GetComponent<Collider>();
            if (col != null) Object.DestroyImmediate(col);
            var rb = go.GetComponent<Rigidbody>();
            if (rb != null) Object.DestroyImmediate(rb);

            // Add subtle dark feather burst particle emitter on takeoff
            var featherGo = new GameObject("FeatherBurst");
            featherGo.transform.SetParent(go.transform, false);
            var ps = featherGo.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.duration = 0.5f;
            main.loop = false;
            main.playOnAwake = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.14f);
            main.startColor = new Color(0.08f, 0.09f, 0.12f, 0.9f);
            main.gravityModifier = 0.35f;
            main.maxParticles = 12;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 6) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.18f;
            var psRend = featherGo.GetComponent<ParticleSystemRenderer>();
            var fMat = AssetDatabase.LoadAssetAtPath<Material>(MatDir + "/featherParticle.mat");
            if (fMat != null) psRend.sharedMaterial = fMat;

            var ai = go.AddComponent<RavenAI>();
            ai.Configure(mgr, perch, soarOnly, caws, flyAways, heightOffset, radiusBias);

            var soAi = new SerializedObject(ai);
            soAi.FindProperty("featherBurst").objectReferenceValue = ps;
            soAi.ApplyModifiedProperties();

            return go;
        }

        private static Vector3 SnapToTopSurface(Vector3 origin)
        {
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 14f, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.point + Vector3.up * 0.02f;
            }
            return new Vector3(origin.x, 0.05f, origin.z);
        }

        private static void AddIdleActionTransition(AnimatorState from, AnimatorState to, int actionIndex)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = false;
            tr.duration = 0.12f;
            tr.AddCondition(AnimatorConditionMode.Equals, actionIndex, "IdleAction");
            tr.AddCondition(AnimatorConditionMode.IfNot, 0, "IsFlying");

            AddReturnToIdle(to, from);
        }

        private static void AddReturnToIdle(AnimatorState from, AnimatorState idle)
        {
            var ret = from.AddTransition(idle);
            ret.hasExitTime = true;
            ret.exitTime = 0.92f;
            ret.duration = 0.15f;
        }

        private static AnimationClip LoadClip(string path)
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath(path);
            if (assets == null) return null;
            return assets.OfType<AnimationClip>().FirstOrDefault(c => !c.name.StartsWith("__preview__"));
        }

        private static AudioClip[] LoadClips(params string[] paths)
        {
            var list = new List<AudioClip>();
            foreach (string p in paths)
            {
                var c = AssetDatabase.LoadAssetAtPath<AudioClip>(p);
                if (c != null) list.Add(c);
            }
            return list.ToArray();
        }
    }
}
