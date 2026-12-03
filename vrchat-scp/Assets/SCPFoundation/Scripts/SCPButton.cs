using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>A console button: press it to send one event to its target (the facility, an SCP, SCP-914 or you).</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPButton : UdonSharpBehaviour
{
    public UdonSharpBehaviour target;
    public string eventName;
    public AudioSource click;

    public override void Interact()
    {
        if (click != null) click.Play();
        if (target != null) target.SendCustomEvent(eventName);
    }
}
