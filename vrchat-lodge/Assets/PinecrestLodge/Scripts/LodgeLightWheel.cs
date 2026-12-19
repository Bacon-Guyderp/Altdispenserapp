using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>Northern Lights: a light races round a ring of numbers. Press the button to set it
/// going, press again to stop it, and win the tickets it stops on. Catch the red light for the jackpot.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeLightWheel : UdonSharpBehaviour
{
    public LodgeWallet wallet;
    public TextMeshPro screen;
    public GameObject[] lamps;        // one lit lamp per space; only the current one is shown
    public int[] values;
    public float stepTime = 0.045f;

    int index;
    bool spinning;
    float nextStep, lockUntil, flashUntil;

    void Start()
    {
        Light(0);
        Show("Press the big button to start the lights.");
    }

    public void Press()
    {
        if (Time.time < lockUntil) return;
        if (!spinning)
        {
            spinning = true;
            index = Random.Range(0, lamps.Length);
            Show("Press again to STOP the light!");
            return;
        }
        spinning = false;
        lockUntil = Time.time + 1.5f;
        flashUntil = Time.time + 1.5f;
        int won = values[index];
        if (wallet != null) wallet.Add(won);
        Show(won >= 100 ? "<color=#ff4f4f>JACKPOT!</color> " + won + " tickets!" : "You won " + won + (won == 1 ? " ticket." : " tickets."));
    }

    void Update()
    {
        if (spinning && Time.time >= nextStep)
        {
            nextStep = Time.time + stepTime;
            Light((index + 1) % lamps.Length);
        }
        else if (!spinning && flashUntil > Time.time)
        {
            // blink the winning lamp
            bool on = ((int)(Time.time * 8f) & 1) == 0;
            if (lamps[index] != null) lamps[index].SetActive(on);
        }
        else if (!spinning && flashUntil > 0f)
        {
            flashUntil = 0f;
            if (lamps[index] != null) lamps[index].SetActive(true);
        }
    }

    void Light(int i)
    {
        if (lamps[index] != null) lamps[index].SetActive(false);
        index = i;
        if (lamps[index] != null) lamps[index].SetActive(true);
    }

    void Show(string t)
    {
        if (screen != null) screen.text = t;
    }
}
