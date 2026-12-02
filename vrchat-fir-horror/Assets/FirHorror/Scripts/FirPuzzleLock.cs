using UdonSharp;
using UnityEngine;
using VRC.Udon;

/// <summary>
/// A secret room's puzzle (Rattlebone Manor). Its inputs are buttons (FirHuntButton, action 80, value = input) and
/// it opens its door (a FirSecret, "Open") once it's solved. Each player solves it for themselves; nothing is synced.
///   mode 0, a sequence: press the inputs in the order `solution` (a wrong one starts you again)
///   mode 1, a set: press every input whose `solution` is 1 (pressing a 0 is a decoy and starts you again)
///   mode 2, states: each press turns an input on to its next state (of `states`); solved when every one matches
///   mode 3, an item: carry `item` to `itemSpot` (within `itemRadius`)
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirPuzzleLock : UdonSharpBehaviour
{
    public int mode;
    public int[] solution;
    public int states = 2;
    public int[] startStates;
    public Transform[] visuals;        // per input: what moves or turns to show it
    public GameObject[] lit;           // per input (optional): shown while it's pressed
    public Vector3 pressMove;          // modes 0/1: how far a pressed input moves (local)
    public Vector3 stateTurn;          // mode 2: degrees per state (local)
    public Transform item;
    public Transform itemSpot;
    public float itemRadius = 0.35f;
    public UdonBehaviour secret;       // FirSecret
    public AudioSource sfx;
    public AudioClip okClip, wrongClip, solvedClip;
    public AudioClip[] notes;          // optional: each input's own sound

    public int argAction;
    public int argValue;

    bool[] pressed;
    int[] state;
    Vector3[] home;
    Quaternion[] homeRot;
    int progress;
    bool solved, inited;
    float next;

    void Start() { Init(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        int n = visuals.Length;
        pressed = new bool[n]; state = new int[n]; home = new Vector3[n]; homeRot = new Quaternion[n];
        for (int i = 0; i < n; i++)
        {
            if (visuals[i] != null) { home[i] = visuals[i].localPosition; homeRot[i] = visuals[i].localRotation; }
            state[i] = startStates != null && i < startStates.Length ? startStates[i] : 0;
            Show(i);
        }
    }

    public void EvButton()
    {
        if (argAction != 80 || solved) return;
        Init();
        int i = argValue;
        if (i < 0 || i >= visuals.Length) return;
        if (notes != null && i < notes.Length && notes[i] != null && sfx != null) sfx.PlayOneShot(notes[i], 0.9f);
        if (mode == 0)
        {
            if (progress < solution.Length && solution[progress] == i)
            {
                pressed[i] = true; Show(i); progress++;
                if (progress >= solution.Length) Solve(); else Play(okClip);
            }
            else { ResetAll(); Play(wrongClip); }
        }
        else if (mode == 1)
        {
            if (solution[i] == 1)
            {
                pressed[i] = true; Show(i);
                bool all = true;
                for (int j = 0; j < solution.Length; j++) if (solution[j] == 1 && !pressed[j]) all = false;
                if (all) Solve(); else Play(okClip);
            }
            else { ResetAll(); Play(wrongClip); }
        }
        else if (mode == 2)
        {
            state[i] = (state[i] + 1) % states; Show(i);
            bool all = true;
            for (int j = 0; j < solution.Length; j++) if (state[j] != solution[j]) all = false;
            if (all) Solve(); else Play(okClip);
        }
    }

    void Update()
    {
        if (mode != 3 || solved || item == null || itemSpot == null) return;
        if (Time.time < next) return;
        next = Time.time + 0.25f;
        if (Vector3.Distance(item.position, itemSpot.position) < itemRadius) Solve();
    }

    void Show(int i)
    {
        if (visuals[i] != null)
        {
            if (mode == 2) visuals[i].localRotation = homeRot[i] * Quaternion.Euler(stateTurn * state[i]);
            else visuals[i].localPosition = home[i] + (pressed[i] ? pressMove : Vector3.zero);
        }
        if (lit != null && i < lit.Length && lit[i] != null) lit[i].SetActive(mode == 2 ? state[i] != 0 : pressed[i]);
    }

    void ResetAll()
    {
        progress = 0;
        for (int i = 0; i < pressed.Length; i++) { pressed[i] = false; Show(i); }
    }

    void Solve()
    {
        solved = true;
        Play(solvedClip);
        if (secret != null) secret.SendCustomEvent("Open");
    }

    void Play(AudioClip c) { if (sfx != null && c != null) sfx.PlayOneShot(c, 0.8f); }

    public bool IsSolved() { return solved; }
    public int StateOf(int i) { Init(); return state[i]; }
}
