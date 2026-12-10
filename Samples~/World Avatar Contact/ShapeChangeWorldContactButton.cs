using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace NumberTales.ShapeChange
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ShapeChangeWorldContactButton : UdonSharpBehaviour
    {
        [Range(-1, ShapeChangeWorldContact.ModeCount - 1)] public int mode;
        public ShapeChangeWorldContact controller;

        public override void Interact()
        {
            if (Utilities.IsValid(controller)) controller.SelectMode(mode);
        }
    }
}
