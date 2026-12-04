using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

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
        if (found == total && fanfare != null)
        {
            // (the fanfare is 3D: it plays right where you are)
            VRCPlayerApi lp = Networking.LocalPlayer;
            if (Utilities.IsValid(lp)) fanfare.transform.position = lp.GetPosition() + new Vector3(0f, 1.5f, 0f);
            fanfare.Play();
        }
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
