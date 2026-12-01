using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>Counts the secret rooms this player has opened (each player's own count; nothing is synced) and shows it.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirSecretTally : UdonSharpBehaviour
{
    public TextMeshPro board;
    public int total = 9;
    public AudioSource fanfare;       // plays when the last one is found
    int found;

    void Start() { Show(); }

    public void Found()
    {
        found++;
        if (found == total && fanfare != null) fanfare.Play();
        Show();
    }

    void Show()
    {
        if (board == null) return;
        if (found >= total) board.text = "<b>SECRET ROOMS FOUND</b>\n<color=#ffd040>" + found + " of " + total + "</color>\n<size=70%>every one. the manor is impressed.</size>";
        else board.text = "<b>SECRET ROOMS FOUND</b>\n<color=#ffd040>" + found + " of " + total + "</color>\n<size=70%>look closely. press everything.</size>";
    }

    public int Count() { return found; }
}
