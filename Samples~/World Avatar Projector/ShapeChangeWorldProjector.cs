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
        public Camera redrawCamera;
        public Shader redrawShader;
        public GameObject redrawDisplay;
        public Transform redrawSphere;
        public Shader sphereCaptureShader;
        public Camera appearanceCamera;
        public RenderTexture appearanceFront;
        public RenderTexture appearanceBack;

        [UdonSynced] private int selectedPlayer = -1;
        [UdonSynced] private int selectedMode = -1;
        private bool configured;
        private bool redrawConfigured;
        private bool capturingSphere;
        private readonly Vector3[] rigPositions = new Vector3[15];
        private readonly Vector4[] bonePositions = new Vector4[15];
        private int appearanceSubject = -1;
        private int appearanceCapturePhase;
        private float nextAppearanceCapture;
        private const string RedrawProperty = "_UdonShapeChangeWorld";
        private VRCPlayerApi[] players = new VRCPlayerApi[16];

        private void Start()
        {
            configured = Utilities.IsValid(remoteProjector) && Utilities.IsValid(localProjector) &&
                Utilities.IsValid(mirror) && Utilities.IsValid(projectorMaterial);
            redrawConfigured = Utilities.IsValid(redrawCamera) && Utilities.IsValid(redrawShader) &&
                Utilities.IsValid(redrawDisplay);
            SetVisible(false, false, false);
            if (!configured)
            {
                Debug.LogError("World Avatar Projector requires two Projectors, a mirror and one dedicated material.");
                return;
            }

            if (redrawConfigured)
            {
                redrawCamera.SetReplacementShader(redrawShader, "RenderType");
                foreach (string property in redrawDefaults)
                    VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + property), projectorMaterial.GetFloat("_SC" + property));
                VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "Frame"), projectorMaterial.GetVector("_SCFrame"));
                VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "Measure"), projectorMaterial.GetVector("_SCMeasure"));
                VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "Head"), projectorMaterial.GetVector("_SCHead"));
                VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "InternalNormalBlend"), projectorMaterial.GetFloat("_ShapeDeformNormals"));
                VRCShader.SetGlobalTexture(VRCShader.PropertyToID(RedrawProperty + "PanelProfile"), Texture2D.blackTexture);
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
            SetVisible(false, false, false);
        }

        public override void PostLateUpdate()
        {
            if (!configured || selectedMode < 0) return;

            VRCPlayerApi subject = VRCPlayerApi.GetPlayerById(selectedPlayer);
            if (!Utilities.IsValid(subject))
            {
                SetVisible(false, false, false);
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
                SetVisible(false, false, false);
                return;
            }

            Transform projector = subject.isLocal ? localProjector : remoteProjector;
            projector.SetPositionAndRotation(origin + Vector3.up * (0.5f * height) - forward * 4f,
                Quaternion.LookRotation(forward, Vector3.up));
            projectorMaterial.SetVector("_ShapeSubjectOrigin", new Vector4(origin.x, origin.y, origin.z, height));
            projectorMaterial.SetFloat("_ShapeClipSource", clipSharedLayer ? 1f : 0f);
            projectorMaterial.SetVector("_ShapeSubjectRight", right);
            projectorMaterial.SetVector("_ShapeSubjectForward", forward);
            Vector3 displayOffset = mirror.right * (0.66f * height);
            projectorMaterial.SetVector("_ShapeViewOffset", displayOffset);
            bool worldAppearance = HasWorldAppearance();
            bool closed = worldAppearance && (selectedMode < 9 || selectedMode >= 14);
            bool legacySphere = !worldAppearance && UsesClosedSphere();
            float size = Mathf.Max(0.05f, projectorMaterial.GetFloat("_SCSize"));
            int playerMask = subject.isLocal ? 1 << 18 : 1 << 9;

            if (closed || legacySphere)
            {
                Vector3 position = origin + displayOffset;
                float scale = 0.62f * height;
                if (legacySphere)
                {
                    float radius = 0.35f * size * scale;
                    position += Vector3.up * radius;
                    scale = radius * 2f;
                }
                redrawSphere.SetPositionAndRotation(position, Quaternion.LookRotation(forward, Vector3.up));
                redrawSphere.localScale = Vector3.one * scale;
            }
            SetVisible(subject.isLocal, !subject.isLocal, closed || legacySphere);
            if (!redrawConfigured) return;
            redrawCamera.cullingMask = playerMask | (closed ? 1 << redrawSphere.gameObject.layer : 0);
            float inflation = projectorMaterial.GetFloat("_SCInflation");
            float halfView = selectedMode == 3 ? Mathf.Max(0.56f, 0.34f * inflation) : 0.54f;
            redrawCamera.orthographicSize = (legacySphere ? 0.66f : worldAppearance ? halfView * Mathf.Max(0.85f, size) : 1.15f) * height;
            redrawCamera.farClipPlane = 6f * height;
            bool horizontal = selectedMode == 9 || selectedMode == 13;
            float centerHeight = horizontal ? 0.04f : worldAppearance ? 0.32f * size : 0.55f;
            Vector3 framing = origin + (worldAppearance ? displayOffset : Vector3.zero) + Vector3.up * (centerHeight * height);
            Vector3 view = forward * 3f + Vector3.up * (horizontal ? 2.4f : selectedMode == 6 ? 1.75f : 0.24f);
            redrawCamera.transform.SetPositionAndRotation(framing + view * height, Quaternion.LookRotation(-view, Vector3.up));
            VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "Origin"), new Vector4(origin.x, origin.y, origin.z, height));
            VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "Right"), right);
            VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "Forward"), forward);
            VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "Clip"), clipSharedLayer ? 1f : 0f);
            VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "Display"),
                worldAppearance ? new Vector4(displayOffset.x, displayOffset.y, displayOffset.z, 0.62f) : Vector4.zero);
            if (worldAppearance) UpdateWorldAppearance(subject, playerMask, origin, height, right, forward);
            VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "Closed"), closed ? 1f : 0f);
        }

        private bool HasWorldAppearance()
        {
            return Utilities.IsValid(appearanceCamera) && Utilities.IsValid(appearanceFront) &&
                Utilities.IsValid(appearanceBack) && Utilities.IsValid(sphereCaptureShader) && Utilities.IsValid(redrawSphere);
        }

        private void UpdateWorldAppearance(VRCPlayerApi subject, int playerMask, Vector3 origin, float height, Vector3 right, Vector3 forward)
        {
            rigPositions[0] = subject.GetBonePosition(HumanBodyBones.Hips);
            rigPositions[1] = subject.GetBonePosition(HumanBodyBones.Neck);
            rigPositions[2] = subject.GetBonePosition(HumanBodyBones.Head);
            rigPositions[3] = subject.GetBonePosition(HumanBodyBones.LeftUpperArm);
            rigPositions[4] = subject.GetBonePosition(HumanBodyBones.LeftLowerArm);
            rigPositions[5] = subject.GetBonePosition(HumanBodyBones.LeftHand);
            rigPositions[6] = subject.GetBonePosition(HumanBodyBones.RightUpperArm);
            rigPositions[7] = subject.GetBonePosition(HumanBodyBones.RightLowerArm);
            rigPositions[8] = subject.GetBonePosition(HumanBodyBones.RightHand);
            rigPositions[9] = subject.GetBonePosition(HumanBodyBones.LeftUpperLeg);
            rigPositions[10] = subject.GetBonePosition(HumanBodyBones.LeftLowerLeg);
            rigPositions[11] = subject.GetBonePosition(HumanBodyBones.LeftFoot);
            rigPositions[12] = subject.GetBonePosition(HumanBodyBones.RightUpperLeg);
            rigPositions[13] = subject.GetBonePosition(HumanBodyBones.RightLowerLeg);
            rigPositions[14] = subject.GetBonePosition(HumanBodyBones.RightFoot);
            for (int i = 0; i < rigPositions.Length; i++)
            {
                Vector3 bone = rigPositions[i];
                Vector3 relative = (bone - origin) / height;
                bonePositions[i] = bone != Vector3.zero
                    ? new Vector4(Vector3.Dot(relative, right), relative.y, Vector3.Dot(relative, forward), 1)
                    : Vector4.zero;
            }
            VRCShader.SetGlobalVectorArray(VRCShader.PropertyToID(RedrawProperty + "Bones"), bonePositions);

            if (appearanceSubject != subject.playerId)
            {
                ClearWorldAppearance();
                appearanceSubject = subject.playerId;
                appearanceCamera.SetReplacementShader(sphereCaptureShader, "RenderType");
            }

            // Capture each side on a normal camera frame, then publish the pair.
            if (appearanceCapturePhase == 2)
            {
                appearanceCamera.enabled = false;
                appearanceCapturePhase = 0;
                VRCShader.SetGlobalTexture(VRCShader.PropertyToID(RedrawProperty + "Front"), appearanceFront);
                VRCShader.SetGlobalTexture(VRCShader.PropertyToID(RedrawProperty + "Back"), appearanceBack);
                VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "AppearanceReady"), 1f);
            }

            bool front = appearanceCapturePhase == 0;
            if (front && Time.time < nextAppearanceCapture) return;
            if (front) nextAppearanceCapture = Time.time + 0.08f;

            appearanceCamera.cullingMask = playerMask;
            appearanceCamera.orthographicSize = 0.75f * height;
            appearanceCamera.farClipPlane = 6f * height;
            appearanceCamera.targetTexture = front ? appearanceFront : appearanceBack;
            Vector3 facing = front ? forward : -forward;
            Vector3 center = origin + Vector3.up * (0.55f * height);
            appearanceCamera.transform.SetPositionAndRotation(center + facing * (3f * height),
                Quaternion.LookRotation(-facing, Vector3.up));
            appearanceCamera.enabled = true;
            appearanceCapturePhase++;
        }

        private void ClearWorldAppearance()
        {
            if (!Utilities.IsValid(appearanceCamera)) return;
            appearanceCamera.enabled = false;
            appearanceCapturePhase = 0;
            VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "AppearanceReady"), 0f);
            VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "Closed"), 0f);
            appearanceSubject = -1;
            nextAppearanceCapture = 0;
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
                SetVisible(false, false, false);
                return;
            }

            projectorMaterial.SetFloat("_SCMode", selectedMode);
            if (!redrawConfigured) return;
            bool sphere = !HasWorldAppearance() && UsesClosedSphere();
            if (sphere != capturingSphere)
            {
                redrawCamera.SetReplacementShader(sphere ? sphereCaptureShader : redrawShader, "RenderType");
                capturingSphere = sphere;
            }
            redrawCamera.backgroundColor = sphere ? Color.clear : new Color(0.095f, 0.078f, 0.068f);
            VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "SphereActive"), sphere ? 1f : 0f);
            VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + "Mode"), selectedMode);
            VRCShader.SetGlobalVector(VRCShader.PropertyToID(RedrawProperty + "BoxAspect"), projectorMaterial.GetVector("_SCBoxAspect"));
            foreach (string parameter in redrawParameters)
                VRCShader.SetGlobalFloat(VRCShader.PropertyToID(RedrawProperty + parameter), projectorMaterial.GetFloat("_SC" + parameter));
        }

        private readonly string[] redrawParameters =
        {
            "Size", "NormalBlend", "Inflation", "Thickness", "Layer", "PressSpread", "PanelWidth", "ClothBend", "SmoothEnvelope"
        };
        private readonly string[] redrawDefaults =
        {
            "Enabled", "Ready", "Amount", "Upright", "PreserveSurface", "SurfaceFollow", "HeadFront",
            "PanelBottom", "BodyBase", "FaceStart", "FaceCoverage"
        };

        private bool UsesClosedSphere()
        {
            return selectedMode == 4 && redrawConfigured && Utilities.IsValid(redrawSphere) &&
                Utilities.IsValid(sphereCaptureShader);
        }

        private void SetVisible(bool showLocal, bool showRemote, bool showSphere)
        {
            if (!showLocal && !showRemote) ClearWorldAppearance();
            bool keepParts = HasWorldAppearance() && (selectedMode == 2 || selectedMode == 3 || selectedMode == 5);
            bool localProjection = showLocal && (!showSphere || keepParts);
            bool remoteProjection = showRemote && (!showSphere || keepParts);
            if (Utilities.IsValid(localProjector) && localProjector.gameObject.activeSelf != localProjection)
                localProjector.gameObject.SetActive(localProjection);
            if (Utilities.IsValid(remoteProjector) && remoteProjector.gameObject.activeSelf != remoteProjection)
                remoteProjector.gameObject.SetActive(remoteProjection);
            if (Utilities.IsValid(redrawSphere) && redrawSphere.gameObject.activeSelf != showSphere)
                redrawSphere.gameObject.SetActive(showSphere);
            if (redrawConfigured)
            {
                bool visible = showLocal || showRemote;
                if (redrawCamera.enabled != visible) redrawCamera.enabled = visible;
                if (redrawDisplay.activeSelf != visible) redrawDisplay.SetActive(visible);
            }
        }
    }
}
