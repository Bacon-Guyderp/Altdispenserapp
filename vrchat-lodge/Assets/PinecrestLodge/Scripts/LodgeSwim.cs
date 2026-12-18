using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// Makes the pools feel like water: in water deeper than your knees you wade slowly,
/// float a little higher on jumps and fall gently. Reads a depth grid baked by the builder,
/// so it needs no triggers and costs one lookup a frame.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeSwim : UdonSharpBehaviour
{
    public byte[] depth;        // per cell, in 5 cm steps
    public int width, height;
    public float originX, originZ, cell = 0.5f;
    public float surfaceY = -0.12f;

    bool wet;

    void Update()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        if (me == null || depth == null) return;
        Vector3 p = me.GetPosition();
        int x = (int)((p.x - originX) / cell), z = (int)((p.z - originZ) / cell);
        float d = 0f;
        if (x >= 0 && z >= 0 && x < width && z < height && p.y < surfaceY + 0.2f) d = depth[z * width + x] * 0.05f;
        bool now = d > 0.45f;
        if (now == wet) return;
        wet = now;
        if (wet)
        {
            me.SetWalkSpeed(1.3f);
            me.SetStrafeSpeed(1.3f);
            me.SetRunSpeed(2.2f);
            me.SetJumpImpulse(4.5f);
            me.SetGravityStrength(0.5f);
        }
        else
        {
            me.SetWalkSpeed(2f);
            me.SetStrafeSpeed(2f);
            me.SetRunSpeed(4f);
            me.SetJumpImpulse(3f);
            me.SetGravityStrength(1f);
        }
    }
}
