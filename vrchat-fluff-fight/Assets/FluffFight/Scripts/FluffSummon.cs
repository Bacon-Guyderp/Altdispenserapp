using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// A "Summon Fluffy" button: drops a Fluffy at <see cref="spot"/>. It brings the Fluffy you last
/// played with (the one you own), or else the nearest one nobody is holding.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffSummon : UdonSharpBehaviour
{
    public FluffyTarget[] fluffies;
    public Transform spot;

    public override void Interact()
    {
        if (fluffies == null || spot == null) return;
        FluffyTarget pick = null;
        float best = 1e9f;
        for (int i = 0; i < fluffies.Length; i++)      // yours first
        {
            FluffyTarget f = fluffies[i];
            if (f == null || !Networking.IsOwner(f.gameObject) || f.IsHeld() || f.IsHeldByMachine()) continue;
            float d = (f.transform.position - spot.position).sqrMagnitude;
            if (d < best) { best = d; pick = f; }
        }
        if (pick == null)
            for (int i = 0; i < fluffies.Length; i++)  // else the nearest free one
            {
                FluffyTarget f = fluffies[i];
                if (f == null || f.IsHeld()) continue;
                float d = (f.transform.position - spot.position).sqrMagnitude;
                if (d < best) { best = d; pick = f; }
            }
        if (pick == null) return;
        pick.SummonTo(spot.position);
        pick.Say("You rang?");
    }
}
