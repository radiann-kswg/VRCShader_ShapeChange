#if SHAPECHANGE_VRCSDK_AVATARS
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDK3.Avatars.Components;
using VRC.SDK3.Avatars.ScriptableObjects;
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;
#endif
using Object = UnityEngine.Object;

namespace ShapeChange
{
    public static class ShapeChangeAvatarExpressions
    {
        const string ToggleLayer = "ShapeChange";
        const string Parameter = ShapeChangeAnimations.ToggleParameter;
        const string ModeParameter = ShapeChangeLocomotion.ModeParameter;
        const string ModesMenuName = "ShapeChange Modes";
        const string WorldLayer = "ShapeChange World Contacts";
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
        const string ActivateInput = "ShapeChangeWorldOn";
        const string ResetInput = "ShapeChangeWorldOff";
        const string ActivateTagPrefix = "RadianNShapeChangeOn";
        const string ResetTag = "RadianNShapeChangeOff";
        const string WorldReadyTag = "NTShapeChangeAvatarReady";
        const string WorldReadyMenu = "Tools/ShapeChange/Add Avatar Ready Contact";
#endif

        internal static bool CanInstall(GameObject root) =>
            root && !EditorApplication.isPlayingOrWillChangePlaymode && root.scene.IsValid() &&
            !EditorUtility.IsPersistent(root) && root.GetComponent<VRCAvatarDescriptor>();

        public static void Install(GameObject root, int mode) => Install(root, new[] { mode });

        public static void Install(GameObject root, params int[] modes) => Configure(root, modes, false, false);

        public static void Remove(GameObject root, int mode) => Configure(root, new[] { mode }, false, true);

        internal static bool HasShapeSelector(GameObject root)
        {
            var controller = ExistingFx(root, out _, out _);
            return controller && controller.layers.Any(layer => layer.name == ToggleLayer);
        }

        internal static bool IsRegistered(GameObject root, int mode)
        {
            if (!CanInstall(root)) return false;
            var descriptor = root.GetComponent<VRCAvatarDescriptor>();
            if (!descriptor.customExpressions || !descriptor.expressionsMenu) return false;
            var menu = descriptor.expressionsMenu;
            int index = FindRegistration(menu);
            if (index < 0) return false;
            var control = menu.controls[index];
            if (IsModeMenu(menu, control))
                return ReadModes(control.subMenu).Contains(mode);
            if (control.parameter.name == ModeParameter) return control.value == mode + 1;
            var controller = ExistingFx(root, out _, out _);
            var shape = controller ? controller.layers.FirstOrDefault(layer => layer.name == ToggleLayer) : null;
            return shape?.stateMachine && ReadManualMode(shape.stateMachine) == mode;
        }

        internal static bool CanInstallLocomotion(GameObject root)
        {
            var controller = ExistingFx(root, out _, out _);
            return controller && controller.layers.Count(layer => layer.name == ToggleLayer) == 1 &&
                controller.layers.All(layer => layer.name != ShapeChangeLocomotion.LayerName);
        }

        public static void InstallLocomotion(GameObject root)
        {
            var source = ExistingFx(root, out var layers, out int fxIndex);
            if (!source || !CanInstallLocomotion(root))
                throw new InvalidOperationException("移動レイヤーが未設定の ShapeChange 用 FX を指定してください。");
            string sourcePath = AssetDatabase.GetAssetPath(source);
            if (!AssetDatabase.IsMainAsset(source) || !sourcePath.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) ||
                AssetDatabase.LoadAllAssetsAtPath(sourcePath).Any(EditorUtility.IsDirty))
                throw new InvalidOperationException("既存の FX Controller とそのサブアセットを保存してください。");

            var shape = source.layers.Single(layer => layer.name == ToggleLayer).stateMachine;
            int? mode = null;
            if (source.parameters.Any(item => item.name == ModeParameter && item.type == AnimatorControllerParameterType.Int))
            {
                if (!Enumerable.Range(0, ShapeChangeSetup.Modes.Length).All(index =>
                    shape.states.Any(item => item.state.name == "On " + index.ToString("D2"))))
                    throw new InvalidOperationException("全形状の ShapeChange ステートを確認できません。");
            }
            else
            {
                if (!source.parameters.Any(item => item.name == Parameter && item.type == AnimatorControllerParameterType.Bool))
                    throw new InvalidOperationException("ShapeChange の切替パラメーターを確認できません。");
                mode = ExistingManualMode(shape);
            }

            string folder = ShapeChangeAnimations.PreparedFolder(root, mode ?? 0);
            string path = AssetDatabase.GenerateUniqueAssetPath(folder + "/ShapeChange Avatar FX with Locomotion.controller");
            AnimatorController controller;
            try
            {
                if (!AssetDatabase.CopyAsset(sourcePath, path))
                    throw new InvalidOperationException("既存の FX Controller を複製できません。");
                controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                if (!controller)
                    throw new InvalidOperationException("複製した FX Controller を読み込めません。");
                ShapeChangeLocomotion.AddLayer(controller, root, mode);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssetIfDirty(controller);
            }
            catch
            {
                if (AssetDatabase.LoadMainAssetAtPath(path)) AssetDatabase.DeleteAsset(path);
                throw;
            }

            var descriptor = root.GetComponent<VRCAvatarDescriptor>();
            Undo.RecordObject(descriptor, "Add ShapeChange Locomotion");
            layers = (VRCAvatarDescriptor.CustomAnimLayer[])layers.Clone();
            layers[fxIndex].animatorController = controller;
            descriptor.baseAnimationLayers = layers;
            PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);
            EditorSceneManager.MarkSceneDirty(root.scene);
        }

        static AnimatorController ExistingFx(GameObject root, out VRCAvatarDescriptor.CustomAnimLayer[] layers, out int fxIndex)
        {
            layers = null;
            fxIndex = -1;
            if (!CanInstall(root)) return null;
            var descriptor = root.GetComponent<VRCAvatarDescriptor>();
            layers = descriptor.baseAnimationLayers;
            if (!descriptor.customizeAnimationLayers || layers == null ||
                layers.Count(layer => layer.type == VRCAvatarDescriptor.AnimLayerType.FX) != 1) return null;
            fxIndex = Array.FindIndex(layers, layer => layer.type == VRCAvatarDescriptor.AnimLayerType.FX);
            return layers[fxIndex].isDefault ? null : layers[fxIndex].animatorController as AnimatorController;
        }

        static int ExistingManualMode(AnimatorStateMachine shape) => ReadManualMode(shape) ??
            throw new InvalidOperationException("既存の ShapeChange On クリップの形状番号を確認できません。");

        static int? ReadManualMode(AnimatorStateMachine shape)
        {
            var on = shape.states.Select(item => item.state).FirstOrDefault(state => state.name == "On");
            if (!(on?.motion is AnimationClip clip))
                return null;
            var values = AnimationUtility.GetCurveBindings(clip).Where(binding => binding.propertyName == "material._SCMode")
                .SelectMany(binding => AnimationUtility.GetEditorCurve(clip, binding).keys).Select(key => key.value)
                .Distinct().ToArray();
            if (values.Length != 1 || values[0] != Mathf.Round(values[0]) ||
                values[0] < 0 || values[0] >= ShapeChangeSetup.Modes.Length)
                return null;
            return (int)values[0];
        }

#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
        public static void InstallWorldContacts(GameObject root, int mode) => Configure(root, new[] { mode }, true, false);

        [MenuItem(WorldReadyMenu, true)]
        static bool CanAddWorldReadyContact() => ExistingWorldContacts(Selection.activeGameObject);

        [MenuItem(WorldReadyMenu)]
        static void AddWorldReadyContact()
        {
            var contacts = ExistingWorldContacts(Selection.activeGameObject);
            if (!contacts)
                throw new InvalidOperationException("ワールド Contact を設定済みで、Ready Contact が未追加のアバターを選んでください。");

            var marker = CreateWorldReadySender(contacts);
            Undo.RegisterCreatedObjectUndo(marker, "Add ShapeChange Avatar Ready Contact");
            EditorSceneManager.MarkSceneDirty(contacts.gameObject.scene);
            Debug.Log("ShapeChange の Ready Contact を追加しました。VRChat で使用するにはアバターを再アップロードしてください。", marker);
        }

        static Transform ExistingWorldContacts(GameObject root)
        {
            var controller = ExistingFx(root, out _, out _);
            if (!controller || !controller.layers.Any(layer => layer.name == WorldLayer) ||
                !controller.parameters.Any(parameter => parameter.name == ModeParameter &&
                    parameter.type == AnimatorControllerParameterType.Int) || HasWorldReadySender(root)) return null;

            var contacts = root.transform.Find(WorldLayer);
            if (!contacts || !contacts.gameObject.activeSelf || contacts.Find(WorldReadyTag)) return null;

            var receivers = contacts.GetComponentsInChildren<VRCContactReceiver>(true);
            bool HasReceiver(string input, string tag) => receivers.Any(receiver =>
                receiver.enabled && receiver.gameObject.activeSelf && receiver.transform.parent == contacts &&
                receiver.parameter == input && receiver.collisionTags != null && receiver.collisionTags.Contains(tag) &&
                (receiver.contentTypes & DynamicsUsageFlags.World) != 0);

            if (!HasReceiver(ResetInput, ResetTag)) return null;
            for (int mode = 0; mode < ShapeChangeSetup.Modes.Length; mode++)
            {
                string suffix = mode.ToString("D2");
                if (!HasReceiver(ActivateInput + suffix, ActivateTagPrefix + suffix)) return null;
            }
            return contacts;
        }

        static bool HasWorldReadySender(GameObject root) => root.GetComponentsInChildren<VRCContactSender>(true)
            .Any(sender => sender.collisionTags != null && sender.collisionTags.Contains(WorldReadyTag));

        static GameObject CreateWorldReadySender(Transform parent)
        {
            var marker = new GameObject(WorldReadyTag);
            marker.transform.SetParent(parent, false);
            var sender = marker.AddComponent<VRCContactSender>();
            sender.shapeType = ContactBase.ShapeType.Sphere;
            sender.radius = .15f;
            sender.collisionTags = new List<string> { WorldReadyTag };
            return marker;
        }
#endif

        static void Configure(GameObject root, int[] modes, bool installWorldContacts, bool remove)
        {
            if (!CanInstall(root))
                throw new InvalidOperationException("VRCAvatarDescriptor が付いたシーン内の複製を選んでください。");
            if (modes == null || modes.Length == 0 || modes.Any(mode => mode < 0 || mode >= ShapeChangeSetup.Modes.Length))
                throw new ArgumentException("登録する形状番号を指定してください。", nameof(modes));
            string folder = ShapeChangeAnimations.PreparedFolder(root, modes[0]);
            var descriptor = root.GetComponent<VRCAvatarDescriptor>();
            var layers = descriptor.baseAnimationLayers;
            if (!descriptor.customizeAnimationLayers || layers == null || layers.Length == 0)
            {
                layers = new[]
                {
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.Base),
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.Additive),
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.Gesture),
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.Action),
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.FX)
                };
            }
            else
                layers = (VRCAvatarDescriptor.CustomAnimLayer[])layers.Clone();

            int fxIndex = Array.FindIndex(layers, layer => layer.type == VRCAvatarDescriptor.AnimLayerType.FX);
            if (fxIndex < 0 || layers.Count(layer => layer.type == VRCAvatarDescriptor.AnimLayerType.FX) != 1)
                throw new InvalidOperationException("Avatar Descriptor の FX を1つ設定してください。");
            var fxLayer = layers[fxIndex];
            var existingFx = fxLayer.isDefault ? null : fxLayer.animatorController;
            var sourceFx = existingFx as AnimatorController;
            if (existingFx && !sourceFx)
                throw new InvalidOperationException("FX には保存済みの Animator Controller を設定してください。");

            var sourceParameters = descriptor.customExpressions ? descriptor.expressionParameters : null;
            var sourceMenu = descriptor.customExpressions ? descriptor.expressionsMenu : null;
            var existingParameters = sourceParameters && sourceParameters.parameters != null
                ? sourceParameters.parameters
                : Array.Empty<VRCExpressionParameters.Parameter>();
            bool IsShapeParameter(string name) => name == Parameter || name == ModeParameter;
            int menuIndex = FindRegistration(sourceMenu);
            var control = menuIndex >= 0 ? sourceMenu.controls[menuIndex] : null;
            var shapeLayers = sourceFx ? sourceFx.layers.Where(layer => layer.name == ToggleLayer).ToArray() : Array.Empty<AnimatorControllerLayer>();
            var registeredFx = sourceFx ? sourceFx.parameters.Where(item => IsShapeParameter(item.name)).ToArray() : Array.Empty<AnimatorControllerParameter>();
            var registeredParameters = existingParameters.Where(item => item != null && IsShapeParameter(item.name)).ToArray();
            bool updating = menuIndex >= 0 || shapeLayers.Length != 0 || registeredFx.Length != 0 || registeredParameters.Length != 0;
            bool legacy = false;
            bool hasWorldContacts = sourceFx && sourceFx.layers.Any(layer => layer.name == WorldLayer);
            var registeredModes = Array.Empty<int>();
            if (updating)
            {
                if (installWorldContacts || shapeLayers.Length != 1 || registeredFx.Length != 1 || registeredParameters.Length != 1)
                    throw new InvalidOperationException("既存の ShapeChange の設定を確認してください。ワールド Contact は初回の組み込み時に追加できます。");
                var machine = shapeLayers[0].stateMachine;
                legacy = registeredFx[0].name == Parameter && registeredFx[0].type == AnimatorControllerParameterType.Bool &&
                    registeredParameters[0].name == Parameter && registeredParameters[0].valueType == VRCExpressionParameters.ValueType.Bool &&
                    control?.parameter?.name == Parameter;
                bool modeSelector = registeredFx[0].name == ModeParameter && registeredFx[0].type == AnimatorControllerParameterType.Int &&
                    registeredParameters[0].name == ModeParameter && registeredParameters[0].valueType == VRCExpressionParameters.ValueType.Int &&
                    Enumerable.Range(0, ShapeChangeSetup.Modes.Length).All(index =>
                        machine.states.Any(item => item.state.name == "On " + index.ToString("D2")));
                if (legacy)
                    registeredModes = new[] { ExistingManualMode(machine) };
                else if (modeSelector && control != null && IsModeMenu(sourceMenu, control))
                    registeredModes = ReadModes(control.subMenu).ToArray();
                else if (modeSelector && control?.parameter?.name == ModeParameter)
                    registeredModes = new[] { (int)control.value - 1 };
                else if (!modeSelector || control != null)
                    throw new InvalidOperationException("既存の ShapeChange パラメーターまたはレイヤーを確認できません。");
            }
            int[] selectedModes = (remove ? registeredModes.Except(modes) : registeredModes.Union(modes)).OrderBy(mode => mode).ToArray();
            if (remove && selectedModes.SequenceEqual(registeredModes) ||
                !remove && updating && control != null && IsModeMenu(sourceMenu, control) && selectedModes.SequenceEqual(registeredModes)) return;
            bool removeSelector = updating && !hasWorldContacts && selectedModes.Length == 0;
            bool changeSelector = !updating || legacy || removeSelector;
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
            if (installWorldContacts &&
                (root.transform.Find(WorldLayer) ||
                 HasWorldReadySender(root) ||
                 existingParameters.Any(item => item != null && IsWorldInput(item.name)) ||
                 root.GetComponentsInChildren<VRCContactReceiver>(true).Any(item => IsWorldInput(item.parameter)) ||
                 (sourceFx && (sourceFx.parameters.Any(item => IsWorldInput(item.name)) ||
                               sourceFx.layers.Any(layer => layer.name == WorldLayer)))))
                throw new InvalidOperationException("既存の ShapeChange ワールド Contact と名前が重複しています。");
#endif
            if (menuIndex < 0 && sourceMenu && sourceMenu.controls != null && sourceMenu.controls.Count >= VRCExpressionsMenu.MAX_CONTROLS)
                throw new InvalidOperationException("ルートの Expressions Menu に、サブメニュー1つ分の空きを作ってください。");
            int parameterCost = legacy ? 7 : 8;
            if (changeSelector && !removeSelector && sourceParameters &&
                sourceParameters.CalcTotalCost() + parameterCost > VRCExpressionParameters.MAX_PARAMETER_COST)
                throw new InvalidOperationException($"Expression Parameters に、同期用に {parameterCost} ビットの空きを作ってください。");

            string sourceFxPath = sourceFx ? AssetDatabase.GetAssetPath(sourceFx) : null;
            if (changeSelector && sourceFx && (!AssetDatabase.IsMainAsset(sourceFx) ||
                             !sourceFxPath.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) ||
                             AssetDatabase.LoadAllAssetsAtPath(sourceFxPath).Any(EditorUtility.IsDirty)))
                throw new InvalidOperationException("既存の FX Controller とそのサブアセットを保存してください。");
            if (!updating && sourceFx && sourceFx.animationClips.Any(clip => clip &&
                    AnimationUtility.GetCurveBindings(clip).Any(binding => binding.propertyName == "material._SCMode" ||
                        binding.propertyName == "material._SCAmount" || binding.propertyName == "material._SCEnabled")))
                throw new InvalidOperationException("既存の FX が ShapeChange のオン／オフまたは形状を操作しています。");

            string controllerPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/ShapeChange Avatar FX.controller");
            string parametersPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/ShapeChange Parameters.asset");
            string menuPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/ShapeChange Menu.asset");
            AnimatorController controller = sourceFx;
            VRCExpressionParameters parameters = sourceParameters;
            VRCExpressionsMenu menu = null;
            GameObject contactsRoot = null;
            try
            {
                if (changeSelector)
                {
                    if (sourceFx)
                    {
                        if (!AssetDatabase.CopyAsset(sourceFxPath, controllerPath))
                            throw new InvalidOperationException("既存の FX Controller を複製できません。");
                        controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                        if (!controller)
                            throw new InvalidOperationException("複製した FX Controller を読み込めません。");
                        if (updating) RemoveSelector(controller, registeredFx[0].name);
                        if (!removeSelector) controller.AddLayer(ToggleLayer);
                    }
                    else
                        controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);

                    if (!removeSelector)
                    {
                        controller.AddParameter(ModeParameter, AnimatorControllerParameterType.Int);
                        var controllerLayers = controller.layers;
                        var toggle = controllerLayers[controllerLayers.Length - 1];
                        toggle.name = ToggleLayer;
                        toggle.defaultWeight = 1f;
                        controller.layers = controllerLayers;
                        AddShapeStates(controller, toggle.stateMachine, root, registeredModes.Length > 0 ? registeredModes[0] : modes[0]);
                        ShapeChangeLocomotion.AddLayer(controller, root, null);
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
                        if (installWorldContacts) AddWorldContactLayer(controller);
#endif
                    }
                    if (controller.layers.Length == 0)
                    {
                        AssetDatabase.DeleteAsset(controllerPath);
                        controller = null;
                    }
                    else
                    {
                        EditorUtility.SetDirty(controller);
                        AssetDatabase.SaveAssetIfDirty(controller);
                    }

                    parameters = sourceParameters ? Object.Instantiate(sourceParameters) : ScriptableObject.CreateInstance<VRCExpressionParameters>();
                    parameters.name = "ShapeChange Parameters";
                    var copiedParameters = (sourceParameters && parameters.parameters != null
                        ? parameters.parameters
                        : Array.Empty<VRCExpressionParameters.Parameter>())
                        .Where(item => item == null || !IsShapeParameter(item.name)).ToList();
                    if (!removeSelector)
                    {
                        var modeParameter = new VRCExpressionParameters.Parameter
                        {
                            name = ModeParameter,
                            valueType = VRCExpressionParameters.ValueType.Int,
                            defaultValue = 0f,
                            saved = false,
                            networkSynced = true
                        };
                        int oldIndex = Array.IndexOf(existingParameters, registeredParameters.FirstOrDefault());
                        copiedParameters.Insert(oldIndex < 0 || !updating ? copiedParameters.Count : oldIndex, modeParameter);
                    }
                    parameters.parameters = copiedParameters.ToArray();
                    AssetDatabase.CreateAsset(parameters, parametersPath);
                }

                menu = sourceMenu ? Object.Instantiate(sourceMenu) : ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                menu.name = "ShapeChange Menu";
                if (menu.controls == null) menu.controls = new List<VRCExpressionsMenu.Control>();
                if (menuIndex >= 0) menu.controls.RemoveAt(menuIndex);
                menu.Parameters = parameters;
                AssetDatabase.CreateAsset(menu, menuPath);
                if (selectedModes.Length > 0)
                    menu.controls.Insert(menuIndex < 0 ? menu.controls.Count : menuIndex, ModeSubMenu(
                        ToggleLayer, AddModeMenu(menu, parameters, selectedModes, 0)));
                EditorUtility.SetDirty(menu);
                AssetDatabase.SaveAssetIfDirty(menu);
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
                if (installWorldContacts)
                {
                    contactsRoot = new GameObject(WorldLayer);
                    contactsRoot.transform.SetParent(root.transform, false);
                    for (int i = 0; i < ShapeChangeSetup.Modes.Length; i++)
                        AddWorldReceiver(contactsRoot.transform, ActivateInput + i.ToString("D2"), ActivateTagPrefix + i.ToString("D2"));
                    AddWorldReceiver(contactsRoot.transform, ResetInput, ResetTag);
                    CreateWorldReadySender(contactsRoot.transform);
                }
#endif
            }
            catch
            {
                if (contactsRoot) Object.DestroyImmediate(contactsRoot);
                foreach (string path in new[] { controllerPath, parametersPath, menuPath })
                    if (AssetDatabase.LoadMainAssetAtPath(path)) AssetDatabase.DeleteAsset(path);
                if (parameters && parameters != sourceParameters && !EditorUtility.IsPersistent(parameters)) Object.DestroyImmediate(parameters);
                if (menu && !EditorUtility.IsPersistent(menu)) Object.DestroyImmediate(menu);
                throw;
            }

            if (contactsRoot) Undo.RegisterCreatedObjectUndo(contactsRoot, "Install ShapeChange World Contacts");
            Undo.RecordObject(descriptor, remove ? "Remove ShapeChange Expression" : "Install ShapeChange Expressions");
            fxLayer.animatorController = controller;
            fxLayer.isDefault = !controller;
            layers[fxIndex] = fxLayer;
            descriptor.baseAnimationLayers = layers;
            if (descriptor.specialAnimationLayers == null || descriptor.specialAnimationLayers.Length == 0)
                descriptor.specialAnimationLayers = new[]
                {
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.Sitting),
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.TPose),
                    DefaultLayer(VRCAvatarDescriptor.AnimLayerType.IKPose)
                };
            descriptor.customizeAnimationLayers = true;
            bool customExpressions = !removeSelector || menu.controls.Count != 0 || parameters.parameters.Length != 0;
            descriptor.expressionParameters = customExpressions ? parameters : null;
            descriptor.expressionsMenu = customExpressions ? menu : null;
            descriptor.customExpressions = customExpressions;
            PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);
            EditorSceneManager.MarkSceneDirty(root.scene);
        }

        static int FindRegistration(VRCExpressionsMenu menu) => menu && menu.controls != null
            ? menu.controls.FindIndex(control => control != null &&
                (IsModeMenu(menu, control) || (control.name == ToggleLayer &&
                    control.type == VRCExpressionsMenu.Control.ControlType.Toggle &&
                    (control.parameter?.name == Parameter || control.parameter?.name == ModeParameter))))
            : -1;

        static bool IsModeMenu(VRCExpressionsMenu root, VRCExpressionsMenu.Control control) =>
            control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu &&
            control.subMenu.name == ModesMenuName && AssetDatabase.IsSubAsset(control.subMenu) &&
            AssetDatabase.GetAssetPath(root) == AssetDatabase.GetAssetPath(control.subMenu);

        static IEnumerable<int> ReadModes(VRCExpressionsMenu menu)
        {
            foreach (var control in menu.controls)
            {
                if (control == null) continue;
                if (control.type == VRCExpressionsMenu.Control.ControlType.Toggle && control.parameter?.name == ModeParameter &&
                    control.value >= 1 && control.value <= ShapeChangeSetup.Modes.Length && control.value == Mathf.Round(control.value))
                    yield return (int)control.value - 1;
                if (control.type == VRCExpressionsMenu.Control.ControlType.SubMenu && control.subMenu &&
                    control.subMenu.name.StartsWith(ModesMenuName + " ", StringComparison.Ordinal) &&
                    AssetDatabase.GetAssetPath(menu) == AssetDatabase.GetAssetPath(control.subMenu) &&
                    string.CompareOrdinal(control.subMenu.name, menu.name) > 0)
                    foreach (int mode in ReadModes(control.subMenu)) yield return mode;
            }
        }

        static VRCExpressionsMenu.Control ModeSubMenu(string name, VRCExpressionsMenu subMenu) =>
            new VRCExpressionsMenu.Control
            {
                name = name,
                type = VRCExpressionsMenu.Control.ControlType.SubMenu,
                subMenu = subMenu
            };

        static VRCExpressionsMenu AddModeMenu(VRCExpressionsMenu root, VRCExpressionParameters parameters, int[] modes, int start)
        {
            var menu = ScriptableObject.CreateInstance<VRCExpressionsMenu>();
            menu.name = start == 0 ? ModesMenuName : ModesMenuName + " " + start.ToString("D2");
            menu.Parameters = parameters;
            int count = modes.Length - start;
            if (count > VRCExpressionsMenu.MAX_CONTROLS) count = VRCExpressionsMenu.MAX_CONTROLS - 1;
            menu.controls = modes.Skip(start).Take(count).Select(mode => new VRCExpressionsMenu.Control
            {
                name = ShapeChangeSetup.Modes[mode],
                type = VRCExpressionsMenu.Control.ControlType.Toggle,
                parameter = new VRCExpressionsMenu.Control.Parameter { name = ModeParameter },
                value = mode + 1
            }).ToList();
            AssetDatabase.AddObjectToAsset(menu, root);
            if (start + count < modes.Length)
                menu.controls.Add(ModeSubMenu("次の形状", AddModeMenu(root, parameters, modes, start + count)));
            EditorUtility.SetDirty(menu);
            return menu;
        }

        static void RemoveSelector(AnimatorController controller, string parameter)
        {
            var layers = controller.layers;
            var remaining = layers.Where(layer => layer.name != ToggleLayer && layer.name != ShapeChangeLocomotion.LayerName).ToArray();
            foreach (var layer in remaining)
                if (layer.syncedLayerIndex >= 0)
                    layer.syncedLayerIndex = Array.IndexOf(remaining, layers[layer.syncedLayerIndex]);
            controller.layers = remaining;
            controller.RemoveParameter(Array.FindIndex(controller.parameters, item => item.name == parameter));
        }

        static VRCAvatarDescriptor.CustomAnimLayer DefaultLayer(VRCAvatarDescriptor.AnimLayerType type) =>
            new VRCAvatarDescriptor.CustomAnimLayer { type = type, isDefault = true };

#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
        static bool IsWorldInput(string parameter) =>
            parameter == ResetInput || (parameter != null && parameter.StartsWith(ActivateInput, StringComparison.Ordinal));
#endif

        static void AddShapeStates(AnimatorController controller, AnimatorStateMachine machine, GameObject root, int defaultMode)
        {
            var idle = AddPose("Original", defaultMode, 0);
            machine.defaultState = idle;
            for (int mode = 0; mode < ShapeChangeSetup.Modes.Length; mode++)
            {
                var off = AddPose("Off " + mode.ToString("D2"), mode, 0);
                var on = AddPose("On " + mode.ToString("D2"), mode, 1);
                int selection = mode + 1;
                // Only blend between clips with the same mode. Other mode changes happen at zero amount.
                Connect(idle, off).AddCondition(AnimatorConditionMode.Equals, selection, ModeParameter);
                Connect(off, on, .25f).AddCondition(AnimatorConditionMode.Equals, selection, ModeParameter);
                Connect(on, off, .25f).AddCondition(AnimatorConditionMode.NotEqual, selection, ModeParameter);
                Connect(off, idle).AddCondition(AnimatorConditionMode.NotEqual, selection, ModeParameter);
            }

            AnimatorState AddPose(string name, int mode, float amount)
            {
                var clip = new AnimationClip { name = name };
                try
                {
                    ShapeChangeSetup.WriteShapeCurves(root, clip, mode, amount, true);
                    if (AnimationUtility.GetCurveBindings(clip).Length == 0)
                        throw new InvalidOperationException("変形用のRendererが見つかりません。");
                    AssetDatabase.AddObjectToAsset(clip, controller);
                    var state = machine.AddState(name);
                    state.motion = clip;
                    state.writeDefaultValues = false;
                    return state;
                }
                finally
                {
                    if (!EditorUtility.IsPersistent(clip)) Object.DestroyImmediate(clip);
                }
            }
        }

#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
        static void AddWorldReceiver(Transform parent, string input, string tag)
        {
            var receiver = new GameObject(tag).AddComponent<VRCContactReceiver>();
            receiver.transform.SetParent(parent, false);
            receiver.shapeType = ContactBase.ShapeType.Sphere;
            receiver.radius = .15f;
            receiver.contentTypes = DynamicsUsageFlags.World;
            receiver.localOnly = true;
            receiver.allowSelf = false;
            receiver.allowOthers = false;
            receiver.receiverType = ContactReceiver.ReceiverType.Constant;
            receiver.collisionTags = new List<string> { tag };
            receiver.parameter = input;
        }

        static void AddWorldContactLayer(AnimatorController controller)
        {
            controller.AddParameter(ResetInput, AnimatorControllerParameterType.Bool);
            controller.AddLayer(WorldLayer);
            var layers = controller.layers;
            var layer = layers[layers.Length - 1];
            layer.defaultWeight = 1;
            controller.layers = layers;

            var machine = layer.stateMachine;
            var waiting = machine.AddState("Waiting");
            var resetting = machine.AddState("Reset");
            waiting.writeDefaultValues = resetting.writeDefaultValues = false;
            machine.defaultState = waiting;
            SetShapeOnEntry(resetting, 0);

            Connect(waiting, resetting).AddCondition(AnimatorConditionMode.If, 0, ResetInput);
            var rearm = Connect(resetting, waiting);
            rearm.AddCondition(AnimatorConditionMode.IfNot, 0, ResetInput);
            for (int mode = 0; mode < ShapeChangeSetup.Modes.Length; mode++)
            {
                string suffix = mode.ToString("D2");
                string input = ActivateInput + suffix;
                controller.AddParameter(input, AnimatorControllerParameterType.Bool);
                var activating = machine.AddState("Activate " + suffix);
                activating.writeDefaultValues = false;
                SetShapeOnEntry(activating, mode + 1);

                var start = Connect(waiting, activating);
                start.AddCondition(AnimatorConditionMode.If, 0, input);
                start.AddCondition(AnimatorConditionMode.IfNot, 0, ResetInput);
                Connect(activating, resetting).AddCondition(AnimatorConditionMode.If, 0, ResetInput);
                Connect(activating, waiting).AddCondition(AnimatorConditionMode.IfNot, 0, input);
                // A held activation contact must clear before reset can re-arm it.
                rearm.AddCondition(AnimatorConditionMode.IfNot, 0, input);
            }
        }

        static void SetShapeOnEntry(AnimatorState state, float value)
        {
            var driver = state.AddStateMachineBehaviour<VRCAvatarParameterDriver>();
            driver.localOnly = true;
            driver.parameters = new List<VRC_AvatarParameterDriver.Parameter>
            {
                new VRC_AvatarParameterDriver.Parameter
                {
                    name = ModeParameter,
                    type = VRC_AvatarParameterDriver.ChangeType.Set,
                    value = value
                }
            };
        }
#endif

        static AnimatorStateTransition Connect(AnimatorState from, AnimatorState to, float duration = 0)
        {
            var transition = from.AddTransition(to);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = duration;
            transition.interruptionSource = TransitionInterruptionSource.None;
            return transition;
        }
    }
}
#endif
