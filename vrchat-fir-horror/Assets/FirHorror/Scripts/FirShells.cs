using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// The shell game: press START (FirHuntButton action 75) and the cups shuffle; then press the cup you think
/// the ball is under (action 74, value = cup). Each player plays their own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirShells : UdonSharpBehaviour
{
    public Transform[] cups;
    public Transform ball;
    public float spacing = 0.45f;
    public int swaps = 7;
    public float swapTime = 0.35f;
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip winClip, loseClip, shuffleClip;

    public int argAction;
    public int argValue;

    int[] slotOf;                     // which slot each cup is in
    int ballCup;
    int phase;                        // 0 idle, 1 shuffling, 2 guess, 3 reveal
    int swapsLeft, a, b;
    float t0, revealUntil;
    int streak, best;
    bool inited;
    Vector3 basePos;

    void Start() { Init(); Show(""); }

    void Init()
    {
        if (inited) return;
        inited = true;
        int n = cups.Length;
        slotOf = new int[n]; for (int i = 0; i < n; i++) slotOf[i] = i;
        basePos = Vector3.zero; for (int i = 0; i < n; i++) basePos += cups[i].localPosition; basePos /= n;
        Place();
    }

    public void EvButton()
    {
        Init();
        if (argAction == 75 && (phase == 0 || phase == 3))
        {
            ballCup = Random.Range(0, cups.Length);
            phase = 1; swapsLeft = swaps; NextSwap();
            if (ball != null) ball.gameObject.SetActive(false);
            Show("watch closely...");
        }
        else if (argAction == 74 && phase == 2)
        {
            int c = argValue;
            phase = 3; revealUntil = Time.time + 1.5f;
            cups[c].localPosition = cups[c].localPosition + new Vector3(0, 0.25f, 0);
            if (ball != null) { ball.gameObject.SetActive(true); ball.localPosition = SlotPos(slotOf[ballCup]); }
            if (c == ballCup) { streak++; if (streak > best) best = streak; if (sfx != null && winClip != null) sfx.PlayOneShot(winClip, 0.8f); Show("you found it!"); }
            else { streak = 0; if (sfx != null && loseClip != null) sfx.PlayOneShot(loseClip, 0.8f); Show("not that one!"); }
        }
    }

    void NextSwap()
    {
        int n = cups.Length;
        a = Random.Range(0, n); b = (a + 1 + Random.Range(0, n - 1)) % n;
        t0 = Time.time;
        if (sfx != null && shuffleClip != null) sfx.PlayOneShot(shuffleClip, 0.4f);
    }

    void Update()
    {
        if (phase == 3 && Time.time > revealUntil) { phase = 0; Place(); }
        if (phase != 1) return;
        float k = Mathf.Clamp01((Time.time - t0) / swapTime);
        Vector3 pa = SlotPos(slotOf[a]), pb = SlotPos(slotOf[b]);
        float hop = Mathf.Sin(k * Mathf.PI) * 0.12f;
        cups[a].localPosition = Vector3.Lerp(pa, pb, k) + new Vector3(0, 0, hop);
        cups[b].localPosition = Vector3.Lerp(pb, pa, k) - new Vector3(0, 0, hop);
        if (k >= 1f)
        {
            int s = slotOf[a]; slotOf[a] = slotOf[b]; slotOf[b] = s;
            Place();
            swapsLeft--;
            if (swapsLeft > 0) NextSwap(); else { phase = 2; Show("which cup?"); }
        }
    }

    Vector3 SlotPos(int s) { return basePos + new Vector3((s - (cups.Length - 1) * 0.5f) * spacing, 0, 0); }

    void Place() { for (int i = 0; i < cups.Length; i++) cups[i].localPosition = SlotPos(slotOf[i]); }

    void Show(string msg)
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>\n" + (msg == "" ? "<size=80%>press START, watch the cups, find the ball</size>" : msg) + "\n<size=70%>streak: " + streak + "   best: " + best + "</size>";
    }

    public bool Guessing() { return phase == 2; }
    public int BallCup() { return ballCup; }
    public int Streak() { return streak; }
}
