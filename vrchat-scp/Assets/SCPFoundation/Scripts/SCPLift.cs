using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Interfaces;

/// <summary>
/// An elevator car between two floors. Pressing its panel sends everyone standing in the car
/// to the matching car on the other floor, where they step out of the same door they came in by.
/// </summary>
// NoVariableSync, not None: a behaviour with sync mode None can't receive network events, so Depart never arrived
[UdonBehaviourSyncMode(BehaviourSyncMode.NoVariableSync)]
public class SCPLift : UdonSharpBehaviour
{
    public SCPLift dest;
    public SCPFacility facility;
    public int liftId;                 // which lift this is, for breakdowns (SCPFacility.LiftWorking)
    public TMPro.TextMeshPro label;    // the destination over the button
    public string labelText = "";
    public Vector3 halfSize = new Vector3(1.6f, 1.6f, 1.5f);   // the car, in its own space (centre at floor level)
    public AudioSource hum, ding;
    public float rideTime = 2.5f;

    private bool _moving;
    private Vector3 _offset;
    private Quaternion _turn;
    private bool _riding;

    /// <summary>The call button.</summary>
    public void Call()
    {
        if (_moving || dest == null) return;
        if (facility != null && !facility.LiftWorking(liftId))
        {
            if (facility.player != null) facility.player.Show("<color=#ff5040>OUT OF SERVICE</color>: " + facility.LiftFault(liftId) + "\nTake the emergency stairs.");
            return;
        }
        SendCustomNetworkEvent(NetworkEventTarget.All, nameof(Depart));
    }

    public void Depart()
    {
        if (_moving) return;
        _moving = true;
        if (hum != null) hum.Play();
        VRCPlayerApi lp = Networking.LocalPlayer;
        _riding = false;
        if (lp != null && Inside(lp.GetPosition()))
        {
            _riding = true;
            _offset = transform.InverseTransformPoint(lp.GetPosition());
            _turn = Quaternion.Inverse(transform.rotation) * lp.GetRotation();
        }
        SendCustomEventDelayedSeconds(nameof(Arrive), rideTime);
    }

    public void Arrive()
    {
        _moving = false;
        if (hum != null) hum.Stop();
        if (_riding && dest != null)
        {
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (lp != null && Inside(lp.GetPosition()))   // stepped out before it left: stay
                lp.TeleportTo(dest.transform.TransformPoint(_offset), dest.transform.rotation * _turn);
            if (dest.ding != null) dest.ding.Play();
        }
        else if (ding != null) ding.Play();
        _riding = false;
    }

    /// <summary>The panel says where it goes, or why it's out of service.</summary>
    public void RefreshStatus()
    {
        if (label == null) return;
        label.text = facility == null || facility.LiftWorking(liftId) ? labelText
            : "<color=#ff4030><b>OUT OF SERVICE</b></color>\n<size=60%>" + facility.LiftFault(liftId) + "</size>";
    }

    public bool Inside(Vector3 p)
    {
        Vector3 l = transform.InverseTransformPoint(p);
        return Mathf.Abs(l.x) < halfSize.x && Mathf.Abs(l.z) < halfSize.z && l.y > -0.6f && l.y < halfSize.y * 2f;
    }
}
