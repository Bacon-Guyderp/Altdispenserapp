using UdonSharp;
using UnityEngine;

/// <summary>One critter in Critter Bop: press it while it's up.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeCritter : UdonSharpBehaviour
{
    public LodgeCritters game;
    public int index;

    public override void Interact()
    {
        if (game != null) game.Bop(index);
    }
}
