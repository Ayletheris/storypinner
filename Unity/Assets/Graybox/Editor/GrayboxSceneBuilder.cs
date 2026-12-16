using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Storypinner.EditorTools
{
    // builds the graybox scenes from what Blender/graybox.py exports:
    //   Graybox.unity - Graybox.fbx, the room with everything in one model
    //   Room.unity    - RoomShell.fbx + one copy from Models/ for every object in layout.json
    // run it from the Storypinner menu or from the command line with -executeMethod
    public static class GrayboxSceneBuilder
    {
        const string FbxPath = "Assets/Graybox/Graybox.fbx";
        const string ShellPath = "Assets/Graybox/RoomShell.fbx";
        const string LayoutPath = "Assets/Graybox/layout.json";
        const string ScenePath = "Assets/Scenes/Graybox.unity";
        const string RoomScenePath = "Assets/Scenes/Room.unity";
        const string MaterialDir = "Assets/Graybox/Materials";
        const string ModelDir = "Assets/Graybox/Models";
        const string VolumePath = "Assets/Graybox/NightVolume.asset";
        const string FogTexturePath = "Assets/Graybox/FogPuff.asset";
        const string DustMaterialPath = "Assets/Graybox/MoonDust.mat";
        const string VolumetricMaterialPath = "Assets/Graybox/Rendering/VolumetricFog.mat";
        const string VolumetricShaderName = "Hidden/Storypinner/VolumetricFog";
        // leftovers from the old particle / mesh fog (deleted on build)
        static readonly string[] StaleFogAssets =
            { "Assets/Graybox/CornerFog.mat", "Assets/Graybox/MoonShaft.mat", "Assets/Graybox/MoonShaft.asset" };
        const string RigPrefabPath = "Assets/Samples/XR Interaction Toolkit/3.6.1/Starter Assets/Prefabs/XR Origin (XR Rig).prefab";
        // the hands rig (xri Hands Interaction Demo, imported by HandsSetup). if its missing we use the controller one
        const string HandsRigPrefabPath = "Assets/Samples/XR Interaction Toolkit/3.6.1/Hands Interaction Demo/Prefabs/XR Origin Hands (XR Rig).prefab";
        const string SimulatorPrefabPath = "Assets/Samples/XR Interaction Toolkit/3.6.1/XR Device Simulator/XR Device Simulator.prefab";
        const float EyeHeight = 1.6f;
        const string CardMaterialPath = "Assets/Graybox/Cards/Card.mat";
        const string CardShaderName = "Storypinner/Card";
        const string OverlayMaterialPath = "Assets/Graybox/Intro/Overlay.mat";
        const string OverlayShaderName = "Storypinner/Overlay";
        static readonly string[] Grabbable = { "Card_Text", "Card_Ghost", "Card_Image", "FileCard", "Book", "TagBubble", "PlusButton" };

        [MenuItem("Storypinner/Build Graybox Scene")]
        public static void Build()
        {
            RemapAll();
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
            if (model == null)
            {
                Debug.LogError($"Lipseste {FbxPath}; ruleaza intai Blender/graybox.py");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var room = (GameObject)PrefabUtility.InstantiatePrefab(model, scene);
            room.name = "Graybox";
            AddColliders(room);
            AddLightsAndCamera(room);

            EditorSceneManager.SaveScene(scene, ScenePath);
            AddToBuildSettings(ScenePath);
            Debug.Log($"Graybox scene saved to {ScenePath}");
        }

        [MenuItem("Storypinner/Build Room Scene")]
        public static void BuildRoom()
        {
            RemapAll();
            var shell = AssetDatabase.LoadAssetAtPath<GameObject>(ShellPath);
            var json = AssetDatabase.LoadAssetAtPath<TextAsset>(LayoutPath);
            if (shell == null || json == null)
            {
                Debug.LogError($"Lipseste {ShellPath} sau {LayoutPath}; ruleaza intai Blender/graybox.py");
                return;
            }

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Room");
            var walls = (GameObject)PrefabUtility.InstantiatePrefab(shell, scene);
            walls.name = "Shell";
            walls.transform.SetParent(root.transform, false);
            AddColliders(walls);

            var objects = new GameObject("Objects").transform;
            objects.SetParent(root.transform, false);
            foreach (var item in JsonUtility.FromJson<Layout>(json.text).items)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{ModelDir}/{item.model}.fbx");
                if (prefab == null)
                {
                    Debug.LogWarning($"Lipseste modelul {item.model} pentru {item.name}");
                    continue;
                }
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                go.name = item.name;
                go.transform.SetParent(objects, false);
                // blender is z-up and right handed, the fbx lands in unity as (x, y, z) -> (-x, z, -y)
                // blender local z becomes "up" in unity and -y becomes "forward"
                go.transform.SetPositionAndRotation(
                    ToUnity(item.position),
                    Quaternion.LookRotation(-ToUnity(item.axisY), ToUnity(item.axisZ)));
                go.transform.localScale = new Vector3(item.scale[0], item.scale[2], item.scale[1]);
                AddColliders(go);
                if (System.Array.IndexOf(Grabbable, item.model) >= 0)
                    MakeGrabbable(go);
            }
            AddLightsAndCamera(root);

            EditorSceneManager.SaveScene(scene, RoomScenePath);
            AddToBuildSettings(RoomScenePath);
            Debug.Log($"Room scene saved to {RoomScenePath}");
        }

        // to start the editor right in the scene: Unity.exe -projectPath ... -executeMethod ...OpenRoom
        public static void OpenRoom() => EditorSceneManager.OpenScene(RoomScenePath);

        [System.Serializable]
        class Layout
        {
            public LayoutItem[] items;
        }

        [System.Serializable]
        class LayoutItem
        {
            public string name;
            public string model;
            public float[] position;
            public float[] axisY;
            public float[] axisZ;
            public float[] scale;
        }

        static Vector3 ToUnity(float[] v) => new Vector3(-v[0], v[2], -v[1]);

        // the fbx doesnt bring colors into urp, so every blender material gets mapped on the importer
        // to a urp lit material with the same color, for the room and for every model in Models/
        static void RemapAll()
        {
            RemapMaterials(FbxPath);
            RemapMaterials(ShellPath);
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { ModelDir }))
                RemapMaterials(AssetDatabase.GUIDToAssetPath(guid));
        }

        // colliders on everything so hands and cards have something to hit
        static void AddColliders(GameObject root)
        {
            foreach (var mf in root.GetComponentsInChildren<MeshFilter>())
                mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;
        }

        // night mode: cold moonlight through the window, dark blue ambient, blue fog,
        // a warm desk lamp, a weak cyan light on the scene chain wall,
        // plus bloom so the strings, cards, moon and fairy lights glow
        static readonly Color NightFog = new Color(0.015f, 0.022f, 0.06f);

        static void AddLightsAndCamera(GameObject room)
        {
            // sky, moon and stars are outside, they must not block the moonlight
            foreach (var r in room.GetComponentsInChildren<Renderer>())
                if (r.name.StartsWith("Sky_"))
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    foreach (var c in r.GetComponents<Collider>())
                        Object.DestroyImmediate(c);
                }

            var moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.66f, 1f);
            moon.intensity = 1.2f;
            moon.shadows = LightShadows.Soft;
            // from behind the window (north, up) towards the rug, so a rectangle of light lands on the floor
            var rug = Center(room, "Rug");
            var window = Center(room, "Window_Frame");
            // the beam hits the floor between window and rug, not on the player
            var hit = Vector3.Lerp(new Vector3(window.x, rug.y, window.z), rug, 0.5f);
            moon.transform.rotation = Quaternion.LookRotation((hit - (window + Vector3.up * 1.1f)).normalized);

            AddPoint("Desk Lamp", Center(room, "DeskLamp_Bulb"), new Color(1f, 0.72f, 0.45f), 2.5f, 3.5f, false); // point light shadows = 6 extra renders, too expensive on quest
            // weak cold light from the led strips under the ceiling, in two spots

            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            // almost black ambient, light only comes from the window and the lamp
            RenderSettings.ambientSkyColor = new Color(0.025f, 0.03f, 0.07f);
            RenderSettings.ambientEquatorColor = new Color(0.015f, 0.02f, 0.045f);
            RenderSettings.ambientGroundColor = new Color(0.005f, 0.007f, 0.015f);
            // normal distance fog is off, the volumetric shader does it in 3d
            RenderSettings.fog = false;
            RenderSettings.sun = moon;
            AddNightVolume();
            AddVolumetricFog(room);
            AddMoonDust(room, moon.transform.forward);

            // the vr rig like in the lab (xri starter assets + device simulator), on PlayerStart,
            // facing the window. without the samples its just a camera at 1.6 m
            var start = Center(room, "PlayerStart");
            var target = Center(room, "Window_Frame");
            var floor = new Vector3(start.x, 0f, start.z);
            var facing = Quaternion.LookRotation(new Vector3(target.x - start.x, 0f, target.z - start.z));
            AddSpawnIntro(floor, target);
            new GameObject("Quest Perf").AddComponent<Storypinner.QuestPerf>();
            new GameObject("Simulator Switch").AddComponent<Storypinner.SimulatorSwitch>();
            AddCardBurst();
            var rigPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(HandsRigPrefabPath)
                ?? AssetDatabase.LoadAssetAtPath<GameObject>(RigPrefabPath);
            if (rigPrefab != null)
            {
                var rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
                rig.transform.SetPositionAndRotation(floor, facing);
                foreach (var c in rig.GetComponentsInChildren<Camera>())
                    SetupCamera(c);
                HandsOnly(rig);
                var sim = AssetDatabase.LoadAssetAtPath<GameObject>(SimulatorPrefabPath);
                if (sim != null)
                    PrefabUtility.InstantiatePrefab(sim);
                return;
            }
            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.gameObject.AddComponent<AudioListener>();
            SetupCamera(cam);
            cam.transform.SetPositionAndRotation(floor + Vector3.up * EyeHeight, facing);
        }

        // the black start screen ("Nod to load in"), see Intro/SpawnIntro.cs
        static void AddSpawnIntro(Vector3 spawn, Vector3 look)
        {
            var shader = Shader.Find(OverlayShaderName);
            if (shader == null)
            {
                Debug.LogWarning($"Nu gasesc shader-ul {OverlayShaderName}, fara intro");
                return;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(OverlayMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, OverlayMaterialPath);
            }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            var intro = new GameObject("Spawn Intro").AddComponent<Storypinner.SpawnIntro>();
            intro.overlay = mat;
            intro.spawnPoint = spawn;
            intro.lookPoint = look;
        }

        // hands only: the rig controllers are turned off and removed from XRInputModalityManager
        // so it doesnt turn them back on when you pick them up
        static void HandsOnly(GameObject rig)
        {
            var modality = rig.GetComponentInChildren<UnityEngine.XR.Interaction.Toolkit.Inputs.XRInputModalityManager>(true);
            if (modality == null)
                return;
            foreach (var controller in new[] { modality.leftController, modality.rightController })
                if (controller != null)
                    controller.SetActive(false);
            modality.leftController = null;
            modality.rightController = null;
        }

        // the cards that come out when you clap, see Cards/CardBurst.cs
        static void AddCardBurst()
        {
            var shader = Shader.Find(CardShaderName);
            if (shader == null)
            {
                Debug.LogWarning($"Nu gasesc shader-ul {CardShaderName}, fara carduri");
                return;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(CardMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, CardMaterialPath);
            }
            mat.shader = shader;
            EditorUtility.SetDirty(mat);
            var burst = new GameObject("Card Burst").AddComponent<Storypinner.CardBurst>();
            burst.cardMaterial = mat;
            burst.labelMaterial = AssetDatabase.LoadAssetAtPath<Material>(OverlayMaterialPath);
            var ray = new GameObject("Pinch Ray").AddComponent<Storypinner.PinchRay>();
            ray.dotMaterial = mat;
            var lineShader = Shader.Find("Storypinner/Line");
            if (lineShader != null)
            {
                const string linePath = "Assets/Graybox/Cards/Line.mat";
                var lineMat = AssetDatabase.LoadAssetAtPath<Material>(linePath);
                if (lineMat == null)
                {
                    lineMat = new Material(lineShader);
                    AssetDatabase.CreateAsset(lineMat, linePath);
                }
                lineMat.shader = lineShader;
                EditorUtility.SetDirty(lineMat);
                ray.lineMaterial = lineMat;
            }
            var bar = new GameObject("Hand Bar").AddComponent<Storypinner.HandBar>();
            bar.burst = burst;
            bar.material = mat;
            var boards = new GameObject("Board Panel").AddComponent<Storypinner.BoardPanel>();
            var details = new GameObject("Card Details").AddComponent<Storypinner.CardDetails>();
            details.burst = burst;
            details.material = mat;
            details.textMaterial = burst.labelMaterial;
            burst.details = details;
            boards.burst = burst;
            boards.bar = bar;
            boards.material = mat;
            boards.textMaterial = burst.labelMaterial;

            // documents from the storypinner server (Server/), see Docs/DocCards.cs
            var docs = new GameObject("Doc Cards").AddComponent<Storypinner.DocCards>();
            docs.cardMaterial = mat;
            docs.lineMaterial = ray.lineMaterial;
            var textShader = Shader.Find("Storypinner/Text");
            if (textShader != null)
            {
                const string textPath = "Assets/Graybox/Docs/Text.mat";
                var textMat = AssetDatabase.LoadAssetAtPath<Material>(textPath);
                if (textMat == null)
                {
                    textMat = new Material(textShader);
                    AssetDatabase.CreateAsset(textMat, textPath);
                }
                textMat.shader = textShader;
                EditorUtility.SetDirty(textMat);
                docs.textMaterial = textMat;
            }
            bar.docs = docs;
            details.docs = docs; // the + on an image card suggests your files

            // reading a pdf / a long text in front of you, see Docs/BookReader.cs
            var book = new GameObject("Book Reader").AddComponent<Storypinner.BookReader>();
            book.docs = docs;
            book.material = mat;
            book.textMaterial = docs.textMaterial;
            docs.book = book;

            // the file explorer on your wrist, see Docs/FileExplorer.cs and Docs/WristMenu.cs
            var explorer = new GameObject("File Explorer").AddComponent<Storypinner.FileExplorer>();
            explorer.docs = docs;
            explorer.material = mat;
            explorer.textMaterial = docs.textMaterial;
            var wrist = new GameObject("Wrist Menu").AddComponent<Storypinner.WristMenu>();
            wrist.explorer = explorer;
            wrist.material = mat;
        }

        static void AddPoint(string name, Vector3 pos, Color color, float intensity, float range, bool shadows)
        {
            var l = new GameObject(name).AddComponent<Light>();
            l.type = LightType.Point;
            l.color = color;
            l.intensity = intensity;
            l.range = range;
            l.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            l.transform.position = pos;
        }

        static void SetupCamera(Camera c)
        {
            c.nearClipPlane = 0.02f;
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = NightFog;
            c.GetUniversalAdditionalCameraData().renderPostProcessing = true;
        }

        // global volume: bloom (for everything emissive), tonemapping and a weak blue vignette
        static void AddNightVolume()
        {
            if (AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumePath) != null)
                AssetDatabase.DeleteAsset(VolumePath);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumePath);
            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(0.9f);
            bloom.intensity.Override(1.5f);
            bloom.scatter.Override(0.65f);
            bloom.tint.Override(new Color(0.75f, 0.85f, 1f));
            profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
            var adj = profile.Add<ColorAdjustments>(true);
            adj.postExposure.Override(0.9f);
            adj.colorFilter.Override(new Color(0.88f, 0.93f, 1f));
            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.Override(0.35f);
            vignette.color.Override(new Color(0.02f, 0.03f, 0.1f));
            foreach (var comp in profile.components)
            {
                comp.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
                AssetDatabase.AddObjectToAsset(comp, profile);
            }
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var volume = new GameObject("Night Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;
        }

        // small objects can be grabbed and stay where you leave them (no gravity),
        // so for the scale test you can hold them and stick them on the wall
        static void MakeGrabbable(GameObject go)
        {
            foreach (var mc in go.GetComponentsInChildren<MeshCollider>())
            {
                mc.gameObject.AddComponent<BoxCollider>();
                Object.DestroyImmediate(mc);
            }
            var body = go.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            var grab = go.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
        }

        // same colors as Blender/graybox.py (COLORS, EMISSION), night mode
        static readonly Dictionary<string, Color> Colors = new Dictionary<string, Color>
        {
            { "Wall", new Color(0.05f, 0.07f, 0.15f) },
            { "Floor", new Color(0.03f, 0.04f, 0.09f) },
            { "Furniture", new Color(0.09f, 0.11f, 0.20f) },
            { "Wood", new Color(0.10f, 0.09f, 0.17f) },
            { "Fabric", new Color(0.08f, 0.09f, 0.26f) },
            { "Trim", new Color(0.14f, 0.18f, 0.32f) },
            { "Neon", new Color(0.20f, 0.42f, 1.00f) },
            { "Plant", new Color(0.08f, 0.24f, 0.26f) },
            { "Sky", new Color(0.03f, 0.06f, 0.18f) },
            { "Moon", new Color(0.85f, 0.90f, 1.00f) },
            { "Glow", new Color(1.00f, 0.74f, 0.45f) },
            { "Screen", new Color(0.22f, 0.42f, 0.85f) },
            { "Cover", new Color(0.20f, 0.32f, 0.56f) },
            { "Card", new Color(0.86f, 0.90f, 0.98f) },
            { "Accent", new Color(0.30f, 0.75f, 1.00f) },
            { "Ghost", new Color(0.55f, 0.70f, 1.00f, 0.4f) },
            { "UI", new Color(0.08f, 0.10f, 0.20f) },
            { "Marker", new Color(0.25f, 0.85f, 0.75f) },
        };

        // how much the material glows by itself (hdr, over the bloom threshold = it glows)
        static readonly Dictionary<string, float> Emission = new Dictionary<string, float>
        {
            { "Neon", 2.5f }, { "Sky", 0.6f }, { "Moon", 4f }, { "Glow", 4f }, { "Screen", 1.6f },
            { "Accent", 2.5f }, { "Ghost", 0.8f }, { "Card", 0.25f }, { "Marker", 0.6f },
        };

        static Material GetMaterial(string name)
        {
            name = name.Split(' ', '.')[0];
            var path = $"{MaterialDir}/{name}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                if (!AssetDatabase.IsValidFolder(MaterialDir))
                    AssetDatabase.CreateFolder("Assets/Graybox", "Materials");
                mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            var color = Colors.TryGetValue(name, out var c) ? c : Color.magenta;
            mat.SetColor("_BaseColor", color);
            mat.SetFloat("_Smoothness", 0.1f);
            if (Emission.TryGetValue(name, out var e))
            {
                mat.EnableKeyword("_EMISSION");
                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                mat.SetColor("_EmissionColor", new Color(color.r, color.g, color.b) * e);
            }
            else
            {
                mat.DisableKeyword("_EMISSION");
                mat.SetColor("_EmissionColor", Color.black);
            }
            if (color.a < 1f)
            {
                // ghost cards (suggested paths) are half transparent
                mat.SetFloat("_Surface", 1f);
                mat.SetFloat("_Blend", 0f);
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                mat.SetInt("_ZWrite", 0);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void RemapMaterials(string path)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null)
                return;
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            if (AssetImporter.GetAtPath(path) is not ModelImporter importer)
                return;
            var used = new HashSet<string>();
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is Renderer r)
                    foreach (var m in r.sharedMaterials)
                        if (m != null)
                            used.Add(m.name);
            foreach (var name in used)
                importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), GetMaterial(name));
            importer.SaveAndReimport();
        }

        // volumetric fog: a shader (Rendering/VolumetricFog.shader) that for every pixel
        // walks through the room step by step and adds up fog + light. moon rays come from the shadow map,
        // so the window frame cuts them and they look right from any angle. the shader is drawn by a renderer
        // feature (VolumetricFogFeature) added to every urp renderer in the project
        static void AddVolumetricFog(GameObject room)
        {
            foreach (var path in StaleFogAssets)
                if (AssetDatabase.LoadMainAssetAtPath(path) != null)
                    AssetDatabase.DeleteAsset(path);

            var floor = FindBounds(room, "Floor");
            if (floor.size == Vector3.zero)
            {
                Debug.LogWarning("Nu am gasit Floor pentru ceata volumetrica");
                return;
            }
            var shader = Shader.Find(VolumetricShaderName);
            if (shader == null)
            {
                Debug.LogWarning($"Nu gasesc shader-ul {VolumetricShaderName}");
                return;
            }
            var mat = AssetDatabase.LoadAssetAtPath<Material>(VolumetricMaterialPath);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, VolumetricMaterialPath);
            }
            mat.shader = shader;

            var ceiling = FindBounds(room, "Ceiling");
            float roomHeight = ceiling.size != Vector3.zero ? ceiling.min.y - floor.max.y : 4.5f; // ROOM_H from graybox.py
            var wallsMin = new Vector3(floor.min.x, floor.max.y, floor.min.z);
            var wallsMax = new Vector3(floor.max.x, floor.max.y + roomHeight, floor.max.z);
            mat.SetVector("_RoomMin", wallsMin);
            mat.SetVector("_RoomMax", wallsMax);
            // rgb = weak blue light the fog has everywhere, a = base density (per meter)
            mat.SetVector("_FogColor", new Vector4(0.007f, 0.012f, 0.04f, 0.035f));
            // corners: how thick the fog is there and how far it reaches. near the floor: density and height
            mat.SetVector("_CornerParams", new Vector4(0f, 6f, 0.3f, 0.6f)); // no corner fog, it looked like diagonal walls
            // moon: strength, how much it scatters forward (the beam glows when you look at the window),
            // extinction, max march distance
            mat.SetVector("_MoonParams", new Vector4(4.5f, 0.6f, 1f, 40f));
            // no led strips under the ceiling, the blue band in the fog is off
            mat.SetVector("_NeonColor", new Vector4(0f, 0f, 0f, 0.55f));
            mat.SetVector("_NoiseParams", new Vector4(0.7f, 0.65f, 0.12f, 0f));

            // lamps that tint the fog around them (no shadows, just a halo). the shader has 4 slots,
            // unused ones keep radius 0
            var glows = new (string name, Color color, float range)[]
            {
                ("Desk Lamp", new Color(1f, 0.62f, 0.32f) * 0.9f, 1.6f),
            };
            for (int i = 0; i < 4; i++)
            {
                if (i >= glows.Length)
                {
                    mat.SetVector($"_P{i}", Vector4.zero);
                    mat.SetVector($"_C{i}", Color.black);
                    continue;
                }
                var light = GameObject.Find(glows[i].name);
                var p = light != null ? light.transform.position : Vector3.zero;
                mat.SetVector($"_P{i}", new Vector4(p.x, p.y, p.z, light != null ? glows[i].range : 0f));
                mat.SetVector($"_C{i}", glows[i].color);
            }
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            InstallFogFeature(mat);
        }

        // adds VolumetricFogFeature to every urp renderer (pc and mobile), only once
        static void InstallFogFeature(Material mat)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:UniversalRendererData"))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.Contains("/Samples/"))
                    continue;
                var data = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(path);
                if (data == null)
                    continue;
                var feature = data.rendererFeatures.OfType<Storypinner.Rendering.VolumetricFogFeature>().FirstOrDefault();
                if (feature == null)
                {
                    feature = ScriptableObject.CreateInstance<Storypinner.Rendering.VolumetricFogFeature>();
                    feature.name = "Volumetric Fog";
                    AssetDatabase.AddObjectToAsset(feature, data);
                    AssetDatabase.TryGetGUIDAndLocalFileIdentifier(feature, out _, out long localId);
                    var so = new SerializedObject(data);
                    var list = so.FindProperty("m_RendererFeatures");
                    var map = so.FindProperty("m_RendererFeatureMap");
                    list.arraySize++;
                    list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = feature;
                    map.arraySize++;
                    map.GetArrayElementAtIndex(map.arraySize - 1).longValue = localId;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
                feature.material = mat;
                feature.passEvent = RenderPassEvent.BeforeRenderingTransparents; // before cards and ui so the fog doesnt cover them
                feature.SetActive(true);
                feature.Create();
                EditorUtility.SetDirty(feature);
                data.SetDirty();
                EditorUtility.SetDirty(data);
            }
            AssetDatabase.SaveAssets();
        }

        static Bounds FindBounds(GameObject room, string name)
        {
            foreach (var t in room.GetComponentsInChildren<Transform>())
                if (t.name == name && t.GetComponentInChildren<Renderer>() is Renderer r)
                    return r.bounds;
            return default;
        }

        // fine dust floating in the moon beam (small additive particles). the beam itself is in the volumetric fog
        static void AddMoonDust(GameObject room, Vector3 dir)
        {
            var win = FindBounds(room, "Window_Frame");
            if (win.size == Vector3.zero || dir.y > -0.05f)
            {
                Debug.LogWarning("Nu am gasit Window_Frame (sau luna nu bate in jos) pentru praful din raza");
                return;
            }
            const float floorY = 0.02f;
            var topMid = new Vector3(win.center.x, win.center.y, win.center.z);
            var botMid = topMid + dir * ((topMid.y - floorY) / -dir.y);
            float length = Vector3.Distance(topMid, botMid);

            var dust = new GameObject("Moon Dust");
            dust.transform.SetPositionAndRotation((topMid + botMid) * 0.5f, Quaternion.LookRotation(dir, Vector3.up));
            var ps = dust.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 14f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.02f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.006f, 0.016f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 0.72f, 1f, 0.4f), new Color(0.85f, 0.9f, 1f, 0.8f));
            main.maxParticles = 400;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 30f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(win.size.x * 0.7f, win.size.y * 0.5f, length * 0.9f);
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.8f), new GradientAlphaKey(0f, 1f) });
            col.color = fade;
            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.05f;
            noise.frequency = 0.3f;
            noise.scrollSpeed = 0.1f;
            var r = dust.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = FogMaterial(DustMaterialPath, true);
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            ps.Play();
        }

        // soft texture (round blob that fades to the edges) + a transparent urp Particles/Unlit material
        static Material FogMaterial(string path, bool additive)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(FogTexturePath);
            if (tex == null)
            {
                const int n = 128;
                tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, name = "FogPuff" };
                var px = new Color[n * n];
                for (int y = 0; y < n; y++)
                    for (int x = 0; x < n; x++)
                    {
                        float dx = (x + 0.5f) / n * 2f - 1f, dy = (y + 0.5f) / n * 2f - 1f;
                        float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));
                        // a bit of noise so it isnt a perfect circle
                        float wobble = 0.85f + 0.15f * Mathf.PerlinNoise(x * 0.06f, y * 0.06f);
                        float a = Mathf.Pow(1f - Mathf.SmoothStep(0f, 1f, d), 2f) * wobble;
                        px[y * n + x] = new Color(1f, 1f, 1f, a);
                    }
                tex.SetPixels(px);
                tex.Apply(true);
                AssetDatabase.CreateAsset(tex, FogTexturePath);
            }

            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit"));
                AssetDatabase.CreateAsset(mat, path);
            }
            mat.SetTexture("_BaseMap", tex);
            mat.SetColor("_BaseColor", Color.white);
            mat.SetFloat("_Surface", 1f);
            // additive = light (moon beam, dust), alpha = fog that covers things
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_Cull", 0f); // the beam is visible from inside too
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
            AssetDatabase.SaveAssets();
            return mat;
        }

        static Vector3 Center(GameObject root, string child)
        {
            // by object name, not mesh name: in Room.unity the mesh is a child of the instance
            foreach (var t in root.GetComponentsInChildren<Transform>())
                if (t.name == child && t.GetComponentInChildren<Renderer>() is Renderer r)
                    return r.bounds.center;
            Debug.LogWarning($"Nu am gasit {child} in graybox");
            return Vector3.zero;
        }

        static void AddToBuildSettings(string path)
        {
            var scenes = EditorBuildSettings.scenes;
            foreach (var s in scenes)
                if (s.path == path)
                    return;
            var list = new System.Collections.Generic.List<EditorBuildSettingsScene>(scenes);
            list.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = list.ToArray();
        }
    }
}
