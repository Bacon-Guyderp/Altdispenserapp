using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.SDK3.Persistence;

/// <summary>Your arcade tickets and the prizes you've traded them for. Every ticket game pays into it,
/// the prize counter spends from it, and it's saved between visits (VRChat persistence).
/// Each player has their own wallet: nobody else sees or spends your tickets.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeWallet : UdonSharpBehaviour
{
    public TextMeshPro[] displays;     // small "your tickets" screens round the arcade
    public TextMeshPro prizeBoard;     // the big board over the prize counter
    public string[] prizeNames;
    public int[] prizeCosts;
    public GameObject[] prizeItems;    // shown on the counter once you own them (only you see yours)

    const string TicketKey = "arcade.tickets", PrizeKey = "arcade.prizes", EarnedKey = "arcade.earned";
    int tickets, prizes, earned;
    bool restored;
    string note = "Play any game to win tickets.";

    void Start() { Refresh(); }

    public int GetTickets() { return tickets; }

    /// <summary>Called by the games when you win.</summary>
    public void Add(int n)
    {
        if (n <= 0) return;
        tickets += n;
        earned += n;
        note = "+" + n + (n == 1 ? " ticket!" : " tickets!");
        Save();
        Refresh();
    }

    /// <summary>Called by a prize counter button.</summary>
    public void Redeem(int i)
    {
        if (i < 0 || i >= prizeCosts.Length) return;
        if (((prizes >> i) & 1) == 1)
        {
            note = "You already have the " + prizeNames[i] + ". It's on the counter.";
        }
        else if (tickets < prizeCosts[i])
        {
            note = "The " + prizeNames[i] + " needs " + (prizeCosts[i] - tickets) + " more tickets.";
        }
        else
        {
            tickets -= prizeCosts[i];
            prizes |= 1 << i;
            note = "Enjoy your " + prizeNames[i] + "! Pick it up off the counter.";
            Save();
        }
        Refresh();
    }

    /// <summary>The "start over" button: hands your prizes back and clears your tickets.</summary>
    public void ResetWallet()
    {
        tickets = 0;
        prizes = 0;
        earned = 0;
        note = "Fresh start! Play any game to win tickets.";
        Save();
        Refresh();
    }

    public override void OnPlayerRestored(VRCPlayerApi player)
    {
        if (player == null || !player.isLocal) return;
        int saved;
        // tickets won before your saved data arrived are kept on top of it
        if (PlayerData.TryGetInt(player, TicketKey, out saved)) tickets += saved;
        if (PlayerData.TryGetInt(player, PrizeKey, out saved)) prizes |= saved;
        if (PlayerData.TryGetInt(player, EarnedKey, out saved)) earned += saved;
        restored = true;
        Save();
        Refresh();
    }

    void Save()
    {
        if (!restored) return;
        PlayerData.SetInt(TicketKey, tickets);
        PlayerData.SetInt(PrizeKey, prizes);
        PlayerData.SetInt(EarnedKey, earned);
    }

    void Refresh()
    {
        string small = "<b>Your tickets</b>\n<size=160%>" + tickets + "</size>";
        for (int i = 0; i < displays.Length; i++) if (displays[i] != null) displays[i].text = small;

        for (int i = 0; i < prizeItems.Length; i++)
            if (prizeItems[i] != null) prizeItems[i].SetActive(((prizes >> i) & 1) == 1);

        if (prizeBoard == null) return;
        string list = "";
        for (int i = 0; i < prizeNames.Length; i++)
        {
            bool own = ((prizes >> i) & 1) == 1;
            string colour = own ? "#9aa3a9" : tickets >= prizeCosts[i] ? "#9dff57" : "#ffffff";
            list += "<color=" + colour + ">" + prizeNames[i] + "  \u00b7  " + prizeCosts[i] + (own ? "  (yours)" : "") + "</color>\n";
        }
        prizeBoard.text = "<b>Prize Counter</b>   You have <color=#ffd23f><b>" + tickets + "</b></color> tickets\n"
                        + "<size=80%>" + list + "</size><size=70%><color=#ffd23f>" + note + "</color>\n"
                        + "Tickets won all-time: " + earned + "</size>";
    }
}
