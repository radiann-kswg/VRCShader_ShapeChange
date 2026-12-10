using System;
using System.Collections.Generic;
using UdonSharp;
using UdonSharp.Compiler;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.Contact.Components;

namespace NumberTales.ShapeChange
{
    public static class ShapeChangeWorldContactSetup
    {
        private const string UndoName = "Add ShapeChange avatar contact buttons";

        public static ShapeChangeWorldContact AddController(Transform parent)
        {
            RequireProgram(typeof(ShapeChangeWorldContact));
            var source = new GameObject("ShapeChange Local Contact");
            Undo.RegisterCreatedObjectUndo(source, UndoName);
            source.transform.SetParent(parent, false);
            var sender = Undo.AddComponent<VRCContactSender>(source);
            sender.enabled = false;
            sender.shapeType = ContactBase.ShapeType.Sphere;
            sender.radius = .15f;
            sender.contentTypes = DynamicsUsageFlags.Avatar;
            sender.collisionTags = new List<string> { "RadianNShapeChangeIdle" };
            var controller = UdonSharpUndo.AddComponent<ShapeChangeWorldContact>(source);
            controller.sender = sender;
            UdonSharpEditorUtility.CopyProxyToUdon(controller);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(controller);
            backing.SyncMethod = VRC.SDKBase.Networking.SyncType.None;
            EditorUtility.SetDirty(backing);
            return controller;
        }

        [MenuItem("Tools/ShapeChange/Create World Contact Demo")]
        public static void CreateDemo()
        {
            var scene = SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode ||
                StageUtility.GetCurrentStageHandle() != StageUtility.GetMainStageHandle() || !scene.isLoaded)
                throw new InvalidOperationException("Open a Worlds scene in Edit mode.");

            RequireProgram(typeof(ShapeChangeWorldContactButton));
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(UndoName);
            try
            {
                var root = new GameObject("ShapeChange World Contact Demo");
                Undo.RegisterCreatedObjectUndo(root, UndoName);
                var controller = AddController(root.transform);
                for (int mode = 0; mode < ShapeChangeWorldContact.ModeCount; mode++)
                    AddButton(root.transform, controller, mode, new Vector3(mode % 4 * .24f, 1.6f - mode / 4 * .21f, 0));
                AddButton(root.transform, controller, -1, new Vector3(.36f, .72f, 0));
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject = root;
                Undo.CollapseUndoOperations(group);
            }
            catch
            {
                Undo.RevertAllDownToGroup(group);
                throw;
            }
        }

        private static void AddButton(Transform parent, ShapeChangeWorldContact controller, int mode, Vector3 position)
        {
            var button = GameObject.CreatePrimitive(PrimitiveType.Cube);
            button.name = mode < 0 ? "Off" : "Shape " + mode.ToString("00");
            Undo.RegisterCreatedObjectUndo(button, UndoName);
            button.transform.SetParent(parent, false);
            button.transform.localPosition = position;
            button.transform.localScale = new Vector3(.18f, .14f, .07f);
            var behaviour = UdonSharpUndo.AddComponent<ShapeChangeWorldContactButton>(button);
            behaviour.controller = controller;
            behaviour.mode = mode;
            UdonSharpEditorUtility.CopyProxyToUdon(behaviour);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(behaviour);
            backing.interactText = button.name;
            backing.proximity = 2;
            EditorUtility.SetDirty(backing);
        }

        private static void RequireProgram(Type type)
        {
            var program = UdonSharpProgramAsset.GetProgramAssetForClass(type);
            if (!program) throw new InvalidOperationException("Import the World Avatar Contact sample with its Udon programs.");
            if (program.GetRealProgram() == null) UdonSharpCompilerV1.CompileSync();
            if (program.GetRealProgram() == null) throw new InvalidOperationException("Check the Console for UdonSharp errors.");
        }
    }
}
