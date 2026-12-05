using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>
/// UNUSED: clearance now comes from your role and the site has no keycards. Kept so an import over an
/// older version replaces the old file instead of leaving it behind.
/// A grabbable keycard. It's non-physical (no gravity, no collisions): let go of it and it stays put. Hold it and press a door, or pull the trigger (click on desktop) next to a door.
/// Its level is shared, because SCP-914 can change it.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
public class SCPKeycard : UdonSharpBehaviour
{
    public SCPFacility facility;
    public int homeLevel = 1;
    public Renderer body;
    public Material[] levelMaterials;    // index = level (0 = scrap)
    public TextMeshPro[] labels;

    [UdonSynced] public int level = 1;
    private int _shown = -1;

    void Start()
    {
        if (Networking.IsOwner(gameObject)) level = homeLevel;
        Refresh();
    }

    // no Update(): the level only changes here or over the network
    public override void OnDeserialization()
    {
        if (_shown != level) Refresh();
    }

    private void Refresh()
    {
        _shown = level;
        int l = Mathf.Clamp(level, 0, 5);
        if (body != null && levelMaterials != null && l < levelMaterials.Length) body.sharedMaterial = levelMaterials[l];
        string t = l == 0 ? "SCRAP" : "LEVEL " + l;
        if (labels != null)
            for (int i = 0; i < labels.Length; i++)
                if (labels[i] != null) labels[i].text = t;
    }

    public void SetLevel(int l)
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        level = Mathf.Clamp(l, 0, 5);
        Refresh();
    }

    public override void OnPickupUseDown()
    {
        if (facility != null) facility.UseCardNear(transform.position, level);
    }

    public override void OnPickup()
    {
        if (facility != null && facility.player != null)
            facility.player.Show(level == 0
                ? "A scrapped keycard. It opens nothing."
                : "<b>Level " + level + " keycard</b>\nPress a door while holding it, or pull the trigger (click) next to the door.");
    }

    /// <summary>Back to its desk, at its starting level.</summary>
    public void ResetHome()
    {
        VRC_Pickup pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        if (pickup != null && pickup.IsHeld) return;
        Networking.SetOwner(Networking.LocalPlayer, gameObject);
        level = homeLevel;
        Refresh();
        VRCObjectSync sync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
        if (sync != null) sync.Respawn();
    }

    /// <summary>Moves the card (SCP-914's output booth). The caller must own it.</summary>
    public void MoveTo(Vector3 pos, Quaternion rot)
    {
        if (!Networking.IsOwner(gameObject)) Networking.SetOwner(Networking.LocalPlayer, gameObject);
        VRCObjectSync sync = (VRCObjectSync)GetComponent(typeof(VRCObjectSync));
        if (sync != null) sync.FlagDiscontinuity();
        transform.SetPositionAndRotation(pos, rot);
        Rigidbody rb = (Rigidbody)GetComponent(typeof(Rigidbody));
        if (rb != null && !rb.isKinematic) { rb.velocity = Vector3.zero; rb.angularVelocity = Vector3.zero; }
    }

    public bool IsHeld()
    {
        VRC_Pickup pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
        return pickup != null && pickup.IsHeld;
    }
}
