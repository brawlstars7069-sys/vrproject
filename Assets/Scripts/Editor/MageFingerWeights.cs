using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace MageArena.EditorTools
{
    // The original glove is skinned by proximity. Neighbouring fingertips share up
    // to half of their weights and the thumb follows the sleeve. Repair the imported
    // mesh, not the FBX, so existing avatar, materials and prefab refs stay intact.
    sealed class MageFingerWeights : AssetPostprocessor
    {
        const string Model = "Assets/Models/Mage/Mage.fbx";

        void OnPostprocessModel(GameObject root)
        {
            if (assetPath != Model) return;
            foreach (var skin in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = skin.sharedMesh;
                if (mesh == null || mesh.name != "Mage robe and boots") continue;
                var weights = mesh.boneWeights;
                var vertices = mesh.vertices;
                var indices = mesh.triangles;
                if (weights.Length != vertices.Length) continue;
                FixHand(skin, vertices, indices, weights, ".R", 1f);
                FixHand(skin, vertices, indices, weights, ".L", -1f);
                mesh.boneWeights = weights;
            }
        }

        static void FixHand(SkinnedMeshRenderer skin, Vector3[] vertices, int[] indices, BoneWeight[] weights, string suffix, float side)
        {
            var bones = skin.bones;
            int Find(string name) => Array.FindIndex(bones, b => b != null && b.name == name + suffix);
            int hand = Find("hand");
            int[] ids = { Find("finger1"), Find("finger2"), Find("finger3"), Find("finger4"), Find("thumb") };
            if (hand < 0 || Array.IndexOf(ids, -1) >= 0) return;
            var palm = bones[hand];
            Vector3 Relative(Vector3 world)
            {
                var p = palm.InverseTransformDirection(world - palm.position);
                p.x *= side;
                return p;
            }

            // Resolve each fingertip as a connected island past the webbing. Weld
            // UV seams for this search only; never merge or move actual vertices.
            var local = new Dictionary<int, Vector3>();
            var islands = new Dictionary<int, int>();
            var welded = new Dictionary<Vector3Int, int>();
            for (int i = 0; i < vertices.Length; ++i)
            {
                Vector3 p = Relative(skin.transform.TransformPoint(vertices[i]));
                if (p.y < -.016f || p.y > .24f || p.x < -.062f || p.x > .16f || Mathf.Abs(p.z) > .062f) continue;
                local[i] = p;
                if (p.y < .138f || p.x > .088f) continue;
                var key = Vector3Int.RoundToInt(p * 25000f);
                if (!welded.TryGetValue(key, out int first)) welded[key] = first = i;
                islands[i] = first;
            }
            int Root(int i)
            {
                while (islands[i] != i) i = islands[i];
                return i;
            }
            for (int t = 0; t < indices.Length; t += 3)
            {
                for (int e = 0; e < 3; ++e)
                {
                    int a = indices[t + e], b = indices[t + (e + 1) % 3];
                    if (islands.ContainsKey(a) && islands.ContainsKey(b)) islands[Root(a)] = Root(b);
                }
            }
            var centers = new Dictionary<int, Vector4>();
            foreach (int i in islands.Keys)
            {
                int id = Root(i);
                centers.TryGetValue(id, out Vector4 sum);
                Vector3 p = local[i];
                centers[id] = sum + new Vector4(p.x, p.y, p.z, 1f);
            }
            // Stable even with a different vertex order on another build target.
            int Digit(Vector3 p)
            {
                float x = p.x - .17f * (p.y - .17f);
                return x < -.024f ? 0 : x < .002f ? 1 : x < .029f ? 2 : 3;
            }
            foreach (var pair in local)
            {
                int i = pair.Key;
                var p = pair.Value;
                int digit;
                float w;
                if (p.x > .070f && p.y < .133f)
                {
                    digit = 4;
                    w = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.07f, .103f, p.x));
                }
                else if (p.y > .09f && p.x < .086f)
                {
                    if (islands.ContainsKey(i))
                    {
                        Vector4 center = centers[Root(i)];
                        digit = Digit(center / center.w);
                    }
                    else digit = Digit(p);
                    w = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.102f, .14f, p.y));
                }
                else
                {
                    // The glove and the base of the thumb should bend with the
                    // wrist rather than stay behind with the forearm or cuff.
                    var old = weights[i];
                    float palmWeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-.016f, .03f, p.y));
                    if (old.boneIndex0 != hand && old.boneIndex1 != hand && Array.IndexOf(ids, old.boneIndex0) < 0) continue;
                    w = 0;
                    digit = 4;
                    if (palmWeight < 1f)
                    {
                        int other = old.boneIndex0 == hand ? old.boneIndex1 : old.boneIndex0;
                        if (other == hand || old.weight1 == 0f) continue;
                        float oldHand = old.boneIndex0 == hand ? old.weight0 : old.weight1;
                        weights[i] = Blend(hand, other, Mathf.Lerp(oldHand, 1f, palmWeight));
                        continue;
                    }
                }
                weights[i] = Blend(ids[digit], hand, w);
            }
        }

        static BoneWeight Blend(int a, int b, float w) => w >= .5f
            ? new BoneWeight { boneIndex0 = a, weight0 = w, boneIndex1 = b, weight1 = 1f - w }
            : new BoneWeight { boneIndex0 = b, weight0 = 1f - w, boneIndex1 = a, weight1 = w };
    }
}
