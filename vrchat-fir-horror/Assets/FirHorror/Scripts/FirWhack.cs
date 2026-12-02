using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>
/// Whack-a-mole (gnomes, ghosts, aliens): press START (FirHuntButton action 70), then press each one that pops up
/// (action 71, value = which) before it ducks down. Thirty seconds a round. Each player plays their own game.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirWhack : UdonSharpBehaviour
{
    public Transform[] moles;
    public float rise = 0.35f;
    public int style;                 // 0 pop-up (whack-a-mole); 1 shooting gallery: the targets slide about and drop when hit
    public Vector3 slide = new Vector3(0, 0, 0.5f);
    public float slideSpeed = 1.6f;
    public int[] points;              // per target: 1, a golden one 3, a bomb -2 (empty: 1 each)
    public float upMin = 0.9f, upMax = 1.5f, gapMin = 0.35f, gapMax = 0.8f;
    public float roundTime = 30f;
    public string title = "";
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip hitClip, popClip, endClip;

    public int argAction;
    public int argValue;

    Vector3[] home;
    bool[] up;
    float[] upUntil;
    bool playing, inited;
    float endAt, nextPop;
    int score, best;

    void Start() { Init(); Show(); }

    void Init()
    {
        if (inited) return;
        inited = true;
        home = new Vector3[moles.Length]; up = new bool[moles.Length]; upUntil = new float[moles.Length];
        for (int i = 0; i < moles.Length; i++) home[i] = moles[i].localPosition;
    }

    public void EvButton()
    {
        Init();
        if (argAction == 70)
        {
            playing = true; score = 0; endAt = Time.time + roundTime; nextPop = Time.time + 0.5f;
            for (int i = 0; i < moles.Length; i++) { if (style == 1) up[i] = true; else Set(i, false); }
            Show();
        }
        else if (argAction == 71 && playing)
        {
            int i = argValue;
            if (i < 0 || i >= moles.Length || !up[i]) return;
            score += PointsOf(i);
            if (style == 1) { up[i] = false; upUntil[i] = Time.time + 0.8f; } else Set(i, false);
            if (sfx != null && hitClip != null) sfx.PlayOneShot(hitClip, 0.9f);
            Show();
        }
    }

    void Update()
    {
        if (!playing) return;
        if (Time.time > endAt)
        {
            playing = false;
            if (score > best) best = score;
            for (int i = 0; i < moles.Length; i++) Set(i, false);
            if (sfx != null && endClip != null) sfx.PlayOneShot(endClip, 0.7f);
            Show();
            return;
        }
        if (style == 1)
        {
            for (int i = 0; i < moles.Length; i++)
            {
                if (!up[i] && Time.time > upUntil[i]) up[i] = true;
                moles[i].localPosition = home[i] + slide * Mathf.Sin(Time.time * slideSpeed + i * 1.7f) + (up[i] ? Vector3.zero : new Vector3(0, -0.45f, 0));
            }
            if (board != null && Time.frameCount % 15 == 0) Show();
            return;
        }
        for (int i = 0; i < moles.Length; i++) if (up[i] && Time.time > upUntil[i]) Set(i, false);
        if (Time.time > nextPop)
        {
            int i = Random.Range(0, moles.Length);
            if (!up[i]) { Set(i, true); upUntil[i] = Time.time + Random.Range(upMin, upMax); if (sfx != null && popClip != null) sfx.PlayOneShot(popClip, 0.5f); }
            nextPop = Time.time + Random.Range(gapMin, gapMax);
        }
        if (board != null && Time.frameCount % 15 == 0) Show();
    }

    void Set(int i, bool on) { up[i] = on; moles[i].localPosition = home[i] + (style == 1 ? Vector3.zero : (on ? new Vector3(0, rise, 0) : Vector3.zero)); }

    void Show()
    {
        if (board == null) return;
        if (playing) board.text = "<b>" + title + "</b>\nscore: <color=#ffd040>" + score + "</color>   time: " + Mathf.CeilToInt(endAt - Time.time);
        else board.text = "<b>" + title + "</b>\n<size=80%>press START, then whack them!</size>\nlast: " + score + "   best: <color=#ffd040>" + best + "</color>";
    }

    public int PointsOf(int i) { return points != null && i < points.Length ? points[i] : 1; }
    public bool IsUp(int i) { Init(); return up[i]; }
    public int Score() { return score; }
    public bool Playing() { return playing; }
}
