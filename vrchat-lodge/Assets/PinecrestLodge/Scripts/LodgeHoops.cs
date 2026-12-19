using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Components;

/// <summary>Hoop Shot: press Start, then sink as many baskets as you can in 30 seconds.
/// Baskets are worth 2, or 3 in the last 10 seconds. Every 2 points is a ticket.
/// Sits on the trigger just under the rim; balls you threw count for you.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeHoops : UdonSharpBehaviour
{
    public LodgeWallet wallet;
    public TextMeshPro screen;
    public VRCObjectSync[] balls;
    public float gameLength = 30f;

    bool running;
    float endAt, nextShow;
    int score, best;
    string result = "Press START, then shoot!";

    void Start() { Show(); }

    public void StartGame()
    {
        VRCPlayerApi me = Networking.LocalPlayer;
        for (int i = 0; i < balls.Length; i++)
        {
            if (balls[i] == null) continue;
            Networking.SetOwner(me, balls[i].gameObject);
            balls[i].Respawn();
        }
        score = 0;
        running = true;
        endAt = Time.time + gameLength;
        Show();
    }

    void OnTriggerEnter(Collider other)
    {
        if (other == null || !other.name.StartsWith("Basketball")) return;
        if (!Networking.IsOwner(other.gameObject)) return;
        Rigidbody rb = other.GetComponent<Rigidbody>();
        if (rb != null && rb.velocity.y > 0.1f) return;   // only balls dropping down through the rim
        if (running) score += Time.time > endAt - 10f ? 3 : 2;
        Show();
        VRCObjectSync sync = other.GetComponent<VRCObjectSync>();
        if (sync != null) sync.Respawn();
    }

    void Update()
    {
        if (!running) return;
        if (Time.time >= endAt)
        {
            running = false;
            if (score > best) best = score;
            int won = score / 2 + (score >= 40 ? 10 : 0);
            result = "Final score " + score + ": you won " + won + " tickets!" + (score >= 40 ? "  (+10 bonus)" : "");
            if (wallet != null) wallet.Add(won);
            Show();
        }
        else if (Time.time >= nextShow)
        {
            nextShow = Time.time + 0.2f;
            Show();
        }
    }

    void Show()
    {
        if (screen == null) return;
        if (running)
        {
            float left = Mathf.Max(0f, endAt - Time.time);
            screen.text = "<b>" + score + "</b>\n<size=60%>" + Mathf.CeilToInt(left) + " s" + (left < 10f ? "  \u00b7  3-pointers!" : "") + "</size>";
        }
        else screen.text = "<size=70%>" + result + "\nBest " + best + "</size>";
    }
}
