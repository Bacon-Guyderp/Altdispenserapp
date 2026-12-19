using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>Your skee-ball score, shown above the lanes. Every 10 points is a ticket, paid into your wallet.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeTickets : UdonSharpBehaviour
{
    public TextMeshPro display;
    public LodgeWallet wallet;
    int score, best, won;

    void Start() { Show(); }

    public void Add(int points)
    {
        score += points;
        won += points / 10;
        if (wallet != null) wallet.Add(points / 10);
        if (score > best) best = score;
        Show();
    }

    public void ResetScore()
    {
        score = 0;
        won = 0;
        Show();
    }

    void Show()
    {
        if (display != null) display.text = "Your score: " + score + "   Tickets won: " + won + "\nBest this visit: " + best;
    }
}
