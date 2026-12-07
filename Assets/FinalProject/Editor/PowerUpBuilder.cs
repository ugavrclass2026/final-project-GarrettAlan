using System.Collections.Generic;
using FinalProject.Anchoring;
using FinalProject.Players;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VelNet;

namespace FinalProject.Editor
{
    /// <summary>
    /// Power-ups in the generated scene (Task 30): the "Power Ups" root object (PowerUps + a VelNet scene
    /// NetworkObject, id PowerUps.SceneNetworkId = 201), the token and ring materials (URP Unlit, alpha
    /// clip, double-sided, from Textures/PowerUps/*.png, which are Look C of the coin mockups), and the
    /// spots asset Resources/PowerUpSpots.asset (created empty if missing, never overwritten: the team
    /// places the spots). Called by FinalProjectSceneBuilder.Build.
    /// </summary>
    public static class PowerUpBuilder
    {
        const string k_TextureFolder = "Assets/FinalProject/Textures/PowerUps";
        const string k_MaterialFolder = "Assets/FinalProject/Materials/PowerUps";
        const string k_SpotsPath = "Assets/FinalProject/Resources/PowerUpSpots.asset";
        const string k_UnlitShaderName = "Universal Render Pipeline/Unlit";

        public static void AddToScene(SharedWorldAnchor anchor)
        {
            EnsureSpotsAsset();
            var invisibility = EnsureMaterial("PowerUpInvisibility");
            var immunity = EnsureMaterial("PowerUpImmunity");
            var ring = EnsureMaterial("PowerUpRing");

            // A root object: VelNet network objects can't nest.
            var root = new GameObject("Power Ups");
            var powerUps = root.AddComponent<PowerUps>();
            var networkObject = root.AddComponent<NetworkObject>();
            networkObject.isSceneObject = true;
            networkObject.sceneNetworkId = PowerUps.SceneNetworkId;
            networkObject.syncedComponents = new List<NetworkComponent> { powerUps };
            powerUps.networkObject = networkObject;

            var so = new SerializedObject(powerUps);
            so.FindProperty("m_Anchor").objectReferenceValue = anchor;
            so.FindProperty("m_InvisibilityMaterial").objectReferenceValue = invisibility;
            so.FindProperty("m_ImmunityMaterial").objectReferenceValue = immunity;
            so.FindProperty("m_RingMaterial").objectReferenceValue = ring;
            so.ApplyModifiedPropertiesWithoutUndo();

            var spots = AssetDatabase.LoadAssetAtPath<PowerUpSpots>(k_SpotsPath);
            Debug.Log($"[PowerUpBuilder] Power Ups added ({(spots != null ? spots.Spots.Count : 0)} spot(s) in {k_SpotsPath}).");
        }

        static void EnsureSpotsAsset()
        {
            if (AssetDatabase.LoadAssetAtPath<PowerUpSpots>(k_SpotsPath) != null)
                return;
            AssetDatabase.CreateAsset(ScriptableObject.CreateInstance<PowerUpSpots>(), k_SpotsPath);
            AssetDatabase.SaveAssets();
            Debug.Log($"[PowerUpBuilder] Created an empty {k_SpotsPath}. Place spots in Play mode with P (see PowerUpSpots).");
        }

        static Material EnsureMaterial(string name)
        {
            var texturePath = $"{k_TextureFolder}/{name}.png";
            if (AssetImporter.GetAtPath(texturePath) is TextureImporter importer &&
                (!importer.alphaIsTransparency || importer.wrapMode != TextureWrapMode.Clamp || !importer.mipMapsPreserveCoverage))
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = true; // keeps the cut-out edge solid when the token is far away
                importer.alphaTestReferenceValue = 0.5f;
                importer.SaveAndReimport();
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath);
            if (texture == null)
                Debug.LogError($"[PowerUpBuilder] Missing {texturePath}; that power-up will show without its picture.");

            if (!AssetDatabase.IsValidFolder(k_MaterialFolder))
                AssetDatabase.CreateFolder("Assets/FinalProject/Materials", "PowerUps");
            var materialPath = $"{k_MaterialFolder}/{name}.mat";
            var shader = Shader.Find(k_UnlitShaderName);
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.shader = shader;
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 0f);   // opaque, cut out by alpha: cheap and no sorting issues on Quest
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Cull", (float)CullMode.Off); // both sides: the token spins
            material.renderQueue = (int)RenderQueue.AlphaTest;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
            return material;
        }
    }
}
