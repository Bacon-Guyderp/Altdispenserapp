using UdonSharp;
using UnityEngine;

/// <summary>
/// One department job station: mop this floor, file that report, check in at this checkpoint.
/// Press it a few times to do the work. Some jobs have a second step somewhere else (take the
/// samples to the lab), linked by <see cref="next"/>. Only your role's jobs work for you.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPJob : UdonSharpBehaviour
{
    public SCPDuty duty;
    public int role;               // SCPPlayer.ROLE_*
    public string title = "";      // what to do, e.g. "Mop the cafeteria floor"
    public string verb = "";       // shown while working, e.g. "Mopping"
    public string roomName = "";
    public int presses = 3;
    public SCPJob next;            // the second step, if any
    public bool firstStep = true;
    public GameObject marker;      // the floating arrow over it, shown only to whoever has it as their task

    public override void Interact()
    {
        if (duty != null) duty.Work(this);
    }
}
