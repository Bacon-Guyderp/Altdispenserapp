using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Quick draw: press a button (FirHuntButton action 77, value = which button) to start; the lamps go red, and after
/// a moment one turns green: press its button as fast as you can. Too soon (or on the yellow fake-out) and you have to
/// start again; the wrong button too. Some play several rounds and take the average. Each player plays their own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirReaction : UdonSharpBehaviour
{
    public GameObject[] reds, greens;   // per lamp
    public GameObject yellow;           // the fake-out flash (or null)
    public int rounds = 1;
    public float waitMin = 1.5f, waitMax = 4f;
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip goClip, tooSoonClip, doneClip;

    public int argAction;
    public int argValue;

    int state;              // 0 idle, 1 waiting for green, 2 green
    float goAt, goTime, fakeAt;
    int target, round, sumMs;
    int lastMs, bestMs, tooSoon;

    void Start() { Lights(); Show(""); }

    public void EvButton()
    {
        if (argAction != 77) return;
        if (state == 0) { round = 0; sumMs = 0; Arm(); Show("wait for green..."); }
        else if (state == 1) { state = 0; tooSoon++; Play(tooSoonClip); Lights(); Show("too soon! press to try again"); }
        else if (argValue != target) { state = 0; Play(tooSoonClip); Lights(); Show("wrong button! press to try again"); }
        else
        {
            sumMs += Mathf.RoundToInt((Time.time - goTime) * 1000f);
            round++;
            if (round < rounds) { Play(doneClip); Arm(); Show("round " + (round + 1) + " of " + rounds + "..."); return; }
            state = 0;
            lastMs = sumMs / rounds;
            if (bestMs == 0 || lastMs < bestMs) bestMs = lastMs;
            Play(doneClip); Lights(); Show(lastMs + " ms" + (rounds > 1 ? " average" : "") + "!");
        }
    }

    void Arm()
    {
        state = 1; goAt = Time.time + Random.Range(waitMin, waitMax);
        fakeAt = yellow != null ? Random.Range(Time.time + 0.4f, goAt - 0.5f) : -1f;
        target = Random.Range(0, greens.Length);
        Lights();
    }

    void Update()
    {
        if (yellow != null) yellow.SetActive(state == 1 && fakeAt > 0f && Time.time > fakeAt && Time.time < fakeAt + 0.3f);
        if (state != 1 || Time.time < goAt) return;
        state = 2; goTime = Time.time; Play(goClip); Lights(); Show("NOW!");
    }

    void Lights()
    {
        for (int i = 0; i < reds.Length; i++) if (reds[i] != null) reds[i].SetActive(state == 1);
        for (int i = 0; i < greens.Length; i++) if (greens[i] != null) greens[i].SetActive(state == 2 && i == target);
    }

    void Play(AudioClip c) { if (sfx != null && c != null) sfx.PlayOneShot(c, 0.9f); }

    void Show(string msg)
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>\n" + (msg == "" ? "<size=80%>press to start, wait for green, then hit its button!</size>" : msg) + "\n<size=70%>best: " + (bestMs == 0 ? "-" : bestMs + " ms") + "</size>";
    }

    public bool IsGo() { return state == 2; }
    public bool Waiting() { return state == 1; }
    public int Target() { return target; }
    public int LastMs() { return lastMs; }
    public int TooSoon() { return tooSoon; }
}
