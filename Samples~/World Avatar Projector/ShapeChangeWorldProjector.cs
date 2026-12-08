using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace NumberTales.ShapeChange
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class ShapeChangeWorldProjector : UdonSharpBehaviour
    {
        public const int ModeCount = 16;

        public Transform remoteProjector;
        public Transform localProjector;
        public Transform mirror;
        public Material projectorMaterial;

        [UdonSynced] private int selectedPlayer = -1;
        [UdonSynced] private int selectedMode = -1;
        private bool configured;
        private VRCPlayerApi[] players = new VRCPlayerApi[16];

        private void Start()
        {
            configured = Utilities.IsValid(remoteProjector) && Utilities.IsValid(localProjector) &&
                Utilities.IsValid(mirror) && Utilities.IsValid(projectorMaterial);
            SetVisible(false, false);
            if (!configured)
            {
                Debug.LogError("World Avatar Projector requires two Projectors, a mirror and one dedicated material.");
                return;
            }

            ApplyMode();
        }

        public void SelectMode(int mode)
        {
            if (!configured || mode < -1 || mode >= ModeCount) return;

            if (Networking.IsOwner(gameObject))
                SetSelection(Networking.LocalPlayer, mode);
            else
                SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(SelectForCaller), mode);
        }

        [NetworkCallable]
        public void SelectForCaller(int mode)
        {
            if (!configured || !Networking.IsOwner(gameObject) || !NetworkCalling.InNetworkCall ||
                mode < -1 || mode >= ModeCount) return;

            SetSelection(NetworkCalling.CallingPlayer, mode);
        }

        private void SetSelection(VRCPlayerApi caller, int mode)
        {
            if (!Utilities.IsValid(caller)) return;
            if (mode < 0 && caller.playerId != selectedPlayer) return;

            selectedPlayer = mode < 0 ? -1 : caller.playerId;
            selectedMode = mode;
            ApplyMode();
            RequestSerialization();
        }

        public override void OnDeserialization()
        {
            if (configured) ApplyMode();
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (Networking.IsOwner(gameObject) && player.playerId == selectedPlayer) ClearSelection();
        }

        public override void OnOwnershipTransferred(VRCPlayerApi newOwner)
        {
            if (Utilities.IsValid(newOwner) && newOwner.isLocal && selectedMode >= 0 &&
                !Utilities.IsValid(VRCPlayerApi.GetPlayerById(selectedPlayer))) ClearSelection();
        }

        private void OnDisable()
        {
            SetVisible(false, false);
        }

        public override void PostLateUpdate()
        {
            if (!configured || selectedMode < 0) return;

            VRCPlayerApi subject = VRCPlayerApi.GetPlayerById(selectedPlayer);
            if (!Utilities.IsValid(subject))
            {
                SetVisible(false, false);
                return;
            }

            float height = subject.GetAvatarEyeHeightAsMeters() * 1.10f;
            Vector3 origin = subject.GetPosition();
            Vector3 forward = Facing(subject);
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            // Layer 18 contains only the local avatar. With two players, layer 9 has only the other avatar.
            bool clipSharedLayer = !subject.isLocal && VRCPlayerApi.GetPlayerCount() != 2;
            if (!(height >= 0.1f) || (clipSharedLayer && SharesSource(origin, height, right, forward)))
            {
                SetVisible(false, false);
                return;
            }

            Transform projector = subject.isLocal ? localProjector : remoteProjector;
            projector.SetPositionAndRotation(origin + Vector3.up * (0.5f * height) - forward * 4f,
                Quaternion.LookRotation(forward, Vector3.up));
            projectorMaterial.SetVector("_ShapeSubjectOrigin", new Vector4(origin.x, origin.y, origin.z, height));
            projectorMaterial.SetFloat("_ShapeClipSource", clipSharedLayer ? 1f : 0f);
            projectorMaterial.SetVector("_ShapeSubjectRight", right);
            projectorMaterial.SetVector("_ShapeSubjectForward", forward);
            projectorMaterial.SetVector("_ShapeViewOffset", mirror.right * (0.66f * height));
            SetVisible(subject.isLocal, !subject.isLocal);
        }

        private Vector3 Facing(VRCPlayerApi player)
        {
            Vector3 forward = Vector3.ProjectOnPlane(player.GetRotation() * Vector3.forward, Vector3.up).normalized;
            return forward.sqrMagnitude > 0.01f ? forward : Vector3.forward;
        }

        private bool SharesSource(Vector3 origin, float height, Vector3 right, Vector3 forward)
        {
            int count = VRCPlayerApi.GetPlayerCount();
            if (count > players.Length) players = new VRCPlayerApi[count];
            VRCPlayerApi.GetPlayers(players);
            for (int index = 0; index < count; index++)
            {
                VRCPlayerApi player = players[index];
                if (!Utilities.IsValid(player) || player.isLocal || player.playerId == selectedPlayer) continue;

                // Match the shader's normalized bounds, rotated into the subject's frame.
                float otherHeight = player.GetAvatarEyeHeightAsMeters() * 1.10f;
                if (!(otherHeight >= 0.1f)) otherHeight = Mathf.Max(1.6f, height);
                Vector3 separation = player.GetPosition() - origin;
                if (separation.y > 1.30f * height + 0.24f * otherHeight ||
                    separation.y < -0.24f * height - 1.30f * otherHeight) continue;

                Vector3 otherForward = Facing(player);
                Vector3 otherRight = Vector3.Cross(Vector3.up, otherForward);
                float width = 0.85f * height + otherHeight *
                    (0.85f * Mathf.Abs(Vector3.Dot(right, otherRight)) + 0.75f * Mathf.Abs(Vector3.Dot(right, otherForward)));
                float depth = 0.75f * height + otherHeight *
                    (0.85f * Mathf.Abs(Vector3.Dot(forward, otherRight)) + 0.75f * Mathf.Abs(Vector3.Dot(forward, otherForward)));
                if (Mathf.Abs(Vector3.Dot(separation, right)) <= width &&
                    Mathf.Abs(Vector3.Dot(separation, forward)) <= depth) return true;
            }

            return false;
        }

        private void ClearSelection()
        {
            selectedMode = -1;
            selectedPlayer = -1;
            if (configured) ApplyMode();
            RequestSerialization();
        }

        private void ApplyMode()
        {
            if (selectedMode < 0)
            {
                SetVisible(false, false);
                return;
            }

            projectorMaterial.SetFloat("_SCMode", selectedMode);
        }

        private void SetVisible(bool showLocal, bool showRemote)
        {
            if (Utilities.IsValid(localProjector) && localProjector.gameObject.activeSelf != showLocal)
                localProjector.gameObject.SetActive(showLocal);
            if (Utilities.IsValid(remoteProjector) && remoteProjector.gameObject.activeSelf != showRemote)
                remoteProjector.gameObject.SetActive(showRemote);
        }
    }
}
