using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Lights out: a grid of lamps (FirHuntButton action 86, value = cell). Pressing one flips it and its neighbours (the
/// pattern: 0 a plus, 1 an X, 2 its whole row and column; `wrap` lets them wrap round the edges). Turn them all off.
/// NEW PUZZLE (action 87) scrambles it with `scramble` random presses, so it can always be solved. Each player's own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirLightsOut : UdonSharpBehaviour
{
    public GameObject[] lit;          // per cell: shown while it's on
    public int size = 3;
    public int pattern;
    public bool wrap;
    public int scramble = 4;
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip pressClip, doneClip;

    public int argAction;
    public int argValue;

    bool[] on;
    int[] made;
    int moves, best;
    bool inited, solved;

    void Start() { Init(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        on = new bool[size * size]; made = new int[scramble];
        NewPuzzle();
    }

    void NewPuzzle()
    {
        bool any = false;
        while (!any)        // (a scramble that happens to cancel itself out goes again)
        {
            for (int i = 0; i < on.Length; i++) on[i] = false;
            int n = 0;
            while (n < scramble)
            {
                int c = Random.Range(0, on.Length);
                bool used = false;
                for (int k = 0; k < n; k++) if (made[k] == c) used = true;
                if (used) continue;
                made[n] = c; n++; Flip(c);
            }
            for (int i = 0; i < on.Length; i++) if (on[i]) any = true;
        }
        moves = 0; solved = false;
        ShowAll(); Show("");
    }

    void Toggle(int x, int y)
    {
        if (wrap) { x = (x + size) % size; y = (y + size) % size; }
        if (x < 0 || y < 0 || x >= size || y >= size) return;
        on[y * size + x] = !on[y * size + x];
    }

    void Flip(int c)
    {
        int x = c % size, y = c / size;
        Toggle(x, y);
        if (pattern == 0) { Toggle(x - 1, y); Toggle(x + 1, y); Toggle(x, y - 1); Toggle(x, y + 1); }
        else if (pattern == 1) { Toggle(x - 1, y - 1); Toggle(x + 1, y - 1); Toggle(x - 1, y + 1); Toggle(x + 1, y + 1); }
        else { for (int k = 0; k < size; k++) { if (k != x) Toggle(k, y); if (k != y) Toggle(x, k); } }
    }

    public void EvButton()
    {
        Init();
        if (argAction == 87) { NewPuzzle(); return; }
        if (argAction != 86 || solved) return;
        int c = argValue;
        if (c < 0 || c >= on.Length) return;
        Flip(c); moves++;
        if (sfx != null && pressClip != null) sfx.PlayOneShot(pressClip, 0.6f);
        ShowAll();
        bool any = false;
        for (int i = 0; i < on.Length; i++) if (on[i]) any = true;
        if (!any)
        {
            solved = true; if (best == 0 || moves < best) best = moves;
            if (sfx != null && doneClip != null) sfx.PlayOneShot(doneClip, 0.8f);
            Show("lights out in " + moves + " moves!");
        }
        else Show("");
    }

    void ShowAll() { for (int i = 0; i < on.Length && i < lit.Length; i++) if (lit[i] != null) lit[i].SetActive(on[i]); }

    void Show(string msg)
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>\n" + (msg == "" ? "moves: " + moves + "   <size=70%>(par " + scramble + ")</size>" : msg) + "\n<size=70%>best: " + (best == 0 ? "-" : best + " moves") + "</size>";
    }

    public bool IsOn(int i) { Init(); return on[i]; }
    public bool Solved() { return solved; }
    public int ScrambleCell(int k) { Init(); return made[k]; }
    public int Cells() { return size * size; }
}
