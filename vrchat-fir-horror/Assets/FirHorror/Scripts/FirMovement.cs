using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The player's movement in Rattlebone Manor: faster than VRChat's defaults (walk 2, run 4) so the long corridors
/// go by quicker, and jumping on (a world with no settings has it off). Applied to the local player when the world
/// starts, when they join, and once more a second later in case anything else set it first.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirMovement : UdonSharpBehaviour
{
    public float walkSpeed = 3f;
    public float runSpeed = 7f;
    public float strafeSpeed = 3f;
    public float jumpImpulse = 4f;      // about 0.8 m up: onto the lava stones, over a bowling ball
    public float gravity = 1f;

    void Start() { Apply(); SendCustomEventDelayedSeconds(nameof(Apply), 1f); }

    public override void OnPlayerJoined(VRCPlayerApi player)
    {
        if (Utilities.IsValid(player) && player.isLocal) Apply();
    }

    public void Apply()
    {
        VRCPlayerApi lp = Networking.LocalPlayer;
        if (!Utilities.IsValid(lp)) return;
        lp.SetWalkSpeed(walkSpeed);
        lp.SetRunSpeed(runSpeed);
        lp.SetStrafeSpeed(strafeSpeed);
        lp.SetJumpImpulse(jumpImpulse);
        lp.SetGravityStrength(gravity);
    }
}
