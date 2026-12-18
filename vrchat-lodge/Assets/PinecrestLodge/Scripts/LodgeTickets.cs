using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>Your arcade score and tickets (one per 10 points), shown above the skee-ball lanes.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeTickets : UdonSharpBehaviour
{
    public TextMeshPro display;
    int score, best;

    void Start() { Show(); }

    public void Add(int points)
    {
        score += points;
        if (score > best) best = score;
        Show();
    }

    public void ResetScore()
    {
        score = 0;
        Show();
    }

    void Show()
    {
        if (display != null) display.text = "Your score: " + score + "   Tickets: " + (score / 10) + "\nBest this visit: " + best;
    }
}
