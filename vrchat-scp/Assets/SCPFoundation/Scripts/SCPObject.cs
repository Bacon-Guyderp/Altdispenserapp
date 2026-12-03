using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// An SCP that never leaves its cell: an object you can walk up to and use (SCP-294's coffee
/// machine, SCP-1162's hole in the wall, SCP-330's candy bowl...). Each press shows one of its
/// lines, just for you. Some are dangerous:
///   mode 0  a random line every press
///   mode 1  counted: lines[0], lines[1], ... and one press past the last line kills (SCP-330: take only two)
///   mode 2  compelling: the first press warns (lines[0]); pressing again within 10 seconds kills
/// Nothing here is synced: what happens to you happens only to you.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class SCPObject : UdonSharpBehaviour
{
    public const int MODE_LINES = 0, MODE_COUNTED = 1, MODE_COMPELLING = 2;

    public SCPFacility facility;
    public string scpId = "";
    public string objectClass = "Safe";
    public string title = "";
    public string[] lines;
    public int mode;
    public string deathCause = "";
    public AudioSource sound;

    private int _count, _last = -1;
    private float _armedUntil, _nextPress;

    public override void Interact()
    {
        SCPPlayer p = facility != null ? facility.player : null;
        if (p == null || lines == null || lines.Length == 0) return;
        if (Time.time < _nextPress) return;
        _nextPress = Time.time + 0.5f;
        if (sound != null) sound.Play();
        string head = "<b>SCP-" + scpId + "</b>  <size=70%>" + objectClass + " - " + title + "</size>\n";

        if (mode == MODE_COUNTED)
        {
            if (_count >= lines.Length)
            {
                _count = 0;
                p.Die(deathCause);
                return;
            }
            p.ShowFor(head + lines[_count], 6f);
            _count++;
            return;
        }
        if (mode == MODE_COMPELLING)
        {
            if (Time.time < _armedUntil)
            {
                _armedUntil = 0f;
                p.Die(deathCause);
                return;
            }
            _armedUntil = Time.time + 10f;
            p.ShowFor(head + lines[0], 7f);
            return;
        }

        int i = Random.Range(0, lines.Length);
        if (i == _last && lines.Length > 1) i = (i + 1) % lines.Length;
        _last = i;
        p.ShowFor(head + lines[i], 6f);
    }
}
