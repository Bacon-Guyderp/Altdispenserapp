using UdonSharp;
using UnityEngine;

/// <summary>A prize counter button: trades your tickets for one prize.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgePrize : UdonSharpBehaviour
{
    public LodgeWallet wallet;
    public int index;

    public override void Interact()
    {
        if (wallet != null) wallet.Redeem(index);
    }
}
