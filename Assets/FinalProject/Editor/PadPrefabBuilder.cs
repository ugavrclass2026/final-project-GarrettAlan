using System.IO;
using FinalProject.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace FinalProject.Editor
{
    /// <summary>
    /// Launch, teleport and power-up pads (Task 31, design §5.8; power-ups Task 30, §5.7). Menu: Final
    /// Project > Rebuild Pad Prefabs; <see cref="BoardBuilder.Build"/> calls it too.
    ///
    /// Every run redraws the icon and particle textures (Textures/Pads) and updates the materials
    /// (Materials/Pads) in place, so their GUIDs stay the same. The power-up pad uses Alan's power-up
    /// pictures (Materials/PowerUps, from <see cref="PowerUpBuilder.EnsureMaterial"/>). The three prefabs (Prefabs/Pads) are
    /// created only if missing and never overwritten: they can be edited by hand, and placed pads in
    /// the Board Extras prefab keep their overrides (each launch pad's Target). Delete a prefab to get
    /// a fresh one. Exception: every run sets each prefab's Center to its colored material and adds
    /// its <see cref="PadCenter"/> (<see cref="UpdateCenters"/>), so prefabs made before that get it.
    ///
    /// Sizes are board meters (the pads sit under the board, which tiny mode scales up by S).
    /// </summary>
    public static class PadPrefabBuilder
    {
        public const string PrefabFolder = "Assets/FinalProject/Prefabs/Pads";
        public const string LaunchPadPath = PrefabFolder + "/LaunchPad.prefab";
        public const string TeleportPadPath = PrefabFolder + "/TeleportPad.prefab";
        public const string PowerUpPadPath = PrefabFolder + "/PowerUpPad.prefab";
        const string k_TextureFolder = "Assets/FinalProject/Textures/Pads";
        const string k_MaterialFolder = "Assets/FinalProject/Materials/Pads";

        // Colors picked from the mockup (Garrett, 2026-12-07).
        static readonly Color k_DiskColor = Hex(0x8C8C8C);
        static readonly Color k_InvisibilityColor = Hex(0xED4799); // Alan's invisibility pink (PowerUpPad recolors it per power)
        static readonly Color k_LaunchColor = Hex(0x3CF06E);
        static readonly Color k_TeleportColor = Hex(0xFFD23C);

        // Sizes (board meters).
        const float k_DiskDiameter = 0.02f;
        const float k_DiskThickness = 0.001f;
        const float k_CenterDiameter = 0.01f;
        const float k_IconSize = 0.01f;
        const float k_IconHeight = 0.012f;
        const float k_ParticleRise = 0.02f;
        const float k_ParticleLifetime = 1.5f;
        const float k_ParticleSize = 0.0012f;
        const float k_ParticleRadius = 0.008f;
        const float k_ParticleRate = 12f;
        static readonly Vector3 k_DefaultTarget = new Vector3(0f, 0f, 0.1f);

        // Icon strokes, in the mockup's units (SVG, y down): polylines with round caps and joins.
        static readonly Vector2[][] k_LaunchStrokes =
        {
            new[] { new Vector2(-26, 6), new Vector2(0, -18), new Vector2(26, 6) },
            new[] { new Vector2(-26, 34), new Vector2(0, 10), new Vector2(26, 34) },
        };
        static readonly Vector2[][] k_TeleportStrokes =
        {
            new[] { new Vector2(-30, -10), new Vector2(26, -10) },
            new[] { new Vector2(12, -24), new Vector2(28, -10), new Vector2(12, 4) },
            new[] { new Vector2(30, 22), new Vector2(-26, 22) },
            new[] { new Vector2(-12, 8), new Vector2(-28, 22), new Vector2(-12, 36) },
        };
        const float k_MockupUnitsPerIcon = 72f;

        [MenuItem("Final Project/Rebuild Pad Prefabs")]
        static void BuildFromMenu() => Build();

        public static void Build()
        {
            BoardBuilder.EnsureFolder(k_TextureFolder);
            BoardBuilder.EnsureFolder(k_MaterialFolder);
            BoardBuilder.EnsureFolder(PrefabFolder);

            var launchTexture = WriteTexture("PadIconLaunch", DrawStrokes(k_LaunchStrokes, 9f, new Vector2(0f, 8f)), true);
            var teleportTexture = WriteTexture("PadIconTeleport", DrawStrokes(k_TeleportStrokes, 8f, new Vector2(0f, 6f)), true);
            var dotTexture = WriteTexture("PadParticle", DrawDot(), false);

            var disk = LitMaterial("PadDisk", k_DiskColor);
            // Centers in the icon's color (Garrett, 2026-12-07); PadCenter grays them while a pad is off.
            var launchCenter = LitMaterial("PadCenterLaunch", k_LaunchColor);
            var teleportCenter = LitMaterial("PadCenterTeleport", k_TeleportColor);
            var powerUpCenter = LitMaterial("PadCenterPowerUp", k_InvisibilityColor);
            var launchIcon = IconMaterial("PadIconLaunch", launchTexture, k_LaunchColor);
            var teleportIcon = IconMaterial("PadIconTeleport", teleportTexture, k_TeleportColor);
            var particle = ParticleMaterial("PadParticle", dotTexture);
            var invisibilityIcon = PowerUpBuilder.EnsureMaterial("PowerUpInvisibility");
            var immunityIcon = PowerUpBuilder.EnsureMaterial("PowerUpImmunity");
            AssetDatabase.SaveAssets();

            var made = 0;
            if (AssetDatabase.LoadAssetAtPath<GameObject>(LaunchPadPath) == null)
            {
                SavePrefab(BuildPad("LaunchPad", true, disk, launchCenter, launchIcon, particle, k_LaunchColor), LaunchPadPath);
                made++;
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(TeleportPadPath) == null)
            {
                SavePrefab(BuildPad("TeleportPad", false, disk, teleportCenter, teleportIcon, particle, k_TeleportColor), TeleportPadPath);
                made++;
            }
            if (AssetDatabase.LoadAssetAtPath<GameObject>(PowerUpPadPath) == null)
            {
                SavePrefab(BuildPowerUpPad(disk, powerUpCenter, invisibilityIcon, immunityIcon, particle), PowerUpPadPath);
                made++;
            }
            UpdateCenters(LaunchPadPath, launchCenter);
            UpdateCenters(TeleportPadPath, teleportCenter);
            UpdateCenters(PowerUpPadPath, powerUpCenter);
            Debug.Log($"[PadPrefabBuilder] Pad textures and materials updated; {made} pad prefab(s) created in {PrefabFolder} (existing ones are kept).");
        }

        // ---------------------------------------------------------------------------------------
        // Prefabs
        // ---------------------------------------------------------------------------------------

        static GameObject BuildPad(string name, bool launch, Material disk, Material center, Material icon, Material particle, Color particleColor)
        {
            var root = new GameObject(name);
            const int ignoreRaycast = 2; // like the power-up tokens: the shrink laser and grabs look past it

            Part(PrimitiveType.Cylinder, "Disk", root.transform, disk,
                Vector3.zero, new Vector3(k_DiskDiameter, k_DiskThickness * 0.5f, k_DiskDiameter));
            // A hair taller than the disk on both faces, so the two never flicker against each other.
            var padCenter = Part(PrimitiveType.Cylinder, "Center", root.transform, center,
                new Vector3(0f, 0.0001f, 0f), new Vector3(k_CenterDiameter, k_DiskThickness * 0.6f, k_CenterDiameter)).AddComponent<PadCenter>();
            var iconGo = Part(PrimitiveType.Quad, "Icon", root.transform, icon,
                new Vector3(0f, k_IconHeight, 0f), Vector3.one * k_IconSize);
            var padIcon = iconGo.AddComponent<PadIcon>();
            var particles = AddParticles(root.transform, particle, particleColor);

            if (launch)
            {
                var target = new GameObject("Target").transform;
                target.SetParent(root.transform, false);
                target.localPosition = k_DefaultTarget;
                var pad = root.AddComponent<LaunchPad>();
                var so = new SerializedObject(pad);
                so.FindProperty("m_Target").objectReferenceValue = target;
                so.ApplyModifiedPropertiesWithoutUndo();
            }
            else
            {
                var pad = root.AddComponent<TeleportPad>();
                var so = new SerializedObject(pad);
                so.FindProperty("m_Icon").objectReferenceValue = padIcon;
                so.FindProperty("m_Center").objectReferenceValue = padCenter;
                so.FindProperty("m_Particles").objectReferenceValue = particles;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = ignoreRaycast;
            return root;
        }

        /// <summary>
        /// The power-up spot: the pads' disk, center, icon and particles, with Alan's pictures on the icon
        /// (PowerUpPad swaps them, and the particle color, to the power waiting there).
        /// </summary>
        static GameObject BuildPowerUpPad(Material disk, Material center, Material invisibilityIcon, Material immunityIcon, Material particle)
        {
            var root = new GameObject("PowerUpPad");
            Part(PrimitiveType.Cylinder, "Disk", root.transform, disk,
                Vector3.zero, new Vector3(k_DiskDiameter, k_DiskThickness * 0.5f, k_DiskDiameter));
            var centerGo = Part(PrimitiveType.Cylinder, "Center", root.transform, center,
                new Vector3(0f, 0.0001f, 0f), new Vector3(k_CenterDiameter, k_DiskThickness * 0.6f, k_CenterDiameter));
            var iconGo = Part(PrimitiveType.Quad, "Icon", root.transform, invisibilityIcon,
                new Vector3(0f, k_IconHeight, 0f), Vector3.one * k_IconSize);
            iconGo.AddComponent<PadIcon>();
            var particles = AddParticles(root.transform, particle, Hex(0xED4799));

            var pad = root.AddComponent<PowerUpPad>();
            var so = new SerializedObject(pad);
            so.FindProperty("m_Icon").objectReferenceValue = iconGo;
            so.FindProperty("m_IconRenderer").objectReferenceValue = iconGo.GetComponent<Renderer>();
            so.FindProperty("m_Center").objectReferenceValue = centerGo.AddComponent<PadCenter>();
            so.FindProperty("m_Particles").objectReferenceValue = particles;
            so.FindProperty("m_InvisibilityIcon").objectReferenceValue = invisibilityIcon;
            so.FindProperty("m_ImmunityIcon").objectReferenceValue = immunityIcon;
            so.ApplyModifiedPropertiesWithoutUndo();

            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.layer = 2; // Ignore Raycast, as the other pads
            return root;
        }

        /// <summary>
        /// Gives an existing pad prefab's Center the colored material and a <see cref="PadCenter"/>, and
        /// hands that to its TeleportPad / PowerUpPad. Leaves everything else as it was; saves only on a change.
        /// </summary>
        static void UpdateCenters(string path, Material material)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var center = root.transform.Find("Center");
                if (center == null)
                {
                    Debug.LogWarning($"[PadPrefabBuilder] {path} has no Center child; its center keeps its look.");
                    return;
                }
                var changed = false;
                var renderer = center.GetComponent<Renderer>();
                if (renderer != null && renderer.sharedMaterial != material)
                {
                    renderer.sharedMaterial = material;
                    changed = true;
                }
                if (!center.TryGetComponent<PadCenter>(out var padCenter))
                {
                    padCenter = center.gameObject.AddComponent<PadCenter>();
                    changed = true;
                }
                MonoBehaviour pad = root.GetComponent<TeleportPad>();
                if (pad == null)
                    pad = root.GetComponent<PowerUpPad>();
                if (pad != null)
                {
                    var so = new SerializedObject(pad);
                    var property = so.FindProperty("m_Center");
                    if (property != null && property.objectReferenceValue != padCenter)
                    {
                        property.objectReferenceValue = padCenter;
                        so.ApplyModifiedPropertiesWithoutUndo();
                        changed = true;
                    }
                }
                if (changed)
                {
                    PrefabUtility.SaveAsPrefabAsset(root, path);
                    Debug.Log($"[PadPrefabBuilder] {path}: Center set to {material.name}.");
                }
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        static GameObject Part(PrimitiveType type, string name, Transform parent, Material material, Vector3 position, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(type);
            go.name = name;
            Object.DestroyImmediate(go.GetComponent<Collider>()); // nothing to bump into: the pads never get in the way
            go.transform.SetParent(parent, false);
            go.transform.localPosition = position;
            go.transform.localScale = scale;
            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        static ParticleSystem AddParticles(Transform parent, Material material, Color color)
        {
            var go = new GameObject("Particles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, k_DiskThickness * 0.7f, 0f);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.playOnAwake = true;
            main.duration = 5f;
            main.prewarm = true;
            main.startLifetime = k_ParticleLifetime;
            main.startSpeed = k_ParticleRise / k_ParticleLifetime;
            main.startSize = k_ParticleSize;
            main.startColor = color;
            main.gravityModifier = 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.Local; // moves with the board
            main.scalingMode = ParticleSystemScalingMode.Hierarchy;     // and scales with it in tiny mode
            main.maxParticles = 40;

            var emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = k_ParticleRate;

            // A flat cone pointing up: born anywhere on the disk, rising straight up.
            var shape = ps.shape;
            shape.enabled = true;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 0f;
            shape.radius = k_ParticleRadius;
            shape.radiusThickness = 1f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return ps;
        }

        static void SavePrefab(GameObject root, string path)
        {
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                SceneManager.MoveGameObjectToScene(root, preview);
                PrefabUtility.SaveAsPrefabAsset(root, path, out var saved);
                if (!saved)
                    Debug.LogError($"[PadPrefabBuilder] Couldn't save {path}.");
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        // ---------------------------------------------------------------------------------------
        // Textures (white, alpha = the shape; the material gives the color)
        // ---------------------------------------------------------------------------------------

        static Color32[] DrawStrokes(Vector2[][] strokes, float width, Vector2 center)
        {
            const int size = 256;
            var pixels = new Color32[size * size];
            var half = width * 0.5f;
            var unitsPerPixel = k_MockupUnitsPerIcon / size;
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    // Pixel center → mockup units (texture v up, mockup y down).
                    var p = new Vector2(center.x + ((x + 0.5f) / size - 0.5f) * k_MockupUnitsPerIcon,
                                        center.y - ((y + 0.5f) / size - 0.5f) * k_MockupUnitsPerIcon);
                    var distance = float.MaxValue;
                    foreach (var stroke in strokes)
                        for (var i = 0; i + 1 < stroke.Length; i++)
                            distance = Mathf.Min(distance, DistanceToSegment(p, stroke[i], stroke[i + 1]));
                    var alpha = Mathf.Clamp01((half - distance) / unitsPerPixel + 0.5f);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            return pixels;
        }

        static Color32[] DrawDot()
        {
            const int size = 64;
            var pixels = new Color32[size * size];
            for (var y = 0; y < size; y++)
                for (var x = 0; x < size; x++)
                {
                    var r = new Vector2((x + 0.5f) / size - 0.5f, (y + 0.5f) / size - 0.5f).magnitude * 2f;
                    var alpha = Mathf.Clamp01(1f - r);
                    alpha *= alpha * (3f - 2f * alpha); // soft edge, bright middle
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            return pixels;
        }

        static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            var t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }

        static Texture2D WriteTexture(string name, Color32[] pixels, bool cutout)
        {
            var size = Mathf.RoundToInt(Mathf.Sqrt(pixels.Length));
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.SetPixels32(pixels);
            texture.Apply();
            var path = $"{k_TextureFolder}/{name}.png";
            File.WriteAllBytes(path, texture.EncodeToPNG());
            Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);

            if (AssetImporter.GetAtPath(path) is TextureImporter importer)
            {
                importer.textureType = TextureImporterType.Default;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.mipmapEnabled = true;
                importer.mipMapsPreserveCoverage = cutout; // keeps the cut-out icon solid when far away
                importer.alphaTestReferenceValue = 0.5f;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        // ---------------------------------------------------------------------------------------
        // Materials (updated in place)
        // ---------------------------------------------------------------------------------------

        static Material EnsureMaterial(string name, string shaderName)
        {
            var shader = Shader.Find(shaderName);
            if (shader == null)
                Debug.LogError($"[PadPrefabBuilder] Shader '{shaderName}' not found.");
            var path = $"{k_MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else if (shader != null)
                material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material LitMaterial(string name, Color color)
        {
            var material = EnsureMaterial(name, "Universal Render Pipeline/Lit");
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.2f);
            material.SetFloat("_Metallic", 0f);
            return material;
        }

        /// <summary>Unlit (reads the same in shade or sun), cut out by the texture's alpha, both sides.</summary>
        static Material IconMaterial(string name, Texture2D texture, Color color)
        {
            var material = EnsureMaterial(name, "Universal Render Pipeline/Unlit");
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 0f); // opaque with alpha clip: cheap and no sorting on Quest
            material.SetFloat("_AlphaClip", 1f);
            material.SetFloat("_Cutoff", 0.5f);
            material.EnableKeyword("_ALPHATEST_ON");
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.renderQueue = (int)RenderQueue.AlphaTest;
            return material;
        }

        /// <summary>URP Particles Unlit, alpha blended; the color comes from each particle (startColor).</summary>
        static Material ParticleMaterial(string name, Texture2D texture)
        {
            var material = EnsureMaterial(name, "Universal Render Pipeline/Particles/Unlit");
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", Color.white);
            material.SetFloat("_Surface", 1f); // transparent
            material.SetFloat("_Blend", 0f);   // alpha
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", (float)CullMode.Off);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        static Color Hex(int rgb) =>
            new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);
    }
}
