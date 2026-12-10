using UdonSharp;
using UnityEngine;
using VRC.SDK3.Dynamics.Contact.Components;
using VRC.SDKBase;

namespace NumberTales.ShapeChange
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class ShapeChangeWorldContact : UdonSharpBehaviour
    {
        public const int ModeCount = 16;
        public VRCContactSender sender;

        private const int NoRequest = -2;
        private const float RearmSeconds = .12f;
        private const float PulseSeconds = .45f;
        private int pendingMode = NoRequest;
        private float nextPulse;
        private float pulseEnd;
        private readonly string[] tags = new string[1];

        public void SelectMode(int mode)
        {
            if (mode < -1 || mode >= ModeCount || !Utilities.IsValid(sender) ||
                !Utilities.IsValid(Networking.LocalPlayer)) return;

            // Let the previous Constant receiver clear before sending another tag.
            sender.enabled = false;
            pendingMode = mode;
            nextPulse = Time.unscaledTime + RearmSeconds;
        }

        private void PostLateUpdate()
        {
            if (!Utilities.IsValid(sender)) return;
            if (pendingMode == NoRequest && !sender.enabled) return;

            VRCPlayerApi player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player))
            {
                StopPulse();
                return;
            }

            float now = Time.unscaledTime;
            if (pendingMode != NoRequest)
            {
                if (now < nextPulse) return;
                tags[0] = pendingMode < 0 ? "RadianNShapeChangeOff" :
                    "RadianNShapeChangeOn" + pendingMode.ToString("00");
                pendingMode = NoRequest;
                sender.transform.position = player.GetPosition();
                sender.UpdateCollisionTags(tags);
                sender.enabled = true;
                pulseEnd = now + PulseSeconds;
                return;
            }

            if (now >= pulseEnd) sender.enabled = false;
            else sender.transform.position = player.GetPosition();
        }

        public override void OnAvatarChanged(VRCPlayerApi player)
        {
            if (Utilities.IsValid(player) && player.isLocal) StopPulse();
        }

        private void OnDisable() => StopPulse();

        private void StopPulse()
        {
            pendingMode = NoRequest;
            if (Utilities.IsValid(sender)) sender.enabled = false;
        }
    }
}
