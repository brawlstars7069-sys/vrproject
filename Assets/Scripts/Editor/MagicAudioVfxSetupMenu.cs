using System.IO;
using UnityEditor;
using UnityEngine;
using MageArena.Magic;

namespace MageArena.EditorTools
{
    public static class MagicAudioVfxSetupMenu
    {
        private const string AudioRoot = "Assets/Audio/Spells";
        private const string VfxRoot = "Assets/VFX";
        private const string ParticleTexPath = VfxRoot + "/SoftParticle.png";
        private const string ParticleMatPath = VfxRoot + "/Mat_SoftParticle.mat";
        private const string MatrixPath = "Assets/Configs/Magic/ElementMatrixConfig.asset";
        private const string SpellsRoot = "Assets/Configs/Magic/Spells";

        [MenuItem("MageArena/Setup Spell Audio & VFX")]
        public static void SetupAudioAndVfx()
        {
            Directory.CreateDirectory(VfxRoot);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            // 1. Configure SoftParticle.png & URP Particles Unlit material (Additive/Alpha soft glow)
            var texImp = AssetImporter.GetAtPath(ParticleTexPath) as TextureImporter;
            if (texImp != null)
            {
                texImp.alphaIsTransparency = true;
                texImp.wrapMode = TextureWrapMode.Clamp;
                texImp.SaveAndReimport();
            }

            var particleTex = AssetDatabase.LoadAssetAtPath<Texture2D>(ParticleTexPath);
            var pMat = AssetDatabase.LoadAssetAtPath<Material>(ParticleMatPath);
            if (pMat == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                pMat = new Material(shader);
                AssetDatabase.CreateAsset(pMat, ParticleMatPath);
            }
            if (particleTex != null) pMat.SetTexture("_BaseMap", particleTex);
            pMat.SetColor("_BaseColor", Color.white);
            if (pMat.HasProperty("_Surface")) pMat.SetFloat("_Surface", 1f); // Transparent
            if (pMat.HasProperty("_Blend")) pMat.SetFloat("_Blend", 2f); // Additive
            pMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            pMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            pMat.SetInt("_ZWrite", 0);
            pMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            pMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            EditorUtility.SetDirty(pMat);

            // 2. Wire ElementMatrixConfig melee audio & soft particle material
            var matrix = AssetDatabase.LoadAssetAtPath<ElementMatrixConfig>(MatrixPath);
            if (matrix != null)
            {
                matrix.softParticleMaterial = pMat;
                matrix.meleeSwingSfx = LoadClip("sfx_dash.wav");
                matrix.meleeHitSfx = LoadClip("sfx_melee_punch.wav");
                matrix.meleeSfxVolume = 0.75f;
                EditorUtility.SetDirty(matrix);
            }

            // 3. Wire audio clips into all 19 Spell_*.asset configs
            Assign("1",   "sfx_water_cast.wav",  "sfx_water_hit.wav",  null,                     "sfx_water_cast.wav");
            Assign("2",   "sfx_storm_cast.wav",  "sfx_storm_hit.wav",  null,                     "sfx_storm_hit.wav");
            Assign("3",   "sfx_flame_cast.wav",  "sfx_flame_hit.wav",  null,                     "sfx_flame_cast.wav");
            Assign("11",  "sfx_water_cast.wav",  "sfx_water_hit.wav",  null,                     "sfx_water_cast.wav");
            Assign("12",  "sfx_storm_cast.wav",  "sfx_storm_hit.wav",  null,                     "sfx_dash.wav");
            Assign("13",  "sfx_boil_cast.wav",   null,                 "sfx_steam_loop.wav",     "sfx_launch.wav");
            Assign("22",  "sfx_thunder.wav",     "sfx_storm_hit.wav",  null,                     "sfx_thunder.wav");
            Assign("23",  "sfx_flame_cast.wav",  "sfx_flame_hit.wav",  null,                     "sfx_dash.wav");
            Assign("33",  "sfx_flame_cast.wav",  "sfx_incinerate.wav", null,                     "sfx_flame_hit.wav");
            Assign("111", "sfx_tsunami.wav",     "sfx_water_hit.wav",  null,                     "sfx_tsunami.wav");
            Assign("112", "sfx_water_cast.wav",  "sfx_storm_hit.wav",  "sfx_whirlpool_loop.wav", "sfx_whirlpool_loop.wav");
            Assign("113", "sfx_boil_cast.wav",   "sfx_water_hit.wav",  null,                     "sfx_launch.wav");
            Assign("122", "sfx_thunder.wav",     "sfx_storm_hit.wav",  null,                     "sfx_thunder.wav");
            Assign("123", "sfx_storm_cast.wav",  "sfx_flame_hit.wav",  null,                     "sfx_heal.wav");
            Assign("133", "sfx_flame_cast.wav",  "sfx_flame_hit.wav",  "sfx_lava_loop.wav",      "sfx_lava_loop.wav");
            Assign("222", "sfx_thunder.wav",     "sfx_thunder.wav",    null,                     "sfx_cleanse.wav");
            Assign("223", "sfx_tornado_loop.wav","sfx_flame_hit.wav",  "sfx_tornado_loop.wav",   "sfx_launch.wav");
            Assign("233", "sfx_magma_cast.wav",  "sfx_incinerate.wav", "sfx_lava_loop.wav",      "sfx_dash.wav");
            Assign("333", "sfx_incinerate.wav",  "sfx_incinerate.wav", null,                     "sfx_cleanse.wav");

            AssetDatabase.SaveAssets();
            Debug.Log("Spell Audio & Stylized Particle VFX configured for all 19 spells!");
        }

        private static AudioClip LoadClip(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return null;
            return AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioRoot}/{fileName}");
        }

        private static void Assign(string code, string castSfx, string hitSfx, string loopSfx, string rmbSfx)
        {
            var spell = AssetDatabase.LoadAssetAtPath<SpellDefinition>($"{SpellsRoot}/Spell_{code}.asset");
            if (spell == null) return;
            spell.lmbCastSfx = LoadClip(castSfx);
            spell.lmbHitSfx = LoadClip(hitSfx);
            spell.lmbLoopSfx = LoadClip(loopSfx);
            spell.rmbCastSfx = LoadClip(rmbSfx);
            spell.sfxVolume = 0.72f;
            EditorUtility.SetDirty(spell);
        }
    }
}
