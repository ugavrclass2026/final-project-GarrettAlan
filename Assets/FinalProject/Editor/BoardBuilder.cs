using System.Collections.Generic;
using System.Linq;
using FinalProject.Board;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Oculus.Interaction;
using Oculus.Interaction.Grab;
using Oculus.Interaction.HandGrab;
using Oculus.Interaction.Surfaces;
using VelNet;

namespace FinalProject.Editor
{
    /// <summary>
    /// Generates the graybox city board, Assets/FinalProject/Prefabs/Board.prefab (implementation
    /// plan Task 5, design §5.8). Menu: Final Project > Rebuild Board Prefab. The scene builder calls
    /// <see cref="Build"/> too, so rebuilding the scene always uses the current layout.
    ///
    /// Units. The board is <see cref="BoardSize"/> m across on the table. The layout below is written
    /// in "city meters": the board is <see cref="CitySize"/> city meters across, so one city meter is
    /// one human-scale meter when S = 45. A "City" child carries the uniform scale BoardSize/CitySize.
    /// Doorways (2.6 x 1.6) and gaps (at least 1.35) stay passable over the whole allowed S range
    /// (40-50): at S = 40 a 1.7 m player is 1.9 city meters tall.
    ///
    /// Layout (top view, +Z away from tag A's corner, origin between the tags):
    ///   - four streets (3.5 wide) split the board into a 3 x 3 grid of blocks
    ///   - corner blocks: two enterable houses each (8 total) with red liftable roofs and a 1 m alley
    ///   - north/south blocks: a tall block with an east-west tunnel through it
    ///   - east/west blocks: a building with a covered arcade along one street
    ///   - center: a small fountain plaza; parked cars on the streets for extra cover
    ///   - a border wall all round, with a tall invisible collider so tiny players can't walk off
    /// Roofs are all the same red so giants learn "red = can lift".
    ///
    /// Layers. Ground and sidewalks go on the physics layer <see cref="WalkableLayerName"/> (Task 7's
    /// figure drop accepts only these); the layer is created if missing.
    ///
    /// Roofs are grabbed with Meta Interaction SDK (Task 19): a <see cref="Grabbable"/> on the roof,
    /// plus the SDK's hand-grab template (HandGrabInteractable for hands and controller-driven hands,
    /// GrabInteractable for controller grip) and ray-grab template (RayInteractable for the
    /// controller ray), wired the way the SDK's Quick Actions grab wizards wire them. Tiny players
    /// can't grab roofs because Task 7 turns the giant interactors off while tiny.
    /// </summary>
    public static class BoardBuilder
    {
        public const string PrefabPath = "Assets/FinalProject/Prefabs/Board.prefab";
        public const string WalkableLayerName = "BoardWalkable";

        /// <summary>Board width on the table, in meters (design §5.1).</summary>
        public const float BoardSize = 0.6f;

        /// <summary>Board width in city meters (BoardSize x 45).</summary>
        public const float CitySize = 27f;

        /// <summary>
        /// VelNet scene network ids of the roofs are this plus the roof's index (100-107). VelNet needs
        /// a unique non-zero id per scene object, identical on every build; keep other scene objects
        /// out of this range.
        /// </summary>
        public const int FirstRoofSceneNetworkId = 100;

        const string k_MaterialFolder = "Assets/FinalProject/Materials/Board";
        // Meta Interaction SDK Quick Actions templates (com.meta.xr.sdk.interaction/Editor/QuickActions/Templates).
        const string k_HandGrabTemplateGuid = "6ee61821e0d5b094a8d732834b365b21"; // Template_HandGrabInteraction
        const string k_RayGrabTemplateGuid = "f1c9f92f4fa1883459a0dfa57e136262";  // Template_RayGrabInteraction

        // Layout, in city meters.
        const float k_Half = CitySize / 2f;  // 13.5: outer edge of the border wall
        const float k_Edge = 13f;            // inner edge of the border wall
        const float k_StreetInner = 2f;      // streets run from 2 to 5.5 out from the center lines
        const float k_StreetOuter = 5.5f;
        const float k_Pad = 0.15f;           // sidewalk (block) height above the street
        const float k_Wall = 0.25f;          // wall thickness
        const float k_DoorHeight = 2.6f;
        const float k_DoorWidth = 1.6f;
        const float k_TunnelHeight = 2.8f;
        const float k_TunnelWidth = 2.4f;
        const float k_ArcadeHeight = 3f;
        const float k_BorderHeight = 1f;
        const float k_BorderColliderHeight = 4f;

        enum Side { North, South, East, West }

        readonly struct Door
        {
            public readonly Side Side;
            public readonly float Center; // along the wall, in city meters
            public Door(Side side, float center) { Side = side; Center = center; }
        }

        sealed class Palette
        {
            public Material Asphalt, Sidewalk, Border, Roof, Chimney, Concrete, Stone, Water, CarYellow, CarBlue, Window;
            public Material[] Walls;
        }

        [MenuItem("Final Project/Rebuild Board Prefab")]
        static void BuildFromMenu() => Build();

        /// <summary>Builds (or replaces) the board prefab and returns it. The prefab keeps its GUID across rebuilds.</summary>
        public static GameObject Build()
        {
            var walkable = EnsurePhysicsLayer(WalkableLayerName);
            var palette = EnsurePalette();

            // Build in a preview scene so the open scene isn't touched or dirtied.
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = new GameObject("Board");
                SceneManager.MoveGameObjectToScene(root, preview);
                root.AddComponent<BoardVisibility>();

                var city = new GameObject("City").transform;
                city.SetParent(root.transform, false);
                city.localScale = Vector3.one * (BoardSize / CitySize);

                var writer = new Writer(city, palette, walkable);
                writer.BuildCity();

                EnsureFolder(System.IO.Path.GetDirectoryName(PrefabPath).Replace('\\', '/'));
                var prefab = PrefabUtility.SaveAsPrefabAsset(root, PrefabPath, out var saved);
                if (!saved)
                {
                    Debug.LogError($"[BoardBuilder] Couldn't save {PrefabPath}.");
                    return null;
                }
                Debug.Log($"[BoardBuilder] Built {PrefabPath}: {writer.Buildings} buildings, {writer.Roofs} liftable roofs, " +
                          $"{writer.Tunnels} tunnels, {writer.Arcades} arcades.");
                return prefab;
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }

        // ---------------------------------------------------------------------------------------
        // City layout
        // ---------------------------------------------------------------------------------------

        sealed class Writer
        {
            readonly Transform m_City;
            readonly Palette m_P;
            readonly int m_Walkable;
            readonly GameObject m_HandGrabTemplate;
            readonly GameObject m_RayGrabTemplate;

            public int Buildings, Roofs, Tunnels, Arcades;

            public Writer(Transform city, Palette palette, int walkableLayer)
            {
                m_City = city;
                m_P = palette;
                m_Walkable = walkableLayer;
                m_HandGrabTemplate = LoadTemplate(k_HandGrabTemplateGuid);
                m_RayGrabTemplate = LoadTemplate(k_RayGrabTemplateGuid);
            }

            static GameObject LoadTemplate(string guid)
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var template = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (template == null)
                    Debug.LogError($"[BoardBuilder] Meta Interaction SDK template {guid} not found; roofs won't be grabbable. Is com.meta.xr.sdk.interaction installed?");
                return template;
            }

            public void BuildCity()
            {
                BuildGround();
                BuildHouses();
                BuildTunnelBlocks();
                BuildArcadeBlocks();
                BuildProps();
                BuildBorder();
            }

            void BuildGround()
            {
                var ground = Group(m_City, "Ground");
                // Street level is y = 0 (the anchor origin sits on the table surface).
                Box(ground, "Streets", new Vector3(-k_Half, -0.5f, -k_Half), new Vector3(k_Half, 0f, k_Half), m_P.Asphalt, m_Walkable);

                // Sidewalk pads, one per block.
                float[] lo = { -k_Edge, -k_StreetInner, k_StreetOuter };
                float[] hi = { -k_StreetOuter, k_StreetInner, k_Edge };
                for (var ix = 0; ix < 3; ix++)
                for (var iz = 0; iz < 3; iz++)
                    Box(ground, $"Block {ix},{iz}", new Vector3(lo[ix], 0f, lo[iz]), new Vector3(hi[ix], k_Pad, hi[iz]), m_P.Sidewalk, m_Walkable);
            }

            void BuildHouses()
            {
                var houses = Group(m_City, "Houses");
                float[] heights = { 3.6f, 4.2f, 3.8f, 4.4f, 3.5f, 4.0f, 4.3f, 3.7f };
                var n = 0;
                foreach (var (sx, sz) in new[] { (1, 1), (-1, 1), (-1, -1), (1, -1) })
                {
                    // Corner block: x from 5.5 to 13 (mirrored by sx), same for z.
                    float z0 = sz > 0 ? k_StreetOuter : -k_Edge, z1 = sz > 0 ? k_Edge : -k_StreetOuter;
                    float innerX0 = sx > 0 ? k_StreetOuter : -8.75f, innerX1 = sx > 0 ? 8.75f : -k_StreetOuter;
                    float outerX0 = sx > 0 ? 9.75f : -k_Edge, outerX1 = sx > 0 ? k_Edge : -9.75f; // 1 m alley between
                    var towardCenterX = sx > 0 ? Side.West : Side.East;  // the north-south street, or the alley
                    var towardCenterZ = sz > 0 ? Side.South : Side.North; // the east-west street

                    // Inner house: doors onto both streets, so it has two ways in and out.
                    House(houses, $"House {++n}", innerX0, z0, innerX1, z1, heights[n - 1], m_P.Walls[(n - 1) % m_P.Walls.Length],
                        new Door(towardCenterX, (z0 + z1) / 2f), new Door(towardCenterZ, (innerX0 + innerX1) / 2f));
                    // Outer house: a door onto the street and a back door into the alley.
                    House(houses, $"House {++n}", outerX0, z0, outerX1, z1, heights[n - 1], m_P.Walls[(n - 1) % m_P.Walls.Length],
                        new Door(towardCenterZ, (outerX0 + outerX1) / 2f), new Door(towardCenterX, sz * 11f));
                }
            }

            void BuildTunnelBlocks()
            {
                var group = Group(m_City, "Tunnels");
                TunnelBlock(group, "Tunnel Block North", 1, 7f, m_P.Concrete);
                TunnelBlock(group, "Tunnel Block South", -1, 6f, m_P.Stone);
            }

            void BuildArcadeBlocks()
            {
                var group = Group(m_City, "Arcades");
                ArcadeBlock(group, "Arcade Block East", 1, 1, 8f, m_P.Stone);
                ArcadeBlock(group, "Arcade Block West", -1, -1, 9f, m_P.Concrete);
            }

            void BuildProps()
            {
                var props = Group(m_City, "Props");

                // Parked cars: cover on the open streets, parked against the curb.
                Car(props, "Car 1", 4.4f, -9f, true, m_P.CarYellow);
                Car(props, "Car 2", -4.4f, 8.5f, true, m_P.CarBlue);
                Car(props, "Car 3", -9.5f, 4.4f, false, m_P.CarBlue);
                Car(props, "Car 4", 9.5f, -4.4f, false, m_P.CarYellow);

                // Fountain in the center plaza.
                var fountain = Group(props, "Fountain");
                Cylinder(fountain, "Basin", new Vector3(0f, k_Pad + 0.3f, 0f), new Vector3(2.2f, 0.3f, 2.2f), m_P.Concrete, true);
                Cylinder(fountain, "Water", new Vector3(0f, k_Pad + 0.61f, 0f), new Vector3(1.9f, 0.01f, 1.9f), m_P.Water, false);
                Cylinder(fountain, "Pillar", new Vector3(0f, k_Pad + 0.9f, 0f), new Vector3(0.4f, 0.9f, 0.4f), m_P.Concrete, true);
            }

            void BuildBorder()
            {
                var border = Group(m_City, "Border");
                BorderWall(border, "Border N", new Vector3(-k_Half, 0f, k_Edge), new Vector3(k_Half, k_BorderHeight, k_Half));
                BorderWall(border, "Border S", new Vector3(-k_Half, 0f, -k_Half), new Vector3(k_Half, k_BorderHeight, -k_Edge));
                BorderWall(border, "Border E", new Vector3(k_Edge, 0f, -k_Edge), new Vector3(k_Half, k_BorderHeight, k_Edge));
                BorderWall(border, "Border W", new Vector3(-k_Half, 0f, -k_Edge), new Vector3(-k_Edge, k_BorderHeight, k_Edge));
            }

            // ---- Pieces ----

            /// <summary>A hollow one-room building with door openings and a liftable roof.</summary>
            void House(Transform group, string name, float x0, float z0, float x1, float z1, float wallHeight, Material wall, params Door[] doors)
            {
                var house = Group(group, name);
                float y0 = k_Pad, y1 = k_Pad + wallHeight, t = k_Wall;
                // North and south walls run the full width; east and west fit between them.
                Wall(house, "Wall N", true, z1 - t, z1, x0, x1, y0, y1, wall, doors, Side.North);
                Wall(house, "Wall S", true, z0, z0 + t, x0, x1, y0, y1, wall, doors, Side.South);
                Wall(house, "Wall E", false, x1 - t, x1, z0 + t, z1 - t, y0, y1, wall, doors, Side.East);
                Wall(house, "Wall W", false, x0, x0 + t, z0 + t, z1 - t, y0, y1, wall, doors, Side.West);
                Roof(house, (x0 + x1) / 2f, (z0 + z1) / 2f, x1 - x0, z1 - z0, y1);
                Buildings++;
            }

            /// <summary>
            /// One wall from a0 to a1 along its length (x if alongX, else z), f0 to f1 across its
            /// thickness, with a gap and a lintel for each door on this side.
            /// </summary>
            void Wall(Transform parent, string name, bool alongX, float f0, float f1, float a0, float a1,
                float y0, float y1, Material material, IEnumerable<Door> doors, Side side)
            {
                const float halfDoor = k_DoorWidth / 2f;
                const float minPier = 0.2f; // keep a bit of wall beside every doorway
                var gaps = doors
                    .Where(d => d.Side == side)
                    .Select(d => Mathf.Clamp(d.Center, a0 + halfDoor + minPier, a1 - halfDoor - minPier))
                    .OrderBy(c => c)
                    .Select(c => (start: c - halfDoor, end: c + halfDoor))
                    .ToList();

                var piece = 0;
                var cursor = a0;
                foreach (var (start, end) in gaps)
                {
                    if (start > cursor + 0.01f)
                        Segment(cursor, start, y0, y1);
                    if (y1 > y0 + k_DoorHeight + 0.01f)
                        Segment(start, end, y0 + k_DoorHeight, y1); // lintel over the doorway
                    cursor = end;
                }
                if (a1 > cursor + 0.01f)
                    Segment(cursor, a1, y0, y1);

                void Segment(float s0, float s1, float h0, float h1)
                {
                    var min = alongX ? new Vector3(s0, h0, f0) : new Vector3(f0, h0, s0);
                    var max = alongX ? new Vector3(s1, h1, f1) : new Vector3(f1, h1, s1);
                    Box(parent, $"{name} {++piece}", min, max, material);
                }
            }

            /// <summary>
            /// A grabbable roof whose origin is the middle of its underside, so its rest pose is simply
            /// "on top of the walls". The Rigidbody is kinematic: it only moves when held or returning.
            /// </summary>
            void Roof(Transform house, float cx, float cz, float width, float depth, float y)
            {
                const float overhang = 0.2f;
                const float thickness = 0.4f;
                var roof = new GameObject("Roof (liftable)");
                roof.transform.SetParent(house, false);
                roof.transform.localPosition = new Vector3(cx, y, cz);

                float hx = width / 2f + overhang, hz = depth / 2f + overhang;
                var slab = Box(roof.transform, "Slab", new Vector3(-hx, 0f, -hz), new Vector3(hx, thickness, hz), m_P.Roof);
                // A chimney gives giants something obvious to pinch and shows the roof is a separate piece.
                var chimney = new Vector3(width * 0.25f, thickness, depth * 0.25f);
                Box(roof.transform, "Chimney", chimney + new Vector3(-0.3f, 0f, -0.3f), chimney + new Vector3(0.3f, 1f, 0.3f), m_P.Chimney);

                AddRoofGrab(roof, slab.GetComponent<Collider>());
                AddRoofNetworking(roof, Roofs);
                Roofs++;
            }

            /// <summary>A tall block with a tunnel running east-west through its middle.</summary>
            void TunnelBlock(Transform group, string name, int sz, float height, Material material)
            {
                var block = Group(group, name);
                float z0 = sz > 0 ? k_StreetOuter : -k_Edge, z1 = sz > 0 ? k_Edge : -k_StreetOuter;
                float center = (z0 + z1) / 2f, half = k_TunnelWidth / 2f;
                float x0 = -k_StreetInner, x1 = k_StreetInner, y0 = k_Pad, y1 = k_Pad + height;
                Box(block, "South Part", new Vector3(x0, y0, z0), new Vector3(x1, y1, center - half), material);
                Box(block, "North Part", new Vector3(x0, y0, center + half), new Vector3(x1, y1, z1), material);
                Box(block, "Over Tunnel", new Vector3(x0, y0 + k_TunnelHeight, center - half), new Vector3(x1, y1, center + half), material);
                Buildings++;
                Tunnels++;
            }

            /// <summary>
            /// A building filling an east or west block, with a covered walkway (upper floors on
            /// columns) along its north (sz = 1) or south (sz = -1) street.
            /// </summary>
            void ArcadeBlock(Transform group, string name, int sx, int sz, float height, Material material)
            {
                var block = Group(group, name);
                float x0 = sx > 0 ? k_StreetOuter : -k_Edge, x1 = sx > 0 ? k_Edge : -k_StreetOuter;
                float y0 = k_Pad, y1 = k_Pad + height;
                // Arcade strip: z 0..2 on the north side, or -2..0 on the south side.
                float arcadeZ0 = sz > 0 ? 0f : -k_StreetInner, arcadeZ1 = sz > 0 ? k_StreetInner : 0f;
                float bodyZ0 = sz > 0 ? -k_StreetInner : 0f, bodyZ1 = sz > 0 ? 0f : k_StreetInner;

                Box(block, "Building", new Vector3(x0, y0, bodyZ0), new Vector3(x1, y1, bodyZ1), material);
                Box(block, "Over Arcade", new Vector3(x0, y0 + k_ArcadeHeight, arcadeZ0), new Vector3(x1, y1, arcadeZ1), material);

                // Columns along the street edge. Gaps between them are 1.55-1.9 city meters.
                float columnZ0 = sz > 0 ? k_StreetInner - 0.5f : -k_StreetInner, columnZ1 = columnZ0 + 0.5f;
                float[] columnX = { 5.85f, 8.2f, 10.6f, 12.65f };
                for (var i = 0; i < columnX.Length; i++)
                {
                    var cx = sx * columnX[i];
                    Box(block, $"Column {i + 1}", new Vector3(cx - 0.25f, y0, columnZ0), new Vector3(cx + 0.25f, y0 + k_ArcadeHeight, columnZ1), material);
                }
                Buildings++;
                Arcades++;
            }

            void Car(Transform group, string name, float cx, float cz, bool alongZ, Material paint)
            {
                var car = Group(group, name);
                Vector3 Size(float width, float length) => alongZ ? new Vector3(width, 0f, length) : new Vector3(length, 0f, width);
                var c = new Vector3(cx, 0f, cz);
                var body = Size(1.8f, 4.2f) / 2f;
                var cabin = Size(1.6f, 2.2f) / 2f;
                Box(car, "Body", c - body + new Vector3(0f, 0.1f, 0f), c + body + new Vector3(0f, 1f, 0f), paint);
                Box(car, "Cabin", c - cabin + new Vector3(0f, 1f, 0f), c + cabin + new Vector3(0f, 1.7f, 0f), m_P.Window);
            }

            void BorderWall(Transform group, string name, Vector3 min, Vector3 max)
            {
                var wall = Box(group, name, min, max, m_P.Border);
                // Visible wall is 1 m; its collider reaches 4 m so tiny players can't climb or jump off the board.
                var collider = wall.GetComponent<BoxCollider>();
                var height = max.y - min.y;
                collider.size = new Vector3(1f, k_BorderColliderHeight / height, 1f);
                collider.center = new Vector3(0f, (k_BorderColliderHeight / height - 1f) / 2f, 0f);
            }

            // ---- Primitives ----

            static Transform Group(Transform parent, string name)
            {
                var t = new GameObject(name).transform;
                t.SetParent(parent, false);
                return t;
            }

            /// <summary>
            /// Makes a roof grabbable with Meta Interaction SDK. The roof keeps a kinematic Rigidbody (it
            /// never falls or gets pushed); the Grabbable moves its transform directly every frame while
            /// held, and LiftableRoof glides it home on release.
            /// </summary>
            void AddRoofGrab(GameObject roof, Collider rayCollider)
            {
                var body = roof.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;

                var grabbable = roof.AddComponent<Grabbable>();
                grabbable.InjectOptionalThrowWhenUnselected(false);
                roof.AddComponent<LiftableRoof>();

                if (m_HandGrabTemplate != null)
                {
                    // Hands and controller-driven hands (HandGrabInteractable), controller grip (GrabInteractable).
                    var handGrab = InstantiateTemplate(m_HandGrabTemplate, roof.transform, "HandGrabInteraction");
                    var handInteractable = handGrab.GetComponent<HandGrabInteractable>();
                    handInteractable.InjectRigidbody(body);
                    handInteractable.InjectSupportedGrabTypes(GrabTypeFlags.Pinch | GrabTypeFlags.Palm);
                    handInteractable.InjectOptionalPointableElement(grabbable);
                    var grabInteractable = handGrab.GetComponent<GrabInteractable>();
                    grabInteractable.InjectRigidbody(body);
                    grabInteractable.InjectOptionalPointableElement(grabbable);
                }

                if (m_RayGrabTemplate != null && rayCollider != null)
                {
                    // Controller ray (bare hands have their ray turned off, design §5.4).
                    var rayGrab = InstantiateTemplate(m_RayGrabTemplate, roof.transform, "RayGrabInteraction");
                    var surface = rayGrab.AddComponent<ColliderSurface>();
                    surface.InjectCollider(rayCollider);
                    var rayInteractable = rayGrab.GetComponent<RayInteractable>();
                    rayInteractable.InjectOptionalPointableElement(grabbable);
                    rayInteractable.InjectSurface(surface);
                }
            }

            /// <summary>
            /// Networking (Task 5 Part B): each roof is a VelNet scene object, found by VelNet when the scene
            /// loads (isSceneObject) and owned by the master client until someone grabs it. The board root
            /// is not a NetworkObject, so network objects never nest.
            /// </summary>
            static void AddRoofNetworking(GameObject roof, int index)
            {
                var sync = roof.AddComponent<BoardPieceSync>();
                var networkObject = roof.AddComponent<NetworkObject>();
                networkObject.isSceneObject = true;
                networkObject.sceneNetworkId = FirstRoofSceneNetworkId + index;
                networkObject.syncedComponents = new List<NetworkComponent> { sync };
                sync.networkObject = networkObject;
            }

            /// <summary>A plain (unlinked) copy of an SDK template, so the board prefab doesn't nest package prefabs.</summary>
            static GameObject InstantiateTemplate(GameObject template, Transform parent, string name)
            {
                var go = Object.Instantiate(template, parent, false);
                go.name = name;
                go.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                go.transform.localScale = Vector3.one;
                return go;
            }

            static GameObject Box(Transform parent, string name, Vector3 min, Vector3 max, Material material, int layer = 0)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = name;
                go.layer = layer;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = (min + max) / 2f;
                go.transform.localScale = max - min;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                return go;
            }

            /// <summary>Unity cylinder (2 tall, 1 wide before scaling) with a mesh collider instead of its capsule.</summary>
            static void Cylinder(Transform parent, string name, Vector3 center, Vector3 scale, Material material, bool collide)
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                go.name = name;
                go.transform.SetParent(parent, false);
                go.transform.localPosition = center;
                go.transform.localScale = scale;
                go.GetComponent<MeshRenderer>().sharedMaterial = material;
                Object.DestroyImmediate(go.GetComponent<Collider>());
                if (collide)
                    go.AddComponent<MeshCollider>().sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            }
        }

        // ---------------------------------------------------------------------------------------
        // Assets and project settings
        // ---------------------------------------------------------------------------------------

        static Palette EnsurePalette()
        {
            return new Palette
            {
                Asphalt = EnsureMaterial("Asphalt", new Color(0.23f, 0.24f, 0.26f)),
                Sidewalk = EnsureMaterial("Sidewalk", new Color(0.66f, 0.65f, 0.62f)),
                Border = EnsureMaterial("Border", new Color(0.36f, 0.30f, 0.25f)),
                Roof = EnsureMaterial("Roof", new Color(0.82f, 0.28f, 0.20f)),
                Chimney = EnsureMaterial("Chimney", new Color(0.45f, 0.20f, 0.16f)),
                Concrete = EnsureMaterial("Concrete", new Color(0.60f, 0.60f, 0.64f)),
                Stone = EnsureMaterial("Stone", new Color(0.50f, 0.47f, 0.52f)),
                Water = EnsureMaterial("Water", new Color(0.30f, 0.58f, 0.85f)),
                CarYellow = EnsureMaterial("CarYellow", new Color(0.95f, 0.78f, 0.15f)),
                CarBlue = EnsureMaterial("CarBlue", new Color(0.20f, 0.42f, 0.85f)),
                Window = EnsureMaterial("Window", new Color(0.18f, 0.22f, 0.28f)),
                Walls = new[]
                {
                    EnsureMaterial("WallCream", new Color(0.94f, 0.88f, 0.74f)),
                    EnsureMaterial("WallSky", new Color(0.62f, 0.78f, 0.92f)),
                    EnsureMaterial("WallSage", new Color(0.66f, 0.80f, 0.62f)),
                    EnsureMaterial("WallPeach", new Color(0.96f, 0.72f, 0.60f)),
                },
            };
        }

        /// <summary>Creates a URP Lit material, or updates its color if it exists (so colors stay in code).</summary>
        static Material EnsureMaterial(string name, Color color)
        {
            EnsureFolder(k_MaterialFolder);
            var path = $"{k_MaterialFolder}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (shader == null)
                {
                    Debug.LogError("[BoardBuilder] URP Lit shader not found.");
                    return null;
                }
                material = new Material(shader) { name = name };
                AssetDatabase.CreateAsset(material, path);
            }
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Smoothness", 0.15f);
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        static void EnsureFolder(string folder)
        {
            if (AssetDatabase.IsValidFolder(folder))
                return;
            var parent = System.IO.Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(folder));
        }

        /// <summary>Returns the index of a physics layer, adding it to the first free user slot if missing.</summary>
        public static int EnsurePhysicsLayer(string name)
        {
            var existing = LayerMask.NameToLayer(name);
            if (existing >= 0)
                return existing;
            var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
            var layers = tagManager.FindProperty("layers");
            for (var i = 8; i < layers.arraySize; i++)
            {
                var layer = layers.GetArrayElementAtIndex(i);
                if (!string.IsNullOrEmpty(layer.stringValue))
                    continue;
                layer.stringValue = name;
                tagManager.ApplyModifiedPropertiesWithoutUndo();
                Debug.Log($"[BoardBuilder] Added physics layer '{name}' at index {i}.");
                return i;
            }
            Debug.LogError($"[BoardBuilder] No free physics layer for '{name}'. Using Default.");
            return 0;
        }
    }
}
