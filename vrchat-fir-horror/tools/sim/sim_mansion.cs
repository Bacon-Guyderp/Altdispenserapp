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
    Check(Sim.BuildLog.Any(l => l.Contains("4 floors, 56 rooms and 9 secret rooms; 65 skeleton hosts and 130 gags")), "4 floors, 56 rooms, 9 secret rooms, 65 hosts, 130 gags");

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
    Check(Plain(tally.board.text).Contains("0 of 9"), "the foyer's board: \"" + Plain(tally.board.text) + "\"");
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
    Check(rooms == 56 && reach == rooms, reach + " of " + rooms + " rooms walk in from the corridor" + (notReached.Count > 0 ? " | " + string.Join(", ", notReached.Take(5)) : ""));

    Console.WriteLine("\n== The stairs");
    var landings = root.GetComponentsInChildren<Transform>(true).Where(t => t.name.EndsWith(" landing") && t.Find("Arrive") != null).OrderBy(t => t.position.y).ToList();
    Check(landings.Count == 4, "a landing on each of the 4 floors");
    for (int l = 0; l + 1 < landings.Count; l++) {
      float y = landings[l].position.y, y2 = landings[l + 1].position.y;
      // up: from the corridor's end, onto the flight, up to the next floor's platform, back along its walkway, into its corridor
      var up = new List<Vector3> { new Vector3(24f, y + 0.05f, 0), new Vector3(29.5f, y + 0.05f, 2.6f) };
      for (int s = 0; s <= 10; s++) up.Add(new Vector3(30.5f + s, y + (y2 - y) * s / 10f + 0.02f, 2.6f));
      up.Add(new Vector3(41.8f, y2 + 0.05f, 2.6f)); up.Add(new Vector3(41.8f, y2 + 0.05f, -1.6f)); up.Add(new Vector3(29.5f, y2 + 0.05f, -1.6f)); up.Add(new Vector3(24f, y2 + 0.05f, 0));
      var ua = up.ToArray();
      bool clear = !Blocked(A, ua, out what), floored = Floored(A, ua, out where);
      Check(clear && floored, "up the stairs from " + landings[l].name.Replace(" landing", "") + " to " + landings[l + 1].name.Replace(" landing", "") + (what != "" ? " | blocked: " + what : "") + (where != "" ? " | " + where : ""));
    }
    var topY = landings.Last().position.y;
    Check(!Floored(A, new[] { new Vector3(31f, topY + 0.05f, 2.6f), new Vector3(31.2f, topY + 0.05f, 2.6f) }, out where) && Blocked(A, new[] { new Vector3(29.5f, topY + 0.05f, 2.6f), new Vector3(31.5f, topY + 0.05f, 2.6f) }, out what), "at the top there's a rail between the landing and the stairwell (" + what + ")");

    Console.WriteLine("\n== Every host and every gag talks");
    int hostOk = 0; var hostBad = new List<string>();
    var hosts = All<FirRainbowSkeleton>(B);
    foreach (var h in hosts) {
      Sim.Events.Clear();
      Sim.Press(B, h); Sim.Run(0.8f);
      bool spoke = h.voice != null && h.voice.clip != null && Sim.Events.Any(e => e.Contains("sound:") && e.Contains(h.voice.clip.name));
      bool cap = !string.IsNullOrEmpty(h.caption) && h.caption.Length > 10;
      if (spoke && cap) hostOk++; else hostBad.Add(h.name + (spoke ? "" : " (silent)") + (cap ? "" : " (no caption)"));
      Sim.Run(4f);
    }
    Check(hosts.Count == 65 && hostOk == hosts.Count, hostOk + " of " + hosts.Count + " skeleton hosts speak their line, with a caption" + (hostBad.Count > 0 ? " | " + string.Join(", ", hostBad.Take(6)) : ""));
    var gf = typeof(FirGag).GetField("running", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    int gagOk = 0; var gagBad = new List<string>(); var gags = All<FirGag>(B);
    foreach (var gag in gags) {
      Sim.Events.Clear();
      var home0 = gag.target.localPosition; var rot0 = gag.target.localRotation; var sc0 = gag.target.localScale;
      Sim.Press(B, gag);
      float moved = 0f; bool bubbled = false;
      for (int f = 0; f < 40; f++) {
        Sim.Step();
        moved = Mathf.Max(moved, Vector3.Distance(home0, gag.target.localPosition) * 100f + Quaternion.Angle(rot0, gag.target.localRotation) + Mathf.Abs(gag.target.localScale.x - sc0.x) * 100f);
        if (gag.bubble != null && gag.bubble.gameObject.activeSelf && gag.bubble.text == gag.line) bubbled = true;
      }
      bool spoke = Sim.Events.Any(e => e.Contains("sound:") && gag.voice != null && gag.voice.clip != null && e.Contains(gag.voice.clip.name));
      Sim.Run(gag.inTime + gag.holdTime + gag.outTime + 0.5f);
      bool reset = !(bool)gf.GetValue(gag) && Vector3.Distance(home0, gag.target.localPosition) < 0.001f;
      if (spoke && bubbled && moved > 1f && reset && gag.line.Length > 10) gagOk++; else gagBad.Add(gag.name + (spoke ? "" : " (silent)") + (bubbled ? "" : " (no bubble)") + (moved > 1f ? "" : " (didn't move)") + (reset ? "" : " (didn't reset)"));
    }
    Check(gags.Count == 130 && gagOk == gags.Count, gagOk + " of " + gags.Count + " gags move, speak, show their line and reset" + (gagBad.Count > 0 ? " | " + string.Join(", ", gagBad.Take(6)) : ""));

    Console.WriteLine("\n== The secret rooms");
    if (cuA != null) cuA.enabled = false;
    var secrets = All<FirSecret>(A); var secretsB = All<FirSecret>(B);
    Check(secrets.Count == 8, secrets.Count + " secret doors with a giveaway prop (and one keypad)");
    // the super secret is last: it's behind a secret room
    foreach (var fs in secrets.OrderBy(s => s.door.name.Contains("SECRET SECRET") ? 1 : 0)) {
      var dr = fs.door; var host = dr.parent;   // the room the door is in
      string target = dr.name.Replace("Secret door to ", "");
      // a route from the room, through the door, into the secret room
      var into = new[] { dr.TransformPoint(new Vector3(0, 0, -1.2f)), dr.TransformPoint(new Vector3(0, 0, 0.8f)), dr.TransformPoint(new Vector3(0, 0, 2.4f)) };
      for (int k = 0; k < into.Length; k++) into[k].y = dr.position.y + 0.05f;
      bool shut = Blocked(A, into, out what);
      int before = tally.Count();
      Sim.Press(A, fs); Sim.Run(2.2f);
      bool open = !Blocked(A, into, out what) && Floored(A, into, out where);
      bool bobShut = !secretsB.First(s => s.door.name == dr.name).IsOpen();
      Check(shut && fs.IsOpen() && open && tally.Count() == before + 1 && bobShut,
            target + ": shut until Alice presses " + fs.name.ToLower() + ", then it opens (for her; Bob's is still shut)" + (what != "" ? " | " + what : "") + (where != "" ? " | " + where : ""));
    }
    var lockA = All<FirCodeLock>(A).Single(); var lockB = All<FirCodeLock>(B).Single();
    var portrait = root.GetComponentsInChildren<TMPro.TextMeshPro>(true).First(t => t.name == "Plate");
    Func<Sim.Client, int, FirHuntButton> K = (c, v) => { var l = All<FirCodeLock>(c)[0]; return All<FirHuntButton>(c).First(b => b.action == 61 && b.value == v && b.hunt != null && b.hunt.program == l); };
    foreach (int d in new[] { 1, 2, 3, 4, 11 }) { Sim.Press(A, K(A, d)); Sim.Step(); }
    Check(!lockA.IsOpen(), "the vault: a wrong code does nothing");
    string code = new string(Plain(portrait.text).Where(char.IsDigit).ToArray());
    foreach (char ch in code) { Sim.Press(A, K(A, ch - '0')); Sim.Step(); }
    Sim.Press(A, K(A, 11)); Sim.Run(0.3f);
    Check(lockA.IsOpen() && !lockA.door.activeSelf && lockB.door.activeSelf, "the year on the founder's portrait (" + code + ") opens the Bone Vault, for Alice only");
    Check(tally.Count() == 9 && Plain(tally.board.text).Contains("9 of 9") && tallyB.Count() == 0, "the foyer board: \"" + Plain(tally.board.text) + "\" (Bob's still says 0)");
    var secretFrames = frames.Where(f => f.GetComponentsInChildren<TMPro.TextMeshPro>(true).Any(t => t.name == "Plaque text")).ToList();
    Check(secretFrames.Count == 9, secretFrames.Count + " secret rooms, each with its own host and plaque");

    Console.WriteLine("\n== The directories and the culler");
    if (cuA != null) cuA.enabled = true;
    A.player.pos = spawn; Sim.Run(0.5f);
    var dirs = All<FirTeleport>(A).Where(t => t.transform.parent != null && t.transform.parent.name.StartsWith("Directory")).ToList();
    Check(dirs.Count == 25, dirs.Count + " directory buttons (5 places, on 4 landings and in the foyer)");
    foreach (var name in new[] { "THE ATTIC", "THE BASEMENT", "UPSTAIRS", "THE GROUND FLOOR", "THE FRONT LAWN" }) {
      var t = dirs.First(d => d.name == name);
      Sim.Press(A, t); Sim.Run(0.6f);
      Check(Vector3.Distance(A.player.pos, t.destination.position) < 0.3f, "the directory sends Alice to " + name);
    }
    if (cuA != null) {
      var dAttic = dirs.First(d => d.name == "THE ATTIC"); Sim.Press(A, dAttic); Sim.Run(0.8f);
      int awake = 0; for (int a = 0; a < 8; a++) if (cuA.IsAwake(a)) awake++;
      Check(cuA.IsAwake(7) && !cuA.IsAwake(0) && !cuA.IsAwake(2) && awake <= 2, "on the attic landing only the attic's east half is awake (" + awake + " of 8 half-floors)");
      A.player.pos = new Vector3(-20f, 10.05f, 0); Sim.Run(1.5f);
      Check(cuA.IsAwake(6) && !cuA.IsAwake(7), "walking west along the attic corridor wakes the west half, and the east half sleeps");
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
