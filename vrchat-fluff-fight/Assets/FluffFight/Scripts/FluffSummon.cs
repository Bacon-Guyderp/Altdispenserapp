using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>A "Summon Fluffy" button: drops Fluffy at <see cref="spot"/>.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FluffSummon : UdonSharpBehaviour
{
    public FluffyTarget fluffy;
    public Transform spot;

    public override void Interact()
    {
        if (fluffy == null || spot == null) return;
        if (fluffy.IsHeldByOther()) { fluffy.Say("Someone's holding me!"); return; }
        fluffy.SummonTo(spot.position);
        fluffy.Say("You rang?");
    }
}
