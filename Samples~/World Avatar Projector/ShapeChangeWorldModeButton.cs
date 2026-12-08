using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace NumberTales.ShapeChange
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ShapeChangeWorldModeButton : UdonSharpBehaviour
    {
        [Range(-1, ShapeChangeWorldProjector.ModeCount - 1)]
        public int mode;
        public ShapeChangeWorldProjector controller;

        public override void Interact()
        {
            if (Utilities.IsValid(controller)) controller.SelectMode(mode);
        }
    }
}
