using UdonSharp;
using UnityEngine;

/// <summary>One hidden rune for Lantern Quest.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeRune : UdonSharpBehaviour
{
    public LodgeQuest quest;
    public int index;

    public override void Interact()
    {
        if (quest != null) quest.Found(index);
    }
}
