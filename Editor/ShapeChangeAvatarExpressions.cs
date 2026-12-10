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
using Object = UnityEngine.Object;

namespace ShapeChange
{
    public static class ShapeChangeAvatarExpressions
    {
        const string ToggleLayer = "ShapeChange";
        const string Parameter = ShapeChangeAnimations.ToggleParameter;
        const string ModeParameter = ShapeChangeLocomotion.ModeParameter;

        internal static bool CanInstall(GameObject root) =>
            root && !EditorApplication.isPlayingOrWillChangePlaymode && root.scene.IsValid() &&
            !EditorUtility.IsPersistent(root) && root.GetComponent<VRCAvatarDescriptor>();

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

        public static void Install(GameObject root, int mode)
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
            if (existingParameters.Any(item => item != null && item.name == Parameter) ||
                (sourceFx && (sourceFx.parameters.Any(item => item.name == Parameter) ||
                              sourceFx.layers.Any(layer => layer.name == ToggleLayer))))
                throw new InvalidOperationException("既存の ShapeChange パラメーターまたはレイヤーがあります。");
            if (sourceMenu && sourceMenu.controls != null && sourceMenu.controls.Count >= VRCExpressionsMenu.MAX_CONTROLS)
                throw new InvalidOperationException("Expressions Menu の先頭に、トグル1つ分の空きを作ってください。");
            if (sourceParameters && sourceParameters.CalcTotalCost() >= VRCExpressionParameters.MAX_PARAMETER_COST)
                throw new InvalidOperationException("Expression Parameters に、同期 Bool 1つ分の空きを作ってください。");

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
                controller.AddParameter(Parameter, AnimatorControllerParameterType.Bool);
                var controllerLayers = controller.layers;
                var toggle = controllerLayers[controllerLayers.Length - 1];
                toggle.name = ToggleLayer;
                toggle.defaultWeight = 1f;
                controllerLayers[controllerLayers.Length - 1] = toggle;
                controller.layers = controllerLayers;
                ShapeChangeAnimations.AddToggleStates(controller, toggle.stateMachine, root, mode);
                ShapeChangeLocomotion.AddLayer(controller, root, mode);
                EditorUtility.SetDirty(controller);
                AssetDatabase.SaveAssetIfDirty(controller);

                parameters = sourceParameters ? Object.Instantiate(sourceParameters) : ScriptableObject.CreateInstance<VRCExpressionParameters>();
                parameters.name = "ShapeChange Parameters";
                var copiedParameters = sourceParameters && parameters.parameters != null
                    ? parameters.parameters
                    : Array.Empty<VRCExpressionParameters.Parameter>();
                parameters.parameters = copiedParameters.Append(new VRCExpressionParameters.Parameter
                {
                    name = Parameter,
                    valueType = VRCExpressionParameters.ValueType.Bool,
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
                    parameter = new VRCExpressionsMenu.Control.Parameter { name = Parameter },
                    value = 1f
                });
                menu.Parameters = parameters;
                AssetDatabase.CreateAsset(menu, menuPath);
            }
            catch
            {
                foreach (string path in new[] { controllerPath, parametersPath, menuPath })
                    if (AssetDatabase.LoadMainAssetAtPath(path)) AssetDatabase.DeleteAsset(path);
                if (parameters && !EditorUtility.IsPersistent(parameters)) Object.DestroyImmediate(parameters);
                if (menu && !EditorUtility.IsPersistent(menu)) Object.DestroyImmediate(menu);
                throw;
            }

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
    }
}
#endif
