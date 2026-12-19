using TMPro;
using UdonSharp;
using UnityEngine;

/// <summary>A claw machine. Nudge the claw with the arrow buttons, press DROP, and if it closes on
/// a prize it carries it to the chute for that prize's tickets. The grip isn't perfect.
/// Your game is your own: other players see their own claw.</summary>
[UdonBehaviourSyncMode(BehaviourSyncMode.None)]
public class LodgeClaw : UdonSharpBehaviour
{
    public LodgeWallet wallet;
    public TextMeshPro screen;
    public Transform claw;
    public Transform[] prizes;
    public int[] prizeTickets;
    public Vector3 chute;               // where the claw lets go (world position, at the top)
    public float minX, maxX, minZ, maxZ, topY, grabY;
    public float step = 0.1f, speed = 0.5f, gripChance = 0.6f, carryDrop = 0.2f;

    const int Aiming = 0, Dropping = 1, Lifting = 2, Returning = 3;
    int state, carrying = -1;
    Vector3 target;
    Vector3[] prizeHome;
    float[] backAt;
    float holdUntil;

    void Start()
    {
        target = claw.position;
        prizeHome = new Vector3[prizes.Length];
        backAt = new float[prizes.Length];
        for (int i = 0; i < prizes.Length; i++) prizeHome[i] = prizes[i].position;
        Show("Move the claw with the arrows, then DROP.");
    }

    public void Left() { Nudge(-step, 0f); }
    public void Right() { Nudge(step, 0f); }
    public void Back() { Nudge(0f, step); }
    public void Front() { Nudge(0f, -step); }

    void Nudge(float dx, float dz)
    {
        if (state != Aiming) return;
        target.x = Mathf.Clamp(target.x + dx, minX, maxX);
        target.z = Mathf.Clamp(target.z + dz, minZ, maxZ);
    }

    public void Drop()
    {
        if (state != Aiming) return;
        state = Dropping;
        target.y = grabY;
        Show("Here it goes...");
    }

    void Update()
    {
        float now = Time.time;
        // prizes that were won come back after a while, so the machine never runs empty
        for (int i = 0; i < prizes.Length; i++)
            if (backAt[i] > 0f && now >= backAt[i])
            {
                backAt[i] = 0f;
                prizes[i].position = prizeHome[i];
                prizes[i].gameObject.SetActive(true);
            }

        if (now < holdUntil) return;
        claw.position = Vector3.MoveTowards(claw.position, target, speed * Time.deltaTime);
        if (carrying >= 0) prizes[carrying].position = claw.position + Vector3.down * carryDrop;
        if ((claw.position - target).sqrMagnitude > 0.00001f) return;

        if (state == Dropping)
        {
            carrying = -1;
            float bestD = 0.11f;
            for (int i = 0; i < prizes.Length; i++)
            {
                if (!prizes[i].gameObject.activeSelf) continue;
                Vector3 d = prizes[i].position - claw.position;
                d.y = 0f;
                if (d.magnitude < bestD) { bestD = d.magnitude; carrying = i; }
            }
            if (carrying >= 0 && Random.value > gripChance) { carrying = -1; Show("So close! It slipped."); }
            state = Lifting;
            target.y = topY;
            holdUntil = now + 0.5f;    // the claw closes
        }
        else if (state == Lifting)
        {
            state = Returning;
            target = chute;
        }
        else if (state == Returning)
        {
            if (carrying >= 0)
            {
                int won = prizeTickets[carrying];
                prizes[carrying].gameObject.SetActive(false);
                backAt[carrying] = now + 20f;
                carrying = -1;
                if (wallet != null) wallet.Add(won);
                Show("Got one! " + won + " tickets.");
            }
            else if (screen != null && screen.text == "Here it goes...") Show("Missed. Try again!");
            state = Aiming;
            holdUntil = now + 0.4f;    // the claw opens
        }
    }

    void Show(string t)
    {
        if (screen != null) screen.text = t;
    }
}
