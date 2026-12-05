using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// A sliding door, checkpoint gate, SCP cell door or Class-D cell bars. Press it to open or close it.
/// A door with a level needs a keycard of that level or higher held in either hand
/// (or use the keycard right next to it). Open/closed is shared with everyone.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
public class SCPDoor : UdonSharpBehaviour
{
    public const int KIND_DOOR = 0, KIND_CHECKPOINT = 1, KIND_CELL = 2, KIND_BARS = 3;

    public SCPFacility facility;
    public string doorName = "Door";
    public int kind;
    public int level;                 // keycard level needed (0 = anyone)
    public Transform[] panels;        // the moving parts
    public Vector3[] closedPos, openPos;   // local positions of each panel
    public Renderer[] lights;         // reader lights: green = open/allowed, red = closed
    public Material lightOpen, lightClosed, lightLocked;
    public AudioSource sound;
    public float speed = 2.2f;

    [UdonSynced] public bool isOpen;
    private bool _shown;
    private float _t;                 // 0 closed .. 1 open
    private int _lightState = -1;
    private bool _ticking;

    // No Update(): with ~240 doors, an Update on each (even one that returns at once) costs a lot in Udon.
    // A door animates itself frame by frame only while it's moving, and its lights change only when its state
    // (or the lockdown) does.
    void Start()
    {
        _t = isOpen ? 1f : 0f;
        _shown = isOpen;
        Apply();
        RefreshLights();
    }

    private void Animate()
    {
        if (_ticking) return;
        _ticking = true;
        SendCustomEventDelayedFrames(nameof(_Tick), 1);
    }

    public void _Tick()
    {
        float target = isOpen ? 1f : 0f;
        _t = Mathf.MoveTowards(_t, target, Time.deltaTime * speed);
        Apply();
        if (_t != target) SendCustomEventDelayedFrames(nameof(_Tick), 1);
        else _ticking = false;
    }

    /// <summary>Reader lights: red closed, green open, orange locked down. Called when anything they show changes.</summary>
    public void RefreshLights()
    {
        int ls = IsLocked() ? 2 : (isOpen ? 1 : 0);
        if (ls == _lightState) return;
        _lightState = ls;
        Material m = ls == 2 ? lightLocked : (ls == 1 ? lightOpen : lightClosed);
        if (lights != null)
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) lights[i].sharedMaterial = m;
    }

    public override void Interact() { Press(); }

    /// <summary>Pressing the door (or one of its panels, which forward here).</summary>
    public void Press()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (IsLocked())
        {
            if (p != null) p.Show("<color=#ff5050>LOCKDOWN</color>\nCheckpoints are sealed. Only a Level 5 keycard can open them.");
            if (p == null || p.HeldLevel() < 5) return;
        }
        if (level > 0)
        {
            int held = p != null ? p.HeldLevel() : 0;
            if (held < level)
            {
                if (p != null)
                    p.Show("<color=#ff5050>ACCESS DENIED</color>\n" + doorName + " needs a <b>Level " + level + "</b> keycard.\n" +
                           (held > 0 ? "Yours is Level " + held + "." : "Hold a keycard in your hand and press the door."));
                return;
            }
        }
        SetOpen(!isOpen);
    }

    /// <summary>Opening with a keycard used next to the door (works the same as pressing it while holding the card).</summary>
    public void UseCard(int cardLevel)
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (IsLocked() && cardLevel < 5)
        {
            if (p != null) p.Show("<color=#ff5050>LOCKDOWN</color>\nOnly a Level 5 keycard opens checkpoints now.");
            return;
        }
        if (cardLevel < level)
        {
            if (p != null) p.Show("<color=#ff5050>ACCESS DENIED</color>\n" + doorName + " needs Level " + level + ". Your card is Level " + cardLevel + ".");
            return;
        }
        SetOpen(!isOpen);
    }

    public bool IsLocked()
    {
        return kind == KIND_CHECKPOINT && facility != null && facility.lockdown;
    }

    /// <summary>Opens or closes the door for everyone (takes ownership of it).</summary>
    public void SetOpen(bool open)
    {
        if (isOpen == open) return;
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        isOpen = open;
        RequestSerialization();
        OnStateChanged();
    }

    public void Open() { SetOpen(true); }
    public void Close() { SetOpen(false); }

    /// <summary>Asked over the network by a breached SCP's simulator.</summary>
    public void NetForceOpen()
    {
        if (isOpen) return;
        isOpen = true;
        RequestSerialization();
        OnStateChanged();
    }

    public override void OnDeserialization() { OnStateChanged(); }

    private void OnStateChanged()
    {
        RefreshLights();
        Animate();
        if (_shown == isOpen) return;
        _shown = isOpen;
        if (sound != null) sound.Play();
    }

    private void Apply()
    {
        if (panels == null) return;
        float e = _t * _t * (3f - 2f * _t);
        for (int i = 0; i < panels.Length; i++)
            if (panels[i] != null) panels[i].localPosition = Vector3.Lerp(closedPos[i], openPos[i], e);
    }

    public Vector3 Center() { return transform.position; }
}
