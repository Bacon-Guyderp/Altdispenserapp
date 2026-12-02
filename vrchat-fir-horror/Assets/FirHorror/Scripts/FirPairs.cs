using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Pairs: face-down tiles (FirHuntButton action 79, value = tile) hide pairs. Turn two at a time; a pair
/// stays face up. START (action 81) shuffles them. Each player plays their own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirPairs : UdonSharpBehaviour
{
    public GameObject[] covers;        // per tile: shown while it's face down
    public GameObject[] symbols;       // tile * kinds + symbol: shown while it's face up
    public int kinds = 4;              // symbols (tiles / 2)
    public float flipBack = 0.9f;      // how long a miss stays face up
    public int turnLimit;              // 0: as many turns as you like
    public float peek;                 // > 0: every tile shows for this long after a shuffle
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip flipClip, matchClip, missClip, doneClip;

    public int argAction;
    public int argValue;

    int[] sym;
    bool[] open, matched;
    int first = -1, second = -1, moves, best;
    float flipBackAt;
    bool inited, done, outOfTurns;
    float peekUntil;

    void Start() { Init(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        int n = covers.Length;
        sym = new int[n]; open = new bool[n]; matched = new bool[n];
        Shuffle();
    }

    void Shuffle()
    {
        int n = covers.Length;
        for (int i = 0; i < n; i++) { sym[i] = i / 2; open[i] = false; matched[i] = false; }
        for (int i = n - 1; i > 0; i--) { int j = Random.Range(0, i + 1); int t = sym[i]; sym[i] = sym[j]; sym[j] = t; }
        first = -1; second = -1; moves = 0; done = false; outOfTurns = false; flipBackAt = 0f;
        peekUntil = peek > 0f ? Time.time + peek : 0f;
        for (int i = 0; i < n; i++) ShowTile(i);
        Show(peek > 0f ? "memorise them!" : "");
    }

    public void EvButton()
    {
        Init();
        if (argAction == 81) { Shuffle(); return; }
        if (argAction != 79 || done || outOfTurns || flipBackAt > 0f || peekUntil > 0f) return;
        int i = argValue;
        if (i < 0 || i >= covers.Length || open[i] || matched[i]) return;
        open[i] = true; ShowTile(i); Play(flipClip);
        if (first < 0) { first = i; return; }
        second = i; moves++;
        if (sym[first] == sym[second])
        {
            matched[first] = true; matched[second] = true; first = -1; second = -1;
            bool all = true;
            for (int k = 0; k < matched.Length; k++) if (!matched[k]) all = false;
            if (all) { done = true; if (best == 0 || moves < best) best = moves; Play(doneClip); Show("all pairs in " + moves + " turns!"); }
            else { Play(matchClip); Show("a pair!"); }
        }
        else { flipBackAt = Time.time + flipBack; Play(missClip); Show(""); }
        if (!done && turnLimit > 0 && moves >= turnLimit) { outOfTurns = true; Show("out of turns! SHUFFLE to try again"); }
    }

    void Update()
    {
        if (peekUntil > 0f && Time.time > peekUntil) { peekUntil = 0f; for (int i = 0; i < covers.Length; i++) ShowTile(i); Show(""); }
        if (flipBackAt <= 0f || Time.time < flipBackAt) return;
        flipBackAt = 0f;
        if (first >= 0) { open[first] = false; ShowTile(first); }
        if (second >= 0) { open[second] = false; ShowTile(second); }
        first = -1; second = -1;
    }

    void ShowTile(int i)
    {
        bool up = open[i] || matched[i] || peekUntil > 0f;
        if (covers[i] != null) covers[i].SetActive(!up);
        for (int s = 0; s < kinds; s++) { int k = i * kinds + s; if (k < symbols.Length && symbols[k] != null) symbols[k].SetActive(up && sym[i] == s); }
    }

    void Play(AudioClip c) { if (sfx != null && c != null) sfx.PlayOneShot(c, 0.8f); }

    void Show(string msg)
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>\n" + (msg == "" ? "turns: " + moves + (turnLimit > 0 ? " of " + turnLimit : "") : msg) + "\n<size=70%>best: " + (best == 0 ? "-" : best + " turns") + "</size>";
    }

    public int SymbolAt(int i) { Init(); return sym[i]; }
    public bool Done() { return done; }
    public bool Waiting() { return flipBackAt > 0f || peekUntil > 0f; }
}
