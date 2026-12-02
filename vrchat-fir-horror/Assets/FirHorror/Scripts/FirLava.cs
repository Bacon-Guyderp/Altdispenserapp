using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

/// <summary>
/// The floor is lava: step in it (a trigger over the lava) and you're back at the start. The bell at the end
/// (FirHuntButton action 76) rings, and counts your finishes. Each player's own.
/// </summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class FirLava : UdonSharpBehaviour
{
    public Transform start;
    public TextMeshPro board;
    public AudioSource sfx;
    public AudioClip sizzleClip, finishClip;
    public string title = "";

    public int argAction;
    public int argValue;

    int finishes, falls;

    void Start() { Show(); }

    public override void OnPlayerTriggerEnter(VRCPlayerApi player)
    {
        if (!Utilities.IsValid(player) || !player.isLocal || start == null) return;
        falls++;
        if (sfx != null && sizzleClip != null) sfx.PlayOneShot(sizzleClip, 0.8f);
        player.TeleportTo(start.position, start.rotation);
        Show();
    }

    public void EvButton()
    {
        if (argAction != 76) return;
        finishes++;
        if (sfx != null && finishClip != null) sfx.PlayOneShot(finishClip, 0.8f);
        Show();
    }

    void Show()
    {
        if (board == null) return;
        board.text = "<b>" + title + "</b>\n<size=80%>cross without touching the lava. ring the bell at the end!</size>\nfinished: <color=#ffd040>" + finishes + "</color>   lava baths: " + falls;
    }

    public int Finishes() { return finishes; }
    public int Falls() { return falls; }
}
