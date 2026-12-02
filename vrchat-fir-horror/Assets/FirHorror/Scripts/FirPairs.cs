using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Pairs: eight face-down tiles (FirHuntButton action 79, value = tile) hide four pairs. Turn two at a time; a pair
/// stays face up. START (action 81) shuffles them. Each player plays their own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirPairs : UdonSharpBehaviour
{
    public GameObject[] covers;        // per tile: shown while it's face down
    public GameObject[] symbols;       // tile * 4 + symbol: shown while it's face up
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
    bool inited, done;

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
        first = -1; second = -1; moves = 0; done = false; flipBackAt = 0f;
        for (int i = 0; i < n; i++) ShowTile(i);
        Show("");
    }

    public void EvButton()
    {
        Init();
        if (argAction == 81) { Shuffle(); return; }
        if (argAction != 79 || done || flipBackAt > 0f) return;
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
        else { flipBackAt = Time.time + 0.9f; Play(missClip); Show(""); }
    }

    void Update()
    {
        if (flipBackAt <= 0f || Time.time < flipBackAt) return;
        flipBackAt = 0f;
        if (first >= 0) { open[first] = false; ShowTile(first); }
        if (second >= 0) { open[second] = false; ShowTile(second); }
        first = -1; second = -1;
    }

    void ShowTile(int i)
    {
        bool up = open[i] || matched[i];
        if (covers[i] != null) covers[i].SetActive(!up);
        for (int s = 0; s < 4; s++) { int k = i * 4 + s; if (k < symbols.Length && symbols[k] != null) symbols[k].SetActive(up && sym[i] == s); }
    }

    void Play(AudioClip c) { if (sfx != null && c != null) sfx.PlayOneShot(c, 0.8f); }

    void Show(string msg)
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>\n" + (msg == "" ? "turns: " + moves : msg) + "\n<size=70%>best: " + (best == 0 ? "-" : best + " turns") + "</size>";
    }

    public int SymbolAt(int i) { Init(); return sym[i]; }
    public bool Done() { return done; }
    public bool Waiting() { return flipBackAt > 0f; }
}
