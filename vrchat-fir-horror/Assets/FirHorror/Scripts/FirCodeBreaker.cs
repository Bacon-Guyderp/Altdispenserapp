using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Code breaker: guess the hidden colour code. Each peg's button (FirHuntButton action 84, value = slot) steps its
/// colour; TRY IT (85) checks the guess: "right" pegs are the right colour in the right place, "close" ones are in the
/// code somewhere else. NEW CODE (88) starts again. The board keeps your last guesses. Each player plays their own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirCodeBreaker : UdonSharpBehaviour
{
    public GameObject[] pegs;         // slot * colours + colour: shown while the slot is that colour
    public int slots = 4, colours = 6, guesses = 8;
    public bool repeats = true;       // may a colour come up twice in the code?
    public string[] colourHex;
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip clickClip, winClip, loseClip;

    public int argAction;
    public int argValue;

    int[] code, cur;
    string history = "";
    int tries, wins;
    bool inited, over, won;

    void Start() { Init(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        code = new int[slots]; cur = new int[slots];
        NewCode();
    }

    void NewCode()
    {
        for (int i = 0; i < slots; i++)
        {
            int c = Random.Range(0, colours);
            if (!repeats && colours >= slots) { bool dup = true; while (dup) { dup = false; for (int k = 0; k < i; k++) if (code[k] == c) dup = true; if (dup) c = Random.Range(0, colours); } }
            code[i] = c; cur[i] = 0;
        }
        tries = 0; over = false; won = false; history = "";
        for (int i = 0; i < slots; i++) ShowSlot(i);
        Show("");
    }

    public void EvButton()
    {
        Init();
        if (argAction == 88) { NewCode(); return; }
        if (over) return;
        if (argAction == 84)
        {
            int s = argValue; if (s < 0 || s >= slots) return;
            cur[s] = (cur[s] + 1) % colours; ShowSlot(s);
            if (sfx != null && clickClip != null) sfx.PlayOneShot(clickClip, 0.5f);
            return;
        }
        if (argAction != 85) return;
        int right = 0, close = 0;
        for (int c = 0; c < colours; c++)
        {
            int inCode = 0, inGuess = 0;
            for (int i = 0; i < slots; i++) { if (code[i] == c) inCode++; if (cur[i] == c) inGuess++; }
            close += inCode < inGuess ? inCode : inGuess;
        }
        for (int i = 0; i < slots; i++) if (code[i] == cur[i]) right++;
        close -= right;
        tries++;
        string line = "";
        for (int i = 0; i < slots; i++) line += "<color=" + colourHex[cur[i]] + "><b>O</b></color>";
        line += "  " + right + " right, " + close + " close";
        history = line + "\n" + history;
        string[] lines = history.Split(new char[] { '\n' });
        if (lines.Length > 3) history = lines[0] + "\n" + lines[1] + "\n" + lines[2];
        if (right == slots) { over = true; won = true; wins++; if (sfx != null && winClip != null) sfx.PlayOneShot(winClip, 0.8f); Show("CRACKED IT in " + tries + "!"); }
        else if (tries >= guesses) { over = true; if (sfx != null && loseClip != null) sfx.PlayOneShot(loseClip, 0.8f); Show("out of guesses!"); }
        else Show("");
    }

    void ShowSlot(int s) { for (int c = 0; c < colours; c++) { int k = s * colours + c; if (k < pegs.Length && pegs[k] != null) pegs[k].SetActive(cur[s] == c); } }

    void Show(string msg)
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>  <size=70%>guess " + tries + " of " + guesses + "  cracked: " + wins + "</size>\n<size=75%>" + (msg != "" ? msg + "\n" : "") + (history == "" ? "set the pegs, then TRY IT" : history) + "</size>";
    }

    public int CodeAt(int i) { Init(); return code[i]; }
    public int SlotColour(int i) { Init(); return cur[i]; }
    public bool Won() { return won; }
    public bool Over() { return over; }
    public int Tries() { return tries; }
}
