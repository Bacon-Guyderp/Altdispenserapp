using UdonSharp;
using UnityEngine;

/// <summary>A pressable object (needs a collider). Sends one custom event to a target behaviour.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FPSBoosterButton : UdonSharpBehaviour
{
    public UdonSharpBehaviour target;
    [Tooltip("For example SetLow, SetHigh, NextPreset, ToggleAdaptive or CycleMirror.")]
    public string eventName = "NextPreset";

    public override void Interact()
    {
        if (target != null) target.SendCustomEvent(eventName);
    }
}
