using UdonSharp;
using UnityEngine;

/// <summary>A button that sends one event to a game (start, stop, claw controls).</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeButton : UdonSharpBehaviour
{
    public UdonSharpBehaviour target;
    public string eventName;

    public override void Interact()
    {
        if (target != null && !string.IsNullOrEmpty(eventName)) target.SendCustomEvent(eventName);
    }
}
