using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Copy the tune: press START (FirHuntButton action 73); the pads play a tune, then you play it back on them
/// (action 72, value = pad). Each time you get it right the tune grows by one note. Each player plays their own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirSimon : UdonSharpBehaviour
{
    public Transform[] pads;
    public AudioClip[] notes;
    public AudioSource sfx;
    public AudioClip wrongClip;
    public string title = "";
    public TextMeshPro board;
    public int startLength = 1;       // notes in the first tune
    public float stepTime = 0.6f;     // how fast it plays them
    public bool reverse;              // play it back BACKWARDS

    public int argAction;
    public int argValue;

    int[] seq;
    int length, pos, showing, best;   // showing: 0 = your turn / idle, 1 = playing the tune to you
    float stepAt;
    int showIndex;
    bool lit, playing, inited;
    Vector3[] home;
    int litPad = -1;
    float unlightAt;

    void Start() { Init(); Show(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        seq = new int[64];
        home = new Vector3[pads.Length];
        for (int i = 0; i < pads.Length; i++) home[i] = pads[i].localPosition;
    }

    public void EvButton()
    {
        Init();
        if (argAction == 73)
        {
            playing = true; length = 0;
            for (int k = 1; k < startLength; k++) seq[length++] = Random.Range(0, pads.Length);
            AddNote();
            return;
        }
        if (argAction != 72 || !playing || showing == 1) return;
        int i = argValue;
        if (i < 0 || i >= pads.Length) return;
        Light(i);
        if (Expected(pos) == i)
        {
            pos++;
            if (pos >= length) { if (length > best) best = length; Show(); AddNote(); }
        }
        else
        {
            playing = false;
            if (sfx != null && wrongClip != null) sfx.PlayOneShot(wrongClip, 0.8f);
            Show();
        }
    }

    void AddNote()
    {
        if (length < seq.Length) { seq[length] = Random.Range(0, pads.Length); length++; }
        showing = 1; showIndex = 0; pos = 0; stepAt = Time.time + 0.9f;
        Show();
    }

    void Update()
    {
        if (litPad >= 0 && Time.time > unlightAt) { pads[litPad].localPosition = home[litPad]; litPad = -1; }
        if (showing != 1 || Time.time < stepAt) return;
        if (showIndex < length) { Light(seq[showIndex]); showIndex++; stepAt = Time.time + stepTime; }
        else { showing = 0; Show(); }
    }

    void Light(int i)
    {
        if (litPad >= 0) pads[litPad].localPosition = home[litPad];
        litPad = i; unlightAt = Time.time + 0.35f;
        pads[i].localPosition = home[i] + new Vector3(0, 0.06f, 0);
        if (sfx != null && notes != null && i < notes.Length && notes[i] != null) sfx.PlayOneShot(notes[i], 0.9f);
    }

    void Show()
    {
        if (board == null) return;
        if (!playing) board.text = "<b>" + title + "</b>\n<size=80%>press START, listen, then play it back</size>\nbest: <color=#ffd040>" + best + " notes</color>";
        else if (showing == 1) board.text = "<b>" + title + "</b>\nlisten... (" + length + " notes)";
        else board.text = "<b>" + title + "</b>\nyour turn! (" + length + " notes" + (reverse ? ", backwards!" : "") + ")";
    }

    public bool YourTurn() { return playing && showing == 0; }
    public int Length() { return length; }
    public int NoteAt(int i) { return seq[i]; }
    public int Expected(int i) { return reverse ? seq[length - 1 - i] : seq[i]; }
    public bool Playing() { return playing; }
}
