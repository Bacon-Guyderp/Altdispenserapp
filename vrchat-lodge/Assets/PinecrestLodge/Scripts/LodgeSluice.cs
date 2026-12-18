using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>Prospector's Sluice: pan a scoop of rough and see what sparkles. Keeps your own tally.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeSluice : UdonSharpBehaviour
{
    public string[] gems;
    public int[] weights;
    public GameObject[] gemShows;   // one per gem, shown in the pan
    public TextMeshPro display;

    int[] counts;
    float hideAt;

    void Start()
    {
        counts = new int[gems.Length];
        Show("Press the pan to sift a scoop of rough.");
    }

    public override void Interact()
    {
        int total = 0;
        for (int i = 0; i < weights.Length; i++) total += weights[i];
        int r = Random.Range(0, total), g = 0;
        while (g < weights.Length - 1 && r >= weights[g]) { r -= weights[g]; g++; }
        counts[g]++;
        for (int i = 0; i < gemShows.Length; i++) if (gemShows[i] != null) gemShows[i].SetActive(i == g);
        hideAt = Time.time + 4f;
        string tally = "";
        for (int i = 0; i < gems.Length; i++) if (counts[i] > 0) tally += gems[i] + " \u00d7" + counts[i] + "\n";
        Show("You found <b>" + gems[g] + "</b>!\n\nYour pouch:\n" + tally);
    }

    void Update()
    {
        if (hideAt > 0f && Time.time > hideAt)
        {
            hideAt = 0f;
            for (int i = 0; i < gemShows.Length; i++) if (gemShows[i] != null) gemShows[i].SetActive(false);
        }
    }

    void Show(string t)
    {
        if (display != null) display.text = t;
    }
}
