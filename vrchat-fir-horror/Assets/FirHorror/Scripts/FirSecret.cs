using UdonSharp;
using UnityEngine;
using VRC.Udon;

/// <summary>
/// A secret door in Rattlebone Manor. Press the giveaway prop (the odd book, the loose brick, the portrait's eyes...)
/// and the door slides out of the way: `door` moves by `moveBy` and turns by `rotateBy` (both in its parent's space)
/// over `openTime` seconds, while the prop itself tilts by `wiggleBy`. Each player finds each secret for themselves:
/// nothing is synced. Tells the tally (if any) so the foyer board can count the secrets you've found.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirSecret : UdonSharpBehaviour
{
    public Transform door;
    public Vector3 moveBy;
    public Vector3 rotateBy;
    public float openTime = 1.6f;
    public Transform wiggle;          // the prop you pressed (optional)
    public Vector3 wiggleBy;          // degrees
    public AudioSource sfx;
    public UdonBehaviour tally;       // FirSecretTally (optional)
    public GameObject reveal;         // shown once it's open (optional)

    Vector3 p0;
    Quaternion r0, w0;
    float t0;
    bool open, moving;

    public bool pressable = true;     // false: only a puzzle opens it (FirPuzzleLock calls Open)

    public override void Interact()
    {
        if (!pressable) return;
        Open();
    }

    public void Open()
    {
        if (open || door == null) return;
        open = true; moving = true; t0 = Time.time;
        p0 = door.localPosition; r0 = door.localRotation;
        if (wiggle != null) w0 = wiggle.localRotation;
        if (sfx != null) sfx.Play();
        if (reveal != null) reveal.SetActive(true);
        if (tally != null) tally.SendCustomEvent("Found");
    }

    void Update()
    {
        if (!moving) return;
        float k = Mathf.Clamp01((Time.time - t0) / openTime);
        float e = k * k * (3f - 2f * k);
        door.localPosition = p0 + moveBy * e;
        door.localRotation = r0 * Quaternion.Euler(rotateBy * e);
        if (wiggle != null) wiggle.localRotation = w0 * Quaternion.Euler(wiggleBy * Mathf.Min(1f, k * 3f));
        if (k >= 1f) moving = false;
    }

    public bool IsOpen() { return open; }
}
