using System.Collections.Generic;
using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;

/// <summary>
/// The arcade's working ticket games and the prize counter (venue 4, Aurora Arcade, Level 1):
/// Hoop Shot (two basketball lanes), Northern Lights (stop the light), Critter Bop, two claw machines,
/// plus skee-ball next door. Every game pays tickets into your wallet (LodgeWallet), which is saved
/// between visits, and the prize counter trades them for prizes you can pick up.
/// </summary>
public static partial class LodgeWorldBuilder
{
    static LodgeWallet arcadeWallet;
    static readonly List<TextMeshPro> walletScreens = new List<TextMeshPro>();

    static void BuildArcadeGames()
    {
        var grp = Group("Arcade games");
        walletScreens.Clear();
        var wgo = new GameObject("Ticket wallet");
        wgo.transform.SetParent(grp, false);
        arcadeWallet = Behaviour<LodgeWallet>(wgo);

        BuildPrizeCounter(grp);
        BuildHoopShot(grp);
        BuildLightWheel(grp);
        BuildCritterBop(grp);
        for (int i = 0; i < 2; i++) BuildClaw(grp, -12f + i * 1.3f, i);
        // ticket balance over the arcade's entrance, on both sides of the wall
        WalletScreen(grp, new Vector3(-8f, L1 + 3.75f, CorZ0 - 0.12f), Vector3.back, 1.6f, 0.75f);
        WalletScreen(grp, new Vector3(-8f, L1 + 3.75f, CorZ0 + 0.12f), Vector3.forward, 1.6f, 0.75f);
        arcadeWallet.displays = walletScreens.ToArray();
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A lit push button with a label. Returns the behaviour on it (the button's collider is what you press).</summary>
    static T GameButton<T>(string name, Transform parent, Vector3 pos, Vector3 facing, Vector2 size, Color col, string label, string interact) where T : UdonSharpBehaviour
    {
        var rot = Quaternion.LookRotation(facing);
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = rot;
        go.AddComponent<BoxCollider>().size = new Vector3(size.x, size.y, 0.08f);
        D.Box(pos - facing * 0.015f, new Vector3(size.x + 0.05f, size.y + 0.05f, 0.03f), cBlack, rot);
        G.Box(pos, new Vector3(size.x, size.y, 0.04f), col, rot);
        if (!string.IsNullOrEmpty(label))
            Text("Label", parent, pos + facing * 0.025f, facing, size * 0.9f, size.y * 0.5f, label, Color.white);
        return Behaviour<T>(go, interact, 2.5f);
    }

    static void EventButton(string name, Transform parent, Vector3 pos, Vector3 facing, Vector2 size, Color col, string label, string interact, UdonSharpBehaviour target, string evt)
    {
        var b = GameButton<LodgeButton>(name, parent, pos, facing, size, col, label, interact);
        b.target = target;
        b.eventName = evt;
    }

    /// <summary>A black screen with text on it, facing out.</summary>
    static TextMeshPro Screen(Transform parent, string name, Vector3 at, Vector3 facing, float w, float h, string text, Color ink)
    {
        D.Box(at - facing * 0.01f, new Vector3(w, h, 0.03f), Hex("0c0f1a"), Quaternion.LookRotation(facing));
        return Text(name, parent, at + facing * 0.01f, facing, new Vector2(w * 0.92f, h * 0.88f), h * 0.45f, text, ink);
    }

    static void WalletScreen(Transform parent, Vector3 at, Vector3 facing, float w, float h)
    {
        walletScreens.Add(Screen(parent, "Your tickets", at, facing, w, h, "<b>Your tickets</b>\n0", Hex("ffd23f")));
    }

    // ------------------------------------------------------------------ the prize counter

    static void BuildPrizeCounter(Transform grp)
    {
        string[] names = { "Pine cone pin", "Glow bracelet", "Super bouncy ball", "Lantern keychain", "Moose plush", "Giant bear plush" };
        int[] costs = { 10, 25, 40, 75, 150, 400 };
        var items = new GameObject[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            float z = 2.55f + i * 0.98f;
            var b = GameButton<LodgePrize>("Redeem " + names[i], grp, new Vector3(-3.6f, L1 + 0.62f, z), Vector3.left, new Vector2(0.86f, 0.42f),
                                           Hex("5b3fa0"), "<b>" + names[i] + "</b>\n" + costs[i] + " tickets", "Trade " + costs[i] + " tickets for the " + names[i]);
            b.wallet = arcadeWallet;
            b.index = i;
            items[i] = PrizeItem(i, names[i], grp, new Vector3(-3.2f, L1 + 1.1f, z));
        }
        // the board over the counter
        D.Box(new Vector3(-1.66f, L1 + 2.2f, 5f), new Vector3(3.9f, 0.85f, 0.06f), Hex("0c0f1a"), Quaternion.LookRotation(Vector3.left));
        var board = Text("Prize board", grp, new Vector3(-1.7f, L1 + 2.2f, 5f), Vector3.left, new Vector2(3.7f, 0.8f), 0.12f, "<b>Prize Counter</b>   You have <color=#ffd23f><b>0</b></color> tickets\n<size=80%>" + PrizeList(names, costs) + "</size>", Color.white);
        arcadeWallet.prizeBoard = board;
        arcadeWallet.prizeNames = names;
        arcadeWallet.prizeCosts = costs;
        arcadeWallet.prizeItems = items;
        // start over (hands the prizes back and clears your tickets)
        EventButton("Start over", grp, new Vector3(-3.2f, L1 + 0.55f, 8.04f), Vector3.forward, new Vector2(0.45f, 0.2f), cRed, "Start over",
                    "Clear my tickets and prizes", arcadeWallet, "ResetWallet");
    }

    static string PrizeList(string[] names, int[] costs)
    {
        string list = "";
        for (int i = 0; i < names.Length; i++) list += names[i] + "  \u00b7  " + costs[i] + "\n";
        return list;
    }

    /// <summary>One prize: a small object you can pick up. It only exists for you, once you've traded for it.</summary>
    static GameObject PrizeItem(int i, string name, Transform grp, Vector3 at)
    {
        var m = new LodgeMesh();
        var mat = mLit;
        Vector3 size;
        switch (i)
        {
            case 0:   // pine cone pin
                m.Cone(Vector3.zero, 0.05f, 0.11f, Hex("7a4e2b"), 7);
                m.Cone(Vector3.up * 0.04f, 0.04f, 0.08f, Hex("8a5a33"), 7);
                size = new Vector3(0.1f, 0.12f, 0.1f);
                break;
            case 1:   // glow bracelet
                m.Lathe(Vector3.zero, new[] { 0.07f, 0.08f, 0.07f }, new[] { 0f, 0.012f, 0.024f }, Hex("9dff57"), 14, false);
                m.Lathe(Vector3.zero, new[] { 0.06f, 0.06f }, new[] { 0f, 0.024f }, Hex("9dff57"), 14, true);
                mat = mGlow;
                size = new Vector3(0.17f, 0.03f, 0.17f);
                break;
            case 2:   // bouncy ball
                m = Ball(0.045f, Hex("ff4fa8"));
                size = new Vector3(0.09f, 0.09f, 0.09f);
                break;
            case 3:   // lantern keychain
                m.Box(new Vector3(0, 0.05f, 0), new Vector3(0.07f, 0.09f, 0.07f), cBlack, Quaternion.identity, true, true);
                m.Box(new Vector3(0, 0.05f, 0), new Vector3(0.08f, 0.06f, 0.05f), Hex("ffd98a"), Quaternion.identity, true, true);
                m.Pyramid(new Vector3(0, 0.095f, 0), 0.07f, 0.07f, 0.03f, cBlack, 0.005f);
                m.Lathe(new Vector3(0, 0.13f, 0), new[] { 0.025f, 0.025f }, new[] { 0f, 0.008f }, cMetal, 10, false);
                size = new Vector3(0.08f, 0.15f, 0.08f);
                break;
            case 4:   // moose plush
                {
                    Color fur = Hex("6b4423");
                    m.Box(new Vector3(0, 0.12f, 0), new Vector3(0.14f, 0.12f, 0.24f), fur, Quaternion.identity, true, true);
                    foreach (var x in new[] { -0.05f, 0.05f })
                        foreach (var z in new[] { -0.08f, 0.08f })
                            m.Box(new Vector3(x, 0.03f, z), new Vector3(0.04f, 0.06f, 0.04f), fur, Quaternion.identity, true, true);
                    m.Box(new Vector3(0, 0.2f, 0.14f), new Vector3(0.1f, 0.1f, 0.12f), fur, Quaternion.identity, true, true);
                    m.Box(new Vector3(0, 0.18f, 0.21f), new Vector3(0.08f, 0.06f, 0.05f), Hex("4a2f1c"), Quaternion.identity, true, true);
                    foreach (var x in new[] { -1f, 1f })
                        m.Box(new Vector3(x * 0.1f, 0.27f, 0.13f), new Vector3(0.12f, 0.015f, 0.06f), cAntler, Quaternion.Euler(0, 0, x * 15f), true, true);
                    size = new Vector3(0.24f, 0.3f, 0.3f);
                }
                break;
            default:  // giant bear plush
                {
                    Color fur = Hex("c08a4a");
                    Blob(m, Vector3.zero, 0.2f, 0.36f, fur, 10);
                    Blob(m, new Vector3(0, 0.32f, 0), 0.14f, 0.24f, fur, 10);
                    foreach (var x in new[] { -0.1f, 0.1f }) Blob(m, new Vector3(x, 0.5f, 0), 0.05f, 0.07f, fur, 6);
                    Blob(m, new Vector3(0, 0.38f, 0.11f), 0.05f, 0.06f, Hex("efe2cf"), 6);
                    m.Box(new Vector3(0, 0.25f, 0.17f), new Vector3(0.18f, 0.04f, 0.04f), cRed, Quaternion.identity, true, true);
                    size = new Vector3(0.4f, 0.56f, 0.4f);
                }
                break;
        }
        var go = Part(name, grp, at, m, mat, "Prize" + i);
        var rb = go.AddComponent<Rigidbody>();
        rb.mass = 0.2f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        var bc = go.AddComponent<BoxCollider>();
        bc.size = size;
        bc.center = new Vector3(0, size.y * 0.5f, 0);
        var p = go.AddComponent<VRCPickup>();
        p.InteractionText = "Your " + name;
        p.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
        go.SetActive(false);   // shown by the wallet once it's yours; no object sync, so it's yours alone
        return go;
    }

    // ------------------------------------------------------------------ Hoop Shot

    static void BuildHoopShot(Transform grp)
    {
        Color net = Hex("3a3550");
        for (int l = 0; l < 2; l++)
        {
            float z0 = 7.4f + l * 1.2f, zc = z0 + 0.45f;
            var lane = Group("Hoop Shot " + (l + 1), grp);
            S.Box(new Vector3(-30.9f, L1, z0), new Vector3(-28.4f, L1 + 0.8f, z0 + 0.9f), Hex("5b3fa0"));
            // the ramp tilts down toward you so missed balls roll back
            S.Box(new Vector3(-29.65f, L1 + 0.92f, zc), new Vector3(2.5f, 0.06f, 0.9f), Hex("c98a4a"), Quaternion.Euler(0, 0, -5f));
            S.Box(new Vector3(-28.46f, L1 + 0.8f, z0), new Vector3(-28.38f, L1 + 1.02f, z0 + 0.9f), cBlack);
            // net sides and the backboard
            S.Box(new Vector3(-30.9f, L1 + 0.8f, z0 - 0.04f), new Vector3(-28.6f, L1 + 2.6f, z0), net);
            S.Box(new Vector3(-30.9f, L1 + 0.8f, z0 + 0.9f), new Vector3(-28.6f, L1 + 2.6f, z0 + 0.94f), net);
            S.Box(new Vector3(-30.98f, L1 + 0.8f, z0), new Vector3(-30.9f, L1 + 3.2f, z0 + 0.9f), cWhite);
            G.Box(new Vector3(-30.9f, L1 + 2.33f, zc - 0.2f), new Vector3(-30.885f, L1 + 2.7f, zc + 0.2f), Hex("ff4fa8"));
            // the rim, its bracket and the net
            Vector3 rim = new Vector3(-30.6f, L1 + 2.3f, zc);
            D.Lathe(rim, new[] { 0.19f, 0.19f }, new[] { 0f, 0.03f }, cOrange, 14, false);
            D.Lathe(rim, new[] { 0.18f, 0.18f }, new[] { 0f, 0.03f }, cOrange, 14, true);
            D.Box(new Vector3(-30.9f, L1 + 2.28f, zc - 0.03f), new Vector3(-30.78f, L1 + 2.33f, zc + 0.03f), cOrange);
            D.Lathe(rim + Vector3.down * 0.3f, new[] { 0.12f, 0.19f }, new[] { 0f, 0.3f }, cWhite, 10, false);
            D.Lathe(rim + Vector3.down * 0.3f, new[] { 0.11f, 0.18f }, new[] { 0f, 0.3f }, cWhite, 10, true);

            var hoopGo = new GameObject("Hoop");
            hoopGo.transform.SetParent(lane, false);
            hoopGo.transform.position = rim + Vector3.down * 0.12f;
            var trig = hoopGo.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.size = new Vector3(0.2f, 0.06f, 0.2f);
            var hoops = Behaviour<LodgeHoops>(hoopGo);
            hoops.wallet = arcadeWallet;
            hoops.screen = Screen(lane, "Score", new Vector3(-30.88f, L1 + 2.95f, zc), Vector3.right, 0.8f, 0.4f, "Press START, then shoot!", Hex("ffd23f"));
            var balls = new List<VRCObjectSync>();
            for (int b = 0; b < 3; b++)
            {
                var ball = Pickup("Basketball " + (l + 1) + "-" + (b + 1), lane, new Vector3(-28.75f, L1 + 1.0f, z0 + 0.2f + b * 0.25f), Ball(0.11f, cOrange), "Basketball", null, 0.5f, "Shoot!");
                ball.AddComponent<SphereCollider>().radius = 0.11f;
                balls.Add(ball.GetComponent<VRCObjectSync>());
            }
            hoops.balls = balls.ToArray();
            EventButton("Start", lane, new Vector3(-28.37f, L1 + 0.5f, zc), Vector3.right, new Vector2(0.5f, 0.25f), cGreen, "START", "Start a 30-second game", hoops, "StartGame");
        }
        WalletScreen(grp, new Vector3(-28.56f, L1 + 2.2f, 8.45f), Vector3.right, 0.26f, 0.4f);
        Sign(new Vector3(-30.85f, L1 + 3.6f, 8.45f), Vector3.right, 2.3f, 0.6f, "Hoop Shot", "30 seconds: baskets are 2 points, 3 in the last 10. Every 2 points is a ticket.", Hex("5b3fa0"), Color.white);
    }

    // ------------------------------------------------------------------ Northern Lights

    static void BuildLightWheel(Transform grp)
    {
        var g = Group("Northern Lights", grp);
        float cx = -24.5f, zf = 10.55f;
        Vector3 c = new Vector3(cx, L1 + 1.95f, zf);
        S.Box(new Vector3(cx - 1.1f, L1, zf), new Vector3(cx + 1.1f, L1 + 3.4f, zf + 0.2f), Hex("1a2440"));
        int[] values = { 100, 2, 4, 2, 8, 2, 4, 2, 15, 2, 4, 2, 25, 2, 4, 2, 8, 2, 4, 2 };
        var lamps = new GameObject[values.Length];
        var face = Quaternion.LookRotation(Vector3.back);
        var gold = new LodgeMesh();
        gold.Box(Vector3.zero, new Vector3(0.16f, 0.16f, 0.03f), Hex("ffd23f"), Quaternion.identity, true, true);
        var red = new LodgeMesh();
        red.Box(Vector3.zero, new Vector3(0.22f, 0.22f, 0.03f), Hex("ff3b3b"), Quaternion.identity, true, true);
        for (int i = 0; i < values.Length; i++)
        {
            float a = (90f - i * 360f / values.Length) * Mathf.Deg2Rad;
            Vector3 dir = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0);
            Vector3 p = c + dir * 0.85f;
            bool jackpot = values[i] >= 100;
            D.Box(new Vector3(p.x, p.y, zf - 0.01f), new Vector3(jackpot ? 0.24f : 0.18f, jackpot ? 0.24f : 0.18f, 0.02f), jackpot ? Hex("5a1414") : Hex("4a4020"), face);
            lamps[i] = Part("Lamp " + (i + 1), g, new Vector3(p.x, p.y, zf - 0.03f), jackpot ? red : gold, mGlow, jackpot ? "WheelLampRed" : "WheelLampGold");
            lamps[i].SetActive(false);
            Vector3 lp = c + dir * 0.58f;
            Text("Value", g, new Vector3(lp.x, lp.y, zf - 0.02f), Vector3.back, new Vector2(0.28f, 0.16f), 0.11f, values[i].ToString(), jackpot ? Hex("ff6a6a") : Color.white);
        }
        Text("Title", g, c + new Vector3(0, 0.08f, -0.02f), Vector3.back, new Vector2(0.8f, 0.3f), 0.12f, "<b>NORTHERN\nLIGHTS</b>", Hex("9dff57"));
        Text("How", g, c + new Vector3(0, -0.22f, -0.02f), Vector3.back, new Vector2(0.8f, 0.2f), 0.05f, "Stop the light, win what it shows", Color.white);
        var wheel = Behaviour<LodgeLightWheel>(g.gameObject);
        wheel.wallet = arcadeWallet;
        wheel.lamps = lamps;
        wheel.values = values;
        wheel.screen = Screen(g, "Message", new Vector3(cx + 0.25f, L1 + 3.05f, zf - 0.02f), Vector3.back, 1.5f, 0.45f, "Press the big button to start the lights.", Hex("ffd23f"));
        WalletScreen(g, new Vector3(cx - 0.8f, L1 + 3.05f, zf - 0.02f), Vector3.back, 0.45f, 0.45f);
        // the console and its big button
        S.Box(new Vector3(cx - 0.6f, L1, zf - 0.65f), new Vector3(cx + 0.6f, L1 + 0.95f, zf), Hex("2a3a9a"));
        EventButton("Button", g, new Vector3(cx, L1 + 0.6f, zf - 0.67f), Vector3.back, new Vector2(0.55f, 0.32f), cRed, "<b>PRESS</b>", "Start / stop the light", wheel, "Press");
    }

    // ------------------------------------------------------------------ Critter Bop

    static void BuildCritterBop(Transform grp)
    {
        var g = Group("Critter Bop", grp);
        float x0 = -21f, x1 = -19.4f, z0 = 9.4f, z1 = 10.6f, top = L1 + 0.85f;
        S.Box(new Vector3(x0, L1, z0), new Vector3(x1, top, z1), Hex("2f8f45"));
        S.Box(new Vector3(x0, top, z1 - 0.1f), new Vector3(x1, L1 + 2.4f, z1), Hex("1f5538"));
        var body = new LodgeMesh();
        Color fur = Hex("9b6a3e");
        body.Lathe(Vector3.zero, new[] { 0.1f, 0.115f, 0.105f, 0.07f, 0.01f }, new[] { 0f, 0.08f, 0.17f, 0.24f, 0.27f }, fur, 10, false);
        body.Box(new Vector3(0, 0.12f, -0.1f), new Vector3(0.12f, 0.1f, 0.04f), Hex("efe2cf"), Quaternion.identity, true, true);
        foreach (var x in new[] { -0.04f, 0.04f })
        {
            body.Box(new Vector3(x, 0.2f, -0.085f), new Vector3(0.025f, 0.03f, 0.02f), cBlack, Quaternion.identity, true, true);
            body.Box(new Vector3(x * 1.6f, 0.26f, 0f), new Vector3(0.04f, 0.04f, 0.02f), fur, Quaternion.identity, true, true);
        }
        body.Box(new Vector3(0, 0.16f, -0.11f), new Vector3(0.025f, 0.02f, 0.02f), cBlack, Quaternion.identity, true, true);
        // a stripe down the back
        body.Box(new Vector3(0, 0.15f, 0.1f), new Vector3(0.03f, 0.2f, 0.02f), Hex("3d2616"), Quaternion.identity, true, true);

        var critters = new Transform[6];
        var game = Behaviour<LodgeCritters>(g.gameObject);
        for (int i = 0; i < 6; i++)
        {
            float hx = x0 + 0.3f + (i % 3) * 0.5f, hz = z0 + 0.32f + (i / 3) * 0.48f;
            D.Lathe(new Vector3(hx, top, hz), new[] { 0.15f, 0.15f }, new[] { 0f, 0.01f }, cBlack, 12, false);
            D.Disc(new Vector3(hx, top + 0.011f, hz), 0.14f, Hex("101010"), 12);
            var go = Part("Critter " + (i + 1), g, new Vector3(hx, top - 0.33f, hz), body, mLit, "Critter");
            var bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(0.24f, 0.27f, 0.24f);
            bc.center = new Vector3(0, 0.135f, 0);
            var c = Behaviour<LodgeCritter>(go, "Bop!", 2.5f);
            c.game = game;
            c.index = i;
            critters[i] = go.transform;
        }
        game.wallet = arcadeWallet;
        game.critters = critters;
        game.rise = 0.3f;
        Text("Title", g, new Vector3((x0 + x1) * 0.5f, L1 + 2.2f, z1 - 0.12f), Vector3.back, new Vector2(1.4f, 0.3f), 0.18f, "<b>Critter Bop</b>", Hex("f3d9a6"));
        game.screen = Screen(g, "Score", new Vector3((x0 + x1) * 0.5f, L1 + 1.6f, z1 - 0.12f), Vector3.back, 1.3f, 0.6f, "Press START, then bop the critters!", Hex("ffd23f"));
        WalletScreen(g, new Vector3((x0 + x1) * 0.5f, L1 + 1.08f, z1 - 0.12f), Vector3.back, 0.9f, 0.3f);
        EventButton("Start", g, new Vector3((x0 + x1) * 0.5f, L1 + 0.6f, z0 - 0.02f), Vector3.back, new Vector2(0.5f, 0.25f), cGreen, "START", "Start a 30-second game", game, "StartGame");
    }

    // ------------------------------------------------------------------ claw machines

    static void BuildClaw(Transform grp, float x0, int n)
    {
        var g = Group("Claw machine " + (n + 1), grp);
        float z0 = 8.6f, z1 = 9.7f, floor = L1 + 0.905f, topY = L1 + 1.45f;
        Color body = n == 0 ? cRed : cBlue;
        S.Box(new Vector3(x0, L1, z0), new Vector3(x0 + 1.2f, L1 + 0.9f, z1), body);
        S.Box(new Vector3(x0, L1 + 2.0f, z0), new Vector3(x0 + 1.2f, L1 + 2.35f, z1), cYellow);
        G.Box(new Vector3(x0 + 0.08f, L1 + 1.97f, z0 + 0.08f), new Vector3(x0 + 1.12f, L1 + 2.0f, z1 - 0.08f), Hex("fff6dc"));
        foreach (var x in new[] { x0 + 0.03f, x0 + 1.17f })
            foreach (var z in new[] { z0 + 0.03f, z1 - 0.03f })
                S.Box(new Vector3(x - 0.03f, L1 + 0.9f, z - 0.03f), new Vector3(x + 0.03f, L1 + 2.0f, z + 0.03f), cMetal);
        S.Box(new Vector3(x0, L1 + 0.9f, z1 - 0.05f), new Vector3(x0 + 1.2f, L1 + 2.0f, z1), Hex("1a1d2b"));
        // invisible glass on the open sides, so reaching hands don't knock things about
        var glass = new GameObject("Glass");
        glass.transform.SetParent(g, false);
        glass.transform.position = new Vector3(x0 + 0.6f, L1 + 1.45f, (z0 + z1) * 0.5f);
        Vector3[] centres = { new Vector3(0, 0, -0.53f), new Vector3(-0.59f, 0, 0), new Vector3(0.59f, 0, 0) };
        Vector3[] sizes = { new Vector3(1.2f, 1.1f, 0.02f), new Vector3(0.02f, 1.1f, 1.1f), new Vector3(0.02f, 1.1f, 1.1f) };
        for (int k = 0; k < 3; k++)
        {
            var bc = glass.AddComponent<BoxCollider>();
            bc.center = centres[k];
            bc.size = sizes[k];
        }
        D.Floor(x0 + 0.05f, z0 + 0.05f, x0 + 1.15f, z1 - 0.05f, floor, Hex("2a2a40"));
        // the prize chute in the front-left corner
        D.Floor(x0 + 0.08f, z0 + 0.06f, x0 + 0.38f, z0 + 0.36f, floor + 0.003f, cBlack);
        D.Box(new Vector3(x0 + 0.38f, floor, z0 + 0.05f), new Vector3(x0 + 0.4f, floor + 0.2f, z0 + 0.38f), Hex("dff4ff"));
        D.Box(new Vector3(x0 + 0.06f, floor, z0 + 0.36f), new Vector3(x0 + 0.4f, floor + 0.2f, z0 + 0.38f), Hex("dff4ff"));

        // the claw: hub, cable and three prongs
        var cm = new LodgeMesh();
        cm.Cylinder(new Vector3(0, -0.03f, 0), 0.05f, 0.06f, cMetal, 8, true);
        cm.Pipe(new Vector3(0, 0.03f, 0), new Vector3(0, 0.92f, 0), 0.008f, cBlack, 4);
        for (int k = 0; k < 3; k++)
        {
            float a = k * Mathf.PI * 2f / 3f;
            Vector3 d = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a));
            cm.Beam(d * 0.04f + Vector3.down * 0.02f, d * 0.09f + Vector3.down * 0.09f, 0.015f, cMetal);
            cm.Beam(d * 0.09f + Vector3.down * 0.09f, d * 0.06f + Vector3.down * 0.15f, 0.015f, cMetal);
        }
        Vector3 chute = new Vector3(x0 + 0.23f, topY, z0 + 0.21f);
        var claw = Part("Claw", g, chute, cm, mLit, "Claw");

        // prizes: little plush critters in six colours
        Color[] cols = { Hex("f6b7c9"), cYellow, Hex("9dff57"), cOrange, Hex("37c8ff"), cWhite };
        int[] worth = { 5, 5, 10, 10, 20, 30 };
        var prizes = new Transform[6];
        for (int k = 0; k < 6; k++)
        {
            var pm = new LodgeMesh();
            Blob(pm, Vector3.zero, 0.075f, 0.14f, cols[k], 8);
            foreach (var x in new[] { -0.04f, 0.04f }) pm.Box(new Vector3(x, 0.13f, 0), new Vector3(0.035f, 0.04f, 0.02f), cols[k], Quaternion.identity, true, true);
            pm.Box(new Vector3(0, 0.09f, -0.07f), new Vector3(0.06f, 0.015f, 0.01f), cBlack, Quaternion.identity, true, true);
            var p = Part("Prize " + (k + 1), g, new Vector3(x0 + 0.55f + (k % 3) * 0.22f, floor, z0 + 0.42f + (k / 3) * 0.3f), pm, mLit, "ClawPrize" + k);
            prizes[k] = p.transform;
        }

        var ctl = Behaviour<LodgeClaw>(g.gameObject);
        ctl.wallet = arcadeWallet;
        ctl.claw = claw.transform;
        ctl.prizes = prizes;
        ctl.prizeTickets = worth;
        ctl.chute = chute;
        ctl.minX = x0 + 0.2f; ctl.maxX = x0 + 1.0f;
        ctl.minZ = z0 + 0.2f; ctl.maxZ = z1 - 0.2f;
        ctl.topY = topY;
        ctl.grabY = floor + 0.22f;
        ctl.screen = Screen(g, "Message", new Vector3(x0 + 0.6f, L1 + 2.18f, z0 - 0.02f), Vector3.back, 1.1f, 0.3f, "Move the claw, then DROP.", Hex("ffd23f"));

        // controls on the front
        string[] labels = { "Left", "Far", "Near", "Right", "DROP" };
        string[] events = { "Left", "Back", "Front", "Right", "Drop" };
        string[] tips = { "Claw left", "Claw back", "Claw forward", "Claw right", "Drop the claw" };
        for (int k = 0; k < 5; k++)
            EventButton(labels[k], g, new Vector3(x0 + 0.15f + k * 0.22f, L1 + 0.72f, z0 - 0.03f), Vector3.back, new Vector2(k == 4 ? 0.2f : 0.17f, 0.15f),
                        k == 4 ? cRed : Hex("37c8ff"), labels[k], tips[k], ctl, events[k]);
    }
}
