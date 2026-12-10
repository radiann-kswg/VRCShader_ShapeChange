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
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
        const string WorldLayer = "ShapeChange World Contacts";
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

        public static void Install(GameObject root, int mode) => Install(root, mode, false);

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

        static int ExistingManualMode(AnimatorStateMachine shape)
        {
            var on = shape.states.Select(item => item.state).SingleOrDefault(state => state.name == "On");
            if (!(on?.motion is AnimationClip clip))
                throw new InvalidOperationException("既存の ShapeChange On クリップを確認できません。");
            var values = AnimationUtility.GetCurveBindings(clip).Where(binding => binding.propertyName == "material._SCMode")
                .SelectMany(binding => AnimationUtility.GetEditorCurve(clip, binding).keys).Select(key => key.value)
                .Distinct().ToArray();
            if (values.Length != 1 || values[0] != Mathf.Round(values[0]) ||
                values[0] < 0 || values[0] >= ShapeChangeSetup.Modes.Length)
                throw new InvalidOperationException("既存の ShapeChange On クリップの形状番号を確認できません。");
            return (int)values[0];
        }

#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
        public static void InstallWorldContacts(GameObject root, int mode) => Install(root, mode, true);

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

        static void Install(GameObject root, int mode, bool withWorldContacts)
        {
            if (!CanInstall(root))
                throw new InvalidOperationException("VRCAvatarDescriptor が付いたシーン内の複製を選んでください。");
            string folder = ShapeChangeAnimations.PreparedFolder(root, mode);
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
            string parameter = withWorldContacts ? ModeParameter : Parameter;
            bool IsShapeParameter(string name) => name == Parameter || name == parameter;
            if (existingParameters.Any(item => item != null && IsShapeParameter(item.name)) ||
                (sourceFx && (sourceFx.parameters.Any(item => IsShapeParameter(item.name)) ||
                              sourceFx.layers.Any(layer => layer.name == ToggleLayer))))
                throw new InvalidOperationException("既存の ShapeChange パラメーターまたはレイヤーがあります。");
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
            if (withWorldContacts &&
                (root.transform.Find(WorldLayer) ||
                 HasWorldReadySender(root) ||
                 existingParameters.Any(item => item != null && IsWorldInput(item.name)) ||
                 root.GetComponentsInChildren<VRCContactReceiver>(true).Any(item => IsWorldInput(item.parameter)) ||
                 (sourceFx && (sourceFx.parameters.Any(item => IsWorldInput(item.name)) ||
                               sourceFx.layers.Any(layer => layer.name == WorldLayer)))))
                throw new InvalidOperationException("既存の ShapeChange ワールド Contact と名前が重複しています。");
#endif
            if (sourceMenu && sourceMenu.controls != null && sourceMenu.controls.Count >= VRCExpressionsMenu.MAX_CONTROLS)
                throw new InvalidOperationException("Expressions Menu の先頭に、トグル1つ分の空きを作ってください。");
            int parameterCost = withWorldContacts ? 8 : 1;
            if (sourceParameters && sourceParameters.CalcTotalCost() + parameterCost > VRCExpressionParameters.MAX_PARAMETER_COST)
                throw new InvalidOperationException($"Expression Parameters に、同期用に {parameterCost} ビットの空きを作ってください。");

            string sourceFxPath = sourceFx ? AssetDatabase.GetAssetPath(sourceFx) : null;
            if (sourceFx && (!AssetDatabase.IsMainAsset(sourceFx) ||
                             !sourceFxPath.EndsWith(".controller", StringComparison.OrdinalIgnoreCase) ||
                             AssetDatabase.LoadAllAssetsAtPath(sourceFxPath).Any(EditorUtility.IsDirty)))
                throw new InvalidOperationException("既存の FX Controller とそのサブアセットを保存してください。");
            if (sourceFx && sourceFx.animationClips.Any(clip => clip &&
                    AnimationUtility.GetCurveBindings(clip).Any(binding => binding.propertyName == "material._SCMode" ||
                        binding.propertyName == "material._SCAmount" || binding.propertyName == "material._SCEnabled")))
                throw new InvalidOperationException("既存の FX が ShapeChange のオン／オフまたは形状を操作しています。");

            string controllerPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/ShapeChange Avatar FX.controller");
            string parametersPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/ShapeChange Parameters.asset");
            string menuPath = AssetDatabase.GenerateUniqueAssetPath(folder + "/ShapeChange Menu.asset");
            AnimatorController controller;
            VRCExpressionParameters parameters = null;
            VRCExpressionsMenu menu = null;
            GameObject contactsRoot = null;
            try
            {
                if (sourceFx)
                {
                    if (!AssetDatabase.CopyAsset(sourceFxPath, controllerPath))
                        throw new InvalidOperationException("既存の FX Controller を複製できません。");
                    controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
                    if (!controller)
                        throw new InvalidOperationException("複製した FX Controller を読み込めません。");
                    controller.AddLayer(ToggleLayer);
                }
                else
                {
                    controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
                }
                controller.AddParameter(parameter, withWorldContacts ? AnimatorControllerParameterType.Int : AnimatorControllerParameterType.Bool);
                var controllerLayers = controller.layers;
                var toggle = controllerLayers[controllerLayers.Length - 1];
                toggle.name = ToggleLayer;
                toggle.defaultWeight = 1f;
                controllerLayers[controllerLayers.Length - 1] = toggle;
                controller.layers = controllerLayers;
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
                if (withWorldContacts)
                {
                    AddWorldShapeStates(controller, toggle.stateMachine, root, mode);
                    AddWorldContactLayer(controller);
                }
                else
#endif
                    ShapeChangeAnimations.AddToggleStates(controller, toggle.stateMachine, root, mode);
                ShapeChangeLocomotion.AddLayer(controller, root, withWorldContacts ? (int?)null : mode);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssetIfDirty(controller);

                parameters = sourceParameters ? Object.Instantiate(sourceParameters) : ScriptableObject.CreateInstance<VRCExpressionParameters>();
                parameters.name = "ShapeChange Parameters";
                var copiedParameters = sourceParameters && parameters.parameters != null
                    ? parameters.parameters
                    : Array.Empty<VRCExpressionParameters.Parameter>();
                parameters.parameters = copiedParameters.Append(new VRCExpressionParameters.Parameter
                {
                    name = parameter,
                    valueType = withWorldContacts ? VRCExpressionParameters.ValueType.Int : VRCExpressionParameters.ValueType.Bool,
                    defaultValue = 0f,
                    saved = false,
                    networkSynced = true
                }).ToArray();
                AssetDatabase.CreateAsset(parameters, parametersPath);

                menu = sourceMenu ? Object.Instantiate(sourceMenu) : ScriptableObject.CreateInstance<VRCExpressionsMenu>();
                menu.name = "ShapeChange Menu";
                if (menu.controls == null) menu.controls = new List<VRCExpressionsMenu.Control>();
                menu.controls.Add(new VRCExpressionsMenu.Control
                {
                    name = "ShapeChange",
                    type = VRCExpressionsMenu.Control.ControlType.Toggle,
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = parameter },
                    value = withWorldContacts ? mode + 1 : 1
                });
                menu.Parameters = parameters;
                AssetDatabase.CreateAsset(menu, menuPath);
#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
                if (withWorldContacts)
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
                if (parameters && !EditorUtility.IsPersistent(parameters)) Object.DestroyImmediate(parameters);
                if (menu && !EditorUtility.IsPersistent(menu)) Object.DestroyImmediate(menu);
                throw;
            }

            if (contactsRoot) Undo.RegisterCreatedObjectUndo(contactsRoot, "Install ShapeChange World Contacts");
            Undo.RecordObject(descriptor, "Install ShapeChange Expressions");
            fxLayer.animatorController = controller;
            fxLayer.isDefault = false;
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
            descriptor.expressionParameters = parameters;
            descriptor.expressionsMenu = menu;
            descriptor.customExpressions = true;
            PrefabUtility.RecordPrefabInstancePropertyModifications(descriptor);
            EditorSceneManager.MarkSceneDirty(root.scene);
        }

        static VRCAvatarDescriptor.CustomAnimLayer DefaultLayer(VRCAvatarDescriptor.AnimLayerType type) =>
            new VRCAvatarDescriptor.CustomAnimLayer { type = type, isDefault = true };

#if SHAPECHANGE_VRCSDK_WORLD_CONTACTS
        static bool IsWorldInput(string parameter) =>
            parameter == ResetInput || (parameter != null && parameter.StartsWith(ActivateInput, StringComparison.Ordinal));

        static void AddWorldShapeStates(AnimatorController controller, AnimatorStateMachine machine, GameObject root, int defaultMode)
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

        static AnimatorStateTransition Connect(AnimatorState from, AnimatorState to, float duration = 0)
        {
            var transition = from.AddTransition(to);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = duration;
            transition.interruptionSource = TransitionInterruptionSource.None;
            return transition;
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
    }
}
#endif
