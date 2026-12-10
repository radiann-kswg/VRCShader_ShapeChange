using UdonSharp;
using UnityEngine;
using VRC.SDK3.UdonNetworkCalling;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

namespace NumberTales.ShapeChange.Worlds
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public sealed class AvatarCube : UdonSharpBehaviour
    {
        public Transform captureSpawn;
        public Transform returnSpawn;
        public Camera faceCamera;
        public Renderer faceRenderer;
        public GameObject cubeRoot;
        public RenderTexture bodyCapture;

        private const int PlayerLayerMask = 1 << 9;
        private const float CaptureInterval = 0.05f;
        private const float BoothRadius = 2.25f;
        private const float AdmissionTimeout = 8f;
        private const float EntryRange = 5f;

        private Vector3[] sampledBones = new Vector3[18];
        private Vector4[] projectedBones = new Vector4[18];
        private Renderer cubeRenderer;
        private RenderTexture faceCapture;
        private MaterialPropertyBlock cubeProperties;
        private bool riggedCube;
        private bool loggedFirstRigCapture;
        private bool loggedCrouch;
        private float tallestRigPose;
        private Color faceBackground = new Color(0.061f, 0.082f, 0.110f, 1f);

        [UdonSynced] private int subjectId = -1;
        [UdonSynced] private int generation;

        private bool configured;
        private bool awaitingEntry;
        private bool localInBooth;
        private bool loggedFirstCapture;
        private int requestedGeneration;
        private int appliedGeneration = -1;
        private int changePositionFrame;
        private float admitUntil;
        private float requestUntil;
        private float nextCapture;
        private VRCPlayerApi[] nearbyPlayers = new VRCPlayerApi[16];

        private void Start()
        {
            if (!Utilities.IsValid(captureSpawn) || !Utilities.IsValid(returnSpawn) ||
                !Utilities.IsValid(faceCamera) || !Utilities.IsValid(faceCamera.targetTexture) ||
                !Utilities.IsValid(faceRenderer) || !Utilities.IsValid(cubeRoot))
            {
                Debug.LogError("[ShapeChange Worlds] Cube requires a capture booth, return point, camera with an RT, and cube renderer.");
                return;
            }

            faceCamera.enabled = false;
            faceCapture = faceCamera.targetTexture;
            faceCamera.cullingMask = PlayerLayerMask;
            faceCamera.clearFlags = CameraClearFlags.SolidColor;
            faceCamera.backgroundColor = faceBackground;
            faceCamera.orthographic = true;
            faceCamera.stereoTargetEye = StereoTargetEyeMask.None;
            faceCamera.useOcclusionCulling = false;
            faceCamera.allowMSAA = false;
            faceCamera.allowHDR = false;
            faceCamera.aspect = 1f;
            faceCamera.nearClipPlane = 0.015f;

            MaterialPropertyBlock face = new MaterialPropertyBlock();
            faceRenderer.GetPropertyBlock(face);
            face.SetTexture("_MainTex", faceCamera.targetTexture);
            faceRenderer.SetPropertyBlock(face);

            cubeRenderer = cubeRoot.GetComponent<MeshRenderer>();
            riggedCube = Utilities.IsValid(cubeRenderer) && Utilities.IsValid(bodyCapture);
            if (riggedCube)
            {
                cubeProperties = new MaterialPropertyBlock();
                cubeRenderer.GetPropertyBlock(cubeProperties);
                cubeProperties.SetTexture("_MainTex", bodyCapture);
                cubeProperties.SetTexture("_FaceTex", faceCapture);
            }
            configured = true;
            ApplyState();
            Debug.Log("[ShapeChange Worlds] Cube capture ready (regular camera, remote Player layer).");
        }

        public override void Interact()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!configured || !Utilities.IsValid(local) || subjectId >= 0 || localInBooth) return;
            awaitingEntry = true;
            requestedGeneration = generation;
            requestUntil = Time.time + AdmissionTimeout;
            Debug.Log("[ShapeChange Worlds] Entry requested by player " + local.playerId);

            if (Networking.IsOwner(gameObject)) GrantEntry(local, generation);
            else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(_RequestEntry), generation);
        }

        [NetworkCallable(maxEventsPerSecond: 2)]
        public void _RequestEntry(int currentGeneration)
        {
            GrantEntry(NetworkCalling.CallingPlayer, currentGeneration);
        }

        private void GrantEntry(VRCPlayerApi requester, int currentGeneration)
        {
            if (!configured || !Networking.IsOwner(gameObject) || subjectId >= 0 ||
                generation != currentGeneration || !Utilities.IsValid(requester) ||
                (requester.GetPosition() - transform.position).sqrMagnitude > EntryRange * EntryRange) return;

            subjectId = requester.playerId;
            generation++;
            Debug.Log("[ShapeChange Worlds] Cube slot assigned to player " + subjectId + ", generation " + generation);
            RequestSerialization();
            ApplyState();
        }

        public void _Exit()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!configured || !Utilities.IsValid(local) || subjectId != local.playerId) return;
            awaitingEntry = false;
            if (localInBooth)
            {
                localInBooth = false;
                local.TeleportTo(returnSpawn.position, returnSpawn.rotation);
            }
            if (Networking.IsOwner(gameObject)) ClearSlot();
            else SendCustomNetworkEvent(NetworkEventTarget.Owner, nameof(_RequestExit), generation);
        }

        [NetworkCallable(maxEventsPerSecond: 2)]
        public void _RequestExit(int currentGeneration)
        {
            VRCPlayerApi requester = NetworkCalling.CallingPlayer;
            if (Networking.IsOwner(gameObject) && generation == currentGeneration &&
                Utilities.IsValid(requester) && subjectId == requester.playerId) ClearSlot();
        }

        private void ClearSlot()
        {
            Debug.Log("[ShapeChange Worlds] Releasing player " + subjectId + " from the cube.");
            subjectId = -1;
            generation++;
            RequestSerialization();
            ApplyState();
        }

        public override void OnDeserialization()
        {
            ApplyState();
        }

        public override void OnOwnershipTransferred(VRCPlayerApi player)
        {
            if (Utilities.IsValid(player) && player.isLocal) admitUntil = Time.time + AdmissionTimeout;
        }

        public override void OnPlayerLeft(VRCPlayerApi player)
        {
            if (Networking.IsOwner(gameObject) && subjectId >= 0 && player.playerId == subjectId) ClearSlot();
        }

        public override void OnPlayerRespawn(VRCPlayerApi player)
        {
            if (!player.isLocal) return;
            localInBooth = false;
            awaitingEntry = false;
            _Exit();
        }

        private void ApplyState()
        {
            if (!configured || appliedGeneration == generation) return;
            appliedGeneration = generation;
            faceRenderer.enabled = false;
            cubeRoot.SetActive(false);
            ClearCubeSurface();
            loggedFirstCapture = false;
            loggedFirstRigCapture = false;
            loggedCrouch = false;
            tallestRigPose = 0f;
            admitUntil = Time.time + AdmissionTimeout;
            nextCapture = 0f;
            // Teleport on a later frame to keep movement out of Udon's network update.
            changePositionFrame = Time.frameCount + 1;
        }

        private void MoveLocalPlayer()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (!Utilities.IsValid(local)) return;

            if (subjectId == local.playerId && awaitingEntry && requestedGeneration + 1 == generation &&
                !localInBooth && Time.time <= requestUntil)
            {
                awaitingEntry = false;
                localInBooth = true;
                local.TeleportTo(captureSpawn.position, captureSpawn.rotation);
                Debug.Log("[ShapeChange Worlds] Player " + local.playerId + " entered the capture booth.");
            }
            else if (localInBooth && subjectId != local.playerId)
            {
                localInBooth = false;
                local.TeleportTo(returnSpawn.position, returnSpawn.rotation);
            }
        }

        public override void PostLateUpdate()
        {
            if (!configured) return;
            if (changePositionFrame > 0 && Time.frameCount >= changePositionFrame)
            {
                changePositionFrame = 0;
                MoveLocalPlayer();
            }
            if (subjectId < 0 || Time.time < nextCapture) return;
            nextCapture = Time.time + CaptureInterval;

            VRCPlayerApi subject = VRCPlayerApi.GetPlayerById(subjectId);
            bool present = Utilities.IsValid(subject) && IsInBooth(subject);
            if (!present && Networking.IsOwner(gameObject) && Time.time >= admitUntil)
            {
                ClearSlot();
                return;
            }

            if (cubeRoot.activeSelf != present) cubeRoot.SetActive(present);
            if (!present || subject.isLocal || BoothHasAnotherRemotePlayer())
            {
                faceRenderer.enabled = false;
                ClearCubeSurface();
                return;
            }

            float eyeHeight = subject.GetAvatarEyeHeightAsMeters();
            if (!(eyeHeight >= 0.10f))
            {
                faceRenderer.enabled = false;
                ClearCubeSurface();
                return;
            }

            Vector3 forward = Vector3.ProjectOnPlane(subject.GetRotation() * Vector3.forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < 0.5f) forward = captureSpawn.forward;
            bool integratedHead = riggedCube && CaptureRig(subject, eyeHeight, forward);
            if (!integratedHead)
            {
                FrameFace(subject, eyeHeight, forward);
                faceCamera.Render();
            }
            if (riggedCube)
            {
                cubeProperties.SetFloat("_FaceVisible", integratedHead ? 0f : 1f);
                cubeProperties.SetFloat("_CrownVisible", integratedHead ? 1f : 0f);
                cubeRenderer.SetPropertyBlock(cubeProperties);
            }
            faceRenderer.enabled = !riggedCube;
            if (loggedFirstCapture) return;
            loggedFirstCapture = true;
            Debug.Log("[ShapeChange Worlds] Observer displayed the live face for player " + subjectId + ", generation " + generation);
        }

        private bool IsInBooth(VRCPlayerApi player)
        {
            return (player.GetPosition() - captureSpawn.position).sqrMagnitude <= BoothRadius * BoothRadius;
        }

        private bool BoothHasAnotherRemotePlayer()
        {
            int count = VRCPlayerApi.GetPlayerCount();
            if (nearbyPlayers.Length < count) nearbyPlayers = new VRCPlayerApi[count];
            VRCPlayerApi.GetPlayers(nearbyPlayers);
            for (int i = 0; i < count; i++)
            {
                VRCPlayerApi player = nearbyPlayers[i];
                if (Utilities.IsValid(player) && !player.isLocal && player.playerId != subjectId && IsInBooth(player))
                    return true;
            }
            return false;
        }

        private void ClearCubeSurface()
        {
            if (!riggedCube) return;
            cubeProperties.SetFloat("_RigVisible", 0f);
            cubeProperties.SetFloat("_FaceVisible", 0f);
            cubeProperties.SetFloat("_CrownVisible", 0f);
            cubeRenderer.SetPropertyBlock(cubeProperties);
        }

        private bool CaptureRig(VRCPlayerApi subject, float eyeHeight, Vector3 forward)
        {
            SampleRig(subject);
            Vector3 origin = subject.GetPosition();
            Vector3 right = Vector3.Cross(forward, Vector3.up).normalized;
            float maxBoneDistanceSquared = eyeHeight * eyeHeight * 9f;
            Vector2 minimum = Vector2.zero;
            Vector2 maximum = new Vector2(0f, eyeHeight);
            for (int i = 0; i < sampledBones.Length; i++)
            {
                Vector3 point = sampledBones[i];
                if (point == Vector3.zero || !((point - origin).sqrMagnitude < maxBoneDistanceSquared))
                {
                    sampledBones[i] = Vector3.zero;
                    projectedBones[i] = Vector4.zero;
                    continue;
                }

                Vector3 relative = point - origin;
                Vector2 view = new Vector2(Vector3.Dot(relative, right), relative.y);
                minimum = Vector2.Min(minimum, view);
                maximum = Vector2.Max(maximum, view);
            }

            Vector3 hips = sampledBones[0];
            Vector3 chest = sampledBones[1];
            if (chest == Vector3.zero && sampledBones[2] != Vector3.zero) chest = sampledBones[2];
            if (chest == Vector3.zero && sampledBones[3] != Vector3.zero && sampledBones[6] != Vector3.zero)
                chest = (sampledBones[3] + sampledBones[6]) * .5f;
            Vector3 torso = chest - hips;
            if (hips == Vector3.zero || chest == Vector3.zero || torso.sqrMagnitude < eyeHeight * eyeHeight * .0025f)
            {
                cubeProperties.SetFloat("_RigVisible", 0f);
                return false;
            }
            if (sampledBones[1] == Vector3.zero) sampledBones[1] = chest;
            Vector3 head = sampledBones[15];
            if (head == Vector3.zero && sampledBones[16] != Vector3.zero && sampledBones[17] != Vector3.zero)
            {
                head = (sampledBones[16] + sampledBones[17]) * .5f - Vector3.up * (eyeHeight * .04f);
                sampledBones[15] = head;
            }
            if (sampledBones[2] == Vector3.zero && head != Vector3.zero)
                sampledBones[2] = Vector3.Lerp(chest, head, .65f);
            bool integratedHead = head != Vector3.zero && sampledBones[2] != Vector3.zero;

            Vector2 center = (minimum + maximum) * .5f;
            Vector2 spans = maximum - minimum;
            Vector3 target = origin + right * center.x + Vector3.up * center.y;
            float depth = Mathf.Clamp(eyeHeight * .7f, .25f, 1.2f);
            float distance = depth + .25f;

            faceCamera.targetTexture = bodyCapture;
            faceCamera.backgroundColor = Color.clear;
            faceCamera.orthographicSize = Mathf.Min(1.8f, Mathf.Max(spans.x, spans.y) * .5f + eyeHeight * .14f);
            faceCamera.nearClipPlane = distance - depth;
            faceCamera.farClipPlane = distance + depth;
            faceCamera.transform.SetPositionAndRotation(target + forward * distance,
                Quaternion.LookRotation(-forward, Vector3.up));
            for (int i = 0; i < sampledBones.Length; i++)
            {
                if (sampledBones[i] == Vector3.zero) continue;
                Vector3 viewport = faceCamera.WorldToViewportPoint(sampledBones[i]);
                projectedBones[i] = new Vector4(viewport.x, viewport.y, 1f, 0f);
            }
            faceCamera.Render();
            faceCamera.targetTexture = faceCapture;
            if (integratedHead) CaptureCrown(head, eyeHeight, forward);
            faceCamera.backgroundColor = faceBackground;
            faceCamera.nearClipPlane = .015f;

            Vector3 poseAxis = torso.normalized;
            float height = head == Vector3.zero ? 1f : Mathf.Clamp(.32f + .68f * (head.y - origin.y) / eyeHeight, .58f, 1.04f);
            float width = 1f;
            if (sampledBones[3] != Vector3.zero && sampledBones[6] != Vector3.zero)
            {
                float shoulders = Vector3.Distance(sampledBones[3], sampledBones[6]);
                width = Mathf.Clamp(.76f + .24f * shoulders / (eyeHeight * .24f), .86f, 1.16f);
            }
            Vector4 pose = new Vector4(height, width, Vector3.Dot(poseAxis, right) * .32f,
                -Vector3.Dot(poseAxis, forward) * .32f);
            cubeProperties.SetFloat("_RigVisible", 1f);
            cubeProperties.SetVector("_RigPose", pose);
            cubeProperties.SetVectorArray("_RigPoints", projectedBones);
            if (!loggedFirstRigCapture)
            {
                loggedFirstRigCapture = true;
                Debug.Log("[ShapeChange Worlds] Observer projected live body using humanoid bone landmarks. Joined head and overhead: " + integratedHead);
            }
            tallestRigPose = Mathf.Max(tallestRigPose, height);
            if (!loggedCrouch && height < tallestRigPose - .07f)
            {
                loggedCrouch = true;
                Debug.Log("[ShapeChange Worlds] Observer applied compressed rig pose: " + tallestRigPose + " -> " + height);
            }
            return integratedHead;
        }

        private void CaptureCrown(Vector3 head, float eyeHeight, Vector3 forward)
        {
            Vector3 center = head;
            float highest = head.y;
            float halfFrame = eyeHeight * .15f;
            Vector3 leftEye = sampledBones[16];
            Vector3 rightEye = sampledBones[17];
            if (leftEye != Vector3.zero && rightEye != Vector3.zero)
            {
                float eyeSpacing = Vector3.Distance(leftEye, rightEye);
                if (eyeSpacing > eyeHeight * .012f && eyeSpacing < eyeHeight * .20f)
                {
                    Vector3 eyes = (leftEye + rightEye) * .5f;
                    center = Vector3.Lerp(head, eyes, .35f);
                    highest = Mathf.Max(highest, eyes.y);
                    halfFrame = Mathf.Max(halfFrame, eyeSpacing * 2.3f);
                }
            }

            float cameraHeight = highest + Mathf.Max(.22f, eyeHeight * .34f);
            float neckline = Mathf.Max(sampledBones[2].y, head.y - eyeHeight * .08f);
            faceCamera.nearClipPlane = .015f;
            faceCamera.farClipPlane = Mathf.Max(.18f, cameraHeight - neckline);
            faceCamera.orthographicSize = Mathf.Min(.8f, halfFrame);
            faceCamera.transform.SetPositionAndRotation(new Vector3(center.x, cameraHeight, center.z),
                Quaternion.LookRotation(Vector3.down, -forward));
            faceCamera.Render();
        }

        private void SampleRig(VRCPlayerApi subject)
        {
            // Indices match the landmark array in RiggedCube.shader.
            sampledBones[0] = subject.GetBonePosition(HumanBodyBones.Hips);
            sampledBones[1] = subject.GetBonePosition(HumanBodyBones.UpperChest);
            if (sampledBones[1] == Vector3.zero) sampledBones[1] = subject.GetBonePosition(HumanBodyBones.Chest);
            sampledBones[2] = subject.GetBonePosition(HumanBodyBones.Neck);
            sampledBones[3] = subject.GetBonePosition(HumanBodyBones.LeftUpperArm);
            sampledBones[4] = subject.GetBonePosition(HumanBodyBones.LeftLowerArm);
            sampledBones[5] = subject.GetBonePosition(HumanBodyBones.LeftHand);
            sampledBones[6] = subject.GetBonePosition(HumanBodyBones.RightUpperArm);
            sampledBones[7] = subject.GetBonePosition(HumanBodyBones.RightLowerArm);
            sampledBones[8] = subject.GetBonePosition(HumanBodyBones.RightHand);
            sampledBones[9] = subject.GetBonePosition(HumanBodyBones.LeftUpperLeg);
            sampledBones[10] = subject.GetBonePosition(HumanBodyBones.LeftLowerLeg);
            sampledBones[11] = subject.GetBonePosition(HumanBodyBones.LeftFoot);
            sampledBones[12] = subject.GetBonePosition(HumanBodyBones.RightUpperLeg);
            sampledBones[13] = subject.GetBonePosition(HumanBodyBones.RightLowerLeg);
            sampledBones[14] = subject.GetBonePosition(HumanBodyBones.RightFoot);
            sampledBones[15] = subject.GetBonePosition(HumanBodyBones.Head);
            sampledBones[16] = subject.GetBonePosition(HumanBodyBones.LeftEye);
            sampledBones[17] = subject.GetBonePosition(HumanBodyBones.RightEye);
        }

        private void FrameFace(VRCPlayerApi subject, float eyeHeight, Vector3 forward)
        {
            Vector3 center = subject.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
            if (center == Vector3.zero || (center - subject.GetPosition()).sqrMagnitude > 9f * eyeHeight * eyeHeight)
                center = subject.GetPosition() + Vector3.up * (eyeHeight * 0.96f);
            float halfFrame = eyeHeight * 0.125f;

            Vector3 leftEye = subject.GetBonePosition(HumanBodyBones.LeftEye);
            Vector3 rightEye = subject.GetBonePosition(HumanBodyBones.RightEye);
            Vector3 eyeLine = rightEye - leftEye;
            float separation = eyeLine.magnitude;
            if (leftEye != Vector3.zero && rightEye != Vector3.zero && separation > eyeHeight * 0.012f &&
                separation < eyeHeight * 0.20f && (leftEye - center).sqrMagnitude < eyeHeight * eyeHeight)
            {
                center = (leftEye + rightEye) * 0.5f - Vector3.up * (separation * 0.45f);
                halfFrame = Mathf.Max(halfFrame * 0.65f, separation * 1.9f);
                Vector3 eyeForward = Vector3.Cross(eyeLine, Vector3.up).normalized;
                if (Vector3.Dot(eyeForward, forward) > 0.3f) forward = eyeForward;
            }

            float distance = Mathf.Max(0.25f, eyeHeight * 0.60f);
            faceCamera.orthographicSize = halfFrame;
            faceCamera.farClipPlane = distance + Mathf.Max(0.15f, halfFrame * 1.4f);
            faceCamera.transform.SetPositionAndRotation(center + forward * distance,
                Quaternion.LookRotation(-forward, Vector3.up));
        }
    }
}
