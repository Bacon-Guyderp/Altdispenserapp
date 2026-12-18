using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Persistence;

/// <summary>Lantern Quest: glowing runes are hidden all over the lodge. Touch one to light it.
/// Your progress is yours alone and is saved between visits.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeQuest : UdonSharpBehaviour
{
    public GameObject[] litMarks;      // shown on each rune once you've found it
    public string[] runeNames;
    public TextMeshPro[] boards;
    const string Key = "lantern.found";

    int found;

    void Start() { Refresh(); }

    public void Found(int index)
    {
        if (index < 0 || index >= litMarks.Length) return;
        if (((found >> index) & 1) == 1) return;
        found |= 1 << index;
        PlayerData.SetInt(Key, found);
        Refresh();
    }

    public void ResetQuest()
    {
        found = 0;
        PlayerData.SetInt(Key, 0);
        Refresh();
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;
        int saved;
        if (PlayerData.TryGetInt(player, Key, out saved)) found = saved;
        Refresh();
    }

    void Refresh()
    {
        int count = 0;
        string list = "";
        for (int i = 0; i < litMarks.Length; i++)
        {
            bool got = ((found >> i) & 1) == 1;
            if (got) count++;
            if (litMarks[i] != null) litMarks[i].SetActive(got);
            list += (got ? "<color=#ffd23f>\u2605 " : "<color=#9aa3a9>\u2606 ") + runeNames[i] + "</color>\n";
        }
        string head = "<b>Lantern Quest</b>\n" + count + " of " + litMarks.Length + " runes lit\n";
        if (count == litMarks.Length) head += "<color=#ffd23f>Master of the Lantern! Every rune is lit.</color>\n";
        string text = head + "\n" + list;
        for (int i = 0; i < boards.Length; i++) if (boards[i] != null) boards[i].text = text;
    }
}
