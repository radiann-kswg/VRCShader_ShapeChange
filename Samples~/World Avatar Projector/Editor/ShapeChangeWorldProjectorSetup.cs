using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UdonSharp;
using UdonSharp.Compiler;
using UdonSharpEditor;
using VRC.SDK3.Components;

namespace NumberTales.ShapeChange
{
    internal static class ShapeChangeWorldProjectorSetup
    {
        private const string UndoName = "Create ShapeChange World Projector Demo";
        private const string MirrorPrefab = "Packages/com.vrchat.worlds/Samples/UdonExampleScene/Prefabs/VRCMirror.prefab";
        private const int RemoteAvatarMask = 1 << 9;
        private const int LocalMirrorMask = 1 << 18;
        private static readonly string[] ModeNames =
        {
            "Cube", "Cuboid", "Headed cube", "Inflate",
            "Sphere", "Headed sphere", "Cylinder top", "Cylinder front",
            "Coin", "Horizontal", "Flatten", "Narrow",
            "Wide", "Press", "Panel", "Cloth"
        };

        [MenuItem("Tools/ShapeChange/Create World Projector Demo")]
        private static void Create()
        {
            var stage = StageUtility.GetCurrentStageHandle();
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || stage != StageUtility.GetMainStageHandle() ||
                !scene.IsValid() || !scene.isLoaded)
            {
                EditorUtility.DisplayDialog(UndoName, "Open a Worlds scene in Edit mode.", "OK");
                return;
            }

            var shader = Shader.Find("ShapeChange/World Avatar Projector");
            var redrawShader = Shader.Find("ShapeChange/World Avatar Redraw");
            var screenShader = Shader.Find("ShapeChange/World Avatar Display");
            var captureShader = Shader.Find("ShapeChange/World Avatar Capture");
            var volumeShader = Shader.Find("ShapeChange/World Avatar Volume");
            var mirrorPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(MirrorPrefab);
            var reflection = mirrorPrefab ? mirrorPrefab.GetComponent<VRCMirrorReflection>() : null;
            if (!shader || !shader.isSupported || !redrawShader || !redrawShader.isSupported ||
                !screenShader || !captureShader || !volumeShader || !reflection ||
                new SerializedObject(reflection).FindProperty("m_ReflectLayers") == null)
            {
                EditorUtility.DisplayDialog(UndoName, "The package shader and the Worlds SDK VRCMirror sample are required.", "OK");
                return;
            }

            var controllerProgram = UdonSharpProgramAsset.GetProgramAssetForClass(typeof(ShapeChangeWorldProjector));
            var buttonProgram = UdonSharpProgramAsset.GetProgramAssetForClass(typeof(ShapeChangeWorldModeButton));
            if (!controllerProgram || !buttonProgram)
            {
                EditorUtility.DisplayDialog(UndoName, "Import the Udon program assets from the World Avatar Projector sample.", "OK");
                return;
            }

            if (controllerProgram.GetRealProgram() == null || buttonProgram.GetRealProgram() == null)
                UdonSharpCompilerV1.CompileSync();
            if (controllerProgram.GetRealProgram() == null || buttonProgram.GetRealProgram() == null)
            {
                EditorUtility.DisplayDialog(UndoName, "The sample Udon programs did not compile. Check the Unity Console.", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);

            var root = new GameObject("ShapeChange World Projector Demo");
            Undo.RegisterCreatedObjectUndo(root, UndoName);
            var mirror = InstallMirror(mirrorPrefab, root.transform);
            var material = new Material(shader) { name = "ShapeChange World Projector", enableInstancing = true };
            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/ShapeChange World Projector.mat");
            AssetDatabase.CreateAsset(material, path);

            var controller = UdonSharpUndo.AddComponent<ShapeChangeWorldProjector>(root);
            controller.remoteProjector = AddProjector(root.transform, "Remote Avatar Projector", RemoteAvatarMask, material);
            controller.localProjector = AddProjector(root.transform, "Local Mirror Projector", LocalMirrorMask, material);
            controller.mirror = mirror;
            controller.projectorMaterial = material;
            InstallRedraw(controller, redrawShader, screenShader, captureShader, volumeShader);
            UdonSharpEditorUtility.CopyProxyToUdon(controller);

            for (int mode = 0; mode < ShapeChangeWorldProjector.ModeCount; mode++)
            {
                var position = new Vector3(1.68f + mode % 4 * 0.4f, 1.88f - mode / 4 * 0.20f, 0);
                AddButton(root.transform, controller, position, mode, ModeNames[mode]);
            }
            AddButton(root.transform, controller, new Vector3(2.28f, 1.06f, 0), -1, "Off");

            EditorSceneManager.MarkSceneDirty(scene);
            Selection.activeGameObject = root;
            Undo.CollapseUndoOperations(undoGroup);
        }

        private static void InstallRedraw(ShapeChangeWorldProjector controller, Shader shader, Shader screenShader,
            Shader captureShader, Shader volumeShader)
        {
            var texture = new RenderTexture(512, 512, 24, RenderTextureFormat.ARGB32)
            {
                name = "ShapeChange Color View",
                useMipMap = true,
                autoGenerateMips = true
            };
            AssetDatabase.CreateAsset(texture, AssetDatabase.GenerateUniqueAssetPath("Assets/ShapeChange Color View.renderTexture"));
            var material = new Material(screenShader) { name = "ShapeChange Color View", mainTexture = texture };
            AssetDatabase.CreateAsset(material, AssetDatabase.GenerateUniqueAssetPath("Assets/ShapeChange Color View.mat"));

            var cameraObject = new GameObject("Avatar Color Camera");
            cameraObject.transform.SetParent(controller.transform, false);
            Undo.RegisterCreatedObjectUndo(cameraObject, UndoName);
            var camera = Undo.AddComponent<Camera>(cameraObject);
            camera.enabled = false;
            camera.cullingMask = LocalMirrorMask;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.095f, 0.078f, 0.068f);
            camera.nearClipPlane = 0.02f;
            camera.orthographic = true;
            camera.targetTexture = texture;
            camera.stereoTargetEye = StereoTargetEyeMask.None;
            camera.allowHDR = false;
            camera.allowMSAA = false;
            camera.useOcclusionCulling = false;

            var display = GameObject.CreatePrimitive(PrimitiveType.Quad);
            display.name = "Avatar Color Display";
            display.transform.SetParent(controller.transform, false);
            display.transform.localPosition = new Vector3(2.28f, 0.61f, -0.03f);
            display.transform.localScale = Vector3.one * 0.70f;
            Undo.RegisterCreatedObjectUndo(display, UndoName);
            Undo.DestroyObjectImmediate(display.GetComponent<Collider>());
            display.GetComponent<MeshRenderer>().sharedMaterial = material;
            display.SetActive(false);

            var sphereMaterial = new Material(volumeShader) { name = "ShapeChange Closed Volume" };
            AssetDatabase.CreateAsset(sphereMaterial, AssetDatabase.GenerateUniqueAssetPath("Assets/ShapeChange Closed Volume.mat"));
            var usedLayers = controller.gameObject.scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<Transform>(true)).Select(item => item.gameObject.layer).ToHashSet();
            int volumeLayer = Enumerable.Range(22, 9).FirstOrDefault(layer =>
                !usedLayers.Contains(layer) && string.IsNullOrEmpty(LayerMask.LayerToName(layer)));
            if (volumeLayer == 0) throw new InvalidOperationException("The ShapeChange preview requires an unused user layer.");
            var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Avatar Closed Volume";
            sphere.layer = volumeLayer;
            sphere.transform.SetParent(controller.transform, false);
            Undo.RegisterCreatedObjectUndo(sphere, UndoName);
            Undo.DestroyObjectImmediate(sphere.GetComponent<Collider>());
            var renderer = sphere.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = sphereMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            sphere.SetActive(false);
            var filter = sphere.GetComponent<MeshFilter>();
            var mesh = UnityEngine.Object.Instantiate(filter.sharedMesh);
            mesh.name = "ShapeChange World Volume Mesh";
            mesh.bounds = new Bounds(new Vector3(0, 0.55f, 0), Vector3.one * 4);
            AssetDatabase.CreateAsset(mesh, AssetDatabase.GenerateUniqueAssetPath("Assets/ShapeChange World Volume Mesh.asset"));
            filter.sharedMesh = mesh;

            var mirror = new SerializedObject(controller.mirror.GetComponent<VRCMirrorReflection>());
            mirror.FindProperty("m_ReflectLayers").intValue |= 1 << volumeLayer;
            mirror.ApplyModifiedProperties();

            var captureObject = new GameObject("Avatar Appearance Camera");
            captureObject.transform.SetParent(controller.transform, false);
            Undo.RegisterCreatedObjectUndo(captureObject, UndoName);
            var appearanceCamera = Undo.AddComponent<Camera>(captureObject);
            appearanceCamera.CopyFrom(camera);
            appearanceCamera.enabled = false;
            appearanceCamera.backgroundColor = Color.clear;
            controller.appearanceFront = AppearanceTarget("ShapeChange Appearance Front");
            controller.appearanceBack = AppearanceTarget("ShapeChange Appearance Back");
            appearanceCamera.targetTexture = controller.appearanceFront;

            controller.redrawCamera = camera;
            controller.redrawShader = shader;
            controller.redrawDisplay = display;
            controller.redrawSphere = sphere.transform;
            controller.sphereCaptureShader = captureShader;
            controller.appearanceCamera = appearanceCamera;
        }

        private static RenderTexture AppearanceTarget(string name)
        {
            var texture = new RenderTexture(256, 256, 24, RenderTextureFormat.ARGB32)
            {
                name = name,
                useMipMap = true,
                autoGenerateMips = true,
                wrapMode = TextureWrapMode.Clamp
            };
            AssetDatabase.CreateAsset(texture, AssetDatabase.GenerateUniqueAssetPath($"Assets/{name}.renderTexture"));
            return texture;
        }

        private static Transform InstallMirror(GameObject prefab, Transform root)
        {
            var mirror = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
            Undo.RegisterCreatedObjectUndo(mirror, UndoName);
            mirror.name = "ShapeChange Mirror";
            mirror.transform.localPosition = new Vector3(0, 1.27f, 0);
            mirror.transform.localScale = new Vector3(2.75f, 2.30f, 1f);
            PrefabUtility.RecordPrefabInstancePropertyModifications(mirror);
            PrefabUtility.RecordPrefabInstancePropertyModifications(mirror.transform);
            var settings = new SerializedObject(mirror.GetComponent<VRCMirrorReflection>());
            // Include the Projector GameObject layer in the mirror camera.
            settings.FindProperty("m_ReflectLayers").intValue = RemoteAvatarMask | LocalMirrorMask | 1;
            settings.ApplyModifiedProperties();
            var collider = mirror.GetComponent<Collider>();
            if (collider)
            {
                collider.enabled = false;
                PrefabUtility.RecordPrefabInstancePropertyModifications(collider);
            }
            return mirror.transform;
        }

        private static Transform AddProjector(Transform root, string label, int receiverMask, Material material)
        {
            var instance = new GameObject(label);
            instance.transform.SetParent(root, false);
            instance.SetActive(false);
            Undo.RegisterCreatedObjectUndo(instance, UndoName);
            var projector = Undo.AddComponent<Projector>(instance);
            projector.orthographic = true;
            projector.orthographicSize = 4.8f;
            projector.aspectRatio = 1;
            projector.nearClipPlane = 0.03f;
            projector.farClipPlane = 9f;
            projector.ignoreLayers = ~receiverMask;
            projector.material = material;
            return instance.transform;
        }

        private static void AddButton(Transform root, ShapeChangeWorldProjector controller, Vector3 position,
            int mode, string label)
        {
            var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = mode >= 0 ? $"{mode:00} {label}" : label;
            button.transform.SetParent(root, false);
            button.transform.localPosition = position;
            button.transform.localScale = new Vector3(0.37f, 0.16f, 0.05f);
            Undo.RegisterCreatedObjectUndo(button, UndoName);

            var modeButton = UdonSharpUndo.AddComponent<ShapeChangeWorldModeButton>(button);
            modeButton.controller = controller;
            modeButton.mode = mode;
            UdonSharpEditorUtility.CopyProxyToUdon(modeButton);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(modeButton);
            backing.interactText = button.name;
            backing.proximity = 2f;

            var caption = new GameObject(button.name + " Label");
            caption.transform.SetParent(root, false);
            caption.transform.localPosition = position + Vector3.back * 0.028f;
            Undo.RegisterCreatedObjectUndo(caption, UndoName);
            var text = Undo.AddComponent<TextMesh>(caption);
            text.text = mode >= 0 ? $"{mode:00}\n{label}" : label;
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.characterSize = 0.018f;
            text.fontSize = 70;
            text.color = new Color(0.07f, 0.08f, 0.10f);
            text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            var renderer = caption.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = text.font.material;
            float scale = Mathf.Min(1f, 0.34f / Mathf.Max(renderer.bounds.size.x, 0.001f),
                0.13f / Mathf.Max(renderer.bounds.size.y, 0.001f));
            caption.transform.localScale = Vector3.one * scale;
        }
    }
}
