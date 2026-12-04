// Builds Rattlebone Manor with FirCheckBuilder.BuildMansion (inside the simulator), then plays it: walks in the front
// door, visits every room, presses every host and gag, finds every secret room, climbs every flight of stairs, and
// checks the culler and the directories. Run: bash tools/sim/run_mansion.sh
using System;
using System.Collections.Generic;
using System.Linq;
using UdonSharp;
using UnityEngine;

public static class SimMansion {
  static int pass, fail;
  static void Check(bool ok, string what) { if (ok) pass++; else fail++; Console.WriteLine((ok ? "  PASS  " : "  FAIL  ") + what); }
  static List<T> All<T>(Sim.Client c) where T : Component { var r = new List<T>(); foreach (var g in c.objects) if (!g.destroyed) foreach (var k in g.comps) if (k is T) r.Add((T)k); return r; }
  static string Plain(string s) { return System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]+>", "").Replace("\n", " | "); }
  static Transform Root(Sim.Client c) { var t = All<FirTeleport>(c).First().transform; while (t.parent != null) t = t.parent; return t; }

  static bool Blocked(Sim.Client c, Vector3[] route, out string what) {
    what = ""; Sim.Current = c; Physics.SyncTransforms();
    try {
      for (int i = 0; i + 1 < route.Length; i++)
        foreach (float h in new[] { 0.4f, 1.2f, 1.75f }) {
          var d = route[i + 1] - route[i]; RaycastHit hit;
          if (Physics.Raycast(route[i] + new Vector3(0, h, 0), d.normalized, out hit, d.magnitude, 1, QueryTriggerInteraction.Ignore)) { what = hit.collider.name + " at " + hit.point; return true; }
        }
      return false;
    } finally { Sim.Current = null; }
  }

  /// <summary>Is there something to stand on under every point of the route (within 0.35 m), every 0.25 m along it?</summary>
  static bool Floored(Sim.Client c, Vector3[] route, out string where) {
    where = ""; Sim.Current = c; Physics.SyncTransforms();
    try {
      for (int i = 0; i + 1 < route.Length; i++) {
        var d = route[i + 1] - route[i]; int n = Mathf.Max(1, Mathf.CeilToInt(d.magnitude / 0.25f));
        for (int k = 0; k <= n; k++) {
          var p = route[i] + d * (k / (float)n); RaycastHit hit;
          if (!Physics.Raycast(p + new Vector3(0, 0.6f, 0), Vector3.down, out hit, 0.95f, 1, QueryTriggerInteraction.Ignore)) { where = "nothing underfoot at " + p; return false; }
        }
      }
      return true;
    } finally { Sim.Current = null; }
  }

  static Vector3 W(Transform frame, float x, float z) { return frame.TransformPoint(new Vector3(x, 0, z)); }

  public static int Main(string[] args) {
    Sim.SceneBuilder = c => { if (!FirCheckBuilder.BuildMansion(true)) Sim.Fail("BuildMansion returned false"); return null; };
    var A = Sim.Join("Alice", new Vector3(-2f, 0.05f, -44f));
    var B = Sim.Join("Bob", new Vector3(-1f, 0.05f, -44f));
    var cuA = All<FirCuller>(A).FirstOrDefault(); var cuB = All<FirCuller>(B).FirstOrDefault();
    var root = Root(A);
    if (cuB != null) cuB.enabled = false;   // Bob presses everything everywhere: keep the whole house awake for him
    Console.WriteLine("\n== Building");
    foreach (var l in Sim.BuildLog.Where(l => l.Contains("Rattlebone Manor") || l.Contains("problem"))) Console.WriteLine("  log: " + l);
    Check(!Sim.BuildLog.Any(l => l.Contains("problem")), "the build reports no problems");
    Check(Sim.BuildLog.Any(l => l.Contains("4 buildings, 25 floors, 308 rooms and 261 secret rooms; 1707 skeletons (at least three in every room) and 1138 gags")), "4 buildings, 25 floors, 308 rooms, 261 secret rooms, 1707 skeletons, 1138 gags");

    Console.WriteLine("\n== No trees");
    var banned = new HashSet<string> { "Check_Wall", "Check_Wall2", "Check_WallGreen", "Check_WallDark", "Check_Needles", "Check_ScareGreen", "Check_Hedge", "Check_WindowSnow", "Check_Trunk", "Check_PixelPine" };
    var bad = root.GetComponentsInChildren<MeshRenderer>(true).Where(r => r.sharedMaterial != null && banned.Contains(r.sharedMaterial.name)).Select(r => r.name + ":" + r.sharedMaterial.name).Distinct().ToList();
    Check(bad.Count == 0, "nothing uses the tree wallpaper, the needles, the hedge or the trunk materials" + (bad.Count > 0 ? " | " + string.Join(", ", bad.Take(8)) : ""));
    var treeNames = root.GetComponentsInChildren<Transform>(true).Where(t => System.Text.RegularExpressions.Regex.IsMatch(t.name, @"\b(Tree|Trunk|Leaves|Fir|Pine|Needles)\b")).Select(t => t.name).Distinct().ToList();
    Check(treeNames.Count == 0, "nothing in the world is called a tree, a trunk, leaves, a fir or a pine" + (treeNames.Count > 0 ? " | " + string.Join(", ", treeNames.Take(8)) : ""));
    Check(!All<FirHunt>(A).Any() && !All<FirStalker>(A).Any(), "no hunting tree, no stalker: it isn't the horror game");

    Console.WriteLine("\n== The way in");
    if (cuA != null) cuA.enabled = true;
    Sim.Run(0.5f);
    var tally = All<FirSecretTally>(A).Single(); var tallyB = All<FirSecretTally>(B).Single();
    Check(Plain(tally.board.text).Contains("0 of 261"), "the foyer's board: \"" + Plain(tally.board.text) + "\"");
    var foyer = root.GetComponentsInChildren<Transform>(true).First(t => t.name == "THE FOYER" && t.Find("Contents") != null);
    var spawn = A.player.pos;
    var door = W(foyer, 0, 4.6f); var inFoyer = W(foyer, 0, 0f); var corridor = W(foyer, 0, -5.5f);
    string what, where;
    var walkIn = new[] { spawn, new Vector3(door.x, 0.05f, -38.5f), new Vector3(door.x, 0.05f, -20f), door, inFoyer, corridor };
    Check(!Blocked(A, walkIn, out what), "from the lawn, through the gate, up the path, in the front door, through the foyer to the corridor" + (what != "" ? " | " + what : ""));
    Check(Floored(A, walkIn, out where), "...with ground underfoot all the way" + (where != "" ? " | " + where : ""));
    Check(Blocked(A, new[] { new Vector3(door.x + 8f, 0.05f, -39f), new Vector3(door.x + 8f, 0.05f, -36f) }, out what), "the fence keeps you to the gate (" + what + ")");

    Console.WriteLine("\n== Every room, from its floor's corridor");
    var frames = root.GetComponentsInChildren<Transform>(true).Where(t => t.Find("Contents") != null && t.Find("Floor") != null).ToList();
    int reach = 0, rooms = 0; var notReached = new List<string>();
    foreach (var f in frames) {
      bool secretRoom = f.GetComponentsInChildren<TMPro.TextMeshPro>(true).Any(t => t.name == "Plaque text");
      if (secretRoom) continue;
      rooms++;
      var route = new[] { new Vector3(W(f, 0, -6f).x, f.position.y + 0.05f, W(f, 0, -6f).z), W(f, 0, -4.5f) + new Vector3(0, 0.05f, 0), W(f, 0, 0f) + new Vector3(0, 0.05f, 0) };
      if (!Blocked(A, route, out what) && Floored(A, route, out where)) reach++; else notReached.Add(f.name + " (" + what + where + ")");
    }
    Check(rooms == 308 && reach == rooms, reach + " of " + rooms + " rooms walk in from the corridor" + (notReached.Count > 0 ? " | " + string.Join(", ", notReached.Take(5)) : ""));

    {
      var allFrames = root.GetComponentsInChildren<Transform>(true).Where(t => t.Find("Contents") != null && t.Find("Floor") != null).ToList();
      var few = allFrames.Where(f => f.Find("Contents").GetComponentsInChildren<FirRainbowSkeleton>(true).Length < 3).Select(f => f.name).ToList();
      Check(allFrames.Count == 569 && few.Count == 0, "all " + allFrames.Count + " rooms have at least three skeletons" + (few.Count > 0 ? " | not: " + string.Join(", ", few.Take(5)) : ""));
      var blocked = new List<string>();
      foreach (var f in allFrames) {
        bool sec = f.GetComponentsInChildren<TMPro.TextMeshPro>(true).Any(t => t.name == "Plaque text");
        if (sec) continue;
        // the two new skeletons stand clear of the way from the door to the middle of the room
        var route = new[] { W(f, 0, -4.5f) + new Vector3(0, 0.05f, 0), W(f, 0, 0f) + new Vector3(0, 0.05f, 0) };
        if (Blocked(A, route, out what)) blocked.Add(f.name + ": " + what);
      }
      Check(blocked.Count == 0, "...and none of them stands in the way in" + (blocked.Count > 0 ? " | " + string.Join(", ", blocked.Take(4)) : ""));
    }

    Console.WriteLine("\n== The stairs, in every building");
    var buildings = new List<Transform>();
    for (int i = 0; i < root.childCount; i++) if (root.GetChild(i).Find("Stair tower") != null) buildings.Add(root.GetChild(i));
    Check(buildings.Count == 4, buildings.Count + " buildings: the house and three wings");
    int flights = 0, flightsOk = 0; var flightBad = new List<string>();
    foreach (var bd in buildings) {
      float oz = bd.position.z;
      var landings = bd.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith(" landing") && t.Find("Arrive") != null).OrderBy(t => t.position.y).ToList();
      for (int l = 0; l + 1 < landings.Count; l++) {
        float y = landings[l].position.y, y2 = landings[l + 1].position.y;
        // up: from the corridor's end, onto the flight, up to the next floor's platform, back along its walkway, into its corridor
        var up = new List<Vector3> { new Vector3(24f, y + 0.05f, oz), new Vector3(29.5f, y + 0.05f, oz + 2.6f) };
        for (int st = 0; st <= 10; st++) up.Add(new Vector3(30.5f + st, y + (y2 - y) * st / 10f + 0.02f, oz + 2.6f));
        up.Add(new Vector3(41.8f, y2 + 0.05f, oz + 2.6f)); up.Add(new Vector3(41.8f, y2 + 0.05f, oz - 1.6f)); up.Add(new Vector3(29.5f, y2 + 0.05f, oz - 1.6f)); up.Add(new Vector3(24f, y2 + 0.05f, oz));
        var ua = up.ToArray(); flights++;
        if (!Blocked(A, ua, out what) && Floored(A, ua, out where)) flightsOk++; else flightBad.Add(bd.name + " " + landings[l].name + ": " + what + where);
      }
      var topY = landings.Last().position.y;
      if (Floored(A, new[] { new Vector3(31f, topY + 0.05f, oz + 2.6f), new Vector3(31.2f, topY + 0.05f, oz + 2.6f) }, out where) || !Blocked(A, new[] { new Vector3(29.5f, topY + 0.05f, oz + 2.6f), new Vector3(31.5f, topY + 0.05f, oz + 2.6f) }, out what))
        flightBad.Add(bd.name + ": no rail at the top");
    }
    Check(flights == 21 && flightsOk == flights && flightBad.Count == 0, flightsOk + " of " + flights + " flights of stairs climb cleanly, and every top landing has a rail" + (flightBad.Count > 0 ? " | " + string.Join(", ", flightBad.Take(4)) : ""));

    Console.WriteLine("\n== The garden path, out of the house to every wing");
    int pathsOk = 0;
    float px = buildings.Min(bd => bd.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Floor garden door").Select(t => t.position.x).DefaultIfEmpty(0f).First()) - 6f;
    var houseDoor = buildings[0].GetComponentsInChildren<Transform>(true).First(t => t.name == "Floor garden door").position;
    foreach (var bd in buildings.Skip(1)) {
      var wingDoor = bd.GetComponentsInChildren<Transform>(true).First(t => t.name == "Floor garden door").position;
      var path = new[] { new Vector3(houseDoor.x + 2.5f, 0.05f, 0), new Vector3(px, 0.05f, 0), new Vector3(px, 0.05f, wingDoor.z), new Vector3(wingDoor.x + 2.5f, 0.05f, wingDoor.z) };
      if (!Blocked(A, path, out what) && Floored(A, path, out where)) pathsOk++; else Console.WriteLine("  path to " + bd.name + ": " + what + where);
    }
    Check(pathsOk == 3, "out of the house's garden door, along the path and in through each wing's garden door (" + pathsOk + " of 3)");

    Console.WriteLine("\n== Every host and every gag talks");
    // everybody at once (pressing them one by one takes too long with 569 of them): press, listen, then let them finish
    var hosts = All<FirRainbowSkeleton>(B);
    Sim.Events.Clear();
    foreach (var h in hosts) Sim.Press(B, h);
    Sim.Run(0.8f);
    var heard = new HashSet<string>(Sim.Events.Where(e => e.Contains("sound:")));
    int hostOk = 0; var hostBad = new List<string>();
    foreach (var h in hosts) {
      bool spoke = h.voice != null && h.voice.clip != null && heard.Any(e => e.Contains(h.voice.clip.name));
      bool cap = !string.IsNullOrEmpty(h.caption) && h.caption.Length > 10;
      if (spoke && cap) hostOk++; else hostBad.Add(h.name + (spoke ? "" : " (silent)") + (cap ? "" : " (no caption)"));
    }
    Sim.Run(8f);
    Check(hosts.Count == 1707 && hostOk == hosts.Count, hostOk + " of " + hosts.Count + " skeletons speak their line, with a caption" + (hostBad.Count > 0 ? " | " + string.Join(", ", hostBad.Take(6)) : ""));
    var gf = typeof(FirGag).GetField("running", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    var gags = All<FirGag>(B);
    var home0 = gags.ToDictionary(g => g, g => g.target.localPosition); var rot0 = gags.ToDictionary(g => g, g => g.target.localRotation); var sc0 = gags.ToDictionary(g => g, g => g.target.localScale);
    var moved = gags.ToDictionary(g => g, g => 0f); var bubbled = gags.ToDictionary(g => g, g => false);
    Sim.Events.Clear();
    foreach (var gag in gags) Sim.Press(B, gag);
    for (int f = 0; f < 40; f++) {
      Sim.Step();
      foreach (var gag in gags) {
        moved[gag] = Mathf.Max(moved[gag], Vector3.Distance(home0[gag], gag.target.localPosition) * 100f + Quaternion.Angle(rot0[gag], gag.target.localRotation) + Mathf.Abs(gag.target.localScale.x - sc0[gag].x) * 100f);
        if (gag.bubble != null && gag.bubble.gameObject.activeSelf && gag.bubble.text == gag.line) bubbled[gag] = true;
      }
    }
    heard = new HashSet<string>(Sim.Events.Where(e => e.Contains("sound:")));
    Sim.Run(20f);
    int gagOk = 0; var gagBad = new List<string>();
    foreach (var gag in gags) {
      bool spoke = gag.voice != null && gag.voice.clip != null && heard.Any(e => e.Contains(gag.voice.clip.name));
      bool reset = !(bool)gf.GetValue(gag) && Vector3.Distance(home0[gag], gag.target.localPosition) < 0.001f;
      if (spoke && bubbled[gag] && moved[gag] > 1f && reset && gag.line.Length > 10) gagOk++; else gagBad.Add(gag.name + (spoke ? "" : " (silent)") + (bubbled[gag] ? "" : " (no bubble)") + (moved[gag] > 1f ? "" : " (didn't move)") + (reset ? "" : " (didn't reset)"));
    }
    Check(gags.Count == 1138 && gagOk == gags.Count, gagOk + " of " + gags.Count + " gags move, speak, show their line and reset" + (gagBad.Count > 0 ? " | " + string.Join(", ", gagBad.Take(6)) : ""));

    Console.WriteLine("\n== The secret rooms");
    if (cuA != null) { cuA.enabled = false; foreach (var pt in cuA.parts) if (pt != null) pt.SetActive(true); }   // wake the whole house for Alice
    var secrets = All<FirSecret>(A); var secretsB = All<FirSecret>(B);
    var locksA = All<FirCodeLock>(A); var locksB = All<FirCodeLock>(B);
    Check(secrets.Count + locksA.Count == 261, secrets.Count + " puzzle doors and " + locksA.Count + " keypad doors: 261 secret rooms");
    // a route from the room, through each door, into its secret room: shut first; then open them all (the secret-secret room's last)
    Func<Transform, Vector3[]> Into = dr => { var r = new[] { dr.TransformPoint(new Vector3(0, 0, -1.2f)), dr.TransformPoint(new Vector3(0, 0, 0.8f)), dr.TransformPoint(new Vector3(0, 0, 2.4f)) }; for (int k = 0; k < r.Length; k++) r[k].y = dr.position.y + 0.05f; return r; };
    int shut = 0, opened = 0, bobShut = 0; var secretBad = new List<string>();
    var routes = secrets.ToDictionary(fs => fs, fs => Into(fs.door));   // worked out while the doors are still shut
    foreach (var fs in secrets) if (Blocked(A, routes[fs], out what)) shut++; else secretBad.Add(fs.door.name + " isn't shut");
    // pressing a puzzle door's opener does nothing: only its puzzle opens it
    foreach (var fs in secrets.Where(x => !x.pressable)) Sim.Press(A, fs);
    Sim.Run(0.5f);
    Check(secrets.Count(x => !x.pressable) == secrets.Count && secrets.All(x => !x.IsOpen()), "every secret door is a puzzle now: pressing at it does nothing (" + secrets.Count + " doors)");
    var puzzles = All<FirPuzzleLock>(A); var puzzlesB = All<FirPuzzleLock>(B);
    var hb = All<FirHuntButton>(A);
    Func<FirPuzzleLock, int, FirHuntButton> In = (pl, v) => hb.First(x => x.action == 80 && x.value == v && x.hunt != null && x.hunt.program == pl);
    var kinds = puzzles.Select(p => p.transform.GetComponentsInChildren<Transform>(true).Select(t => t.name).FirstOrDefault(n => n.StartsWith("Candle ") || n.StartsWith("Book ") || n.StartsWith("Bust ") || n.StartsWith("Lever ") || n == "Wind the clock" || n.StartsWith("Chime ") || n.StartsWith("Hidden switch") || n == "Missing skull") ?? "?")
                       .Select(n => n.Split(' ')[0]).GroupBy(n => n).ToDictionary(g => g.Key, g => g.Count());
    Console.WriteLine("  puzzles: " + string.Join(", ", kinds.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value)));
    Check(kinds.Count >= 8, kinds.Count + " different kinds of puzzle (plus the coloured-digit keypads)");
    int wrongOk = 0, wrongN = 0;
    foreach (var pl in puzzles.Where(p => p.mode == 0 || (p.mode == 1 && p.solution.Contains(0))))
    {
        wrongN++;
        int good = pl.mode == 0 ? pl.solution[0] : Array.IndexOf(pl.solution, 1);
        int wrongIn = pl.mode == 0 ? Enumerable.Range(0, pl.visuals.Length).First(v => pl.solution.Length < 2 || v != pl.solution[1]) : Array.IndexOf(pl.solution, 0);
        Sim.Press(A, In(pl, good)); Sim.Step(); Sim.Press(A, In(pl, wrongIn)); Sim.Step();
        if (!pl.IsSolved()) wrongOk++;
    }
    Check(wrongOk == wrongN, "a wrong candle, chime or book starts the puzzle again (" + wrongOk + " of " + wrongN + ")");
    foreach (var pl in puzzles)
    {
        if (pl.mode == 0) foreach (int v in pl.solution) { Sim.Press(A, In(pl, v)); Sim.Step(); }
        else if (pl.mode == 1) for (int v = 0; v < pl.solution.Length; v++) { if (pl.solution[v] == 1) { Sim.Press(A, In(pl, v)); Sim.Step(); } }
        else if (pl.mode == 2) for (int v = 0; v < pl.solution.Length; v++) { int n = (pl.solution[v] - pl.StateOf(v) + pl.states) % pl.states; for (int k = 0; k < n; k++) { Sim.Press(A, In(pl, v)); Sim.Step(); } }
        else { pl.item.position = pl.itemSpot.position; Sim.Run(0.4f); }
    }
    Sim.Run(0.5f);
    Check(puzzles.All(p => p.IsSolved()) && puzzlesB.All(p => !p.IsSolved()), "Alice solves all " + puzzles.Count + " puzzles (Bob hasn't solved any)" + (puzzles.Any(p => !p.IsSolved()) ? " | unsolved: " + string.Join(", ", puzzles.Where(p => !p.IsSolved()).Take(4).Select(p => p.name)) : ""));
    var portrait = root.GetComponentsInChildren<TMPro.TextMeshPro>(true).First(t => t.name == "Plate");
    string founder = new string(Plain(portrait.text).Where(char.IsDigit).ToArray());
    int locksOk = 0, digitsOk = 0;
    for (int i = 0; i < locksA.Count; i++) {
      var l = locksA[i];
      Func<int, FirHuntButton> K = v => hb.First(b => b.action == 61 && b.value == v && b.hunt != null && b.hunt.program == l);
      bool vault = l.transform.name == "Vault keypad";
      string code = founder;
      if (!vault)
      {
        // read the four coloured plates hidden in the same room, in the clue's colour order
        var room = l.transform.parent;
        var digits = room.GetComponentsInChildren<TMPro.TextMeshPro>(true).Where(t => t.name == "Digit").ToList();
        code = string.Join("", new[] { "red", "blue", "green", "gold" }.Select(cn => Plain(digits.First(d => d.transform.parent.name == "Hidden digit " + cn).text)));
        if (code == l.code) digitsOk++;
      }
      foreach (int d in new[] { 9, 9, 9, 9, 11 }) { Sim.Press(A, K(d)); Sim.Step(); }
      bool wrongShut = !l.IsOpen() || code == "9999";
      foreach (char ch in code) { Sim.Press(A, K(ch - '0')); Sim.Step(); }
      Sim.Press(A, K(11)); Sim.Step();
      if (wrongShut && l.IsOpen() && !l.door.activeSelf && locksB[i].door.activeSelf) locksOk++;
    }
    Check(locksOk == locksA.Count && digitsOk == locksA.Count - 1, "every keypad opens on its code (" + locksOk + " of " + locksA.Count + "): the founder's year for the Bone Vault, the four hidden coloured digits for the rest (" + digitsOk + " read from their rooms)");
    Sim.Run(2.2f);
    foreach (var fs in secrets) {
      if (fs.IsOpen() && !Blocked(A, routes[fs], out what) && Floored(A, routes[fs], out where)) opened++; else secretBad.Add(fs.door.name + ": " + what + where);
      if (!secretsB.First(x => x.door.name == fs.door.name).IsOpen()) bobShut++;
    }
    Check(shut == secrets.Count && opened == secrets.Count && bobShut == secrets.Count, "every secret door was shut, and opens once its puzzle is solved (" + opened + " of " + secrets.Count + "); Bob's stay shut" + (secretBad.Count > 0 ? " | " + string.Join(", ", secretBad.Take(5)) : ""));

    Check(tally.Count() == 261 && Plain(tally.board.text).Contains("261 of 261") && tallyB.Count() == 0, "the foyer board: \"" + Plain(tally.board.text) + "\" (Bob's still says 0)");
    frames = root.GetComponentsInChildren<Transform>(true).Where(t => t.Find("Contents") != null && t.Find("Floor") != null).ToList();
    var secretFrames = frames.Where(f => f.GetComponentsInChildren<TMPro.TextMeshPro>(true).Any(t => t.name == "Plaque text")).ToList();
    Check(secretFrames.Count == 261, secretFrames.Count + " secret rooms, each with its own host and plaque");

    Console.WriteLine("\n== Moving about");
    Check(All<FirMovement>(A).Count == 1 && A.player.runSpeed == 7f && A.player.walkSpeed == 3f && A.player.jumpImpulse == 4f && B.player.runSpeed == 7f && B.player.jumpImpulse == 4f,
          "everyone runs faster (run " + A.player.runSpeed + " m/s, walk " + A.player.walkSpeed + ", was 4 and 2) and can jump (impulse " + A.player.jumpImpulse + ")");

    Console.WriteLine("\n== The games");
    {
      var ballGames = All<FirBallGame>(A); var whacks = All<FirWhack>(A); var simons = All<FirSimon>(A); var shells = All<FirShells>(A); var lavas = All<FirLava>(A);
      var reacts = All<FirReaction>(A); var pairs = All<FirPairs>(A); var stacks = All<FirStack>(A); var lights = All<FirLightsOut>(A); var codes = All<FirCodeBreaker>(A);
      int total = ballGames.Count + whacks.Count + simons.Count + shells.Count + lavas.Count + reacts.Count + pairs.Count + stacks.Count + lights.Count + codes.Count;
      var normal = frames.Where(f => !f.GetComponentsInChildren<TMPro.TextMeshPro>(true).Any(t => t.name == "Plaque text") && f.name != "THE FOYER").ToList();
      var noGame = normal.Where(f => f.Find("Game") == null).Select(f => f.name).ToList();
      Check(total == 307 && noGame.Count == 0, "every room but the foyer has a game: " + total + " games (" + ballGames.Count(g => g.mode == 0) + " bowling, " + ballGames.Count(g => g.mode == 1) + " toss/goal, " + whacks.Count(w => w.style == 0) + " whack-a-mole, " + whacks.Count(w => w.style == 1) + " shooting gallery, " + simons.Count + " copy the tune, " + shells.Count + " shell game, " + lavas.Count + " floor is lava, " + pairs.Count + " pairs, " + stacks.Count + " tower, " + reacts.Count + " quick draw, " + lights.Count + " lights out, " + codes.Count + " code breaker)" + (noGame.Count > 0 ? " | none in: " + string.Join(", ", noGame.Take(4)) : ""));
      // one of a kind: every game's rules (what the builder made, read back off the scripts) and name are different
      var sigs = new List<string>();
      foreach (var x in ballGames) sigs.Add(x.mode + "b|" + x.pins.Length + "|" + string.Join(",", x.pins.Select(q => (q.localPosition - x.pins[0].localPosition).ToString()).ToArray()) + "|" + x.balls.Length + "|" + (x.goals == null ? 0 : x.goals.Length) + "|" + x.goalSize + "|" + (x.movers == null ? 0 : x.movers.Length) + "|" + (x.goal != null ? x.goal.localPosition.y.ToString("0.00") : "") + "|" + string.Join(",", x.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Free throw line" || t.name == "Penalty spot" || t.name == "Throw line" || t.name == "Hole" || t.name == "Backstop").Select(t => t.name + "@" + t.localPosition.z.ToString("0.0") + "/" + Mathf.Abs(t.localPosition.x - x.transform.InverseTransformPoint(x.balls[0].position).x).ToString("0.0") + (t.localPosition.x > x.transform.InverseTransformPoint(x.balls[0].position).x + 0.05f ? "R" : t.localPosition.x < x.transform.InverseTransformPoint(x.balls[0].position).x - 0.05f ? "L" : "")).OrderBy(q => q).ToArray()) + "|" + string.Join(",", x.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Bumper" || t.name == "Slalom post" || t.name == "Wall" || t.name == "Ramp" || t.name == "Windmill block" || t.name == "Bump" || t.name == "Stool" || t.name == "Pole").Select(t => t.name).OrderBy(q => q).ToArray()));
      foreach (var x in whacks) sigs.Add("w" + x.style + "|" + x.moles.Length + "|" + x.upMin + "|" + x.slideSpeed + "|" + x.roundTime + "|" + string.Join(",", x.points.Select(q => q.ToString()).ToArray()));
      foreach (var x in simons) sigs.Add("s|" + x.pads.Length + "|" + x.startLength + "|" + x.stepTime + "|" + x.reverse);
      foreach (var x in shells) sigs.Add("c|" + x.cups.Length + "|" + x.swaps + "|" + x.swapTime);
      foreach (var x in lavas) sigs.Add("l|" + x.transform.parent.GetComponentsInChildren<Transform>(true).Count(t => t.name.EndsWith("Stone") || t.name == "Moving stone") + "|" + string.Join(",", x.transform.parent.GetComponentsInChildren<Transform>(true).Where(t => t.name == "Stone").Select(t => t.localPosition.x.ToString("0.00") + "/" + t.localScale.y.ToString("0.00")).ToArray()) + "|" + x.movers.Length + "|" + x.timeLimit);
      foreach (var x in pairs) sigs.Add("p|" + x.covers.Length + "|" + x.flipBack + "|" + (x.turnLimit > 0) + "|" + x.peek);
      foreach (var x in stacks) sigs.Add("t|" + x.blocks.Length + "|" + x.blocks[0].GetComponent<BoxCollider>().size + "|" + x.target + "|" + x.zoneRadius);
      foreach (var x in reacts) sigs.Add("r|" + x.greens.Length + "|" + x.rounds + "|" + x.waitMin + "|" + (x.yellow != null));
      foreach (var x in lights) sigs.Add("o|" + x.size + "|" + x.pattern + "|" + x.wrap + "|" + x.scramble);
      foreach (var x in codes) sigs.Add("k|" + x.slots + "|" + x.colours + "|" + x.guesses + "|" + x.repeats);
      var dupSig = sigs.GroupBy(q => q).Where(q => q.Count() > 1).Select(q => q.Key).ToList();
      var names = normal.Select(f => f.Find("Game")).Where(t => t != null).Select(t => t.GetComponentsInChildren<TMPro.TextMeshPro>(true).First(x => x.transform.parent.name == "Rules").text.Split('\n')[0]).ToList();
      var dupName = names.GroupBy(q => q).Where(q => q.Count() > 1).Select(q => q.Key).ToList();
      Check(sigs.Count == 307 && dupSig.Count == 0 && dupName.Count == 0 && names.Count == 307, "no two rooms play the same game: " + sigs.Distinct().Count() + " different rule sets and " + names.Distinct().Count() + " different names, each with its rules on a plaque" + (dupSig.Count > 0 ? " | same rules: " + string.Join(" / ", dupSig.Take(3)) : "") + (dupName.Count > 0 ? " | same name: " + string.Join(", ", dupName.Take(3)) : ""));
      Console.WriteLine("  for example: " + string.Join(" | ", normal.Take(4).Select(f => f.name + ": " + f.Find("Game").GetComponentsInChildren<TMPro.TextMeshPro>(true).First(x => x.transform.parent.name == "Rules").text.Replace("\n", " ").Replace("<b>", "").Replace("</b>", "").Replace("<size=80%>", "").Replace("</size>", "")).ToArray()));
      var synced = root.GetComponentsInChildren<VRC.SDK3.Components.VRCObjectSync>(true).Length;
      Check(synced > 0 && synced <= 40, "only the five shared physics games are synced (" + synced + " synced objects); the rest are each player's own");
      var gameKinds = new[] { ballGames.Count(g => g.mode == 0), ballGames.Count(g => g.mode == 1), whacks.Count(w => w.style == 0), whacks.Count(w => w.style == 1), simons.Count, shells.Count, lavas.Count, pairs.Count, stacks.Count, reacts.Count, lights.Count, codes.Count };
      Check(gameKinds.Min() >= 8, "the kinds are spread out: at least " + gameKinds.Min() + " of each");
      Func<UdonSharp.UdonSharpBehaviour, int, int, FirHuntButton> Btn = (gm, act, v) => hb.First(b => b.action == act && b.value == v && b.hunt != null && b.hunt.program == gm);
      // bowling: knock pins over, the board counts them; reset stands them up
      int bowlOk = 0;
      var bowls = ballGames.Where(g => g.mode == 0).ToList();
      foreach (var bowl in bowls) for (int i = 0; i < Math.Min(3, bowl.pins.Length); i++) bowl.pins[i].rotation = Quaternion.Euler(90f, 0, 0);
      Sim.Run(0.6f);
      var knocked = bowls.ToDictionary(g => g, g => g.Score());
      foreach (var bowl in bowls) Sim.Press(A, Btn(bowl, 90, 0));
      Sim.Run(0.6f);
      foreach (var bowl in bowls) if (knocked[bowl] == 3 && bowl.PinsDown() == 0) bowlOk++;
      Check(bowlOk == bowls.Count, "bowling (" + string.Join("/", bowls.Select(b => b.pins.Length).Distinct().OrderBy(n => n).Select(n => n.ToString()).ToArray()) + " pins): knock three over and the board counts 3; reset stands them all up (" + bowlOk + ")");
      // the goal games: a ball in the goal scores (the far targets more), and the button sends it home
      int goalsOk = 0;
      var goalGames = ballGames.Where(g => g.mode == 1).ToList();
      var homes = goalGames.ToDictionary(g => g, g => g.balls[0].position);
      foreach (var g in goalGames) g.balls[0].position = g.goals[g.goals.Length - 1].position;
      Sim.Run(0.5f);
      var scored = goalGames.ToDictionary(g => g, g => g.Score() == g.goals.Length);
      foreach (var g in goalGames) Sim.Press(A, Btn(g, 90, 0));
      Sim.Run(1.6f);
      foreach (var g in goalGames) if (scored[g] && Vector3.Distance(g.balls[0].position, homes[g]) < 0.01f) goalsOk++; else Console.WriteLine("  " + g.title + ": score " + g.Score());
      var movingGoals = goalGames.Where(g => g.movers.Length > 0).ToList();
      var m0 = movingGoals.ToDictionary(g => g, g => g.movers[0].position); var mMax = movingGoals.ToDictionary(g => g, g => 0f);
      for (int f = 0; f < 25; f++) { Sim.Run(0.1f); foreach (var g in movingGoals) mMax[g] = Mathf.Max(mMax[g], Vector3.Distance(g.movers[0].position, m0[g])); }
      Check(goalsOk == goalGames.Count && movingGoals.All(g => mMax[g] > 0.1f), "toss, hoops, penalties and golf: in the goal scores (the furthest target is worth most), the button brings it home, and " + movingGoals.Count + " have a moving target or a goalkeeper (" + goalsOk + " of " + goalGames.Count + ")");
      // whack-a-mole and the shooting gallery, all at once (short rounds): hit the good ones; one bomb costs 2
      foreach (var w in whacks) { w.roundTime = 12f; Sim.Press(A, Btn(w, 70, 0)); }
      var hits = whacks.ToDictionary(w => w, w => 0);
      for (int f = 0; f < 300 && whacks.Any(w => hits[w] < 3); f++) { Sim.Step(); foreach (var w in whacks) if (hits[w] < 3) for (int i = 0; i < w.moles.Length; i++) if (w.IsUp(i) && w.PointsOf(i) > 0) { Sim.Press(A, Btn(w, 71, i)); hits[w] += w.PointsOf(i) > 1 ? 3 : 1; break; } }
      var whackScored = whacks.ToDictionary(w => w, w => w.Score() >= 3);
      var bombers = whacks.Where(w => w.points.Any(q => q < 0)).ToList();
      var before = bombers.ToDictionary(w => w, w => w.Score());
      for (int f = 0; f < 200 && bombers.Any(w => before[w] == w.Score()); f++) { Sim.Step(); foreach (var w in bombers) if (before[w] == w.Score()) for (int i = 0; i < w.moles.Length; i++) if (w.IsUp(i) && w.PointsOf(i) < 0) { Sim.Press(A, Btn(w, 71, i)); break; } }
      int bombOk = bombers.Count(w => w.Score() == before[w] - 2);
      Sim.Run(12.5f);
      int whackOk = whacks.Count(w => whackScored[w] && !w.Playing());
      Check(whackOk == whacks.Count && bombOk == bombers.Count, "whack-a-mole and the shooting galleries: things pop up or slide by, hitting scores, the round ends; " + bombers.Count + " have bombs or skeletons that cost 2 (" + whackOk + " of " + whacks.Count + ", " + bombOk + " bombs)");
      // copy the tune, all at once: two rounds right (backwards where it says so), then a wrong note
      foreach (var sm in simons) Sim.Press(A, Btn(sm, 73, 0));
      for (int round = 0; round < 2; round++)
      {
        for (int f = 0; f < 600 && simons.Any(sm => !sm.YourTurn()); f++) Sim.Step();
        foreach (var sm in simons) { int len = sm.Length(); for (int i = 0; i < len; i++) Sim.Press(A, Btn(sm, 72, sm.Expected(i))); }
        Sim.Step();
      }
      for (int f = 0; f < 600 && simons.Any(sm => !sm.YourTurn()); f++) Sim.Step();
      var grew = simons.ToDictionary(sm => sm, sm => sm.Length() == sm.startLength + 2);
      foreach (var sm in simons) Sim.Press(A, Btn(sm, 72, (sm.Expected(0) + 1) % sm.pads.Length));
      Sim.Step();
      int simonOk = simons.Count(sm => grew[sm] && !sm.Playing());
      Check(simonOk == simons.Count, "copy the tune (3 to 6 pads, " + simons.Count(sm => sm.reverse) + " backwards): play it back right and it grows a note each time; a wrong note ends it (" + simonOk + " of " + simons.Count + ")");
      // the shell games
      foreach (var sh in shells) Sim.Press(A, Btn(sh, 75, 0));
      for (int f = 0; f < 3000 && shells.Any(sh => !sh.Guessing()); f++) Sim.Step();
      foreach (var sh in shells) Sim.Press(A, Btn(sh, 74, sh.BallCup()));
      Sim.Run(0.3f);
      Check(shells.All(sh => sh.Streak() == 1), "the shell games (3 to 6 cups): the cups shuffle, and picking the right one wins (" + shells.Count(sh => sh.Streak() == 1) + " of " + shells.Count + ")");
      // the floor is lava (and soup, and sharks...): some against the clock
      int lavaOk = 0;
      foreach (var lv in lavas)
      {
        A.player.pos = lv.start.position + new Vector3(0, 0, 2f);
        Sim.Current = A; lv.OnPlayerTriggerEnter(A.player); Sim.Current = null;
        bool sent = Vector3.Distance(A.player.pos, lv.start.position) < 0.3f;
        if (lv.timeLimit > 0f) Sim.Press(A, Btn(lv, 83, 0));
        Sim.Press(A, Btn(lv, 76, 0));
        if (sent && lv.Falls() == 1 && lv.Finishes() == 1 && (lv.timeLimit == 0f || lv.Wins() == 1)) lavaOk++;
      }
      var movingLava = lavas.Where(l => l.movers.Length > 0).ToList();
      var l0 = movingLava.ToDictionary(l => l, l => l.movers[0].position); var lMax = movingLava.ToDictionary(l => l, l => 0f);
      for (int f = 0; f < 25; f++) { Sim.Run(0.1f); foreach (var l in movingLava) lMax[l] = Mathf.Max(lMax[l], Vector3.Distance(l.movers[0].position, l0[l])); }
      Check(lavaOk == lavas.Count && movingLava.All(l => lMax[l] > 0.1f), "the floor is lava: touch it and you're back at the start; the bell counts your finish (" + lavas.Count(l => l.timeLimit > 0f) + " against the clock, " + movingLava.Count + " with moving stones) (" + lavaOk + " of " + lavas.Count + ")");
      // pairs: turn over the matching pairs
      Sim.Run(3f);   // (the peeks)
      foreach (var pg in pairs)
      {
        var bySym = Enumerable.Range(0, pg.covers.Length).GroupBy(i => pg.SymbolAt(i)).ToList();
        Sim.Press(A, Btn(pg, 79, bySym[0].First())); Sim.Press(A, Btn(pg, 79, bySym[1].First()));   // a miss first
      }
      Sim.Run(1.6f);
      foreach (var pg in pairs) foreach (var grp in Enumerable.Range(0, pg.covers.Length).GroupBy(i => pg.SymbolAt(i))) foreach (int i in grp) Sim.Press(A, Btn(pg, 79, i));
      Sim.Step();
      Check(pairs.All(pg => pg.Done()), "pairs (6 to 16 tiles): a miss turns back over; matching every pair finishes (" + pairs.Count(pg => pg.Done()) + " of " + pairs.Count + ")");
      // the towers: stack three blocks, the board measures it; the ones with a line: stack them all to reach it; put them back
      foreach (var st in stacks) for (int i = 0; i < 3; i++) st.blocks[i].position = st.transform.position + new Vector3(0, st.blockHalf + i * st.blockHalf * 2f, 0);
      Sim.Run(0.8f);
      var tall = stacks.ToDictionary(st => st, st => st.Height());
      foreach (var st in stacks.Where(q => q.target > 0f)) for (int i = 0; i < st.blocks.Length; i++) st.blocks[i].position = st.transform.position + new Vector3(0, st.blockHalf + i * st.blockHalf * 2f, 0);
      Sim.Run(0.8f);
      int reachedOk = stacks.Count(st => st.target > 0f && st.Reached() == 1);
      foreach (var st in stacks) Sim.Press(A, Btn(st, 82, 0));
      Sim.Run(0.8f);
      Check(stacks.All(st => Mathf.Abs(tall[st] - st.blockHalf * 6f) < 0.02f && st.Height() < 0.01f) && reachedOk == stacks.Count(st => st.target > 0f), "the towers: three blocks measure three blocks high; " + reachedOk + " with a gold line to reach; PUT BACK returns them (" + stacks.Count + ")");
      // quick draw: too soon, then a proper go (every round, on the lamp that goes green)
      foreach (var rc in reacts) { Sim.Press(A, Btn(rc, 77, 0)); Sim.Press(A, Btn(rc, 77, 0)); Sim.Press(A, Btn(rc, 77, 0)); }
      for (int f = 0; f < 4000 && reacts.Any(rc => rc.LastMs() == 0); f++)
      {
        Sim.Step();
        foreach (var rc in reacts) if (rc.IsGo()) { Sim.Step(); Sim.Press(A, Btn(rc, 77, rc.Target())); }
      }
      Check(reacts.All(rc => rc.TooSoon() == 1 && rc.LastMs() > 0), "quick draw (1 to 3 lamps, up to 5 rounds): pressing before green is too soon; pressing the green one's button times you (" + reacts.Count(rc => rc.LastMs() > 0) + " of " + reacts.Count + ")");
      // lights out: undo the scramble
      foreach (var lo in lights) { Sim.Press(A, Btn(lo, 87, 0)); int on0 = Enumerable.Range(0, lo.Cells()).Count(i => lo.IsOn(i)); for (int k = 0; k < lo.scramble; k++) Sim.Press(A, Btn(lo, 86, lo.ScrambleCell(k))); }
      Check(lights.All(lo => lo.Solved()) && lights.Count > 0, "lights out (3x3 to 5x5, plus, X and row-and-column): pressing the right lamps turns them all off (" + lights.Count(lo => lo.Solved()) + " of " + lights.Count + ")");
      // code breaker: one wrong guess, then the code
      foreach (var cb in codes)
      {
        Sim.Press(A, Btn(cb, 84, 0));   // (peg 1 to colour 1: right only if the code says so)
        Sim.Press(A, Btn(cb, 85, 0));
        for (int s = 0; s < cb.slots; s++) { int want = cb.CodeAt(s); for (int t = 0; t < 8 && cb.SlotColour(s) != want; t++) Sim.Press(A, Btn(cb, 84, s)); }
        Sim.Press(A, Btn(cb, 85, 0));
      }
      Check(codes.All(cb => cb.Won() && cb.Tries() <= 2) && codes.Count > 0, "code breaker (3 to 5 pegs, 3 to 7 colours): set the pegs to the code and TRY IT cracks it (" + codes.Count(cb => cb.Won()) + " of " + codes.Count + ")");
    }

    Console.WriteLine("\n== The directories and the culler");
    if (cuA != null) { for (int i = 0; i < cuA.parts.Length; i++) if (cuA.parts[i] != null) cuA.parts[i].SetActive(cuA.IsAwake(cuA.partArea[i])); cuA.enabled = true; }   // back to how the culler left them
    A.player.pos = spawn; Sim.Run(0.5f);
    var dirs = All<FirTeleport>(A).Where(t => t.transform.parent != null && t.transform.parent.name.StartsWith("Directory")).ToList();
    Check(dirs.Count == 271, dirs.Count + " directory buttons (on all 25 landings and in the foyer)");
    foreach (var name in new[] { "THE ATTIC", "THE BASEMENT", "UPSTAIRS", "THE GROUND FLOOR", "THE TRIBUTE WING", "THE FAR WING", "THE EAST WING", "THE FRONT LAWN" }) {
      var t = dirs.First(d => d.name == name && Vector3.Distance(d.transform.position, A.player.pos) < 200f);
      Sim.Press(A, t); Sim.Run(0.6f);
      Check(Vector3.Distance(A.player.pos, t.destination.position) < 0.3f, "the directory sends Alice to " + name);
    }
    // every sound is 3D, with VRChat's spatial audio keeping its own range
    {
      var srcs = root.GetComponentsInChildren<AudioSource>(true);
      int flat = srcs.Count(q => q.spatialBlend < 0.99f), noSpat = srcs.Count(q => !q.spatialize), noSas = 0, badRange = 0;
      foreach (var q in srcs)
      {
        var sas = q.gameObject.GetComponent<VRC.SDK3.Components.VRCSpatialAudioSource>();
        if (sas == null || !sas.EnableSpatialization) noSas++;
        else if (!sas.UseAudioSourceVolumeCurve || Mathf.Abs(sas.Far - q.maxDistance) > 0.01f || sas.Gain != 0f) badRange++;
      }
      Check(srcs.Length > 3000 && flat == 0 && noSpat == 0 && noSas == 0 && badRange == 0, "every sound is spatial: all " + srcs.Length + " sources are 3D, have Spatialize ticked, and VRChat spatial audio keeping their own range (" + flat + " flat, " + noSpat + " not spatialized, " + noSas + " without it, " + badRange + " off)");
      // a teleport's whoosh plays where you land, so you still hear it
      var tp = All<FirTeleport>(A).First(t => t.name.StartsWith("Back to the stairs"));
      Sim.Press(A, tp);
      Check(Vector3.Distance(tp.sfx.transform.position, tp.destination.position) < 2f, "the teleport whoosh is 3D and plays where you land");
      A.player.pos = spawn; Sim.Run(0.3f);
    }

    // the button at the end of every corridor takes you back to its start, by the stairs
    var backs = All<FirTeleport>(A).Where(t => t.name.StartsWith("Back to the stairs")).ToList();
    int backOk = 0;
    foreach (var t in backs)
    {
      A.player.pos = t.transform.position + new Vector3(1.2f, -1.3f, 0);
      Sim.Press(A, t); Sim.Run(0.6f);
      bool sameFloor = Mathf.Abs(t.destination.position.y - (t.transform.position.y - 1.35f)) < 0.3f;
      bool farEnd = t.destination.position.x - t.transform.position.x > 20f;
      if (Vector3.Distance(A.player.pos, t.destination.position) < 0.3f && sameFloor && farEnd) backOk++;
    }
    Check(backs.Count == 25 && backOk == backs.Count, "every corridor (" + backs.Count + ") has a button at its far end that takes you back to its start by the stairs, on the same floor (" + backOk + " work)");
    A.player.pos = spawn; Sim.Run(0.5f);
    if (cuA != null) {
      int areas = cuA.ax0.Length;
      Func<int> Awake = () => { int n = 0; for (int a = 0; a < areas; a++) if (cuA.IsAwake(a)) n++; return n; };
      Func<Vector3, int> AreaOf = p => { for (int a = 0; a < areas; a++) if (p.x > cuA.ax0[a] + 3f && p.x < cuA.ax1[a] - 3f && p.y > cuA.ay0[a] && p.y < cuA.ay1[a] && p.z > cuA.az0[a] + 2.5f && p.z < cuA.az1[a] - 0.6f) return a; return -1; };
      var dAttic = dirs.First(d => d.name == "THE ATTIC"); Sim.Press(A, dAttic); Sim.Run(2f);
      int onLanding = Awake();
      Check(areas == 569 && onLanding <= 4, "each of the " + areas + " rooms sleeps on its own: on the attic landing only " + onLanding + " are awake");
      var lib = frames.First(f => f.name == "THE LIBRARY");
      A.player.pos = lib.position + new Vector3(0, 0.05f, 0); Sim.Run(1f);
      int inLib = Awake(), libArea = AreaOf(lib.position + new Vector3(0, 0.5f, 0));
      Check(libArea >= 0 && cuA.IsAwake(libArea) && inLib <= 3, "standing in the library, it's awake, and only " + inLib + " rooms are");
      var corridorSpot = lib.TransformPoint(new Vector3(0, 0, -7f)); corridorSpot.y = lib.position.y + 0.05f;
      A.player.pos = corridorSpot; Sim.Run(1f);
      int across = AreaOf(lib.TransformPoint(new Vector3(0, 0.5f, -14f)));
      Check(cuA.IsAwake(libArea) && (across < 0 || cuA.IsAwake(across)) && Awake() <= 6, "in the corridor outside, the rooms either side are awake (" + Awake() + " in all)");
      var awakeScripts = All<UdonSharpBehaviour>(A).Count(b => b.gameObject.activeInHierarchy && b.enabled && b.GetType().GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly) != null);
      Console.WriteLine("  per-frame scripts awake there: " + awakeScripts);
    }
    int scripts = root.GetComponentsInChildren<UdonSharpBehaviour>(true).Count(b => b.GetType().GetMethod("Update", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly) != null);
    int verts = 0, meshes = 0; foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true)) if (mf.sharedMesh != null) { verts += mf.sharedMesh.vertexCount; meshes++; }
    Console.WriteLine("  stats: " + meshes + " meshes, " + verts + " vertices, " + scripts + " per-frame scripts");

    Console.WriteLine("\n" + pass + " passed, " + fail + " failed, " + Sim.Failures.Count + " runtime problems");
    foreach (var f in Sim.Failures.Take(10)) Console.WriteLine("  problem: " + f);
    return fail == 0 && Sim.Failures.Count == 0 ? 0 : 1;
  }
}
