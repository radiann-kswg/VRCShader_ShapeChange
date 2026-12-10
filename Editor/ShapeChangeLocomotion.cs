using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace ShapeChange
{
    internal static class ShapeChangeLocomotion
    {
        internal const string LayerName = "ShapeChange Locomotion";
        internal const string ModeParameter = "ShapeChangeMode";
        const string LateralSpeed = "VelocityX";
        const string ForwardSpeed = "VelocityZ";
        const float MoveSpeed = 1.6f;
        const float RunSpeed = 4f;

        // Idle and moving cycle lengths in seconds, in ShapeChange mode order.
        static readonly Vector2[] Periods =
        {
            new Vector2(2.8f, 0.92f), new Vector2(3.2f, 1.12f),
            new Vector2(2.4f, 0.86f), new Vector2(3.4f, 2.15f),
            new Vector2(4.8f, 4.15f), new Vector2(2.25f, 0.72f),
            new Vector2(2.9f, 1.25f), new Vector2(4.2f, 3.4f),
            new Vector2(2.15f, 0.88f), new Vector2(2.8f, 1.25f),
            new Vector2(3.0f, 1.02f), new Vector2(2.05f, 0.76f),
            new Vector2(2.65f, 1.04f), new Vector2(2.45f, 0.68f),
            new Vector2(2.8f, 1.16f), new Vector2(2.55f, 1.06f)
        };

        static readonly Vector2[] Directions = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };
        static readonly string[] Properties = { "_SCLocoPhase", "_SCLocoWeight", "_SCLocoTravelX", "_SCLocoTravelZ" };

        internal static void AddLayer(AnimatorController controller, GameObject root, int? manualMode)
        {
            if (Periods.Length != ShapeChangeSetup.Modes.Length)
                throw new InvalidOperationException("形状と移動周期の数が一致していません。");
            if (controller.layers.Any(layer => layer.name == LayerName))
                throw new InvalidOperationException("形状別の移動レイヤーは設定済みです。");
            var bindings = ShapeChangeSetup.PreparedRendererPaths(root).SelectMany(path =>
                Properties.Select(property => EditorCurveBinding.FloatCurve(
                    path, typeof(SkinnedMeshRenderer), "material." + property))).ToArray();
            if (bindings.Length == 0)
                throw new InvalidOperationException("移動アニメーション用の Renderer が見つかりません。");
            RequireFloat(controller, LateralSpeed);
            RequireFloat(controller, ForwardSpeed);

            controller.AddLayer(LayerName);
            var layers = controller.layers;
            var layer = layers[layers.Length - 1];
            layer.defaultWeight = 1;
            layers[layers.Length - 1] = layer;
            controller.layers = layers;
            var machine = layer.stateMachine;
            var neutral = machine.AddState("Neutral");
            neutral.writeDefaultValues = false;
            neutral.motion = Clip(controller, bindings, "Reset locomotion", 1, 0, Vector2.zero, false);
            machine.defaultState = neutral;

            if (manualMode.HasValue)
            {
                var movement = MovementState(manualMode.Value);
                Connect(neutral, movement, AnimatorConditionMode.If, 0, ShapeChangeAnimations.ToggleParameter);
                Connect(movement, neutral, AnimatorConditionMode.IfNot, 0, ShapeChangeAnimations.ToggleParameter);
                return;
            }
            for (int mode = 0; mode < Periods.Length; mode++)
            {
                var movement = MovementState(mode);
                Connect(neutral, movement, AnimatorConditionMode.Equals, mode + 1, ModeParameter);
                Connect(movement, neutral, AnimatorConditionMode.NotEqual, mode + 1, ModeParameter);
            }

            AnimatorState MovementState(int mode)
            {
                var state = machine.AddState("Travel " + mode.ToString("00"));
                state.writeDefaultValues = false;
                state.motion = MovementTree(controller, bindings, mode);
                return state;
            }
        }

        static void RequireFloat(AnimatorController controller, string name)
        {
            var parameter = controller.parameters.FirstOrDefault(item => item.name == name);
            if (parameter == null)
                controller.AddParameter(name, AnimatorControllerParameterType.Float);
            else if (parameter.type != AnimatorControllerParameterType.Float)
                throw new InvalidOperationException(name + " の型を Float にしてください。");
        }

        static void Connect(AnimatorState from, AnimatorState to, AnimatorConditionMode condition, int value, string parameter)
        {
            var transition = from.AddTransition(to);
            transition.hasExitTime = false;
            transition.hasFixedDuration = true;
            transition.duration = 0.12f;
            transition.interruptionSource = TransitionInterruptionSource.None;
            transition.AddCondition(condition, value, parameter);
        }

        static BlendTree MovementTree(AnimatorController controller, EditorCurveBinding[] bindings, int mode)
        {
            string name = "Locomotion " + mode.ToString("00");
            var period = Periods[mode];
            var tree = new BlendTree
            {
                name = name,
                blendType = BlendTreeType.FreeformDirectional2D,
                blendParameter = LateralSpeed,
                blendParameterY = ForwardSpeed,
                useAutomaticThresholds = false
            };
            AssetDatabase.AddObjectToAsset(tree, controller);
            var children = new List<ChildMotion>
            {
                new ChildMotion
                {
                    motion = Clip(controller, bindings, name + " Idle", period.x, 0, Vector2.zero, true),
                    position = Vector2.zero,
                    timeScale = 1
                }
            };
            string[] headings = { "Right", "Forward", "Left", "Back" };
            // Rolling cycles cover roughly two circumferences at the nominal avatar size.
            float runRate = mode == 4 || mode == 7 ? RunSpeed / MoveSpeed : 1.65f;
            for (int i = 0; i < Directions.Length; i++)
            {
                var direction = Directions[i];
                var clip = Clip(controller, bindings, name + " " + headings[i], period.y, 1, direction, true);
                children.Add(new ChildMotion { motion = clip, position = direction * MoveSpeed, timeScale = 1 });
                children.Add(new ChildMotion { motion = clip, position = direction * RunSpeed, timeScale = runRate });
            }
            tree.children = children.ToArray();
            return tree;
        }

        static AnimationClip Clip(AnimatorController controller, EditorCurveBinding[] bindings, string name,
            float duration, float weight, Vector2 direction, bool loop)
        {
            var clip = new AnimationClip { name = name };
            AssetDatabase.AddObjectToAsset(clip, controller);
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);
            var channels = new[]
            {
                AnimationCurve.Linear(0, 0, duration, loop ? 1 : 0),
                AnimationCurve.Constant(0, duration, weight),
                AnimationCurve.Constant(0, duration, direction.x),
                AnimationCurve.Constant(0, duration, direction.y)
            };
            var curves = new AnimationCurve[bindings.Length];
            for (int offset = 0; offset < curves.Length; offset += channels.Length)
                Array.Copy(channels, 0, curves, offset, channels.Length);
            AnimationUtility.SetEditorCurves(clip, bindings, curves);
            return clip;
        }
    }
}
