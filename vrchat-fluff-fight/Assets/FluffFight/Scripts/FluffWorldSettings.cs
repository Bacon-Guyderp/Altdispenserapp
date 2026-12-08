using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Player movement for the world. VRChat's default jump is 0 (no jumping), so it has to be set here,
/// for the local player, when they arrive.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffWorldSettings : UdonSharpBehaviour
{
    public float jumpImpulse = 3f;
    public float walkSpeed = 2.5f;
    public float runSpeed = 5f;
    public float strafeSpeed = 2.5f;
    public float gravityStrength = 1f;

    void Start() { Apply(Networking.LocalPlayer); }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) Apply(player);
    }

    private void Apply(VRCPlayerApi p)
    {
        if (!Utilities.IsValid(p)) return;
        p.SetJumpImpulse(jumpImpulse);
        p.SetWalkSpeed(walkSpeed);
        p.SetRunSpeed(runSpeed);
        p.SetStrafeSpeed(strafeSpeed);
        p.SetGravityStrength(gravityStrength);
    }
}
