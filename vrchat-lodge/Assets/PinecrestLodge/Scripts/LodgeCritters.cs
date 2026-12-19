using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>Critter Bop: chipmunks pop out of six holes. Press Start, then bop each one before it
/// ducks back down. They get quicker as the 30 seconds run out. One ticket per bop.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeCritters : UdonSharpBehaviour
{
    public LodgeWallet wallet;
    public TextMeshPro screen;
    public Transform[] critters;
    public float rise = 0.3f;
    public float gameLength = 30f;

    float[] downY, upUntil;
    bool running;
    float endAt, nextPop, nextShow;
    int score, best;
    string result = "Press START, then bop the critters!";

    void Start()
    {
        downY = new float[critters.Length];
        upUntil = new float[critters.Length];
        for (int i = 0; i < critters.Length; i++) downY[i] = critters[i].localPosition.y;
        Show();
    }

    public void StartGame()
    {
        if (running) return;
        score = 0;
        running = true;
        endAt = Time.time + gameLength;
        nextPop = Time.time + 0.8f;
        for (int i = 0; i < upUntil.Length; i++) upUntil[i] = 0f;
        Show();
    }

    public void Bop(int i)
    {
        if (!running || i < 0 || i >= upUntil.Length || Time.time > upUntil[i]) return;
        upUntil[i] = 0f;
        score++;
        Show();
    }

    void Update()
    {
        float now = Time.time;
        for (int i = 0; i < critters.Length; i++)
        {
            Vector3 p = critters[i].localPosition;
            float want = downY[i] + (now < upUntil[i] ? rise : 0f);
            p.y = Mathf.MoveTowards(p.y, want, 3f * Time.deltaTime);
            critters[i].localPosition = p;
        }
        if (!running) return;
        if (now >= endAt)
        {
            running = false;
            for (int i = 0; i < upUntil.Length; i++) upUntil[i] = 0f;
            if (score > best) best = score;
            int won = score + (score >= 25 ? 10 : 0);
            result = "You bopped " + score + ": " + won + " tickets!" + (score >= 25 ? "  (+10 bonus)" : "");
            if (wallet != null) wallet.Add(won);
            Show();
            return;
        }
        float t = 1f - (endAt - now) / gameLength;
        if (now >= nextPop)
        {
            int i = Random.Range(0, critters.Length);
            if (upUntil[i] < now) upUntil[i] = now + Mathf.Lerp(1.2f, 0.6f, t);
            nextPop = now + Mathf.Lerp(0.85f, 0.35f, t);
        }
        if (now >= nextShow)
        {
            nextShow = now + 0.2f;
            Show();
        }
    }

    void Show()
    {
        if (screen == null) return;
        if (running) screen.text = "<b>" + score + "</b>\n<size=60%>" + Mathf.CeilToInt(Mathf.Max(0f, endAt - Time.time)) + " s</size>";
        else screen.text = "<size=70%>" + result + "\nBest " + best + "</size>";
    }
}
