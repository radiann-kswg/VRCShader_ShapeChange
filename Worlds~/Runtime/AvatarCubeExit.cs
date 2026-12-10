using UdonSharp;
using VRC.SDKBase;

namespace NumberTales.ShapeChange.Worlds
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class AvatarCubeExit : UdonSharpBehaviour
    {
        public AvatarCube cube;

        public override void Interact()
        {
            if (Utilities.IsValid(cube)) cube._Exit();
        }
    }
}
