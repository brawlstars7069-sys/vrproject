using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.Video;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using MageArena.Multiplayer;
using MageArena.UI;
using MageArena.Visuals;

namespace MageArena.EditorTools
{
    /// <summary>
    /// Non-destructive IN-PLACE enhancer for the currently open AlchemyMenuScene.unity!
    /// NEVER rebuilds or overwrites the user's hand-adjusted furniture/props.
    /// Adds/updates:
    ///   1. Hanging swaying medieval chandelier from "Laterns and candles" with moving warm candlelight
    ///   2. Pulled-back camera with dynamic rightward Dutch tilt
    ///   3. Film Grain on AlchemyMenu_VolumeProfile.asset
    ///   4. Arcane Teleport VFX prefab (VFX_MageTeleportArcane.prefab)
    ///   5. Living Teleporting Showcase Mage (Chair -> Left Bookshelf -> Breach loop) aligned to live scene furniture
    /// </summary>
    public static class AlchemyMenuEnhancementsMenu
    {
        private const string ScenePath = "Assets/Scenes/AlchemyMenuScene.unity";
        private const string VolumeProfilePath = "Assets/Configs/AlchemyMenu_VolumeProfile.asset";
        private const string TeleportVfxDir = "Assets/Resources/VFX/AlchemyMenu";
        private const string TeleportVfxPath = TeleportVfxDir + "/VFX_MageTeleportArcane.prefab";

        [MenuItem("MageArena/Enhance Active Alchemy Menu (Preserve User Edits)")]
        public static void EnhanceActiveAlchemyMenuInPlace()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != "AlchemyMenuScene")
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            var worldRoot = GameObject.Find("AlchemyMenuWorld");
            if (worldRoot == null)
            {
                Debug.LogError("[AlchemyEnhance] AlchemyMenuWorld not found in active scene!");
                return;
            }

            // 1. Film Grain in AlchemyMenu_VolumeProfile.asset
            AddFilmGrainToVolumeProfile();

            // 2. Pull Main Camera slightly further back & apply dynamic rightward Dutch tilt (-3.2 deg roll)
            AdjustCameraPositionAndTilt();

            // 3. Hang swaying medieval chandelier from ceiling with dim, moody moving candlelight!
            SetupSwayingChandelier(worldRoot.transform);

            // 4. Build bespoke multi-layered Arcane Teleport VFX prefab
            var tpVfxPrefab = BuildArcaneTeleportVfxPrefab();

            // 5. Upgrade Mat_Mage_HoodVoid to pure pitch-black Unlit & build Anamorphic Glowing Eyes assets
            EnsurePitchBlackHoodVoidAndEyeAssets(out var voidMat, out var veilMat, out var eyeCoreMat, out var eyeWhiteQuadMat, out var eyeFlareMat);

            // 6. Add living teleporting Showcase Mage aligned to LIVE scene's Chair, Left Bookshelf & Breach + Glowing Eyes!
            SetupTeleportingShowcaseMage(worldRoot.transform, tpVfxPrefab, voidMat, veilMat, eyeCoreMat, eyeWhiteQuadMat, eyeFlareMat);

            // 7. Install exact same Pitch-Black Hood Void + Team-Colored Glowing Eyes onto NetworkMagePlayer.prefab!
            InstallEyesOnNetworkPlayerPrefab(voidMat, veilMat, eyeCoreMat, eyeWhiteQuadMat, eyeFlareMat);

            // 8. Wire persistent NetworkManager + NetworkGameManager + Startup Intro Splash Video!
            EnsureMultiplayerManagerInMenuScene();
            EnsureStartupIntroInMenuScene();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            // 9. Replace old MainMenuScene with AlchemyMenuScene in Build Settings (Scene 0), update PauseMenuControllers,
            //    AND install the hovering Pitch-Black Hood Void + Glowing Eyes onto single-player Mages in ALL game scenes!
            PromoteAlchemyMenuToPrimaryMainMenu(voidMat, veilMat, eyeCoreMat, eyeWhiteQuadMat, eyeFlareMat);

            AssetDatabase.SaveAssets();
            Debug.Log("[MageArena] Enhanced AlchemyMenuScene IN-PLACE + Hood Eyes + Promoted to Primary Main Menu!");
        }

        [MenuItem("MageArena/Verify/Capture Chair, Hood Eyes & Chandelier Closeups")]
        public static void CaptureChairAndEyesVerification()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != "AlchemyMenuScene")
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            var cam = Camera.main;
            var director = Object.FindAnyObjectByType<AlchemyMenuMageDirector>();
            if (cam == null || director == null) return;

            SafeSimulateSceneParticles();

            director.ApplyPoseForEditorPreview(AlchemyMenuMageDirector.MenuPoseState.SittingOnChair, 1.2f);

            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var prevRt = cam.targetTexture;
            Vector3 savedPos = cam.transform.position;
            Quaternion savedRot = cam.transform.rotation;
            float savedFov = cam.fieldOfView;
            cam.targetTexture = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);

            void Snap(string fileName)
            {
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, fileName), tex.EncodeToPNG());
            }

            // 1) Full Main Menu Camera view (dimmer chandelier + relaxed lounge pose + glowing red eyes!)
            Snap("Verify_Final_ChairFull.png");

            // 2) Close-up 3/4 view of the Mage lounging on the chair (hands behind head, right leg crossed over left!)
            Transform m = director.transform;
            Vector3 mf = m.forward;
            Vector3 mr = m.right;
            cam.fieldOfView = 36f;
            cam.transform.position = m.position + mf * 2.15f - mr * 1.15f + Vector3.up * 1.25f;
            cam.transform.LookAt(m.position + Vector3.up * 0.78f);
            Snap("Verify_Final_ChairCloseup.png");

            // 3) Tight portrait close-up straight into the pitch-black Hood Void + Hovering Glowing Crimson Eyes!
            Transform rigT = null;
            foreach (var tr in director.GetComponentsInChildren<Transform>(true))
            {
                if (tr.name == "MageHoodEyes_Rig") { rigT = tr; break; }
            }
            Vector3 eyeFocus = rigT != null ? rigT.position + rigT.forward * 0.16f : (m.position + Vector3.up * 1.48f);
            Vector3 eyeFwd = rigT != null ? rigT.forward : mf;
            Vector3 eyeRight = rigT != null ? rigT.right : mr;
            cam.fieldOfView = 30f;
            cam.transform.position = eyeFocus + eyeFwd * 0.65f - Vector3.up * 0.01f;
            cam.transform.LookAt(eyeFocus);
            Snap("Verify_Final_HoodEyesCloseup.png");

            // 4) 3/4 Oblique angle close-up to prove the eyes hover cleanly IN FRONT OF the hood brim (zero cloth intersection!)
            cam.fieldOfView = 30f;
            cam.transform.position = eyeFocus + eyeFwd * 0.50f + eyeRight * 0.42f + Vector3.up * 0.03f;
            cam.transform.LookAt(eyeFocus);
            Snap("Verify_Final_HoodSideAngle.png");

            // Restore camera & clean standing bind pose
            cam.transform.position = savedPos;
            cam.transform.rotation = savedRot;
            cam.fieldOfView = savedFov;
            cam.targetTexture = prevRt;
            RenderTexture.active = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            director.RestoreBindPoseAtChairForEditMode();
            Debug.Log("[MageArena] Captured Chair, Hood Eyes & Chandelier close-up verification screenshots!");
        }

        [MenuItem("MageArena/Verify/Capture Alchemy Menu 3-Pose & Chandelier Showcase")]
        public static void CaptureThreePoseShowcase()
        {
            const string outDir = "Assets/Screenshots";
            Directory.CreateDirectory(outDir);

            var scene = EditorSceneManager.GetActiveScene();
            if (!scene.IsValid() || scene.name != "AlchemyMenuScene")
            {
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }

            var cam = Camera.main;
            var director = Object.FindAnyObjectByType<AlchemyMenuMageDirector>();
            if (cam == null || director == null)
            {
                Debug.LogError("[AlchemyVerify] Missing Main Camera or AlchemyMenuMageDirector!");
                return;
            }

            SafeSimulateSceneParticles();

            var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            var prevRt = cam.targetTexture;
            cam.targetTexture = rt;
            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);

            void SnapPose(AlchemyMenuMageDirector.MenuPoseState st, string fileName, bool spawnTpFx = false)
            {
                director.ApplyPoseForEditorPreview(st, 1.8f);
                GameObject tempFx = null;
                if (spawnTpFx)
                {
                    var tpPref = AssetDatabase.LoadAssetAtPath<GameObject>(TeleportVfxPath);
                    if (tpPref != null)
                    {
                        tempFx = Object.Instantiate(tpPref, director.transform.position + Vector3.up * 0.08f, Quaternion.identity);
                        foreach (var ps in tempFx.GetComponentsInChildren<ParticleSystem>(true))
                            ps.Simulate(0.28f, true, true);
                    }
                }
                cam.Render();
                RenderTexture.active = rt;
                tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(outDir, fileName), tex.EncodeToPNG());
                if (tempFx != null) Object.DestroyImmediate(tempFx);
            }

            SnapPose(AlchemyMenuMageDirector.MenuPoseState.InspectingBookshelf, "Verify_Alchemy_Pose2_Bookshelf.png", true);
            SnapPose(AlchemyMenuMageDirector.MenuPoseState.SittingOnChair, "Verify_Alchemy_Pose1_Chair.png", false);
            SnapPose(AlchemyMenuMageDirector.MenuPoseState.CrouchingAtBreach, "Verify_Alchemy_Pose3_Breach.png", false);

            // Restore clean standing bind pose at chair waypoint so Play Mode Awake() always caches clean standing bones!
            director.RestoreBindPoseAtChairForEditMode();

            cam.targetTexture = prevRt;
            RenderTexture.active = null;
            rt.Release();
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(tex);
            Debug.Log("[MageArena] Captured 3-pose + chandelier + teleport VFX verification screenshots!");
        }

        // =========================================================================
        // 1. PERSISTED VOLUME PROFILE (BLOOM + ACES + VIGNETTE + FILM GRAIN!)
        // =========================================================================
        private static void AddFilmGrainToVolumeProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
            if (profile == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(VolumeProfilePath));
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, VolumeProfilePath);
            }

            // Strip any corrupted null entries from prior Add() calls without AddObjectToAsset
            profile.components.RemoveAll(c => c == null);

            T EnsureComponent<T>() where T : VolumeComponent
            {
                if (!profile.TryGet<T>(out var comp) || comp == null)
                {
                    comp = ScriptableObject.CreateInstance<T>();
                    comp.name = typeof(T).Name;
                    AssetDatabase.AddObjectToAsset(comp, profile);
                    profile.components.Add(comp);
                }
                comp.active = true;
                return comp;
            }

            var bloom = EnsureComponent<Bloom>();
            bloom.threshold.Override(1.05f);
            bloom.intensity.Override(0.48f);
            bloom.scatter.Override(0.60f);
            bloom.clamp.Override(65472f);

            var tonemap = EnsureComponent<Tonemapping>();
            tonemap.mode.Override(TonemappingMode.ACES);

            var colorAdj = EnsureComponent<ColorAdjustments>();
            colorAdj.postExposure.Override(0.05f);
            colorAdj.contrast.Override(12f);
            colorAdj.saturation.Override(8f);

            var vignette = EnsureComponent<Vignette>();
            vignette.intensity.Override(0.30f);
            vignette.smoothness.Override(0.45f);

            var grain = EnsureComponent<FilmGrain>();
            grain.type.Override(FilmGrainLookup.Medium1);
            grain.intensity.Override(0.24f);
            grain.response.Override(0.75f);

            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            // Guarantee active scene Global Volume references this profile & Main Camera renders Post Processing!
            var vol = Object.FindAnyObjectByType<Volume>();
            if (vol != null)
            {
                vol.sharedProfile = profile;
                vol.isGlobal = true;
                EditorUtility.SetDirty(vol);
            }
            var cam = Camera.main;
            if (cam != null)
            {
                var uac = cam.GetComponent<UniversalAdditionalCameraData>();
                if (uac == null) uac = cam.gameObject.AddComponent<UniversalAdditionalCameraData>();
                uac.renderPostProcessing = true;
            }
        }

        // =========================================================================
        // 2. PULL CAMERA BACK & APPLY RIGHTWARD DUTCH TILT (-3.2 deg roll)
        // =========================================================================
        private static void AdjustCameraPositionAndTilt()
        {
            var cam = Camera.main;
            if (cam == null) return;

            // Pull ~1.15m further back into the hall for a wider, grander view of the chandelier, chair & breach
            cam.transform.position = new Vector3(-0.98f, 2.02f, -0.78f);
            cam.transform.LookAt(new Vector3(0.65f, 2.22f, 15.8f));
            // Subtle rightward Dutch tilt (right side dips slightly clockwise -> negative Z roll in Unity!)
            cam.transform.rotation *= Quaternion.Euler(0f, 0f, -3.2f);
            cam.fieldOfView = 46f;
        }

        // =========================================================================
        // 3. HANGING SWAYING CHANDELIER WITH MOVING LIGHT
        // =========================================================================
        private static void SetupSwayingChandelier(Transform worldRoot)
        {
            var decorRoot = worldRoot.Find("03_LanternsCandlesCobwebs");
            Transform parent = decorRoot != null ? decorRoot : worldRoot;

            var existing = parent.Find("CeilingChandelier_Pivot");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            // Pivot anchored right on the central overhead timber ceiling beam at Z = 6.35, Y = 5.82!
            var pivot = new GameObject("CeilingChandelier_Pivot");
            pivot.transform.SetParent(parent, false);
            pivot.transform.position = new Vector3(0.32f, 5.82f, 6.35f);
            pivot.transform.rotation = Quaternion.identity;

            var sway = pivot.AddComponent<AlchemyChandelierSway>();
            sway.Configure(angleDeg: 3.6f, speed: 0.74f, pitchDeg: 0.70f);

            // Chain descending from ceiling beam to chandelier crown
            var chainPref = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Laterns and candles/Prefabs/ceiling chain.prefab");
            if (chainPref != null)
            {
                var ch = (GameObject)PrefabUtility.InstantiatePrefab(chainPref);
                ch.name = "Chandelier_Chain";
                ch.transform.SetParent(pivot.transform, false);
                ch.transform.localPosition = new Vector3(0f, -0.35f, 0f);
                ch.transform.localScale = new Vector3(1.0f, 0.9f, 1.0f);
            }

            // Hanging Medieval Wrought-Iron Chandelier ("Laterns and candles/Meshes/Lustre.fbx" + URP lustre.mat!)
            var lustreFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Laterns and candles/Meshes/Lustre.fbx");
            var lustreMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Laterns and candles/Materials/lustre.mat");

            float lightLocalY = -1.42f;
            float flameLocalY = -1.25f;
            if (lustreFbx != null)
            {
                var holder = new GameObject("Chandelier_MeshHolder");
                holder.transform.SetParent(pivot.transform, false);
                holder.transform.localPosition = new Vector3(0f, -1.0f, 0f);

                var inst = (GameObject)PrefabUtility.InstantiatePrefab(lustreFbx);
                inst.name = "Chandelier_Lustre";
                inst.transform.SetParent(holder.transform, false);

                if (lustreMat != null)
                {
                    foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
                        r.sharedMaterial = lustreMat;
                }

                // Normalize chandelier diameter cleanly to ~1.72m wide so it frames the upper hall without blocking the moon!
                Bounds rawB = CalcBounds(holder, out bool hasB);
                if (hasB)
                {
                    float maxXZ = Mathf.Max(0.1f, Mathf.Max(rawB.size.x, rawB.size.z));
                    float normScale = 1.72f / maxXZ;
                    holder.transform.localScale = Vector3.one * normScale;

                    // Hang top of chandelier cleanly right beneath the ceiling beam (so bottom stays high at ~Y = 4.15!)
                    Bounds scaledB = CalcBounds(holder, out _);
                    float desiredTopY = pivot.transform.position.y - 0.58f;
                    holder.transform.position += new Vector3(0f, desiredTopY - scaledB.max.y, 0f);
                    Bounds finalB = CalcBounds(holder, out _);
                    // Seat flames directly on the bottom wrought-iron candle cups (just above finalB.min.y!)
                    flameLocalY = (finalB.min.y + 0.19f) - pivot.transform.position.y;
                    lightLocalY = (finalB.min.y + 0.08f) - pivot.transform.position.y;
                    Debug.Log($"[Chandelier Lustre] rawSize={rawB.size} normScale={normScale:F2} finalBounds={finalB}");
                }

                // Subtle warm candle flames perched directly on the 6 wrought-iron candle cups of Lustre.fbx
                var flamePref = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Multistory Dungeons 2/Prefabs/VFX/Candle_Fire_FX_02.prefab");
                if (flamePref != null)
                {
                    int flameCount = 6;
                    float ringR = 0.77f;
                    for (int i = 0; i < flameCount; i++)
                    {
                        float ang = (i / (float)flameCount) * Mathf.PI * 2f + Mathf.PI / 6f;
                        var fl = (GameObject)PrefabUtility.InstantiatePrefab(flamePref);
                        fl.name = $"ChandelierFlame_{i}";
                        fl.transform.SetParent(pivot.transform, false);
                        fl.transform.localPosition = new Vector3(Mathf.Cos(ang) * ringR, flameLocalY, Mathf.Sin(ang) * ringR);
                        fl.transform.localScale = Vector3.one * 0.42f;
                    }
                }
            }

            // Subtle, moody swaying Point Light attached directly to the chandelier pivot (moves & casts shifting shadows!)
            var lightGo = new GameObject("Chandelier_SwayingLight");
            lightGo.transform.SetParent(pivot.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, lightLocalY - 0.12f, 0f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(1.0f, 0.56f, 0.20f);
            l.intensity = 1.85f;
            l.range = 9.0f;
            l.shadows = LightShadows.Soft;
            l.shadowStrength = 0.58f;
            lightGo.AddComponent<UniversalAdditionalLightData>();
            var flick = lightGo.AddComponent<AlchemyMenuLightFlicker>();
            flick.Configure(l, 1.85f, 0.18f, 4.0f, 0.85f);
        }

        // =========================================================================
        // 4. BESPOKE ARCANE TELEPORT VFX PREFAB (VORTEX + RUNES + SHOCK RING + FLASH)
        // =========================================================================
        private static GameObject BuildArcaneTeleportVfxPrefab()
        {
            Directory.CreateDirectory(TeleportVfxDir);

            var matGlow = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/Mat_VFX_Glow_Add.mat");
            var matRing = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/Mat_VFX_Ring_Add.mat");
            var matSpark = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/Mat_VFX_Spark_Add.mat");
            var matSmoke = AssetDatabase.LoadAssetAtPath<Material>("Assets/VFX/Materials/Mat_VFX_Smoke_Alpha.mat");

            var root = new GameObject("VFX_MageTeleportArcane");

            Color arcaneViolet = new Color(0.58f, 0.30f, 1.00f);
            Color arcaneCyan = new Color(0.32f, 0.86f, 1.00f);
            Color arcaneWhite = new Color(0.92f, 0.96f, 1.00f);

            // Layer 1: Expanding Horizontal Arcane Runic Shock Ring at feet
            var ringPs = AddPs(root, "RuneRing", matRing);
            var rm = ringPs.main;
            rm.duration = 0.7f;
            rm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.65f);
            rm.startSpeed = 0f;
            rm.startSize = new ParticleSystem.MinMaxCurve(2.4f, 3.0f);
            rm.startColor = new ParticleSystem.MinMaxGradient(arcaneCyan, arcaneViolet);
            ringPs.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            var re = ringPs.emission; re.rateOverTime = 0f;
            re.SetBursts(new[] { new ParticleSystem.Burst(0f, 2), new ParticleSystem.Burst(0.08f, 1) });
            var rSol = ringPs.sizeOverLifetime; rSol.enabled = true;
            rSol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.15f, 1f, 1.15f));
            AddColorFade(ringPs, arcaneWhite, arcaneViolet);

            // Layer 2: Swirling Vertical Arcane Vortex Column (orbital spiral upward!)
            var vortexPs = AddPs(root, "ArcaneVortex", matGlow);
            var vm = vortexPs.main;
            vm.duration = 0.85f;
            vm.startLifetime = new ParticleSystem.MinMaxCurve(0.45f, 0.85f);
            vm.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            vm.startSize = new ParticleSystem.MinMaxCurve(0.28f, 0.68f);
            vm.startColor = new ParticleSystem.MinMaxGradient(arcaneCyan, arcaneViolet);
            var ve = vortexPs.emission; ve.rateOverTime = 0f;
            ve.SetBursts(new[] { new ParticleSystem.Burst(0f, 32), new ParticleSystem.Burst(0.10f, 18) });
            var vs = vortexPs.shape; vs.shapeType = ParticleSystemShapeType.Circle; vs.radius = 0.55f; vs.rotation = new Vector3(-90f, 0f, 0f);
            var vv = vortexPs.velocityOverLifetime; vv.enabled = true;
            vv.x = new ParticleSystem.MinMaxCurve(0f, 0f);
            vv.y = new ParticleSystem.MinMaxCurve(2.2f, 3.8f);
            vv.z = new ParticleSystem.MinMaxCurve(0f, 0f);
            vv.orbitalX = new ParticleSystem.MinMaxCurve(0f, 0f);
            vv.orbitalY = new ParticleSystem.MinMaxCurve(6.8f, 8.2f);
            vv.orbitalZ = new ParticleSystem.MinMaxCurve(0f, 0f);
            vv.radial = new ParticleSystem.MinMaxCurve(-0.4f, -0.25f);
            var vSol = vortexPs.sizeOverLifetime; vSol.enabled = true;
            vSol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1.0f, 1f, 0.0f));
            AddColorFade(vortexPs, arcaneCyan, arcaneViolet);

            // Layer 3: Ascending Razor Arcane Sparks / Starlight Motes
            var sparkPs = AddPs(root, "TeleportSparks", matSpark, stretched: true);
            var sm = sparkPs.main;
            sm.duration = 0.8f;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.78f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(2.2f, 5.2f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.10f, 0.24f);
            sm.startColor = new ParticleSystem.MinMaxGradient(arcaneWhite, arcaneCyan);
            var se = sparkPs.emission; se.rateOverTime = 0f;
            se.SetBursts(new[] { new ParticleSystem.Burst(0f, 38) });
            var ss = sparkPs.shape; ss.shapeType = ParticleSystemShapeType.Cone; ss.angle = 16f; ss.radius = 0.45f; ss.rotation = new Vector3(-90f, 0f, 0f);
            var sSol = sparkPs.sizeOverLifetime; sSol.enabled = true;
            sSol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            AddColorFade(sparkPs, arcaneWhite, arcaneViolet);

            // Layer 4: Soft Ethereal Indigo Mist Puff
            if (matSmoke != null)
            {
                var mistPs = AddPs(root, "ArcaneMist", matSmoke);
                var mm = mistPs.main;
                mm.duration = 0.9f;
                mm.startLifetime = new ParticleSystem.MinMaxCurve(0.55f, 1.05f);
                mm.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.4f);
                mm.startSize = new ParticleSystem.MinMaxCurve(0.65f, 1.45f);
                mm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                mm.startColor = new ParticleSystem.MinMaxGradient(new Color(0.32f, 0.22f, 0.65f, 0.48f), new Color(0.24f, 0.55f, 0.85f, 0.40f));
                var me = mistPs.emission; me.rateOverTime = 0f;
                me.SetBursts(new[] { new ParticleSystem.Burst(0f, 16) });
                var ms = mistPs.shape; ms.shapeType = ParticleSystemShapeType.Sphere; ms.radius = 0.42f;
                ms.position = new Vector3(0f, 0.95f, 0f);
                AddColorFade(mistPs, new Color(0.55f, 0.72f, 1f, 0.48f), new Color(0.38f, 0.20f, 0.68f, 0f));
            }

            // Radiant Arcane Point Light Flash
            var lightGo = new GameObject("TeleportLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 1.05f, 0f);
            var l = lightGo.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = new Color(0.52f, 0.72f, 1.0f);
            l.intensity = 10.0f;
            l.range = 8.0f;
            l.shadows = LightShadows.None;
            lightGo.AddComponent<UniversalAdditionalLightData>();
            lightGo.AddComponent<MageArena.Magic.LightFadeOut>().Init(0.52f);

            var prefab = PrefabUtility.SaveAsPrefabAsset(root, TeleportVfxPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        private static void SafeSimulateSceneParticles()
        {
            foreach (var ps in Object.FindObjectsByType<ParticleSystem>(FindObjectsInactive.Exclude))
            {
                if (ps == null) continue;
                var vel = ps.velocityOverLifetime;
                if (vel.enabled)
                {
                    if (vel.x.mode != vel.y.mode || vel.x.mode != vel.z.mode)
                    {
                        vel.x = new ParticleSystem.MinMaxCurve(vel.x.constantMin, vel.x.constantMax);
                        vel.y = new ParticleSystem.MinMaxCurve(vel.y.constantMin, vel.y.constantMax);
                        vel.z = new ParticleSystem.MinMaxCurve(vel.z.constantMin, vel.z.constantMax);
                    }
                    if (vel.orbitalX.mode != vel.orbitalY.mode || vel.orbitalX.mode != vel.orbitalZ.mode)
                    {
                        vel.orbitalX = new ParticleSystem.MinMaxCurve(vel.orbitalX.constantMin, vel.orbitalX.constantMax);
                        vel.orbitalY = new ParticleSystem.MinMaxCurve(vel.orbitalY.constantMin, vel.orbitalY.constantMax);
                        vel.orbitalZ = new ParticleSystem.MinMaxCurve(vel.orbitalZ.constantMin, vel.orbitalZ.constantMax);
                    }
                }
                ps.Simulate(5.0f, true, true);
            }
        }

        // =========================================================================
        // 5. PITCH-BLACK HOOD VOID + ANAMORPHIC GLOWING EYES (1-to-1 REFERENCE!)
        // =========================================================================
        private static void EnsurePitchBlackHoodVoidAndEyeAssets(
            out Material voidMat, out Material veilMat, out Material eyeCoreMat,
            out Material eyeWhiteQuadMat, out Material eyeFlareMat)
        {
            Directory.CreateDirectory("Assets/VFX/Textures");
            Directory.CreateDirectory("Assets/VFX/Materials");

            var unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
            var particlesUnlitShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (particlesUnlitShader == null) particlesUnlitShader = unlitShader;

            // 1) Pure pitch-black Unlit HoodVoid material (zero grey bounce, zero specular glare!)
            const string voidMatPath = "Assets/Models/Mage/Materials/Mat_Mage_HoodVoid.mat";
            voidMat = AssetDatabase.LoadAssetAtPath<Material>(voidMatPath);
            if (voidMat == null)
            {
                voidMat = new Material(unlitShader);
                AssetDatabase.CreateAsset(voidMat, voidMatPath);
            }
            if (unlitShader != null) voidMat.shader = unlitShader;
            voidMat.SetColor("_BaseColor", Color.black);
            if (voidMat.HasProperty("_BaseMap")) voidMat.SetTexture("_BaseMap", null);
            voidMat.DisableKeyword("_EMISSION");
            EditorUtility.SetDirty(voidMat);

            // 1b) Full-Coverage Hood Opening Pitch-Black Shadow Veil (masks 100% of inner red hood cloth into pure abyss!)
            const string veilTexPath = "Assets/VFX/Textures/Tex_MageHood_ShadowVeil.png";
            var vTex = new Texture2D(256, 256, TextureFormat.RGBA32, false);
            for (int y = 0; y < 256; y++)
            {
                float v = y / 255f; // 0 = bottom jaw/collar, 1 = top pointed apex
                float halfWidth = Mathf.Lerp(0.50f, 0.22f, Mathf.Pow(v, 1.35f));
                for (int x = 0; x < 256; x++)
                {
                    float u = x / 255f;
                    float dx = Mathf.Abs(u - 0.5f) / Mathf.Max(0.05f, halfWidth);
                    float dyTop = Mathf.Clamp01((v - 0.90f) / 0.10f);
                    float dyBot = Mathf.Clamp01((0.06f - v) / 0.06f);
                    float dist = Mathf.Sqrt(dx * dx + dyTop * dyTop * 2.0f + dyBot * dyBot * 2.0f);
                    float alpha = Mathf.Clamp01(1f - Mathf.SmoothStep(0.74f, 1.00f, dist));
                    vTex.SetPixel(x, y, new Color(0f, 0f, 0f, alpha));
                }
            }
            vTex.Apply();
            File.WriteAllBytes(veilTexPath, vTex.EncodeToPNG());
            Object.DestroyImmediate(vTex);
            ConfigureUiVfxTexture(veilTexPath);
            var veilTex = AssetDatabase.LoadAssetAtPath<Texture2D>(veilTexPath);

            const string veilMatPath = "Assets/VFX/Materials/Mat_MageHood_ShadowVeil.mat";
            veilMat = AssetDatabase.LoadAssetAtPath<Material>(veilMatPath);
            if (veilMat == null)
            {
                veilMat = new Material(particlesUnlitShader);
                AssetDatabase.CreateAsset(veilMat, veilMatPath);
            }
            veilMat.shader = particlesUnlitShader;
            if (veilTex != null) veilMat.SetTexture("_BaseMap", veilTex);
            veilMat.SetColor("_BaseColor", Color.black);
            veilMat.SetColor("_Color", Color.black);
            veilMat.SetFloat("_Surface", 1f);
            veilMat.SetFloat("_Blend", 0f);
            veilMat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            veilMat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            veilMat.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
            veilMat.SetInt("_DstBlendAlpha", (int)BlendMode.OneMinusSrcAlpha);
            veilMat.SetInt("_ZWrite", 0);
            veilMat.SetInt("_Cull", (int)CullMode.Off);
            veilMat.SetOverrideTag("RenderType", "Transparent");
            veilMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            veilMat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            veilMat.renderQueue = (int)RenderQueue.Transparent + 15;
            EditorUtility.SetDirty(veilMat);

            // 2a) Refined Razor-Sharp Colored Anamorphic Lens Flare Texture (512x128)
            // Pixel-locked to eyes at x = +/-0.036m on a 0.38m wide flare quad -> uL = 0.405, uR = 0.595!
            const string flareTexPath = "Assets/VFX/Textures/Tex_MageEyes_Anamorphic.png";
            var tex = new Texture2D(512, 128, TextureFormat.RGBA32, false);
            for (int y = 0; y < 128; y++)
            {
                float v = y / 127f;
                float dy = (v - 0.5f) * 2f; // -1..+1
                for (int x = 0; x < 512; x++)
                {
                    float u = x / 511f;
                    // Sleek almond eye coronas locked to uL=0.405, uR=0.595
                    float dxL = (u - 0.405f) / 0.056f;
                    float dxR = (u - 0.595f) / 0.056f;
                    float dyEye = dy / 0.23f;
                    float eyeCoronaL = Mathf.Exp(-(dxL * dxL + dyEye * dyEye) * 1.65f) * 0.85f;
                    float eyeCoronaR = Mathf.Exp(-(dxR * dxR + dyEye * dyEye) * 1.65f) * 0.85f;

                    // Subtle glowing bridge between the two eyes
                    float centerMask = Mathf.Exp(-Mathf.Pow((u - 0.5f) / 0.14f, 4f));
                    float bridge = Mathf.Exp(-dy * dy * 34f) * 0.55f * centerMask;

                    // Crisp, refined horizontal anamorphic streak tapering gracefully past the eyes
                    float horizEnv = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(u - 0.5f) / 0.48f, 1.45f));
                    float needleRay = Mathf.Exp(-dy * dy * 115f) * 0.90f * horizEnv;
                    float tightGlow = Mathf.Exp(-dy * dy * 26f) * 0.24f * horizEnv * horizEnv;

                    float intensity = Mathf.Clamp01(Mathf.Max(eyeCoronaL, eyeCoronaR) + bridge + needleRay + tightGlow);
                    float borderFade = Mathf.Clamp01(Mathf.Min(u, 1f - u) * 16f) * Mathf.Clamp01(Mathf.Min(v, 1f - v) * 8f);
                    float a = Mathf.Clamp01(intensity * borderFade);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            tex.Apply();
            File.WriteAllBytes(flareTexPath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            ConfigureUiVfxTexture(flareTexPath);
            var flareTex = AssetDatabase.LoadAssetAtPath<Texture2D>(flareTexPath);

            // 2b) Soft-Edged White-Hot Glowing Eye Cores + Subtle Inner Streak Texture (256x64)
            // Pixel-locked to eyes at x = +/-0.036m on a 0.24m wide quad -> uL = 0.350, uR = 0.650!
            const string coreTexPath = "Assets/VFX/Textures/Tex_MageEyes_WhiteCore.png";
            var cTex = new Texture2D(256, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
            {
                float v = y / 63f;
                float dy = (v - 0.5f) * 2f;
                for (int x = 0; x < 256; x++)
                {
                    float u = x / 255f;
                    float dxL = (u - 0.350f) / 0.074f;
                    float dxR = (u - 0.650f) / 0.074f;
                    float dyE = dy / 0.26f;
                    float coreL = Mathf.Exp(-(dxL * dxL + dyE * dyE) * 2.4f);
                    float coreR = Mathf.Exp(-(dxR * dxR + dyE * dyE) * 2.4f);
                    float lineEnv = Mathf.Clamp01(1f - Mathf.Pow(Mathf.Abs(u - 0.5f) / 0.42f, 1.7f));
                    float coreLine = Mathf.Exp(-dy * dy * 145f) * 0.58f * lineEnv;
                    float a = Mathf.Clamp01(Mathf.Max(coreL, coreR) + coreLine);
                    cTex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }
            cTex.Apply();
            File.WriteAllBytes(coreTexPath, cTex.EncodeToPNG());
            Object.DestroyImmediate(cTex);
            ConfigureUiVfxTexture(coreTexPath);
            var coreTex = AssetDatabase.LoadAssetAtPath<Texture2D>(coreTexPath);

            Material SetupAdditiveParticlesMat(string matPath, Texture2D map, Color hdrCol, int queueOffset)
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (m == null)
                {
                    m = new Material(particlesUnlitShader);
                    AssetDatabase.CreateAsset(m, matPath);
                }
                m.shader = particlesUnlitShader;
                m.SetTexture("_BaseMap", map);
                m.SetColor("_BaseColor", hdrCol);
                m.SetColor("_Color", hdrCol);
                m.SetFloat("_Surface", 1f);
                m.SetFloat("_Blend", 2f); // Additive
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                m.SetInt("_DstBlend", (int)BlendMode.One);
                m.SetInt("_SrcBlendAlpha", (int)BlendMode.One);
                m.SetInt("_DstBlendAlpha", (int)BlendMode.One);
                m.SetInt("_ZWrite", 0);
                m.SetInt("_Cull", (int)CullMode.Off);
                m.SetOverrideTag("RenderType", "Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                m.renderQueue = (int)RenderQueue.Transparent + queueOffset;
                EditorUtility.SetDirty(m);
                return m;
            }

            // 3) Moderate, atmospheric HDR intensities (crisp glow without nuclear over-bloom!)
            eyeCoreMat = SetupAdditiveParticlesMat("Assets/VFX/Materials/Mat_MageEyes_Core.mat", null, new Color(3.45f, 2.55f, 2.40f, 0.94f), 22);
            eyeWhiteQuadMat = SetupAdditiveParticlesMat("Assets/VFX/Materials/Mat_MageEyes_WhiteQuad.mat", coreTex, new Color(3.45f, 2.55f, 2.40f, 0.94f), 28);
            eyeFlareMat = SetupAdditiveParticlesMat("Assets/VFX/Materials/Mat_MageEyes_Flare.mat", flareTex, new Color(2.35f, 0.14f, 0.10f, 0.88f), 25);
        }

        private static void ConfigureUiVfxTexture(string texPath)
        {
            AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
            var ti = AssetImporter.GetAtPath(texPath) as TextureImporter;
            if (ti != null)
            {
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = false;
                ti.SaveAndReimport();
            }
        }

        private static void AttachHoodVoidAndEyesRig(
            GameObject mageRoot, Material voidMat, Material veilMat,
            Material eyeCoreMat, Material eyeWhiteQuadMat, Material eyeFlareMat, bool isBlueTeam)
        {
            Transform head = null;
            foreach (var anim in mageRoot.GetComponentsInChildren<Animator>(true))
            {
                if (anim == null || !anim.isHuman) continue;
                if (!anim.isInitialized) anim.Rebind();
                head = anim.GetBoneTransform(HumanBodyBones.Head);
                if (head != null) break;
            }
            if (head == null)
            {
                foreach (var tr in mageRoot.GetComponentsInChildren<Transform>(true))
                {
                    if (tr.name.Equals("head", System.StringComparison.OrdinalIgnoreCase) ||
                        tr.name.EndsWith(":Head", System.StringComparison.OrdinalIgnoreCase) ||
                        tr.name.Equals("Head", System.StringComparison.OrdinalIgnoreCase))
                    {
                        head = tr;
                        break;
                    }
                }
            }
            if (head == null)
            {
                Debug.LogWarning($"[HoodEyes] Could not find Head bone on {mageRoot.name}!");
                return;
            }

            // Remove any prior rig before rebuilding cleanly
            var oldRig = head.Find("MageHoodEyes_Rig");
            if (oldRig != null) Object.DestroyImmediate(oldRig.gameObject);

            // Seat eyes cleanly in the WIDE middle of the triangular hood opening so BOTH eyes & flare shine unobstructed!
            Bounds mb = CalcBounds(mageRoot, out bool hasMb);
            float hoodTopY = hasMb ? mb.max.y : (head.position.y + 0.30f);
            float eyeWorldY = Mathf.Clamp(hoodTopY - 0.220f, head.position.y + 0.02f, head.position.y + 0.15f);
            Debug.Log($"[HoodEyes] Attached to {mageRoot.name} bone={head.name} headY={head.position.y:F3} hoodTopY={hoodTopY:F3} eyeWorldY={eyeWorldY:F3}");

            var rig = new GameObject("MageHoodEyes_Rig");
            rig.transform.SetParent(head, false);
            rig.transform.rotation = mageRoot.transform.rotation;
            rig.transform.position = new Vector3(head.position.x, eyeWorldY, head.position.z) + mageRoot.transform.forward * 0.055f;

            // 1) Deep Pitch-Black Inner Hood Void Mask (fills 100% of the recessed inner cavity behind the hood brim!)
            var voidGo = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            voidGo.name = "HoodVoid_InnerMask";
            Object.DestroyImmediate(voidGo.GetComponent<Collider>());
            voidGo.transform.SetParent(rig.transform, false);
            voidGo.transform.localPosition = new Vector3(0f, -0.018f, 0.020f);
            voidGo.transform.localScale = new Vector3(0.235f, 0.275f, 0.170f);
            var voidRend = voidGo.GetComponent<Renderer>();
            voidRend.sharedMaterial = voidMat;
            voidRend.shadowCastingMode = ShadowCastingMode.Off;
            voidRend.receiveShadows = false;

            // 1b) Contoured Abyssal Shadow Veil just inside the hood rim (eliminates 100% of lit pink inner hood cloth!)
            var veilGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            veilGo.name = "HoodVoid_ShadowVeil";
            Object.DestroyImmediate(veilGo.GetComponent<Collider>());
            veilGo.transform.SetParent(rig.transform, false);
            veilGo.transform.localPosition = new Vector3(0f, -0.020f, 0.105f);
            veilGo.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            veilGo.transform.localScale = new Vector3(0.295f, 0.285f, 1f);
            var veilRend = veilGo.GetComponent<Renderer>();
            veilRend.sharedMaterial = veilMat;
            veilRend.shadowCastingMode = ShadowCastingMode.Off;
            veilRend.receiveShadows = false;

            // 2) Sleek 3D Side-Angle Eye Beads floating cleanly IN FRONT OF the hood brim (never inside hood fabric!)
            Renderer MakeEyeCore(string eyeName, float xOff)
            {
                var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                core.name = eyeName;
                Object.DestroyImmediate(core.GetComponent<Collider>());
                core.transform.SetParent(rig.transform, false);
                core.transform.localPosition = new Vector3(xOff, 0.012f, 0.242f);
                core.transform.localScale = new Vector3(0.020f, 0.008f, 0.008f);
                var r = core.GetComponent<Renderer>();
                r.sharedMaterial = eyeCoreMat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                return r;
            }
            var eyeL = MakeEyeCore("HoodEye_CoreL", -0.036f);
            var eyeR = MakeEyeCore("HoodEye_CoreR",  0.036f);

            // 3a) Sleek Colored Anamorphic Flare floating cleanly IN FRONT OF the hood brim (zero clipping through hood!)
            var flare = GameObject.CreatePrimitive(PrimitiveType.Quad);
            flare.name = "HoodEye_AnamorphicFlare";
            Object.DestroyImmediate(flare.GetComponent<Collider>());
            flare.transform.SetParent(rig.transform, false);
            flare.transform.localPosition = new Vector3(0f, 0.012f, 0.248f);
            flare.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            flare.transform.localScale = new Vector3(0.38f, 0.068f, 1f);
            var flareRend = flare.GetComponent<Renderer>();
            flareRend.sharedMaterial = eyeFlareMat;
            flareRend.shadowCastingMode = ShadowCastingMode.Off;
            flareRend.receiveShadows = false;

            // 3b) Refined White-Hot Eye Cores floating cleanly right in front of the flare!
            var whiteCore = GameObject.CreatePrimitive(PrimitiveType.Quad);
            whiteCore.name = "HoodEye_WhiteHotCore";
            Object.DestroyImmediate(whiteCore.GetComponent<Collider>());
            whiteCore.transform.SetParent(rig.transform, false);
            whiteCore.transform.localPosition = new Vector3(0f, 0.012f, 0.251f);
            whiteCore.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            whiteCore.transform.localScale = new Vector3(0.24f, 0.040f, 1f);
            var whiteCoreRend = whiteCore.GetComponent<Renderer>();
            whiteCoreRend.sharedMaterial = eyeWhiteQuadMat;
            whiteCoreRend.shadowCastingMode = ShadowCastingMode.Off;
            whiteCoreRend.receiveShadows = false;

            // Place MageHoodEyesController directly on the MageVisualSync object when present (or root on Showcase Mage),
            // removing any duplicate on root so MageVisualSync & Ragdoll cloning always see the single controller!
            var visSync = mageRoot.GetComponentInChildren<MageVisualSync>(true);
            GameObject ctrlHost = visSync != null ? visSync.gameObject : mageRoot;
            if (ctrlHost != mageRoot)
            {
                var oldRootCtrl = mageRoot.GetComponent<MageHoodEyesController>();
                if (oldRootCtrl != null) Object.DestroyImmediate(oldRootCtrl);
            }
            var ctrl = ctrlHost.GetComponent<MageHoodEyesController>();
            if (ctrl == null) ctrl = ctrlHost.AddComponent<MageHoodEyesController>();
            ctrl.AssignRenderers(voidRend, veilRend, eyeL, eyeR, whiteCoreRend, flareRend);
            ctrl.SetBlueTeam(isBlueTeam);
        }

        private static void InstallEyesOnNetworkPlayerPrefab(
            Material voidMat, Material veilMat, Material eyeCoreMat, Material eyeWhiteQuadMat, Material eyeFlareMat)
        {
            const string playerPrefabPath = "Assets/Prefabs/NetworkMagePlayer.prefab";
            if (!File.Exists(playerPrefabPath)) return;

            var root = PrefabUtility.LoadPrefabContents(playerPrefabPath);
            if (root == null) return;
            try
            {
                foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    bool changed = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        if (mats[i] != null && mats[i].name.Contains("HoodVoid"))
                        {
                            mats[i] = voidMat;
                            changed = true;
                        }
                    }
                    if (changed) r.sharedMaterials = mats;
                }

                AttachHoodVoidAndEyesRig(root, voidMat, veilMat, eyeCoreMat, eyeWhiteQuadMat, eyeFlareMat, isBlueTeam: false);
                PrefabUtility.SaveAsPrefabAsset(root, playerPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        // =========================================================================
        // 6. LIVING TELEPORTING MAGE ALIGNED EXACTLY TO LIVE CHAIR & BOOKSHELF
        // =========================================================================
        private static void SetupTeleportingShowcaseMage(
            Transform worldRoot, GameObject tpVfxPrefab,
            Material voidMat, Material veilMat, Material eyeCoreMat, Material eyeWhiteQuadMat, Material eyeFlareMat)
        {
            var existing = worldRoot.Find("MenuShowcaseMage");
            if (existing != null) Object.DestroyImmediate(existing.gameObject);

            var mageFbx = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Models/Mage/Mage.fbx");
            if (mageFbx == null)
            {
                Debug.LogError("[AlchemyEnhance] Assets/Models/Mage/Mage.fbx not found!");
                return;
            }

            var mage = (GameObject)PrefabUtility.InstantiatePrefab(mageFbx);
            mage.name = "MenuShowcaseMage";
            mage.transform.SetParent(worldRoot, false);
            mage.transform.localScale = Vector3.one;

            // Ensure calibrated matte dark-fantasy materials + pure pitch-black HoodVoid
            var robeMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/Mage/Materials/Mat_Mage_Robe.mat");
            var trouserMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Models/Mage/Materials/Mat_Mage_Trousers.mat");
            foreach (var r in mage.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string mn = mats[i].name;
                    if (mn.Contains("HoodVoid") && voidMat != null) { mats[i] = voidMat; changed = true; }
                    else if ((mn.Contains("Trouser") || mn.Contains("Material_0.001")) && trouserMat != null) { mats[i] = trouserMat; changed = true; }
                    else if ((mn.Contains("Robe") || mn.Contains("Material_0.002")) && robeMat != null) { mats[i] = robeMat; changed = true; }
                }
                if (changed) r.sharedMaterials = mats;
            }

            var anim = mage.GetComponentInChildren<Animator>(true);
            var ctrl = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>("Assets/Animations/MageAnimator.controller");
            if (anim != null && ctrl != null)
            {
                anim.runtimeAnimatorController = ctrl;
                anim.applyRootMotion = false;
            }

            // Attach 1-to-1 Pitch-Black Hood Void + Glowing Crimson Anamorphic Eyes onto Head bone!
            AttachHoodVoidAndEyesRig(mage, voidMat, veilMat, eyeCoreMat, eyeWhiteQuadMat, eyeFlareMat, isBlueTeam: false);

            // Compute EXACT chair facing direction & seat top height directly from Right_Chair_1's actual mesh geometry!
            Vector3 chairPos = new Vector3(2.659f, 0f, 7.478f);
            float chairYaw = 198f;
            float seatY = 0.47f;
            var chairGo = GameObject.Find("Right_Chair_1");
            if (chairGo != null)
            {
                ComputeChairFacingAndSeat(chairGo, out chairPos, out chairYaw, out seatY);
                Debug.Log($"[ChairExact] seatCenter={chairPos} chairYaw={chairYaw:F1}° seatTopY={seatY:F3}m");
            }

            // Left bookshelf spot: cleanly standing full-body in front of the left tall bookcase!
            Vector3 shelfPos = new Vector3(-2.65f, 0f, 6.25f);
            float shelfYaw = -115f;
            var shelfGo = GameObject.Find("Left_Cupboard_2");
            if (shelfGo != null)
            {
                Bounds sb = CalcBounds(shelfGo, out bool sok);
                float frontX = sok ? sb.max.x + 1.05f : -2.65f;
                shelfPos = new Vector3(frontX, 0f, shelfGo.transform.position.z - 0.55f);
            }

            // Breach squatting spot: perched cleanly on the stone floor right before the blown-out breach, gazing out!
            Vector3 breachPos = new Vector3(0.82f, 0f, 12.65f);
            float breachYaw = -24f;

            var director = mage.AddComponent<AlchemyMenuMageDirector>();
            director.ConfigureWaypoints(chairPos, chairYaw, seatY, shelfPos, shelfYaw, breachPos, breachYaw, tpVfxPrefab);
            // Keep clean standing bones saved in scene so Awake() caches true upright bind pose in Play Mode!
            mage.transform.position = chairPos;
            mage.transform.rotation = Quaternion.Euler(0f, chairYaw, 0f);
        }

        /// <summary>
        /// Geometrically determines a chair's TRUE facing yaw and seat surface height directly from its mesh vertices:
        /// upper backrest centroid -> lower seat centroid = exact world forward vector!
        /// </summary>
        private static void ComputeChairFacingAndSeat(GameObject chairGo, out Vector3 seatFloorPos, out float exactYaw, out float seatTopY)
        {
            Bounds cb = CalcBounds(chairGo, out bool hasB);
            seatFloorPos = new Vector3(chairGo.transform.position.x, 0f, chairGo.transform.position.z);
            exactYaw = chairGo.transform.eulerAngles.y;
            seatTopY = hasB ? (cb.min.y + cb.size.y * 0.46f) : 0.48f;
            if (!hasB) return;

            float backrestMinY = cb.min.y + cb.size.y * 0.62f;
            float seatBandLow = cb.min.y + cb.size.y * 0.34f;
            float seatBandHigh = cb.min.y + cb.size.y * 0.56f;

            Vector3 backSum = Vector3.zero; int backCount = 0;
            Vector3 seatSum = Vector3.zero; int seatCount = 0;
            float measuredSeatTop = seatTopY;

            foreach (var mf in chairGo.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh = mf.sharedMesh;
                if (mesh == null) continue;
                var verts = mesh.vertices;
                Matrix4x4 l2w = mf.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Length; i++)
                {
                    Vector3 wp = l2w.MultiplyPoint3x4(verts[i]);
                    if (wp.y >= backrestMinY)
                    {
                        backSum += wp;
                        backCount++;
                    }
                    else if (wp.y >= seatBandLow && wp.y <= seatBandHigh)
                    {
                        seatSum += wp;
                        seatCount++;
                        if (wp.y > measuredSeatTop && wp.y < cb.min.y + cb.size.y * 0.53f)
                        {
                            measuredSeatTop = wp.y;
                        }
                    }
                }
            }

            if (backCount > 0 && seatCount > 0)
            {
                Vector3 backCenter = backSum / backCount;
                Vector3 seatCenter = seatSum / seatCount;
                Vector3 fwd = seatCenter - backCenter;
                fwd.y = 0f;
                if (fwd.sqrMagnitude > 0.0001f)
                {
                    fwd.Normalize();
                    exactYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
                    // Place Mage pelvis right over center of wooden seat (slightly forward of backrest!)
                    seatFloorPos = new Vector3(seatCenter.x, 0f, seatCenter.z) + fwd * 0.04f;
                }
                seatTopY = Mathf.Clamp(measuredSeatTop, 0.42f, 0.56f);
            }
        }

        // =========================================================================
        // 7. WIRE MULTIPLAYER & PROMOTE ALCHEMYMENUSCENE TO PRIMARY MAIN MENU!
        // =========================================================================
        private static void EnsureMultiplayerManagerInMenuScene()
        {
            var lobbyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/LobbyAndMatchManager.prefab");
            var netPlayerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/NetworkMagePlayer.prefab");
            var prefabsList = AssetDatabase.LoadAssetAtPath<NetworkPrefabsList>("Assets/Configs/MageNetworkPrefabs.asset");

            var oldNm = Object.FindAnyObjectByType<NetworkManager>();
            if (oldNm != null) Object.DestroyImmediate(oldNm.gameObject);

            if (lobbyPrefab != null && netPlayerPrefab != null && prefabsList != null)
            {
                var nmGo = new GameObject("NetworkManager");
                var nm = nmGo.AddComponent<NetworkManager>();
                var utp = nmGo.AddComponent<UnityTransport>();
                utp.SetConnectionData("127.0.0.1", 7777, "0.0.0.0");
                utp.ConnectTimeoutMS = 1500;
                utp.MaxConnectAttempts = 8;
                utp.DisconnectTimeoutMS = 60000;
                utp.HeartbeatTimeoutMS = 500;
                utp.MaxPacketQueueSize = 512;
                utp.MaxPayloadSize = 6144;

                nm.NetworkConfig = new NetworkConfig
                {
                    NetworkTransport = utp,
                    EnableSceneManagement = true,
                    ConnectionApproval = true,
                    LoadSceneTimeOut = 120,
                    TickRate = 30
                };
                nm.NetworkConfig.Prefabs.NetworkPrefabsLists.Add(prefabsList);

                var ngm = nmGo.AddComponent<NetworkGameManager>();
                var nso = new SerializedObject(ngm);
                nso.FindProperty("lobbyManagerPrefab").objectReferenceValue = lobbyPrefab;
                nso.FindProperty("networkPlayerPrefab").objectReferenceValue = netPlayerPrefab;
                nso.ApplyModifiedProperties();
            }
            else
            {
                Debug.LogError($"[AlchemyMenu] Failed to wire NetworkManager! lobby={lobbyPrefab}, player={netPlayerPrefab}, list={prefabsList}");
            }

            var menuCtrl = Object.FindAnyObjectByType<MainMenuController>();
            if (menuCtrl != null)
            {
                var mso = new SerializedObject(menuCtrl);
                mso.FindProperty("gameSceneName").stringValue = "NordicFortressScene";
                mso.ApplyModifiedProperties();
            }
        }

        private static void EnsureStartupIntroInMenuScene()
        {
            const string videoPath = "Assets/Video/IntroSplash.mp4";
            var clip = AssetDatabase.LoadAssetAtPath<VideoClip>(videoPath);
            if (clip == null)
            {
                Debug.LogWarning($"[StartupIntro] VideoClip not found at {videoPath}! Check import.");
            }

            var existing = Object.FindAnyObjectByType<StartupIntroController>();
            GameObject host = existing != null ? existing.gameObject : new GameObject("StartupIntroController");
            var intro = existing != null ? existing : host.AddComponent<StartupIntroController>();

            var so = new SerializedObject(intro);
            so.FindProperty("introClip").objectReferenceValue = clip;
            so.FindProperty("fadeFromBlackIntoVideoDuration").floatValue = 0.22f;
            so.FindProperty("fadeToBlackAfterVideoDuration").floatValue = 0.35f;
            so.FindProperty("holdBlackDuration").floatValue = 0.22f;
            so.FindProperty("fadeInMenuDuration").floatValue = 1.65f;
            so.ApplyModifiedProperties();

            Debug.Log($"[StartupIntro] Wired IntroSplash VideoClip={(clip != null ? clip.name + $" ({clip.length:F1}s, {clip.width}x{clip.height})" : "NULL")}");
        }

        private static void PromoteAlchemyMenuToPrimaryMainMenu(
            Material voidMat, Material veilMat, Material eyeCoreMat, Material eyeWhiteQuadMat, Material eyeFlareMat)
        {
            // 1) Set Build Settings: AlchemyMenuScene = Index 0 (launch scene!), followed by all playable maps
            var buildScenes = new System.Collections.Generic.List<EditorBuildSettingsScene>
            {
                new EditorBuildSettingsScene(ScenePath, true)
            };
            string[] playablePaths =
            {
                "Assets/Scenes/NordicFortressScene.unity",
                "Assets/Scenes/NordicArenaScene.unity",
                "Assets/Scenes/CTF.unity"
            };
            foreach (var p in playablePaths)
            {
                if (File.Exists(p)) buildScenes.Add(new EditorBuildSettingsScene(p, true));
            }
            EditorBuildSettings.scenes = buildScenes.ToArray();

            // 2) Update PauseMenuController AND install Hovering Hood Eyes onto ALL single-player Mages across every playable map!
            foreach (var p in playablePaths)
            {
                if (!File.Exists(p)) continue;
                var sc = EditorSceneManager.OpenScene(p, OpenSceneMode.Single);
                bool dirty = false;

                var pause = Object.FindAnyObjectByType<PauseMenuController>();
                if (pause != null)
                {
                    var pso = new SerializedObject(pause);
                    pso.FindProperty("mainMenuSceneName").stringValue = "AlchemyMenuScene";
                    pso.ApplyModifiedProperties();
                    dirty = true;
                }

                // Install exact same pitch-black Hood Void + hovering Glowing Eyes onto EVERY MageVisualSync in this scene!
                var mages = Object.FindObjectsByType<MageVisualSync>(FindObjectsInactive.Include);
                foreach (var vs in mages)
                {
                    if (vs == null) continue;
                    foreach (var r in vs.GetComponentsInChildren<Renderer>(true))
                    {
                        var mats = r.sharedMaterials;
                        bool changed = false;
                        for (int i = 0; i < mats.Length; i++)
                        {
                            if (mats[i] != null && mats[i].name.Contains("HoodVoid"))
                            {
                                mats[i] = voidMat;
                                changed = true;
                            }
                        }
                        if (changed) r.sharedMaterials = mats;
                    }
                    AttachHoodVoidAndEyesRig(vs.gameObject, voidMat, veilMat, eyeCoreMat, eyeWhiteQuadMat, eyeFlareMat, isBlueTeam: false);
                    dirty = true;
                }

                if (dirty)
                {
                    EditorSceneManager.MarkSceneDirty(sc);
                    EditorSceneManager.SaveScene(sc, p);
                    Debug.Log($"[HoodEyes] Installed hovering eyes on {mages.Length} Mage(s) + updated PauseMenu in {p}");
                }
            }

            // Re-open AlchemyMenuScene so the user stays right in the new Main Menu!
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static ParticleSystem AddPs(GameObject parent, string name, Material mat, bool stretched = false)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent.transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = true;
            main.loop = false;
            main.maxParticles = 160;
            var r = go.GetComponent<ParticleSystemRenderer>();
            if (r != null)
            {
                r.sharedMaterial = mat;
                if (stretched)
                {
                    r.renderMode = ParticleSystemRenderMode.Stretch;
                    r.velocityScale = 0.08f;
                    r.lengthScale = 2.2f;
                }
            }
            return ps;
        }

        private static void AddColorFade(ParticleSystem ps, Color startCol, Color endCol)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(
                new[] { new GradientColorKey(startCol, 0f), new GradientColorKey(endCol, 0.65f), new GradientColorKey(endCol * 0.5f, 1f) },
                new[] { new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.80f, 0.45f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        private static Bounds CalcBounds(GameObject go, out bool hasBounds)
        {
            var rends = go.GetComponentsInChildren<Renderer>(true);
            hasBounds = false;
            Bounds b = new Bounds(go.transform.position, Vector3.zero);
            foreach (var r in rends)
            {
                if (r is ParticleSystemRenderer) continue;
                if (!hasBounds) { b = r.bounds; hasBounds = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }
    }
}
