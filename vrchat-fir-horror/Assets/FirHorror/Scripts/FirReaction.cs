using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Quick draw: press the big button (FirHuntButton action 77) to start; the light goes red, and after a moment it turns
/// green: press again as fast as you can. Too soon and you have to start again. Each player plays their own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirReaction : UdonSharpBehaviour
{
    public GameObject redLight, greenLight;
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip goClip, tooSoonClip, doneClip;

    public int argAction;
    public int argValue;

    int state;              // 0 idle, 1 waiting for green, 2 green
    float goAt, goTime;
    int lastMs, bestMs, tooSoon;

    void Start() { Lights(); Show(""); }

    public void EvButton()
    {
        if (argAction != 77) return;
        if (state == 0) { state = 1; goAt = Time.time + Random.Range(1.5f, 4f); Lights(); Show("wait for green..."); }
        else if (state == 1) { state = 0; tooSoon++; Play(tooSoonClip); Lights(); Show("too soon! press to try again"); }
        else
        {
            state = 0;
            lastMs = Mathf.RoundToInt((Time.time - goTime) * 1000f);
            if (bestMs == 0 || lastMs < bestMs) bestMs = lastMs;
            Play(doneClip); Lights(); Show(lastMs + " ms!");
        }
    }

    void Update()
    {
        if (state != 1 || Time.time < goAt) return;
        state = 2; goTime = Time.time; Play(goClip); Lights(); Show("NOW!");
    }

    void Lights()
    {
        if (redLight != null) redLight.SetActive(state == 1);
        if (greenLight != null) greenLight.SetActive(state == 2);
    }

    void Play(AudioClip c) { if (sfx != null && c != null) sfx.PlayOneShot(c, 0.9f); }

    void Show(string msg)
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>\n" + (msg == "" ? "<size=80%>press the button, wait for green, press again!</size>" : msg) + "\n<size=70%>best: " + (bestMs == 0 ? "-" : bestMs + " ms") + "</size>";
    }

    public bool IsGo() { return state == 2; }
    public int LastMs() { return lastMs; }
    public int TooSoon() { return tooSoon; }
}
