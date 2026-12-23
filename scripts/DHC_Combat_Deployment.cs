/*
 * DHC Combat Deployment v0.13  (DHC = Drone Host Controller family)
 * Formerly "Combat Drone Deployment System" v0.7-v0.12.
 *
 * Based on "Combat Drone Deployment Script" v0.4 by Come and See
 * Original: https://steamcommunity.com/sharedfiles/filedetails/?id=3255835980
 *
 * Changelog
 *   v0.13 - Renamed DHC Combat Deployment. Blocks set BY NAME (ActionRelay=, AIBlock=<name>,
 *           the name fields below) are now only accepted from this ship. Before, a docked drone's
 *           block with the same name (e.g. its own "Action Relay") could be picked instead.
 *           Antenna is now required (stops without one). All settings moved to PB Custom Data in the
 *           DHC style ("DHC Key=value"); a v0.11/v0.12 [DroneDeploy] section is converted once.
 *   v0.12 - Custom Data AIBlock also accepts a block NAME (quotes optional); type is detected.
 *           Custom Data ActionRelay= sets the relay by name. Missing-block errors now say if a
 *           matching block exists on a connected grid (e.g. docked drone) and that it's ignored.
 *   v0.11 - PB Custom Data picks the AI block (Auto / Offensive / Defensive) and the detection
 *           method (Target / Status). Edits are picked up live, no recompile needed.
 *   v0.10 - Works with an AI Offensive OR AI Defensive block (whichever is active).
 *           Warns if both are active (they conflict - base weapons may not fire).
 *           Enemy detection uses the block's found-enemy target instead of the status text
 *           (the status text can lag behind). Per-block ON/OFF, AI Behavior, target shown.
 *   v0.9  - PB screen styling: Debug font, 0.75 size; black/white while searching,
 *           red background/green text while attacking
 *   v0.8  - AI Behavior ON/OFF line + warning banner; version shown on screen
 *   v0.7  - Block report, hold when the AI block is off/damaged/unpowered/behavior disabled,
 *           recall delay, optional attackRange (Event Controller / turrets), state kept in Storage
 *   v0.4  - Original by Come and See
 *
 * Runs on the BASE/carrier. Needs:
 *   Programmable Block, Action Relay, Antenna,
 *   and an AI Defensive (recommended for bases - weapons still fire) OR AI Offensive block.
 * Only have ONE of the two AI blocks active (AI Behavior ticked) at a time.
 *
 * When the active AI block finds an enemy -> Action Relay sends attackChannel (drones launch,
 * your drone script/AI does the hunting). When it no longer has an enemy for recallDelay
 * seconds -> returnChannel.
 *
 * Off, damaged, unpowered, "Behavior Disabled", or no active AI block = HOLD (no signal sent).
 *
 * PB CUSTOM DATA (written with defaults on first run, edit any time, no recompile):
 *   DHC AIBlock=Auto          Auto | Offensive | Defensive | exact block name
 *   DHC Detection=Target      Target = block's found-enemy target | Status = status text (v0.4 method)
 *   DHC ActionRelay=          exact Action Relay name (blank = first one on this ship)
 *   DHC Antenna=              exact antenna name (blank = first one on this ship)
 *   DHC AttackChannel=35      Action Relay channel sent when drones should launch
 *   DHC ReturnChannel=36      Action Relay channel sent when drones should come home
 *   DHC RecallDelay=10        seconds with no enemy before the return signal
 *   DHC AttackRange=0         0 = AI block's own range; >0 needs Event Controller or turrets (below)
 *   DHC AttackTimer=          (optional) timer triggered on launch
 *   DHC ReturnTimer=          (optional) timer triggered on return
 *   DHC LCD=                  (optional) extra LCD showing the PB screen
 *   DHC EventController=      (optional) only needed for AttackRange
 * Only blocks on THIS ship are used (rotor/piston subgrids yes, grids docked by connector no).
 *
 * Optional range limit (for modded AI ranges): set DHC AttackRange > 0 and add either
 *   - an Event Controller: "Distance to Locked Target", selected block = the active AI block,
 *     Threshold = AttackRange, "Below"; Slot 1 -> this PB Run "inrange", Slot 2 -> Run "outrange"
 *   - and/or turrets / Custom Turret Controllers on this grid (only see out to their weapon range)
 */

// ================= Configuration =================
// Everything players normally change is in PB Custom Data (see header). Only display style lives here.
double aiDefaultRange = 2500;  // AI combat block engage range (vanilla 2500 m) - display only, change if modded

// PB screen style
float  pbFontSize    = 0.75f;
string pbFont        = "Debug";
Color  searchingText = Color.White;   // no enemy
Color  searchingBack = Color.Black;
Color  attackingText = Color.Green;   // enemy, drones out
Color  attackingBack = Color.Red;

// ================= Internals =================
const string VERSION = "v0.13";
const string OLD_SECTION = "[DroneDeploy]";   // v0.11/v0.12 Custom Data, converted once

// Set from PB Custom Data
string aiMode = "AUTO";          // AUTO / OFFENSIVE / DEFENSIVE / NAMED (from Custom Data)
string aiNamed = "";             // block name when aiMode == NAMED
string effMode = "AUTO";         // resolved: AUTO / OFFENSIVE / DEFENSIVE
string detection = "TARGET";     // TARGET / STATUS
string relayName = "", antennaName = "", lcdPanelName = "";
string attackTimerBlockName = "", returnTimerBlockName = "", eventControllerName = "";
int attackChannel = 35, returnChannel = 36;
double recallDelay = 10, attackRange = 0;
string lastCustomData = null;
string configError = "";

IMyOffensiveCombatBlock offensive;
IMyDefensiveCombatBlock defensive;
IMyTransponder relay;
IMyRadioAntenna antenna;
IMyTerminalBlock eventController;
IMyTextPanel lcd;
IMyTimerBlock attackTimer, returnTimer;
List<IMyLargeTurretBase> turrets = new List<IMyLargeTurretBase>();
List<IMyTurretControlBlock> turretCtrls = new List<IMyTurretControlBlock>();

List<string> problems = new List<string>();
bool fatal = false;

string state = "";
bool eventInRange = false;
double clearTimer = 0;
int rescanCounter = 0;

public Program()
{
    Runtime.UpdateFrequency = UpdateFrequency.Update100;
    var s = (Storage ?? "").Split(';');
    state = s[0];
    eventInRange = s.Length > 1 && s[1] == "1";
    ReadConfig();
    InitializeBlocks();
}

void Save()
{
    Storage = state + ";" + (eventInRange ? "1" : "0");
}

// ---------- Custom Data config ----------

const string DEFAULTS =
    "DHC Combat Deployment settings (blank = first block found on this ship)\n" +
    "DHC AIBlock=Auto\n" +
    "DHC Detection=Target\n" +
    "DHC ActionRelay=\n" +
    "DHC Antenna=\n" +
    "DHC AttackChannel=35\n" +
    "DHC ReturnChannel=36\n" +
    "DHC RecallDelay=10\n" +
    "DHC AttackRange=0\n" +
    "DHC AttackTimer=\n" +
    "DHC ReturnTimer=\n" +
    "DHC LCD=\n" +
    "DHC EventController=\n";

// "DHC <key>=value" lookup: case and spaces in the key don't matter. Missing = "".
string Cfg(string data, string key)
{
    string want = ("dhc" + key).Replace(" ", "").ToLower();
    foreach (var raw in data.Split('\n'))
    {
        int eq = raw.IndexOf('=');
        if (eq > 0 && raw.Substring(0, eq).Replace(" ", "").ToLower() == want) return Unquote(raw.Substring(eq + 1));
    }
    return "";
}

// v0.11/v0.12 kept AIBlock / Detection / ActionRelay under [DroneDeploy]: carry them over once.
string Old(string data, string key)
{
    foreach (var raw in data.Split('\n'))
    {
        int eq = raw.IndexOf('=');
        if (eq > 0 && raw.Substring(0, eq).Trim().ToLower() == key.ToLower()) return Unquote(raw.Substring(eq + 1));
    }
    return "";
}

double Num(string data, string key, double def)
{
    string v = Cfg(data, key);
    double d;
    if (v == "") return def;
    if (double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d) && d >= 0) return d;
    configError += $" DHC {key}=\"{v}\" isn't a number - using {def:0.##}.";
    return def;
}

// Returns true if the config changed.
bool ReadConfig()
{
    string cd = Me.CustomData ?? "";
    if (string.IsNullOrWhiteSpace(cd)) Me.CustomData = DEFAULTS;
    else if (cd.Contains(OLD_SECTION) && cd.ToLower().IndexOf("dhc aiblock") < 0)
    {
        string a = Old(cd, "AIBlock"), d = Old(cd, "Detection"), rl = Old(cd, "ActionRelay");
        Me.CustomData = DEFAULTS
            .Replace("DHC AIBlock=Auto", "DHC AIBlock=" + (a == "" ? "Auto" : a))
            .Replace("DHC Detection=Target", "DHC Detection=" + (d == "" ? "Target" : d))
            .Replace("DHC ActionRelay=\n", "DHC ActionRelay=" + rl + "\n");
    }
    if (Me.CustomData == lastCustomData) return false;
    lastCustomData = cd = Me.CustomData;
    configError = "";

    string raw = Cfg(cd, "AIBlock");
    string m = raw.ToUpperInvariant();
    aiNamed = "";
    if (m == "" || m == "AUTO") aiMode = "AUTO";
    else if (m == "OFFENSIVE" || m == "DEFENSIVE") aiMode = m;
    else { aiMode = "NAMED"; aiNamed = raw; }   // treat as a block name

    string d2 = Cfg(cd, "Detection").ToUpperInvariant();
    if (d2 == "" || d2 == "TARGET" || d2 == "STATUS") detection = d2 == "" ? "TARGET" : d2;
    else { detection = "TARGET"; configError += $" DHC Detection=\"{d2}\" isn't Target/Status - using Target."; }

    relayName            = Cfg(cd, "ActionRelay");
    antennaName          = Cfg(cd, "Antenna");
    attackTimerBlockName = Cfg(cd, "AttackTimer");
    returnTimerBlockName = Cfg(cd, "ReturnTimer");
    lcdPanelName         = Cfg(cd, "LCD");
    eventControllerName  = Cfg(cd, "EventController");
    attackChannel = (int)Num(cd, "AttackChannel", 35);
    returnChannel = (int)Num(cd, "ReturnChannel", 36);
    recallDelay   = Num(cd, "RecallDelay", 10);
    attackRange   = Num(cd, "AttackRange", 0);
    if (attackChannel == returnChannel) configError += $" AttackChannel and ReturnChannel are both {attackChannel}.";
    return true;
}

string Unquote(string v)
{
    v = (v ?? "").Trim();
    if (v.Length >= 2 && ((v[0] == '"' && v[v.Length - 1] == '"') || (v[0] == '\'' && v[v.Length - 1] == '\'')))
        v = v.Substring(1, v.Length - 2).Trim();
    return v;
}

// ---------- Discovery ----------

void InitializeBlocks()
{
    problems.Clear();
    fatal = false;

    if (configError != "") problems.Add(configError.Trim());

    offensive = null;
    defensive = null;
    effMode = aiMode;
    if (aiMode == "NAMED")
    {
        string foreign;
        var b = NamedOnShip(aiNamed, out foreign);
        if (b == null)
        { problems.Add(NotFound("AI block", aiNamed, foreign) + " (Custom Data AIBlock)"); fatal = true; }
        else if (b is IMyOffensiveCombatBlock) { offensive = (IMyOffensiveCombatBlock)b; effMode = "OFFENSIVE"; }
        else if (b is IMyDefensiveCombatBlock) { defensive = (IMyDefensiveCombatBlock)b; effMode = "DEFENSIVE"; }
        else
        { problems.Add($"WRONG TYPE: \"{aiNamed}\" is a {b.DefinitionDisplayNameText}, not an AI Offensive/Defensive block."); fatal = true; }
    }
    else
    {
        offensive = aiMode != "DEFENSIVE" ? FindAI<IMyOffensiveCombatBlock>("", "AI Offensive") : null;
        defensive = aiMode != "OFFENSIVE" ? FindAI<IMyDefensiveCombatBlock>("", "AI Defensive") : null;
    }

    if (fatal) { }
    else if (aiMode == "OFFENSIVE" && offensive == null)
    { problems.Add("MISSING AI Offensive block (selected in Custom Data: AIBlock=Offensive)."); fatal = true; }
    else if (aiMode == "DEFENSIVE" && defensive == null)
    { problems.Add("MISSING AI Defensive block (selected in Custom Data: AIBlock=Defensive)."); fatal = true; }
    else if (offensive == null && defensive == null)
    { problems.Add("MISSING AI block: need an AI Defensive or AI Offensive block on this grid."); fatal = true; }

    relay   = Find<IMyTransponder>(relayName, "Action Relay", true);
    antenna = Find<IMyRadioAntenna>(antennaName, "Antenna", true);

    lcd             = Named<IMyTextPanel>(lcdPanelName, "LCD");
    attackTimer     = Named<IMyTimerBlock>(attackTimerBlockName, "Attack Timer");
    returnTimer     = Named<IMyTimerBlock>(returnTimerBlockName, "Return Timer");
    eventController = Named<IMyTerminalBlock>(eventControllerName, "Event Controller");

    turrets.Clear();
    turretCtrls.Clear();
    if (attackRange > 0)
    {
        // IsSameConstructAs: this grid + rotors/pistons, NOT drones docked on connectors
        GridTerminalSystem.GetBlocksOfType(turrets, b => b.IsSameConstructAs(Me));
        GridTerminalSystem.GetBlocksOfType(turretCtrls, b => b.IsSameConstructAs(Me));
        if (eventController == null && turrets.Count + turretCtrls.Count == 0)
            problems.Add($"DHC AttackRange is {attackRange:0} m but there's no Event Controller or turret - range limit ignored.");
    }

    if (lcd != null) lcd.ContentType = VRage.Game.GUI.TextPanel.ContentType.TEXT_AND_IMAGE;
    var pb = Me.GetSurface(0);
    pb.ContentType = VRage.Game.GUI.TextPanel.ContentType.TEXT_AND_IMAGE;
    pb.FontSize = pbFontSize;
    pb.Font = pbFont;
}

// AI blocks: a missing one is normal (you only need one), unless you named it.
T FindAI<T>(string name, string label) where T : class, IMyTerminalBlock
{
    if (!string.IsNullOrEmpty(name))
    {
        string foreign;
        var b = NamedOnShip(name, out foreign);
        if (b == null) { problems.Add(NotFound(label, name, foreign)); return null; }
        if (!(b is T)) { problems.Add($"WRONG TYPE: \"{name}\" is a {b.DefinitionDisplayNameText}, not an {label}."); return null; }
        return b as T;
    }
    var list = new List<T>();
    GridTerminalSystem.GetBlocksOfType(list, x => x.IsSameConstructAs(Me));
    if (list.Count > 1)
        problems.Add($"{list.Count} {label} blocks found - using \"{list[0].CustomName}\". Set DHC AIBlock=<name>.");
    return list.Count > 0 ? list[0] : null;
}

T Find<T>(string name, string label, bool required) where T : class, IMyTerminalBlock
{
    if (!string.IsNullOrEmpty(name)) return Resolve<T>(name, label, required);

    var list = new List<T>();
    GridTerminalSystem.GetBlocksOfType(list, b => b.IsSameConstructAs(Me));
    if (list.Count == 0)
    {
        problems.Add($"MISSING {label}: none on this ship (PB grid \"{Me.CubeGrid.CustomName}\").");
        var other = new List<T>();
        GridTerminalSystem.GetBlocksOfType(other);
        foreach (var x in other)
            problems.Add($"  Seen on connected grid \"{x.CubeGrid.CustomName}\": \"{x.CustomName}\" (ignored - not part of this ship).");
        if (required) fatal = true;
        return null;
    }
    if (list.Count > 1)
        problems.Add($"{list.Count} {label} blocks found - using \"{list[0].CustomName}\". Set its name in Custom Data.");
    return list[0];
}

T Named<T>(string name, string label) where T : class, IMyTerminalBlock
{
    return string.IsNullOrEmpty(name) ? null : Resolve<T>(name, label, false);
}

T Resolve<T>(string name, string label, bool required) where T : class, IMyTerminalBlock
{
    string foreign;
    var b = NamedOnShip(name, out foreign);
    string msg = null;
    if (b == null) msg = NotFound(label, name, foreign);
    else if (!(b is T)) msg = $"WRONG TYPE: \"{name}\" is a {b.DefinitionDisplayNameText}, not a {label}.";
    if (msg != null)
    {
        problems.Add(msg);
        if (required) fatal = true;
        return null;
    }
    return b as T;
}

// Block by exact name on THIS ship only (rotor/piston subgrids yes, docked drones no).
// GetBlockWithName searches every connected grid, so a docked drone's "Action Relay" could win.
List<IMyTerminalBlock> nameHits = new List<IMyTerminalBlock>();
IMyTerminalBlock NamedOnShip(string name, out string foreign)
{
    foreign = "";
    nameHits.Clear();
    GridTerminalSystem.GetBlocksOfType(nameHits, x => x.CustomName == name);
    foreach (var x in nameHits) if (x.IsSameConstructAs(Me)) return x;
    if (nameHits.Count > 0) foreign = nameHits[0].CubeGrid.CustomName;
    return null;
}

string NotFound(string label, string name, string foreign)
{
    return foreign != ""
        ? $"MISSING {label}: \"{name}\" is only on connected grid \"{foreign}\" (ignored - not part of this ship)."
        : $"MISSING {label}: no block named \"{name}\" on this ship (names are case-sensitive).";
}

bool Gone(IMyTerminalBlock b) { return b != null && b.Closed; }

bool NeedsRescan()
{
    if (Gone(offensive) || Gone(defensive) || Gone(relay) || Gone(antenna) || Gone(lcd) ||
        Gone(attackTimer) || Gone(returnTimer) || Gone(eventController))
        return true;
    foreach (var t in turrets) if (t.Closed) return true;
    foreach (var t in turretCtrls) if (t.Closed) return true;
    if (fatal || problems.Count > 0)
        if (++rescanCounter >= 10) { rescanCounter = 0; return true; }  // ~16 s
    return false;
}

// ---------- AI block reading ----------

class AIReading
{
    public string Label, Name, Status, Condition;
    public bool Present, Active, BehaviorOff, EnemyFound;
}

AIReading ReadAI(IMyFunctionalBlock b, IMySearchEnemyComponent search, string label)
{
    var r = new AIReading { Label = label };
    if (b == null) { r.Condition = "not installed"; return r; }

    r.Present = true;
    r.Name = b.CustomName;
    r.Status = StatusLine(b.DetailedInfo ?? "");
    r.BehaviorOff = r.Status.Contains("Behavior Disabled");

    if (!b.Enabled)            r.Condition = "block OFF";
    else if (!b.IsFunctional)  r.Condition = "DAMAGED";
    else if (r.BehaviorOff)    r.Condition = "AI Behavior OFF";
    else if (!b.IsWorking)     r.Condition = "not working (power?)";
    else
    {
        r.Active = true;
        // Primary: the block's found-enemy target. Fallback: status text.
        if (detection == "TARGET" && search != null) r.EnemyFound = search.FoundEnemyId.HasValue;
        else r.EnemyFound = !r.Status.Contains("Searching");
        r.Condition = r.EnemyFound ? "ENEMY FOUND" : "searching";
    }
    return r;
}

string StatusLine(string info)
{
    foreach (var l in info.Split('\n'))
        if (l.Contains("Status:")) return l.Trim();
    return "Status: (none)";
}

// ---------- Range helpers ----------

double NearestTurretEnemy(out string seenBy)
{
    seenBy = "";
    double nearest = double.MaxValue;
    Vector3D me = Me.GetPosition();
    foreach (var t in turrets)
        if (t.IsWorking && t.HasTarget) Consider(t.GetTargetedEntity(), me, t.CustomName, ref nearest, ref seenBy);
    foreach (var c in turretCtrls)
        if (c.IsWorking && c.HasTarget) Consider(c.GetTargetedEntity(), me, c.CustomName, ref nearest, ref seenBy);
    return nearest;
}

void Consider(MyDetectedEntityInfo e, Vector3D me, string src, ref double nearest, ref string seenBy)
{
    if (e.IsEmpty() || e.Relationship != MyRelationsBetweenPlayerAndBlock.Enemies) return;
    double d = Vector3D.Distance(me, e.Position);
    if (d < nearest) { nearest = d; seenBy = src; }
}

// ---------- Display helpers ----------

string BlockLine(string label, IMyTerminalBlock b, bool required)
{
    if (b == null) return $"{label}: {(required ? "MISSING!" : "not set")}";
    var f = b as IMyFunctionalBlock;
    string onOff = f == null ? "" : (f.Enabled ? "ON" : "OFF");
    string work = b.IsWorking ? "working" : (!b.IsFunctional ? "DAMAGED" : "NOT WORKING");
    var slim = b.CubeGrid.GetCubeBlock(b.Position);
    string hp = slim == null ? "" : $" {100 * slim.BuildIntegrity / slim.MaxIntegrity:0}%";
    return $"{label}: {onOff} / {work}{hp}\n   \"{b.CustomName}\"";
}

void AppendAI(StringBuilder o, AIReading r, IMyFunctionalBlock b)
{
    o.AppendLine($"{r.Label}:");
    if (!r.Present) { o.AppendLine("  not installed"); return; }
    o.AppendLine($"  \"{r.Name}\"");
    o.AppendLine($"  Block: {(b.Enabled ? "ON" : "OFF")} | AI Behavior: {(r.BehaviorOff ? "OFF" : "ON")}");
    o.AppendLine($"  {r.Status}");
    o.AppendLine($"  -> {r.Condition}");
}

string Show(string s) { return s == "Attacking" ? "ATTACK (ch " + attackChannel + ")" : s == "Searching" ? "RETURN (ch " + returnChannel + ")" : "IDLE"; }

// ---------- Main ----------

void Main(string argument, UpdateType updateSource)
{
    string arg = (argument ?? "").Trim().ToLowerInvariant();
    if (arg == "inrange") eventInRange = true;
    else if (arg == "outrange") eventInRange = false;

    bool configChanged = ReadConfig();
    if (configChanged || NeedsRescan()) InitializeBlocks();

    var o = new StringBuilder();
    o.AppendLine($"== DHC COMBAT DEPLOYMENT {VERSION} ==");
    o.AppendLine($"Mode: {effMode}{(aiMode == "NAMED" ? " (by name)" : "")} | Detect: {detection}");

    if (fatal)
    {
        o.AppendLine("STOPPED - required block missing\n");
        foreach (var p in problems) o.AppendLine("! " + p);
        Output(o.ToString());
        return;
    }

    // --- Read both AI blocks ---
    var off = ReadAI(offensive, offensive != null ? offensive.SearchEnemyComponent : null, "AI Offensive");
    var def = ReadAI(defensive, defensive != null ? defensive.SearchEnemyComponent : null, "AI Defensive");

    bool bothActive = off.Active && def.Active;
    bool anyActive = off.Active || def.Active;
    bool enemy = (off.Active && off.EnemyFound) || (def.Active && def.EnemyFound);

    bool? engaged = anyActive ? (bool?)enemy : null;   // null = hold
    string aiSummary;
    if (!anyActive)
        aiSummary = "No active AI block - holding";
    else
        aiSummary = "Using: " + (bothActive ? "BOTH (conflict!)" : off.Active ? "AI Offensive" : "AI Defensive");
    if (!anyActive && effMode != "AUTO")
        aiSummary = $"AI {(effMode == "OFFENSIVE" ? "Offensive" : "Defensive")} not active - holding";

    // --- Optional range limit ---
    bool rangeActive = attackRange > 0 && (eventController != null || turrets.Count + turretCtrls.Count > 0);
    string seenBy = "";
    double turretDist = rangeActive ? NearestTurretEnemy(out seenBy) : double.MaxValue;
    if (engaged != true) eventInRange = false;   // stale Event Controller report
    bool inRange = !rangeActive || eventInRange || turretDist <= attackRange;

    string reason;
    bool? attack;
    if (engaged == null) { attack = null; reason = aiSummary; }
    else if (engaged == true && !inRange) { attack = false; reason = "Enemy found but OUTSIDE attack range"; }
    else { attack = engaged; reason = engaged == true ? "Enemy found" : "No enemy"; }

    // --- Recall delay & state change ---
    string newState = state;
    if (attack == true) { clearTimer = 0; newState = "Attacking"; }
    else if (attack == false)
    {
        clearTimer += Runtime.TimeSinceLastRun.TotalSeconds;
        if (state != "Attacking" || clearTimer >= recallDelay) newState = "Searching";
        else reason += $" - recall in {recallDelay - clearTimer:0} s";
    }

    if (newState != state)
    {
        relay.Channel = newState == "Attacking" ? attackChannel : returnChannel;
        relay.SendSignal();
        var timer = newState == "Attacking" ? attackTimer : returnTimer;
        if (timer != null) timer.Trigger();
        state = newState;
    }

    // --- Screen ---
    if (!anyActive)
    {
        o.AppendLine("!! NO ACTIVE AI BLOCK !!");
        o.AppendLine("Turn on an AI block and tick 'AI Behavior'");
        o.AppendLine();
    }
    else if (bothActive && effMode == "AUTO")
    {
        o.AppendLine("!! BOTH AI BLOCKS ACTIVE !!");
        o.AppendLine("They conflict - turn one off");
        o.AppendLine();
    }

    o.AppendLine($"Drones: {Show(state)}");
    o.AppendLine($"  {reason}");
    o.AppendLine($"  {aiSummary}");
    o.AppendLine();
    if (effMode != "OFFENSIVE" && (def.Present || !off.Present)) AppendAI(o, def, defensive);
    if (effMode != "DEFENSIVE" && (off.Present || !def.Present)) AppendAI(o, off, offensive);
    if (offensive != null && off.Active)
        o.AppendLine($"  Last scan {offensive.LastScan / 1000.0:0.0}s ago | Priority: {offensive.TargetPriority}");
    o.AppendLine();

    o.AppendLine("Range:");
    o.AppendLine($"  AI engage range: {aiDefaultRange:0} m (block default)");
    if (attackRange <= 0) o.AppendLine("  Attack limit: none (uses AI range)");
    else
    {
        o.AppendLine($"  Attack limit: {attackRange:0} m{(rangeActive ? "" : " (NOT ACTIVE)")}");
        if (eventController != null) o.AppendLine($"  Event Ctrl: {(eventInRange ? "IN RANGE" : "out of range")}");
        if (turrets.Count + turretCtrls.Count > 0)
            o.AppendLine($"  Turrets: {(turretDist == double.MaxValue ? "no enemy tracked" : $"{turretDist:0} m ({seenBy})")}");
    }
    o.AppendLine();

    o.AppendLine("Blocks:");
    o.AppendLine(BlockLine("Action Relay", relay, true));
    o.AppendLine(BlockLine("Antenna", antenna, true) +
        (antenna != null ? $"\n   {antenna.Radius:0} m, broadcast {(antenna.EnableBroadcasting ? "on" : "OFF")}" : ""));
    if (eventController != null || attackRange > 0) o.AppendLine(BlockLine("Event Ctrl", eventController, false));
    if (lcd != null) o.AppendLine(BlockLine("LCD", lcd, false));
    if (attackTimer != null) o.AppendLine(BlockLine("Attack Timer", attackTimer, false));
    if (returnTimer != null) o.AppendLine(BlockLine("Return Timer", returnTimer, false));

    if (problems.Count > 0)
    {
        o.AppendLine();
        o.AppendLine("Problems:");
        foreach (var p in problems) o.AppendLine("! " + p);
    }

    Output(o.ToString());
}

void Output(string text)
{
    Echo(text);
    var pb = Me.GetSurface(0);
    bool attacking = state == "Attacking";
    pb.FontColor = attacking ? attackingText : searchingText;
    pb.BackgroundColor = attacking ? attackingBack : searchingBack;
    pb.WriteText(text);
    if (lcd != null) lcd.WriteText(text);
}
