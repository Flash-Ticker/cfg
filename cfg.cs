// cfg.cs – Server Config UI Plugin for Rust (uMod/Oxide)
// Single Source of Truth for server settings with in-game CUI management

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using Oxide.Core;
using Oxide.Core.Plugins;
using Oxide.Game.Rust.Cui;
using UnityEngine;
using UnityEngine.UI;

namespace Oxide.Plugins
{
    [Info("cfg", "RustFlash", "0.0.58")]
    [Description("Manage server settings with Single Source of Truth")]
    public class cfg : RustPlugin
    {
        #region Constants

        private const string PermView = "cfg.view";
        private const string PermEdit = "cfg.edit";
        private const string PermEditCritical = "cfg.editcritical";

        private const string MainPanel = "CfgUI_Main";
        private const string ContentPanel = "CfgUI_Content";
        private const string EditPanel = "CfgUI_Edit";
        private const string ColBg = "0.09 0.09 0.09 0.97";
        private const string ColBgDark = "0.06 0.06 0.06 1";
        private const string ColHeader = "0.12 0.12 0.12 1";
        private const string ColSidebar = "0.08 0.08 0.08 1";
        private const string ColCard = "0.14 0.14 0.14 0.95";
        private const string ColCardHover = "0.18 0.18 0.18 1";
        private const string ColAccent = "0.80 0.34 0.16 1";  
        private const string ColAccentHover = "0.90 0.44 0.22 1";
        private const string ColGreen = "0.30 0.70 0.30 1";
        private const string ColRed = "0.80 0.25 0.25 1";
        private const string ColYellow = "0.85 0.75 0.20 1";
        private const string ColTextPrimary = "0.90 0.90 0.90 1";
        private const string ColTextSecondary = "0.55 0.55 0.55 1";
        private const string ColTextMuted = "0.40 0.40 0.40 1";
        private const string ColInputBg = "0.10 0.10 0.10 1";
        private const string ColInputBorder = "0.25 0.25 0.25 1";
        private const string ColBtnPrimary = "0.80 0.34 0.16 1";
        private const string ColBtnDanger = "0.70 0.20 0.20 1";
        private const string ColBtnSuccess = "0.25 0.60 0.25 1";
        private const string ColCatActive = "0.80 0.34 0.16 0.25";
        private const string ColCatInactive = "0 0 0 0";
        private const string ColDivider = "0.20 0.20 0.20 1";
        private const string ColSearchBg = "0.10 0.10 0.10 0.9";
        private const string ColBadgeLive = "0.20 0.50 0.20 0.9";
        private const string ColBadgeRestart = "0.60 0.20 0.20 0.9";
        private const string ColBadgeDirty = "0.70 0.60 0.10 0.9";
        private const string ColBadgeInfo = "0.20 0.40 0.70 0.9";

        #endregion

        #region Data Classes

        private class ConVarDef
        {
            public string Key;
            public string DisplayName;
            public string Description;
            public string Category;
            public ConVarType Type;
            public bool LiveApply;
            public bool Critical;
            public double? Min;
            public double? Max;
            public string[] Options;
        }

        private enum ConVarType
        {
            String,
            Int,
            Float,
            Bool
        }

        private class PlayerSession
        {
            public string Category = "Server";
            public string SearchQuery = "";
            public string EditingKey = "";
        }

        #endregion

        #region Fields

        private Dictionary<string, object> savedValues = new Dictionary<string, object>();
        private Dictionary<string, object> dirtyValues = new Dictionary<string, object>();
        private Dictionary<string, ConVarDef> schema = new Dictionary<string, ConVarDef>();
        private Dictionary<ulong, PlayerSession> sessions = new Dictionary<ulong, PlayerSession>();
        private List<string> categories = new List<string>();
        private string generatedCfgPath;

        #endregion

        #region Schema Definition

        private void InitSchema()
        {
            schema.Clear();

            // ── Server Basics ──
            AddDef("server.hostname", "Server Name", "Der angezeigte Servername in der Serverliste", "Server", ConVarType.String, true, false);
            AddDef("server.description", "Beschreibung", "Serverbeschreibung (wird im Serverinfo angezeigt)", "Server", ConVarType.String, true, false);
            AddDef("server.url", "Website URL", "Link zur Server-Website", "Server", ConVarType.String, true, false);
            AddDef("server.headerimage", "Header Bild URL", "URL zum Server-Headerbild (Serverliste)", "Server", ConVarType.String, true, false);
            AddDef("server.tags", "Server Tags", "Komma-getrennte Tags (z.B. monthly,vanilla,eu)", "Server", ConVarType.String, true, false);
            AddDef("server.maxplayers", "Max Spieler", "Maximale Spieleranzahl auf dem Server", "Server", ConVarType.Int, true, false, 1, 500);
            AddDef("server.worldsize", "Weltgröße", "Map-Größe in Metern (z.B. 3000-6000)", "Server", ConVarType.Int, false, true, 1000, 8000);
            AddDef("server.seed", "Map Seed", "Seed für die prozedurale Map-Generierung", "Server", ConVarType.Int, false, true, 0, int.MaxValue);
            AddDef("server.saveinterval", "Auto-Save Intervall", "Automatisches Speichern alle X Sekunden", "Server", ConVarType.Int, true, false, 30, 3600);
            AddDef("server.globalchat", "Globaler Chat", "Globalen Chat aktivieren (true/false)", "Server", ConVarType.Bool, true, false);
            AddDef("server.pve", "PvE Modus", "PvE Modus aktivieren (kein Spieler-Schaden)", "Server", ConVarType.Bool, false, false);
            AddDef("server.stability", "Gebäude-Stabilität", "Stabilitätssystem aktivieren", "Server", ConVarType.Bool, true, false);

            // ── RCON / Admin ──
            AddDef("rcon.port", "RCON Port", "Port für Remote Console Zugriff", "RCON", ConVarType.Int, false, true, 1, 65535);
            AddDef("rcon.password", "RCON Passwort", "Passwort für RCON-Zugang (KRITISCH!)", "RCON", ConVarType.String, false, true);
            AddDef("rcon.web", "WebRCON", "WebSocket RCON aktivieren (1=an, 0=aus)", "RCON", ConVarType.Int, false, true, 0, 1);

            // ── Performance ──
            AddDef("fps.limit", "FPS Limit", "Server Framerate Limit (-1 = unbegrenzt)", "Performance", ConVarType.Int, true, false, -1, 1000);
            AddDef("server.tickrate", "Tickrate", "Server Tickrate (Standard: 10)", "Performance", ConVarType.Int, false, true, 1, 100);
            AddDef("server.netcache", "Network Cache", "Netzwerk-Cache aktivieren", "Performance", ConVarType.Bool, true, false);

            // ── Decay / Upkeep ──
            AddDef("decay.scale", "Decay Rate", "Multiplikator für Verfall (0=aus, 1=normal, 2=doppelt)", "Decay", ConVarType.Float, true, false, 0, 100);
            AddDef("decay.tick", "Decay Tick", "Sekunden zwischen Decay-Berechnungen", "Decay", ConVarType.Float, true, false, 1, 3600);
            AddDef("decay.upkeep", "Upkeep", "Upkeep-System aktivieren", "Decay", ConVarType.Bool, true, false);

            // ── Environment / Time ──
            AddDef("env.time", "Aktuelle Uhrzeit", "Aktuelle In-Game Tageszeit (0-24)", "Umgebung", ConVarType.Float, true, false, 0, 24);
            AddDef("env.daylength", "Tageslänge", "Dauer eines Tages in Minuten", "Umgebung", ConVarType.Float, true, false, 1, 1440);
            AddDef("env.nightlength", "Nachtlänge", "Dauer einer Nacht in Minuten", "Umgebung", ConVarType.Float, true, false, 1, 1440);

            // ── Events ──
            AddDef("heli.lifetimeminutes", "Heli Lebensdauer", "Patrol Helicopter Lebensdauer in Minuten", "Events", ConVarType.Float, true, false, 0, 1440);
            AddDef("heli.guns", "Heli Bewaffnung", "Helicopter Waffen aktivieren", "Events", ConVarType.Int, true, false, 0, 1);
            AddDef("heli.bulletdamagescale", "Heli Kugelschaden", "Schadens-Multiplikator für Heli-Kugeln", "Events", ConVarType.Float, true, false, 0, 100);
            AddDef("heli.bulletaccuracy", "Heli Genauigkeit", "Treffgenauigkeit des Helicopters", "Events", ConVarType.Float, true, false, 0, 1);
            AddDef("bradley.enabled", "Bradley APC", "Bradley APC Spawn aktivieren", "Events", ConVarType.Bool, true, false);
            AddDef("bradley.respawndelayminutes", "Bradley Respawn", "Bradley Respawn-Zeit in Minuten", "Events", ConVarType.Float, true, false, 0, 1440);

            // ── Crafting ──
            AddDef("crafting.instant", "Instant Craft", "Sofortiges Craften aktivieren", "Crafting", ConVarType.Bool, true, false);
            AddDef("crafting.timescale", "Craft-Geschwindigkeit", "Multiplikator für Craftzeit (kleiner=schneller)", "Crafting", ConVarType.Float, true, false, 0, 10);

            // ── Chat ──
            AddDef("chat.enabled", "Chat aktiviert", "Chat-System ein/ausschalten", "Chat", ConVarType.Bool, true, false);
            AddDef("chat.serverlog", "Chat Logging", "Chat-Nachrichten im Server-Log speichern", "Chat", ConVarType.Bool, true, false);

            // ── Deep Sea ──
            AddDef("boatai.enable_mount_sync_distance", "Mount Sync Distanz", "Distanz, ab der montierte Sitze synchronisiert werden", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("ai.npc_spawn_on_deep_sea_islands", "NPCs auf Inseln", "NPCs auf Deep Sea Inseln spawnen", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("debug.disablelootnavobstaclesindeepsea", "Loot Nav Obstacles deaktivieren", "Loot-Navigations-Hindernisse in Deep Sea deaktivieren", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("deepsea.block_building", "Bauen blockieren", "Bauen im Deep Sea blockieren", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("deepsea.boat_drift_deep_sea", "Boot-Drift", "Boot-Drift-Verhalten im Deep Sea aktivieren", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("deepsea.debug_portal_spawnattempts", "Portal Spawn Debug", "Debug-Logging für Portal-Spawn-Versuche", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("deepsea.enabled", "Deep Sea aktiviert", "Deep Sea ein-/ausschalten. Benötigt Server-Neustart. Gespeicherte Entities werden beim nächsten Start gelöscht.", "Deep Sea", ConVarType.Bool, false, true);
            AddDef("deepsea.floatingcity_count", "Floating City Anzahl", "Anzahl der zu spawnenden Floating Cities", "Deep Sea", ConVarType.Int, true, false, 0, 20);
            AddDef("deepsea.floatingcity_edgemargin", "Floating City Randabstand", "Minimaler Abstand der Floating City vom Deep Sea Rand", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.floatingcity_mindist", "Floating City Mindestabstand", "Minimaler Abstand zwischen Floating Cities", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.floatingcity_radius", "Floating City Radius", "Platzierungsradius für Floating City Abstände", "Deep Sea", ConVarType.Float, true, false, 0, 2000);
            AddDef("deepsea.forceentranceportaldirection", "Portal Richtung", "Eingangsportal-Richtung: 0=Kartenbasiert, 1=Nord, 2=Ost, 3=Süd, 4=West", "Deep Sea", ConVarType.Int, true, false, 0, 4);
            AddDef("deepsea.ghostship_count", "Ghost Ship Anzahl", "Anzahl der zu spawnenden Ghost Ships", "Deep Sea", ConVarType.Int, true, false, 0, 20);
            AddDef("deepsea.ghostship_edgemargin", "Ghost Ship Randabstand", "Minimaler Abstand des Ghost Ships vom Deep Sea Rand", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.ghostship_mindist", "Ghost Ship Mindestabstand", "Minimaler Abstand zwischen Ghost Ships", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.ghostship_radius", "Ghost Ship Radius", "Platzierungsradius für Ghost Ship Abstände", "Deep Sea", ConVarType.Float, true, false, 0, 2000);
            AddDef("deepsea.hackablecrate_count", "Hackable Crate Anzahl", "Anzahl der hackbaren Crates im Deep Sea", "Deep Sea", ConVarType.Int, true, false, 0, 50);
            AddDef("deepsea.island_count", "Insel Anzahl", "Anzahl der zu spawnenden Inseln", "Deep Sea", ConVarType.Int, true, false, 0, 30);
            AddDef("deepsea.island_edgemargin", "Insel Randabstand", "Minimaler Abstand der Insel vom Deep Sea Rand", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.island_mindist", "Insel Mindestabstand", "Minimaler Abstand zwischen Inseln", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.island_portal_terrain_distance", "Insel Portal Terrain-Distanz", "Distanz für Portal/Terrain-Prüfungen nahe Inseln", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.island_radius", "Insel Radius", "Platzierungsradius für Insel-Abstände", "Deep Sea", ConVarType.Float, true, false, 0, 2000);
            AddDef("deepsea.logs", "Deep Sea Logging", "Deep Sea Logging aktivieren", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("deepsea.portals_use_whitelist", "Portal Whitelist", "Portale nur für Whitelist-Fahrzeuge öffnen", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("deepsea.rhib_count", "RHIB Gruppen Anzahl", "Anzahl der zu spawnenden RHIB-Gruppen", "Deep Sea", ConVarType.Int, true, false, 0, 20);
            AddDef("deepsea.rhib_edgemargin", "RHIB Randabstand", "Minimaler Abstand der RHIB-Gruppe vom Deep Sea Rand", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.rhib_mindist", "RHIB Mindestabstand", "Minimaler Abstand zwischen RHIB-Gruppen", "Deep Sea", ConVarType.Float, true, false, 0, 5000);
            AddDef("deepsea.rhib_radius", "RHIB Radius", "Platzierungsradius für RHIB-Abstände", "Deep Sea", ConVarType.Float, true, false, 0, 2000);
            AddDef("deepsea.wipecooldown", "Wipe Cooldown", "Sekunden bevor Deep Sea nach dem Schließen wieder öffnet", "Deep Sea", ConVarType.Float, true, false, 0, 86400);
            AddDef("deepsea.wipeduration", "Wipe Dauer", "Dauer des Deep Sea Events in Sekunden", "Deep Sea", ConVarType.Float, true, false, 0, 86400);
            AddDef("deepsea.wipeendphaseduration", "End-Phase Dauer", "Dauer der finalen Wipe-Phase in Sekunden (schlechtes Wetter etc.)", "Deep Sea", ConVarType.Float, true, false, 0, 86400);
            AddDef("deepsea.wiperadiationphaseduration", "Strahlung Vorlaufzeit", "Sekunden bevor die Strahlung vor dem Wipe einsetzt", "Deep Sea", ConVarType.Float, true, false, 0, 3600);
            AddDef("server.deepseafogofwar", "Fog of War", "Deep Sea Karte mit Fog of War abdecken", "Deep Sea", ConVarType.Bool, true, false);
            AddDef("vehicle.deepseaportal_boundary_force_start_distance", "Portal Grenz-Distanz", "Distanz von der Portalgrenze, ab der die Grenzkraft wirkt", "Deep Sea", ConVarType.Float, true, false, 0, 100);
            AddDef("planterboxstatic.deepsearespawnchecktimer", "Planter Respawn Timer", "Respawn-Check-Timer (Sekunden) für statische Pflanzboxen im Deep Sea", "Deep Sea", ConVarType.Float, true, false, 0, 3600);
            AddDef("playerboat.deepseatransitionpowerdowngraceduration", "Boot Power-Down Grace", "Sekunden Toleranz beim Power-Down während Deep Sea Transition", "Deep Sea", ConVarType.Float, true, false, 0, 60);

            // Deep Sea Admin Commands (nicht als ConVars verwaltbar – per Konsole/RCON ausführen):
            // deepsea.close | deepsea.createdeepsea | deepsea.enterdeepsea | deepsea.leavedeepsea
            // deepsea.open | deepsea.printentitycount | deepsea.printloot | deepsea.printstate
            // deepsea.printtimetowipe | deepsea.settimetonextopening | deepsea.settimetowipe
            // deepsea.spawnfloatingcityhere | deepsea.spawnghostshiphere | deepsea.spawnislandhere
            // deepsea.spawnrhibgrouphere | deepsea.testportalspawnlocation

            // ── Antihack ──
            AddDef("antihack.admincheat", "Admincheat", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.build_inside_check", "Build Inside Check", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.build_losradius", "Build Losradius", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.build_losradius_sleepingbag", "Build Losradius Sleepingbag", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.build_terraincheck", "Build Terraincheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.build_vehiclecheck", "Build Vehiclecheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.explosive_vehicle_parent_damage_deployables", "Explosive Vehicle Parent Damage Deployables", "Should explosives parented to vehicles damage deployables", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.eye_clientframes", "Eye Clientframes", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_distance_parented_mounted_forgiveness", "Eye Distance Parented Mounted Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_forgiveness", "Eye Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_history_forgiveness", "Eye History Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_history_penalty", "Eye History Penalty", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_losradius", "Eye Losradius", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_noclip_cutoff", "Eye Noclip Cutoff", "", "Antihack", ConVarType.Float, false, true);
            AddDef("antihack.eye_noclip_margin", "Eye Noclip Margin", "", "Antihack", ConVarType.Float, false, true);
            AddDef("antihack.eye_penalty", "Eye Penalty", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_protection", "Eye Protection", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.eye_serverframes", "Eye Serverframes", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.eye_terraincheck", "Eye Terraincheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.eye_vehiclecheck", "Eye Vehiclecheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.flyhack_extrusion", "Flyhack Extrusion", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_forgiveness_horizontal", "Flyhack Forgiveness Horizontal", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_forgiveness_horizontal_inertia", "Flyhack Forgiveness Horizontal Inertia", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_forgiveness_vertical", "Flyhack Forgiveness Vertical", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_forgiveness_vertical_inertia", "Flyhack Forgiveness Vertical Inertia", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_margin", "Flyhack Margin", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_maxsteps", "Flyhack Maxsteps", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.flyhack_penalty", "Flyhack Penalty", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_protection", "Flyhack Protection", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.flyhack_reject", "Flyhack Reject", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.flyhack_stepsize", "Flyhack Stepsize", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.flyhack_usecachedstate", "Flyhack Usecachedstate", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.impact_effect_distance_forgiveness", "Impact Effect Distance Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.maxdeltatime", "Maxdeltatime", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.maxdesync", "Maxdesync", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.maxviolation", "Maxviolation", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.melee_clientframes", "Melee Clientframes", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.melee_forgiveness", "Melee Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.melee_losforgiveness", "Melee Losforgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.melee_penalty", "Melee Penalty", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.melee_protection", "Melee Protection", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.melee_serverframes", "Melee Serverframes", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.melee_terraincheck", "Melee Terraincheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.melee_vehiclecheck", "Melee Vehiclecheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.mesh_inside_check_distance", "Mesh Inside Check Distance", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.modelstate", "Modelstate", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.noclip_margin", "Noclip Margin", "", "Antihack", ConVarType.Float, false, true);
            AddDef("antihack.noclip_maxsteps", "Noclip Maxsteps", "", "Antihack", ConVarType.Int, false, true);
            AddDef("antihack.noclip_penalty", "Noclip Penalty", "", "Antihack", ConVarType.Float, false, true);
            AddDef("antihack.noclip_protection", "Noclip Protection", "", "Antihack", ConVarType.Int, false, true);
            AddDef("antihack.noclip_reject", "Noclip Reject", "", "Antihack", ConVarType.Bool, false, true);
            AddDef("antihack.noclip_stepsize", "Noclip Stepsize", "", "Antihack", ConVarType.Float, false, true);
            AddDef("antihack.objectplacement", "Objectplacement", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.projectile_anglechange", "Projectile Anglechange", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_clientframes", "Projectile Clientframes", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_damagedepth", "Projectile Damagedepth", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.projectile_desync", "Projectile Desync", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_distance_forgiveness_minimum", "Projectile Distance Forgiveness Minimum", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_forgiveness", "Projectile Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_impactspawndepth", "Projectile Impactspawndepth", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.projectile_losforgiveness", "Projectile Losforgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_penalty", "Projectile Penalty", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_positionoffset", "Projectile Positionoffset", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.projectile_protection", "Projectile Protection", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.projectile_serverframes", "Projectile Serverframes", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_terraincheck", "Projectile Terraincheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.projectile_trajectory", "Projectile Trajectory", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_trajectory_update", "Projectile Trajectory Update", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.projectile_update_limit", "Projectile Update Limit", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.projectile_vehiclecheck", "Projectile Vehiclecheck", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.projectile_velocitychange", "Projectile Velocitychange", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.relaxationpause", "Relaxationpause", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.relaxationrate", "Relaxationrate", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.rpc_timer_forgiveness", "Rpc Timer Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.rpcstallfade", "Rpcstallfade", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.rpcstallmode", "Rpcstallmode", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.rpcstallthreshold", "Rpcstallthreshold", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.server_occlusion_admin_bypass", "Server Occlusion Admin Bypass", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.server_occlusion_blocked_grid_threshold", "Server Occlusion Blocked Grid Threshold", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.server_occlusion_caching", "Server Occlusion Caching", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.server_occlusion_disable_los", "Server Occlusion Disable Los", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.server_occlusion_disable_sleeper_los", "Server Occlusion Disable Sleeper Los", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.server_occlusion_neighbour_threshold", "Server Occlusion Neighbour Threshold", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.server_occlusion_save_grid", "Server Occlusion Save Grid", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.server_occlusion_use_neighbour_thresholds", "Server Occlusion Use Neighbour Thresholds", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.serverside_fall_damage", "Serverside Fall Damage", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.speedhack_forgiveness", "Speedhack Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.speedhack_forgiveness_inertia", "Speedhack Forgiveness Inertia", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.speedhack_penalty", "Speedhack Penalty", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.speedhack_protection", "Speedhack Protection", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.speedhack_reject", "Speedhack Reject", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.speedhack_slopespeed", "Speedhack Slopespeed", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.terrain_check_geometry", "Terrain Check Geometry", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.terrain_kill", "Terrain Kill", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.terrain_padding", "Terrain Padding", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.terrain_penalty", "Terrain Penalty", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.terrain_protection", "Terrain Protection", "", "Antihack", ConVarType.Int, true, true);
            AddDef("antihack.tick_buffer_noclip_threshold", "Tick Buffer Noclip Threshold", "", "Antihack", ConVarType.Float, false, true);
            AddDef("antihack.tick_buffer_preventions", "Tick Buffer Preventions", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.tick_buffer_reject_threshold", "Tick Buffer Reject Threshold", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.tick_buffer_server_lag_threshold", "Tick Buffer Server Lag Threshold", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.tick_distance_forgiveness", "Tick Distance Forgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.tick_max_distance", "Tick Max Distance", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.tick_max_distance_falling", "Tick Max Distance Falling", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.tick_max_distance_parented", "Tick Max Distance Parented", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.tickhistoryforgiveness", "Tickhistoryforgiveness", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.tickhistorytime", "Tickhistorytime", "", "Antihack", ConVarType.Float, true, true);
            AddDef("antihack.use_legacy_mesh_inside_check", "Use Legacy Mesh Inside Check", "", "Antihack", ConVarType.Bool, true, true);
            AddDef("antihack.userlevel", "Userlevel", "", "Antihack", ConVarType.Int, true, true);

            // ── Chat ──
            AddDef("chat.historysize", "Historysize", "Number of messages to keep in memory for chat history", "Chat", ConVarType.Int, true, false);
            AddDef("chat.localchatrange", "Localchatrange", "", "Chat", ConVarType.Float, true, false);

            // ── Clan / Social ──
            AddDef("clan.enabled", "Enabled", "Enables the clan system if set to true (must be set at boot, requires restart)", "Clan / Social", ConVarType.Bool, false, false);
            AddDef("clan.maxmembercount", "Maxmembercount", "Maximum number of members each clan can have (local backend only!)", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scorefordestroyingbradley", "Scorefordestroyingbradley", "How much score players earn for destroying bradley", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scorefordestroyingtoolcupboards", "Scorefordestroyingtoolcupboards", "How much score players earn for destroying other player's tool cupboards", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scoreforhackingcrates", "Scoreforhackingcrates", "How much score players earn for hacking crates", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scoreforkilledbyplayerinotherclan", "Scoreforkilledbyplayerinotherclan", "How much score players earn for being killed by a player in another clan (this value should be negative)", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scoreforkillingplayerinotherclan", "Scoreforkillingplayerinotherclan", "How much score players earn for killing a player in another clan", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scoreforkillingunarmedplayer", "Scoreforkillingunarmedplayer", "How much score players earn for killing unarmed players (this value should be negative)", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scoreforlootingelitecrate", "Scoreforlootingelitecrate", "How much score players earn for looting an elite crate", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scoreforopeninghackedcrates", "Scoreforopeninghackedcrates", "How much score players earn for opening hacked crates", "Clan / Social", ConVarType.Int, true, false);
            AddDef("clan.scoreforreachingcargoship", "Scoreforreachingcargoship", "How much score players earn for reaching cargo ship", "Clan / Social", ConVarType.Int, false, false);
            AddDef("clan.scoreforrunningexcavator", "Scoreforrunningexcavator", "How much score players earn for running the excavator", "Clan / Social", ConVarType.Int, true, false);
            AddDef("party.maxpartyspawnattempts", "Maxpartyspawnattempts", "", "Clan / Social", ConVarType.Int, true, false);
            AddDef("party.maxpartyspawndistance", "Maxpartyspawndistance", "", "Clan / Social", ConVarType.Int, true, false);
            AddDef("party.nearbypartyspawns", "Nearbypartyspawns", "", "Clan / Social", ConVarType.Bool, true, false);
            AddDef("relationshipmanager.forgetafterminutes", "Forgetafterminutes", "", "Clan / Social", ConVarType.Int, false, false);
            AddDef("relationshipmanager.maxplayerrelationships", "Maxplayerrelationships", "", "Clan / Social", ConVarType.Int, false, false);
            AddDef("relationshipmanager.mugshotupdateinterval", "Mugshotupdateinterval", "", "Clan / Social", ConVarType.Float, false, false);
            AddDef("relationshipmanager.seendistance", "Seendistance", "", "Clan / Social", ConVarType.Float, false, false);

            // ── Companion App ──
            AddDef("app.alarmcooldown", "Alarmcooldown", "Cooldown time before alarms can send another notification (in seconds)", "Companion App", ConVarType.Float, true, false);
            AddDef("app.listenip", "Listenip", "", "Companion App", ConVarType.String, false, false);
            AddDef("app.maxconnections", "Maxconnections", "", "Companion App", ConVarType.Int, true, false);
            AddDef("app.maxconnectionsperip", "Maxconnectionsperip", "", "Companion App", ConVarType.Int, false, false);
            AddDef("app.maxmessagesize", "Maxmessagesize", "", "Companion App", ConVarType.Int, true, false);
            AddDef("app.notifications", "Notifications", "Enables sending push notifications", "Companion App", ConVarType.Bool, true, false);
            AddDef("app.port", "Port", "", "Companion App", ConVarType.Int, false, false);
            AddDef("app.publicip", "Publicip", "", "Companion App", ConVarType.String, false, false);
            AddDef("app.queuelimit", "Queuelimit", "Max number of queued messages - set to 0 to disable message processing", "Companion App", ConVarType.Int, true, false);
            AddDef("app.update", "Update", "Disables updating entirely - emergency use only", "Companion App", ConVarType.Bool, true, false);

            // ── Crafting ──
            AddDef("craft.instant", "Instant", "", "Crafting", ConVarType.Bool, true, false);

            // ── Debug / Internal ──
            AddDef("adventcalendar.overrideadventcalendarday", "Overrideadventcalendarday", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("adventcalendar.overrideadventcalendarmonth", "Overrideadventcalendarmonth", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("ai.logissues", "Logissues", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("ai.npc_speed_sprint", "Npc Speed Sprint", "npc_speed_walk define the speed of an npc when in the sprint state, and should be a number between 0 and 1. (Default: 1.0)", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("aithinkmanager.animalframebudgetms", "Animalframebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("aithinkmanager.framebudgetms", "Framebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("aithinkmanager.petframebudgetms", "Petframebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("antihack.debuglevel", "Debuglevel", "", "Debug / Internal", ConVarType.Int, true, true);
            AddDef("antihack.enforcementlevel", "Enforcementlevel", "", "Debug / Internal", ConVarType.Int, true, true);
            AddDef("antihack.eye_noclip_backtracking", "Eye Noclip Backtracking", "", "Debug / Internal", ConVarType.Float, false, true);
            AddDef("antihack.forceposition", "Forceposition", "", "Debug / Internal", ConVarType.Bool, true, true);
            AddDef("antihack.melee_backtracking", "Melee Backtracking", "", "Debug / Internal", ConVarType.Float, true, true);
            AddDef("antihack.projectile_backtracking", "Projectile Backtracking", "", "Debug / Internal", ConVarType.Float, true, true);
            AddDef("antihack.reporting", "Reporting", "", "Debug / Internal", ConVarType.Bool, false, true);
            AddDef("antihack.terrain_timeslice", "Terrain Timeslice", "", "Debug / Internal", ConVarType.Int, true, true);
            AddDef("autoturret.scan_budget_ms", "Scan Budget Ms", "How many milliseconds to spend on target scanning per frame", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("baseboat.debug_eject_ai", "Debug Eject Ai", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("basefishingrod.forcefail", "Forcefail", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("basefishingrod.forcesuccess", "Forcesuccess", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("basepet.movementupdatebudgetms", "Movementupdatebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("baseplayer.botcolliderframebudgetms", "Botcolliderframebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("baseplayer.lifestoryframebudgetms", "Lifestoryframebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("baseplayer.relationshipupdatequeueframebudgetms", "Relationshipupdatequeueframebudgetms", "", "Debug / Internal", ConVarType.Float, false, false);
            AddDef("batching.verbose", "Verbose", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("beeswarmai.think_budget_ms", "Think Budget Ms", "How many milliseconds to spend on thinking per frame", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("boatai.boat_ai_frame_budget_ms", "Boat Ai Frame Budget Ms", "How long per frame to spend on boat ai", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("boatai.draw_debugs", "Draw Debugs", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("boatai.print_debugs", "Print Debugs", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("boatbuildingstation.logboatbuildingevents", "Logboatbuildingevents", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("boombox.backtracklength", "Backtracklength", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("camerarenderer.completionframebudgetms", "Completionframebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("cargoship.docking_debug", "Docking Debug", "", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("cctv.inputbudgetms", "Inputbudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("commandblock.commands_enabled", "Commands Enabled", "Can command blocks execute commands", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("commandblock.log_executions", "Log Executions", "Print a log message when a command block is executed", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("commandblock.use_player", "Use Player", "If enabled, commands from command blocks will run using the last player who set them, allowing for a wider range of commands to be used", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("convartimedprefabspawner.prefab_despawn_time", "Prefab Despawn Time", "Time in seconds before spawned prefabs are despawned. Set to 0 to disable despawning.", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("convartimedprefabspawner.prefab_spawn_interval", "Prefab Spawn Interval", "Time in seconds between prefab spawns. Set to 0 to disable spawning.", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("convartimedprefabspawner.prefab_spawn_interval_variance", "Prefab Spawn Interval Variance", "Variance in seconds to add/subtract from the spawn interval", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("convartimedprefabspawner.prefab_spawn_random_position_offset", "Prefab Spawn Random Position Offset", "Maximum random offset (sphere radius) from the spawner's position when spawning prefabs", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("convartimedprefabspawner.prefab_spawn_random_rotation", "Prefab Spawn Random Rotation", "If true, spawned prefabs will have a random rotation", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("creative.alwaysonenabled", "Alwaysonenabled", "", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("debug.debugclippingchecks", "Debugclippingchecks", "Shows debug info for what objects are causing clipping checks to fail.", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("debug.debugdismounts", "Debugdismounts", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("debug.printmissionspeakinfo", "Printmissionspeakinfo", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("decay.debug", "Debug", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("decay.delay_override", "Delay Override", "When set to a value above 0 everything will decay with this delay", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("decay.duration_override", "Duration Override", "When set to a value above 0 everything will decay with this duration", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("decay.outside_test_range", "Outside Test Range", "Maximum distance to test to see if a structure is outside, higher values are slower but accurate for huge buildings", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("demo.recordlist", "Recordlist", "", "Debug / Internal", ConVarType.String, true, false);
            AddDef("demo.splitmegabytes", "Splitmegabytes", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("demo.splitseconds", "Splitseconds", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("drone.altitudespeedoverride", "Altitudespeedoverride", "If greater than zero, overrides the drone's vertical movement speed", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("drone.movementspeedoverride", "Movementspeedoverride", "If greater than zero, overrides the drone's planar movement speed", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("droppeditem.underwater_drag_budget_ms", "Underwater Drag Budget Ms", "How many milliseconds to spend on updating underwater drag levels", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("electricbattery.dischargebudgetms", "Dischargebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("global.cinematicgingerbreadcorpses", "Cinematicgingerbreadcorpses", "When enabled a player wearing a gingerbread suit will gib like the gingerbread NPC's", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("global.disablebagdropping", "Disablebagdropping", "Disables the backpacks that appear after a corpse times out", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("global.forceunloadbundles", "Forceunloadbundles", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("global.legacymonumentnotifications", "Legacymonumentnotifications", "Forces old monument event notification behaviour (UI popup, no sounds)", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("global.maxspraysperplayer", "Maxspraysperplayer", "If a player sprays more than this, the oldest spray will be destroyed. 0 will disable", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("global.maxthreads", "Maxthreads", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("global.perf", "Perf", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("global.sprayduration", "Sprayduration", "Base time (in seconds) that sprays last", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("global.sprayoutofauthmultiplier", "Sprayoutofauthmultiplier", "Multiplier applied to SprayDuration if a spray isn't in the sprayers auth (cannot go above 1f)", "Debug / Internal", ConVarType.Float, false, false);
            AddDef("global.updatenetworkpositionwithdebugcamerawhilespectating", "Updatenetworkpositionwithdebugcamerawhilespectating", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("growableentity.framebudgetms", "Framebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("guntrap.gun_trap_budget_ms", "Gun Trap Budget Ms", "How many milliseconds to spend on target scanning per frame", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("ioentity.backtracking", "Backtracking", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("ioentity.debugbudget", "Debugbudget", "Print out what is taking so long in the IO frame budget", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("ioentity.debugbudgetthreshold", "Debugbudgetthreshold", "Ignore frames with a lower ms than this while debugBudget is active", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("ioentity.framebudgetelectrichighpriorityms", "Framebudgetelectrichighpriorityms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("ioentity.framebudgetelectriclowpriorityms", "Framebudgetelectriclowpriorityms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("ioentity.framebudgetfluidms", "Framebudgetfluidms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("ioentity.framebudgetgenericms", "Framebudgetgenericms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("ioentity.framebudgetindustrialms", "Framebudgetindustrialms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("ioentity.framebudgetkineticms", "Framebudgetkineticms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("junkpilewater.framebudgetms", "Framebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("net.global_network_debug", "Global Network Debug", "Toggle printing time taken to send all global entities to client when they connect", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("net.globalnetworkedbases", "Globalnetworkedbases", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("net.limit_global_update_broadcast", "Limit Global Update Broadcast", "(default) true = only broadcast to clients with global networking enabled, false = broadcast to every client regardless", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("net.network_group_debug", "Network Group Debug", "Toggle checking network group bounds whenever an entity changes its network group", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("net.visdebug", "Visdebug", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("net.visibilityradiusdeepsea", "Visibilityradiusdeepsea", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("net.visibilityradiusfaroverride", "Visibilityradiusfaroverride", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("net.visibilityradiusnearoverride", "Visibilityradiusnearoverride", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("nexus.logging", "Logging", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("physics.allowhorsetempragdoll", "Allowhorsetempragdoll", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("physics.allowplayertempragdoll", "Allowplayertempragdoll", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("physics.batchsynctransforms", "Batchsynctransforms", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("physics.droppedmode", "Droppedmode", "The collision detection mode that dropped items and corpses should use", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("physics.groundwatchdebug", "Groundwatchdebug", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("physics.groundwatchdelay", "Groundwatchdelay", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("physics.groundwatchfails", "Groundwatchfails", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("physics.sendeffects", "Sendeffects", "Send effects to clients when physics objects collide", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("physics.serverragdollmode", "Serverragdollmode", "The collision detection mode that server-side ragdolls should use", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("physics.towingmaxlinearaccelfromjoint", "Towingmaxlinearaccelfromjoint", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("physicstumblingentity.angular_drag_override", "Angular Drag Override", "Override for rigidbody angular drag. Set to -1 to disable.", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("physicstumblingentity.drag_override", "Drag Override", "Override for rigidbody drag. Set to -1 to disable.", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("physicstumblingentity.max_tumbling_force", "Max Tumbling Force", "Maximum force applied on collision to cause tumbling", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("physicstumblingentity.min_tumbling_force", "Min Tumbling Force", "Minimum force applied on collision to cause tumbling", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("physicstumblingentity.tumbling_force_cone_angle", "Tumbling Force Cone Angle", "Cone angle in degrees for randomizing tumbling force direction", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("physicstumblingentity.velocity_threshold_for_tumbling_force", "Velocity Threshold For Tumbling Force", "Minimum velocity required for an object to get tumbling force applied on collision", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("planterbox.outsidetestdistance", "Outsidetestdistance", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("playerinventory.forcebirthday", "Forcebirthday", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("pool.debug", "Debug", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("pool.enabled", "Enabled", "", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("pool.mode", "Mode", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("pool.prewarm", "Prewarm", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("profile.quiet", "Quiet", "Controls whether perfsnapshot commands emit chat messages", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("rcon.print", "Print", "If true, RCON commands will be printed in the console", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("ridablehorse.debug", "Debug", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("sentry.debugpreventduplicates", "Debugpreventduplicates", "Prevents auto turrets getting added more than once to the IO queue", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("server.combatlogdelay", "Combatlogdelay", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("server.combatlogsize", "Combatlogsize", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("server.drawpuzzleresets", "Drawpuzzleresets", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("server.enforcepipechecksonbuildingblockchanges", "Enforcepipechecksonbuildingblockchanges", "Whether to check for illegal industrial pipes when changing building block states (roof bunkers)", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("server.explosive_testing_mode", "Explosive Testing Mode", "Lower damage of explosives to 1 and allow them to be triggered multiple times", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("server.filefolderoverride", "Filefolderoverride", "", "Debug / Internal", ConVarType.String, true, false);
            AddDef("server.foodspoilingbudgetms", "Foodspoilingbudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("server.hopperanimationbudgetms", "Hopperanimationbudgetms", "How long per frame to spend animating items moving into the hopper (will be instant if <= 0)", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("server.industrialframebudgetms", "Industrialframebudgetms", "How long per frame to spend on industrial jobs", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("server.logoimage", "Logoimage", "", "Debug / Internal", ConVarType.String, true, false);
            AddDef("server.monumentpuzzleresetradiationoverride", "Monumentpuzzleresetradiationoverride", "Force enable radiation in monument puzzles to confirm they work", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("server.ovencookbudgetms", "Ovencookbudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("server.packetlog_enabled", "Packetlog Enabled", "", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("server.ping_region_code_override", "Ping Region Code Override", "", "Debug / Internal", ConVarType.String, true, false);
            AddDef("server.printreportstoconsole", "Printreportstoconsole", "Should F7 reports from players be printed to console", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("server.rpclog_enabled", "Rpclog Enabled", "", "Debug / Internal", ConVarType.Bool, false, false);
            AddDef("server.saveframebudget", "Saveframebudget", "MS per frame to spend warming up entity save caches", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("simpleshark.forcesurfaceamount", "Forcesurfaceamount", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("slotmachine.forcepayoutindex", "Forcepayoutindex", "", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("solarpanel.sunupdatebudgetms", "Sunupdatebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("spawn.loot_population_test", "Loot Population Test", "If set the loot spawn system will consider this the player count, not the actual player count. Useful for testing", "Debug / Internal", ConVarType.Int, true, false);
            AddDef("stability.log_ground_missing_death", "Log Ground Missing Death", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("stability.log_stability_death", "Log Stability Death", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("stability.log_stability_updates", "Log Stability Updates", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("treemanager.playerbudgetms", "Playerbudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("treemanager.updatebudgetms", "Updatebudgetms", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("tutorialisland.enforcetrespasschecks", "Enforcetrespasschecks", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("tutorialisland.overridetutoriallocation", "Overridetutoriallocation", "Will place the tutorial as close as possible to this pos, only for debugging", "Debug / Internal", ConVarType.String, true, false);
            AddDef("vehicle.world_boundary_force_offset", "World Boundary Force Offset", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("vehicle.world_boundary_force_start_distance", "World Boundary Force Start Distance", "", "Debug / Internal", ConVarType.Float, true, false);
            AddDef("vis.attack", "Attack", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("vis.damage", "Damage", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("vis.hitboxes", "Hitboxes", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("vis.lineofsight", "Lineofsight", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("vis.protection", "Protection", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("vis.sense", "Sense", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("vis.triggers", "Triggers", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("vis.weakspots", "Weakspots", "", "Debug / Internal", ConVarType.Bool, true, false);
            AddDef("wipetimer.daystoaddtest", "Daystoaddtest", "", "Debug / Internal", ConVarType.Int, false, false);
            AddDef("wipetimer.hourstoaddtest", "Hourstoaddtest", "", "Debug / Internal", ConVarType.Float, false, false);
            AddDef("wipetimer.wipecronoverride", "Wipecronoverride", "Custom cron expression for the wipe schedule. Overrides all other convars (except wipeUnixTimestampOverride) if set. Uses Cronos as a parser: https://github.com/HangfireIO/Cronos/", "Debug / Internal", ConVarType.String, false, false);
            AddDef("wipetimer.wipeunixtimestampoverride", "Wipeunixtimestampoverride", "Unix timestamp (seconds) for the upcoming wipe. Overrides all other convars if set to a time in the future.", "Debug / Internal", ConVarType.Int, false, false);

            // ── Decay ──
            AddDef("decay.bracket_0_blockcount", "Bracket 0 Blockcount", "Number of blocks in the 1st upkeep bracket", "Decay", ConVarType.Int, true, false);
            AddDef("decay.bracket_0_costfraction", "Bracket 0 Costfraction", "Blocks in the 1st upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.bracket_0_doorcount", "Bracket 0 Doorcount", "Number of doors in the 1st upkeep bracket", "Decay", ConVarType.Int, true, false);
            AddDef("decay.bracket_0_doorfraction", "Bracket 0 Doorfraction", "Doors in the 1st upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.bracket_1_blockcount", "Bracket 1 Blockcount", "Number of blocks in the 2nd upkeep bracket", "Decay", ConVarType.Int, true, false);
            AddDef("decay.bracket_1_costfraction", "Bracket 1 Costfraction", "Blocks in the 2nd upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.bracket_1_doorcount", "Bracket 1 Doorcount", "Number of doors in the 2nd upkeep bracket", "Decay", ConVarType.Int, true, false);
            AddDef("decay.bracket_1_doorfraction", "Bracket 1 Doorfraction", "Doors in the 2nd upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.bracket_2_blockcount", "Bracket 2 Blockcount", "The number of blocks in the 3rd upkeep bracket", "Decay", ConVarType.Int, true, false);
            AddDef("decay.bracket_2_costfraction", "Bracket 2 Costfraction", "Blocks in the 3rd upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.bracket_2_doorcount", "Bracket 2 Doorcount", "The number of doors in the 3rd upkeep bracket", "Decay", ConVarType.Int, true, false);
            AddDef("decay.bracket_2_doorfraction", "Bracket 2 Doorfraction", "Doors in the 3rd upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.bracket_3_costfraction", "Bracket 3 Costfraction", "Blocks in the 4th upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.bracket_3_doorfraction", "Bracket 3 Doorfraction", "Doors in the 4th upkeep bracket will cost this value per day to maintain", "Decay", ConVarType.Float, true, false);
            AddDef("decay.delay_metal", "Delay Metal", "How long should this building grade decay be delayed when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.delay_stone", "Delay Stone", "How long should this building grade decay be delayed when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.delay_toptier", "Delay Toptier", "How long should this building grade decay be delayed when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.delay_twig", "Delay Twig", "How long should this building grade decay be delayed when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.delay_wood", "Delay Wood", "How long should this building grade decay be delayed when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.duration_metal", "Duration Metal", "How long should this building grade take to decay when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.duration_stone", "Duration Stone", "How long should this building grade take to decay when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.duration_toptier", "Duration Toptier", "How long should this building grade take to decay when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.duration_twig", "Duration Twig", "How long should this building grade take to decay when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.duration_wood", "Duration Wood", "How long should this building grade take to decay when not protected by upkeep, in hours", "Decay", ConVarType.Float, true, false);
            AddDef("decay.upkeep_grief_protection", "Upkeep Grief Protection", "How many minutes can the upkeep cost last after the cupboard was destroyed? default : 1440 (24 hours)", "Decay", ConVarType.Float, true, false);
            AddDef("decay.upkeep_heal_scale", "Upkeep Heal Scale", "Scale at which objects heal when upkeep conditions are met, default of 1 is same rate at which they decay", "Decay", ConVarType.Float, true, false);
            AddDef("decay.upkeep_inside_decay_scale", "Upkeep Inside Decay Scale", "Scale at which objects decay when they are inside, default of 0.1", "Decay", ConVarType.Float, true, false);
            AddDef("decay.upkeep_period_minutes", "Upkeep Period Minutes", "How many minutes does the upkeep cost last? default : 1440 (24 hours)", "Decay", ConVarType.Float, true, false);
            AddDef("decay.use_door_upkeep_brackets", "Use Door Upkeep Brackets", "Should doors have their own upkeep brackets separate from building blocks", "Decay", ConVarType.Bool, true, false);
            AddDef("decayentity.demolish_seconds", "Demolish Seconds", "", "Decay", ConVarType.Int, true, false);

            // ── Elektrik ──
            AddDef("ioentity.responsetime", "Responsetime", "", "Elektrik", ConVarType.Float, true, false);

            // ── Events ──
            AddDef("basefirework.maxactivefireworks", "Maxactivefireworks", "", "Events", ConVarType.Int, true, false);
            AddDef("bigwheelgame.spinfrequencyseconds", "Spinfrequencyseconds", "", "Events", ConVarType.Float, true, false);
            AddDef("bradley.respawndelayvariance", "Respawndelayvariance", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.deployattackdistancemax", "Deployattackdistancemax", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.deployhealthrangemax", "Deployhealthrangemax", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.deployhealthrangemin", "Deployhealthrangemin", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.deployinterval", "Deployinterval", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.deployondamagecheckinterval", "Deployondamagecheckinterval", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.killscientistsonbradleydeath", "Killscientistsonbradleydeath", "", "Events", ConVarType.Bool, true, false);
            AddDef("bradleyapc.mountafternotattackedduration", "Mountafternotattackedduration", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.mountafternotfiredduration", "Mountafternotfiredduration", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.mountafternottargetsduration", "Mountafternottargetsduration", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.scientistredeploymentmininterval", "Scientistredeploymentmininterval", "", "Events", ConVarType.Float, true, false);
            AddDef("bradleyapc.usesmokegrenades", "Usesmokegrenades", "", "Events", ConVarType.Bool, true, false);
            AddDef("cargoship.cargo_escape_boat_rhib", "Cargo Escape Boat Rhib", "", "Events", ConVarType.Bool, false, false);
            AddDef("cargoship.dock_time", "Dock Time", "", "Events", ConVarType.Float, false, false);
            AddDef("cargoship.egress_duration_minutes", "Egress Duration Minutes", "", "Events", ConVarType.Float, false, false);
            AddDef("cargoship.event_duration_minutes", "Event Duration Minutes", "", "Events", ConVarType.Float, false, false);
            AddDef("cargoship.event_enabled", "Event Enabled", "", "Events", ConVarType.Bool, false, false);
            AddDef("cargoship.loot_round_spacing_minutes", "Loot Round Spacing Minutes", "", "Events", ConVarType.Float, false, false);
            AddDef("cargoship.loot_rounds", "Loot Rounds", "", "Events", ConVarType.Int, false, false);
            AddDef("cargoship.refresh_loot_on_dock", "Refresh Loot On Dock", "", "Events", ConVarType.Bool, false, false);
            AddDef("cargoship.should_dock", "Should Dock", "", "Events", ConVarType.Bool, false, false);
            AddDef("egghuntevent.includebots", "Includebots", "Will spawn eggs for bots, only for debug purposes - don't enable it!", "Events", ConVarType.Bool, true, false);
            AddDef("eventschedulewipeoffset.hoursbeforewiperealtime", "Hoursbeforewiperealtime", "", "Events", ConVarType.Float, false, false);
            AddDef("halloween.enabled", "Enabled", "", "Events", ConVarType.Bool, false, false);
            AddDef("halloween.murdererpopulation", "Murdererpopulation", "Population active on the server, per square km", "Events", ConVarType.Float, true, false);
            AddDef("halloween.scarecrow_beancan_vs_player_dmg_modifier", "Scarecrow Beancan Vs Player Dmg Modifier", "Modified damage from beancan explosion vs players (Default: 0.1).", "Events", ConVarType.Float, true, false);
            AddDef("halloween.scarecrow_body_dmg_modifier", "Scarecrow Body Dmg Modifier", "Modifier to how much damage scarecrows take to the body. (Default: 0.25)", "Events", ConVarType.Float, true, false);
            AddDef("halloween.scarecrow_chase_stopping_distance", "Scarecrow Chase Stopping Distance", "Stopping distance for destinations set while chasing a target (Default: 0.5)", "Events", ConVarType.Float, true, false);
            AddDef("halloween.scarecrow_throw_beancan_global_delay", "Scarecrow Throw Beancan Global Delay", "The delay globally on a server between each time a scarecrow throws a beancan (Default: 8 seconds).", "Events", ConVarType.Float, true, false);
            AddDef("halloween.scarecrowpopulation", "Scarecrowpopulation", "Population active on the server, per square km", "Events", ConVarType.Float, true, false);
            AddDef("halloween.scarecrows_throw_beancans", "Scarecrows Throw Beancans", "Scarecrows can throw beancans (Default: true).", "Events", ConVarType.Bool, true, false);
            AddDef("halloweendungeon.lifetime", "Lifetime", "How long each active dungeon should last before dying", "Events", ConVarType.Float, true, false);
            AddDef("halloweendungeon.population", "Population", "Population active on the server", "Events", ConVarType.Float, true, false);
            AddDef("patrolhelicopterai.flee_damage_percentage", "Flee Damage Percentage", "", "Events", ConVarType.Float, true, false);
            AddDef("patrolhelicopterai.monument_crash", "Monument Crash", "", "Events", ConVarType.Bool, true, false);
            AddDef("patrolhelicopterai.use_danger_zones", "Use Danger Zones", "", "Events", ConVarType.Bool, true, false);
            AddDef("santasleigh.altitudeaboveterrain", "Altitudeaboveterrain", "", "Events", ConVarType.Float, true, false);
            AddDef("santasleigh.desiredaltitude", "Desiredaltitude", "", "Events", ConVarType.Float, true, false);
            AddDef("waypointrace.racetimeout", "Racetimeout", "How long a race can go until it times out (in seconds)", "Events", ConVarType.Float, true, false);
            AddDef("xmas.enabled", "Enabled", "", "Events", ConVarType.Bool, false, false);
            AddDef("xmas.giftsperplayer", "Giftsperplayer", "", "Events", ConVarType.Int, true, false);
            AddDef("xmas.spawnattempts", "Spawnattempts", "", "Events", ConVarType.Int, true, false);
            AddDef("xmas.spawnrange", "Spawnrange", "", "Events", ConVarType.Float, true, false);
            AddDef("xmasdungeon.playerdetectrange", "Playerdetectrange", "How far we detect players from our inside/outside", "Events", ConVarType.Float, true, false);
            AddDef("xmasdungeon.xmaslifetime", "Xmaslifetime", "How long each active dungeon should last before dying", "Events", ConVarType.Float, true, false);
            AddDef("xmasdungeon.xmaspopulation", "Xmaspopulation", "Population active on the server", "Events", ConVarType.Float, true, false);

            // ── Fahrzeuge ──
            AddDef("baseboat.do_shore_drift", "Do Shore Drift", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("baseboat.drift_speed", "Drift Speed", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("baseboat.generate_paths", "Generate Paths", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("basesiegeweapon.outsidedecayminutes", "Outsidedecayminutes", "How many minutes before a siege weapon loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("basesubmarine.deepwaterdecayminutes", "Deepwaterdecayminutes", "How long before a submarine loses all its health while in deep water", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("basesubmarine.outsidedecayminutes", "Outsidedecayminutes", "How long before a submarine loses all its health while outside. If it's in deep water, deepwaterdecayminutes is used", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("basesubmarine.oxygenminutes", "Oxygenminutes", "How long a submarine can stay underwater until players start taking damage from low oxygen", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("batteringram.maxbuildingblockgrade", "Maxbuildingblockgrade", "", "Fahrzeuge", ConVarType.Int, true, false);
            AddDef("bike.doplayerdamage", "Doplayerdamage", "Can bike crashes cause damage or death to the rider?", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("bike.motorbikemonumentpopulation", "Motorbikemonumentpopulation", "Motorbike population in monuments", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("bike.outsidedecayminutes", "Outsidedecayminutes", "How long before a bike loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("bike.pedalmonumentpopulation", "Pedalmonumentpopulation", "Pedal bike population in monuments", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("bike.pedalroadsidepopulation", "Pedalroadsidepopulation", "Pedal bike population active on the server (roadside spawns)", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("bike.playerdamageragdolltheshold", "Playerdamageragdolltheshold", "Amount of collision damage on a bike required to ragdoll the player", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("boatai.allow_sleeping", "Allow Sleeping", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("boatai.avoidance_update_interval", "Avoidance Update Interval", "How often to update the avoidance cache. Lower number means a more accurate cache at the expensive of performance.", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("boatai.max_speed_percentage", "Max Speed Percentage", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("boatai.seconds_until_sleep", "Seconds Until Sleep", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("boatbuildingblock.forwarddamagetoparentboat", "Forwarddamagetoparentboat", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("boatbuildingblockdecay.decaydelayminutes", "Decaydelayminutes", "Multiplied by the base BuildingBlockDecay duration", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("boatbuildingblockdecay.decaydurationmultiplier", "Decaydurationmultiplier", "Multiplied by the base BuildingBlockDecay duration", "Fahrzeuge", ConVarType.Float, false, false);
            AddDef("boatbuildingstation.autocloseplayercheckinterval", "Autocloseplayercheckinterval", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("boatbuildingstation.autocloseplayerchecktriggercount", "Autocloseplayerchecktriggercount", "", "Fahrzeuge", ConVarType.Int, true, false);
            AddDef("boatbuildingstation.globaleditfinishuseinterval", "Globaleditfinishuseinterval", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("buoyancy.use_batching", "Use Batching", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("cannon.ignore_boat_mount_restrictions", "Ignore Boat Mount Restrictions", "Allows mounting cannons outside of boats for testing.", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("drone.disablesamtargeting", "Disablesamtargeting", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("hotairballoon.minimumaltitudeterrain", "Minimumaltitudeterrain", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("hotairballoon.outsidedecayminutes", "Outsidedecayminutes", "How long before a HAB loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("hotairballoon.population", "Population", "Population active on the server", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("hotairballoon.serviceceiling", "Serviceceiling", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("minicopter.population", "Population", "Population active on the server", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("modularcar.outsidedecayminutes", "Outsidedecayminutes", "How many minutes before a ModularCar loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("modularcar.population", "Population", "Population active on the server", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("motorrowboat.decaystartdelayminutes", "Decaystartdelayminutes", "How long until decay begins after the boat was last used", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("motorrowboat.deepwaterdecayminutes", "Deepwaterdecayminutes", "How long before a boat loses all its health while in deep water", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("motorrowboat.outsidedecayminutes", "Outsidedecayminutes", "How long before a boat loses all its health while outside. If it's in deep water, deepwaterdecayminutes is used", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("motorrowboat.population", "Population", "Population active on the server", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerboat.aboardplayercheckinterval", "Aboardplayercheckinterval", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerboat.anchoreddriftdelayseconds", "Anchoreddriftdelayseconds", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerboat.corpseseconds", "Corpseseconds", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerboat.decayminutes", "Decayminutes", "How long before a boat loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerboat.decaystartdelayminutes", "Decaystartdelayminutes", "How long until decay begins after the boat was last used", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerboat.enginepositioninfluences", "Enginepositioninfluences", "0 - 1", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerboat.powerdownonnoplayers", "Powerdownonnoplayers", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("playerboat.sailpositioninfluence", "Sailpositioninfluence", "0 - 1", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerhelicopter.insidedecayminutes", "Insidedecayminutes", "How long before a player helicopter loses all its health while indoors", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("playerhelicopter.outsidedecayminutes", "Outsidedecayminutes", "How long before a player helicopter loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("rhib.rhibpopulation", "Rhibpopulation", "Population active on the server", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("scraptransporthelicopter.population", "Population", "Population active on the server", "Fahrzeuge", ConVarType.Float, false, false);
            AddDef("snowmobile.allowpassengeronly", "Allowpassengeronly", "Allow mounting as a passenger when there's no driver", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("snowmobile.allterrain", "Allterrain", "If true, snowmobile goes fast on all terrain types", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("snowmobile.outsidedecayminutes", "Outsidedecayminutes", "How long before a snowmobile loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("traincar.decayminutes", "Decayminutes", "How long before a train car despawns", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("traincar.killofftracktrains", "Killofftracktrains", "Should train cars that are not spawned near train tracks be killed instantly (default = true)", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("traincar.population", "Population", "Population active on the server", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("traincar.trainturretinaccuratepervelocity", "Trainturretinaccuratepervelocity", "Chance to miss per m/s of velocity for turrets shooting players on moving trains", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("traincar.wagons_per_engine", "Wagons Per Engine", "Ratio of wagons to train engines that spawn", "Fahrzeuge", ConVarType.Int, true, false);
            AddDef("traincarunloadable.decayminutesafterunload", "Decayminutesafterunload", "How long before an unloadable train car despawns afer being unloaded", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("traincouplingcontroller.max_couple_speed", "Max Couple Speed", "Maximum difference in velocity for train cars to couple", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("tugboat.tugcorpseseconds", "Tugcorpseseconds", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("tugboat.tugdecayminutes", "Tugdecayminutes", "How long before a tugboat loses all its health while outside", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("tugboat.tugdecaystartdelayminutes", "Tugdecaystartdelayminutes", "How long until decay begins after the tugboat was last used", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("vehicle.boat_corpse_seconds", "Boat Corpse Seconds", "", "Fahrzeuge", ConVarType.Float, true, false);
            AddDef("vehicle.carwrecks", "Carwrecks", "Determines whether modular cars turn into wrecks when destroyed, or just immediately gib. Default: true", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("vehicle.cinematictrains", "Cinematictrains", "If true, trains always explode when destroyed, and hitting a barrier always destroys the train immediately. Default: false", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("vehicle.disable_wheels_when_sleeping", "Disable Wheels When Sleeping", "", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("vehicle.trainskeeprunning", "Trainskeeprunning", "Determines whether trains stop automatically when there's no-one on them. Default: false", "Fahrzeuge", ConVarType.Bool, true, false);
            AddDef("vehicle.vehiclesdroploot", "Vehiclesdroploot", "Determines whether vehicles drop storage items when destroyed. Default: true", "Fahrzeuge", ConVarType.Bool, true, false);

            // ── Farming ──
            AddDef("beehive.updatehiveinterval", "Updatehiveinterval", "How long before a Beehive will update", "Farming", ConVarType.Float, true, false);
            AddDef("beehive.updatehivestatsinterval", "Updatehivestatsinterval", "How long before the Beehive will perform temperature and inside checks", "Farming", ConVarType.Float, true, false);
            AddDef("beehive.xpincreaseperhoneycomb", "Xpincreaseperhoneycomb", "How much the Nucleus's XP should be increased per honeycomb generated", "Farming", ConVarType.Int, true, false);
            AddDef("planterboxstatic.favourablegenechance", "Favourablegenechance", "Chance of a favourable gene being picked [0-1]. Setting this to 0 does not ensure no favourable genes are picked up, but it greatly reduces the chances.", "Farming", ConVarType.Float, true, false);

            // ── Gebäude ──
            AddDef("construct.frameminutes", "Frameminutes", "", "Gebäude", ConVarType.Float, true, false);
            AddDef("stability.accuracy", "Accuracy", "", "Gebäude", ConVarType.Float, true, false);
            AddDef("stability.collapse", "Collapse", "", "Gebäude", ConVarType.Float, true, false);
            AddDef("stability.stabilityqueue", "Stabilityqueue", "", "Gebäude", ConVarType.Float, true, false);
            AddDef("stability.strikes", "Strikes", "", "Gebäude", ConVarType.Int, true, false);
            AddDef("stability.surroundingsqueue", "Surroundingsqueue", "", "Gebäude", ConVarType.Float, true, false);
            AddDef("stability.verbose", "Verbose", "", "Gebäude", ConVarType.Int, true, false);

            // ── Inventar ──
            AddDef("inventory.stackable_item_ownership", "Stackable Item Ownership", "", "Inventar", ConVarType.Bool, false, false);
            AddDef("itemmanager.enablepooling", "Enablepooling", "", "Inventar", ConVarType.Bool, true, false);
            AddDef("playerinventory.directionaldropenabled", "Directionaldropenabled", "", "Inventar", ConVarType.Bool, false, false);

            // ── Kamera / CCTV ──
            AddDef("camerarenderer.enabled", "Enabled", "", "Kamera / CCTV", ConVarType.Bool, false, false);
            AddDef("camerarenderer.entitymaxage", "Entitymaxage", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.entitymaxdistance", "Entitymaxdistance", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.farplane", "Farplane", "", "Kamera / CCTV", ConVarType.Float, true, false);
            AddDef("camerarenderer.height", "Height", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.layermask", "Layermask", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.maxraysperframe", "Maxraysperframe", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.maxrendersperframe", "Maxrendersperframe", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.nearplane", "Nearplane", "", "Kamera / CCTV", ConVarType.Float, true, false);
            AddDef("camerarenderer.playermaxdistance", "Playermaxdistance", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.playernamemaxdistance", "Playernamemaxdistance", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.renderinterval", "Renderinterval", "", "Kamera / CCTV", ConVarType.Float, true, false);
            AddDef("camerarenderer.samplesperrender", "Samplesperrender", "", "Kamera / CCTV", ConVarType.Int, true, false);
            AddDef("camerarenderer.verticalfov", "Verticalfov", "", "Kamera / CCTV", ConVarType.Float, true, false);
            AddDef("camerarenderer.width", "Width", "", "Kamera / CCTV", ConVarType.Int, true, false);

            // ── Kommunikation ──
            AddDef("telephonemanager.maxcalllength", "Maxcalllength", "", "Kommunikation", ConVarType.Int, true, false);
            AddDef("telephonemanager.maxconcurrentcalls", "Maxconcurrentcalls", "", "Kommunikation", ConVarType.Int, true, false);

            // ── Loot ──
            AddDef("basemetaldetector.detectlongrangetick", "Detectlongrangetick", "", "Loot", ConVarType.Float, true, false);
            AddDef("basemetaldetector.detectminmovementdistance", "Detectminmovementdistance", "", "Loot", ConVarType.Float, true, false);
            AddDef("basemetaldetector.nearestdistancetick", "Nearestdistancetick", "", "Loot", ConVarType.Float, true, false);
            AddDef("burieditems.burieditemweight", "Burieditemweight", "Metal detector loot weight is 100.", "Loot", ConVarType.Int, true, false);
            AddDef("burieditems.buryitemchance", "Buryitemchance", "[0.0 to 1.0]", "Loot", ConVarType.Float, true, false);
            AddDef("burieditems.expirytime", "Expirytime", "Time in seconds before an item expires.", "Loot", ConVarType.Float, true, false);
            AddDef("burieditems.maxburieditems", "Maxburieditems", "", "Loot", ConVarType.Int, true, false);
            AddDef("hackablelockedcrate.decayseconds", "Decayseconds", "How many seconds until the crate is destroyed without any hack attempts", "Loot", ConVarType.Float, true, false);
            AddDef("hackablelockedcrate.requiredhackseconds", "Requiredhackseconds", "How many seconds for the crate to unlock", "Loot", ConVarType.Float, true, false);
            AddDef("junkpilewater.destroyablebyplayerboats", "Destroyablebyplayerboats", "", "Loot", ConVarType.Bool, true, false);
            AddDef("junkpilewater.minimumplayerboatmasstobedestroyed", "Minimumplayerboatmasstobedestroyed", "", "Loot", ConVarType.Float, true, false);
            AddDef("junkpilewater.minimumplayerboatvelocitytobedestroyed", "Minimumplayerboatvelocitytobedestroyed", "", "Loot", ConVarType.Float, true, false);
            AddDef("metaldetectorflag.timeoutduration", "Timeoutduration", "", "Loot", ConVarType.Float, true, false);
            AddDef("metaldetectorsource.attemptspersubsourcespawn", "Attemptspersubsourcespawn", "", "Loot", ConVarType.Int, true, false);
            AddDef("metaldetectorsource.mindistancebetweensubsources", "Mindistancebetweensubsources", "", "Loot", ConVarType.Float, true, false);
            AddDef("metaldetectorsource.population", "Population", "Population active on the server, per square km", "Loot", ConVarType.Float, true, false);
            AddDef("metaldetectorsource.timeoutduration", "Timeoutduration", "", "Loot", ConVarType.Float, true, false);
            AddDef("npcvendingmachine.dynamicpricingenabled", "Dynamicpricingenabled", "Whether to run the the dynamic pricing system", "Loot", ConVarType.Bool, false, false);
            AddDef("npcvendingmachine.maximumpricemultiplier", "Maximumpricemultiplier", "The maximum point that a price can increase to (2 = 200%)", "Loot", ConVarType.Float, false, false);
            AddDef("npcvendingmachine.minimumpricemultiplier", "Minimumpricemultiplier", "The Minimum point that the price can drop to (0.5 = 50% off)", "Loot", ConVarType.Float, false, false);
            AddDef("npcvendingmachine.pricedecreaseamount", "Pricedecreaseamount", "How much to decrease the price for if it is underselling (0.05 = 5%)", "Loot", ConVarType.Float, true, false);
            AddDef("npcvendingmachine.priceincreaseamount", "Priceincreaseamount", "How much to increase the price by if it is selling a lot (0.05 = 5%)", "Loot", ConVarType.Float, true, false);
            AddDef("npcvendingmachine.priceupdatefrequencybiweekly", "Priceupdatefrequencybiweekly", "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)", "Loot", ConVarType.Float, true, false);
            AddDef("npcvendingmachine.priceupdatefrequencydefault", "Priceupdatefrequencydefault", "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)", "Loot", ConVarType.Float, true, false);
            AddDef("npcvendingmachine.priceupdatefrequencyweekly", "Priceupdatefrequencyweekly", "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)", "Loot", ConVarType.Float, true, false);
            AddDef("npcvendingmachine.startingpricemultiplier", "Startingpricemultiplier", "What discount surcharge should be applied to items when the server starts", "Loot", ConVarType.Float, false, false);
            AddDef("storagecontainer.canrequireauthifnolock", "Canrequireauthifnolock", "", "Loot", ConVarType.Bool, true, false);
            AddDef("storagecontainer.corpseitemssavedpercent", "Corpseitemssavedpercent", "", "Loot", ConVarType.Float, true, false);
            AddDef("storagecontainer.dropcorpseondeath", "Dropcorpseondeath", "", "Loot", ConVarType.Bool, true, false);
            AddDef("vendingmachine.max_history", "Max History", "", "Loot", ConVarType.Int, true, false);
            AddDef("vendingmachine.max_processed", "Max Processed", "", "Loot", ConVarType.Int, true, false);
            AddDef("vendingmachine.max_returned", "Max Returned", "", "Loot", ConVarType.Int, true, false);

            // ── Missionen ──
            AddDef("basemission.missionsenabled", "Missionsenabled", "", "Missionen", ConVarType.Bool, false, false);
            AddDef("basemission.missionvalidstateworkqueuebudget", "Missionvalidstateworkqueuebudget", "How long per frame (ms) to spend processing which missions are valid", "Missionen", ConVarType.Float, true, false);

            // ── Monumente ──
            AddDef("excavatorsignalcomputer.automaticchargeneededforsupplies", "Automaticchargeneededforsupplies", "", "Monumente", ConVarType.Float, true, false);
            AddDef("excavatorsignalcomputer.chargeneededforsupplies", "Chargeneededforsupplies", "", "Monumente", ConVarType.Float, true, false);
            AddDef("travellingvendor.alive_time_seconds", "Alive Time Seconds", "", "Monumente", ConVarType.Float, true, false);
            AddDef("travellingvendor.attempt_pullovers", "Attempt Pullovers", "", "Monumente", ConVarType.Bool, true, false);
            AddDef("travellingvendor.should_destroy_buildings", "Should Destroy Buildings", "", "Monumente", ConVarType.Bool, true, false);
            AddDef("travellingvendor.should_spawn", "Should Spawn", "", "Monumente", ConVarType.Bool, true, false);
            AddDef("vinemountable.allowchaining", "Allowchaining", "", "Monumente", ConVarType.Bool, true, false);

            // ── NPC / AI ──
            AddDef("ai.accuratevisiondistance", "Accuratevisiondistance", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.aimedatangle", "Aimedatangle", "The angle under which the AI will think it's being aimed at at by a player", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.animal_ignore_food", "Animal Ignore Food", "If animal_ignore_food is true, animals will not sense food sources or interact with them (server optimization). (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.defaultinterpolationdelay", "Defaultinterpolationdelay", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.effectaiweapons", "Effectaiweapons", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.frametime", "Frametime", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.groups", "Groups", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.ignoreplayers", "Ignoreplayers", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.move", "Move", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.nav_carve_height", "Nav Carve Height", "The height of the carve volume. (default: 2)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.nav_carve_min_base_size", "Nav Carve Min Base Size", "The minimum size we allow a carving volume to be. (default: 2)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.nav_carve_min_building_blocks_to_apply_optimization", "Nav Carve Min Building Blocks To Apply Optimization", "The minimum number of building blocks a building needs to consist of for this optimization to be applied. (default: 25)", "NPC / AI", ConVarType.Int, true, false);
            AddDef("ai.nav_carve_size_multiplier", "Nav Carve Size Multiplier", "The size multiplier applied to the size of the carve volume. The smaller the value, the tighter the skirt around foundation edges, but too small and animals can attack through walls. (default: 4)", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.nav_carve_use_building_optimization", "Nav Carve Use Building Optimization", "If nav_carve_use_building_optimization is true, we attempt to reduce the amount of navmesh carves for a building. (default: false)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.navthink", "Navthink", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_alertness_drain_rate", "Npc Alertness Drain Rate", "npc_alertness_drain_rate define the rate at which we drain the alertness level of an NPC when there are no enemies in sight. (Default: 0.01)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_alertness_to_aim_modifier", "Npc Alertness To Aim Modifier", "This is multiplied with the current alertness (0-10) to decide how long it will take for the NPC to deliberately miss again. (default: 0.33)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_alertness_zero_detection_mod", "Npc Alertness Zero Detection Mod", "npc_alertness_zero_detection_mod define the threshold of visibility required to detect an enemy when alertness is zero. (Default: 0.5)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_check_spawner_is_on_navmesh", "Npc Check Spawner Is On Navmesh", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_cover_compromised_cooldown", "Npc Cover Compromised Cooldown", "npc_cover_compromised_cooldown defines how long a cover point is marked as compromised before it's cleared again for selection. (default: 10)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_cover_info_tick_rate_multiplier", "Npc Cover Info Tick Rate Multiplier", "The rate at which we gather information about available cover points. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 20)", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.npc_cover_path_vs_straight_dist_max_diff", "Npc Cover Path Vs Straight Dist Max Diff", "npc_cover_path_vs_straight_dist_max_diff defines what the maximum difference between straight-line distance and path distance can be when evaluating cover points. (default: 2)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_cover_use_path_distance", "Npc Cover Use Path Distance", "If npc_cover_use_path_distance is set to true then npcs will look at the distance between the cover point and their target using the path between the two, rather than the straight-line distance.", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_deliberate_hit_randomizer", "Npc Deliberate Hit Randomizer", "The percentage away from a maximum miss the randomizer is allowed to travel when shooting to deliberately hit the target (we don't want perfect hits with every shot). (default: 0.85f)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_deliberate_miss_offset_multiplier", "Npc Deliberate Miss Offset Multiplier", "The offset with which the NPC will maximum miss the target. (default: 1.25)", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.npc_deliberate_miss_to_hit_alignment_time", "Npc Deliberate Miss To Hit Alignment Time", "The time it takes for the NPC to deliberately miss to the time the NPC tries to hit its target. (default: 1.5)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_door_trigger_size", "Npc Door Trigger Size", "npc_door_trigger_size defines the size of the trigger box on doors that opens the door as npcs walk close to it (default: 1.5)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_enable", "Npc Enable", "If npc_enable is set to false then npcs won't spawn. (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_families_no_hurt", "Npc Families No Hurt", "If npc_families_no_hurt is true, npcs of the same family won't be able to hurt each other. (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_gun_noise_silencer_modifier", "Npc Gun Noise Silencer Modifier", "The modifier by which a silencer reduce the noise that a gun makes when shot. (Default: 0.15)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_htn_player_base_damage_modifier", "Npc Htn Player Base Damage Modifier", "Baseline damage modifier for the new HTN Player NPCs to nerf their damage compared to the old NPCs. (default: 1.15f)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_htn_player_frustration_threshold", "Npc Htn Player Frustration Threshold", "npc_htn_player_frustration_threshold defines where the frustration threshold for NPCs go, where they have the opportunity to change to a more aggressive tactic. (default: 3)", "NPC / AI", ConVarType.Int, true, false);
            AddDef("ai.npc_ignore_chairs", "Npc Ignore Chairs", "If npc_ignore_chairs is true, npcs won't care about seeking out and sitting in chairs. (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_junkpile_dist_aggro_gate", "Npc Junkpile Dist Aggro Gate", "npc_junkpile_dist_aggro_gate define at what range (or closer) a junkpile scientist will get aggressive. (Default: 8)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_junkpilespawn_chance", "Npc Junkpilespawn Chance", "defines the chance for scientists to spawn at NPC junkpiles. (Default: 0.1)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_max_junkpile_count", "Npc Max Junkpile Count", "npc_max_junkpile_count define how many npcs can spawn into the world at junkpiles at the same time (does not include monuments) (Default: 30)", "NPC / AI", ConVarType.Int, true, false);
            AddDef("ai.npc_max_population_military_tunnels", "Npc Max Population Military Tunnels", "npc_max_population_military_tunnels defines the size of the npc population at military tunnels. (default: 3)", "NPC / AI", ConVarType.Int, true, false);
            AddDef("ai.npc_max_roam_multiplier", "Npc Max Roam Multiplier", "This is multiplied with the max roam range stat of an NPC to determine how far from its spawn point the NPC is allowed to roam. (default: 3)", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.npc_only_hurt_active_target_in_safezone", "Npc Only Hurt Active Target In Safezone", "If npc_only_hurt_active_target_in_safezone is true, npcs won't any player other than their actively targeted player when in a safe zone. (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_patrol_point_cooldown", "Npc Patrol Point Cooldown", "npc_patrol_point_cooldown defines the cooldown time on a patrol point until it's available again (default: 5)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_reasoning_system_tick_rate_multiplier", "Npc Reasoning System Tick Rate Multiplier", "The rate at which we tick the reasoning system. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 1)", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.npc_respawn_delay_max_military_tunnels", "Npc Respawn Delay Max Military Tunnels", "npc_respawn_delay_max_military_tunnels defines the maximum delay between spawn ticks at military tunnels. (default: 1920)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_respawn_delay_min_military_tunnels", "Npc Respawn Delay Min Military Tunnels", "npc_respawn_delay_min_military_tunnels defines the minimum delay between spawn ticks at military tunnels. (default: 480)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_sensory_system_tick_rate_multiplier", "Npc Sensory System Tick Rate Multiplier", "The rate at which we tick the sensory system. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 5)", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.npc_spawn_on_cargo_ship", "Npc Spawn On Cargo Ship", "Spawn NPCs on the Cargo Ship. (default: true)", "NPC / AI", ConVarType.Bool, false, false);
            AddDef("ai.npc_spawn_on_junkpile", "Npc Spawn On Junkpile", "Spawn NPCs on junkpiles (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_spawn_per_tick_max_military_tunnels", "Npc Spawn Per Tick Max Military Tunnels", "npc_spawn_per_tick_max_military_tunnels defines how many can maximum spawn at once at military tunnels. (default: 1)", "NPC / AI", ConVarType.Int, true, false);
            AddDef("ai.npc_spawn_per_tick_min_military_tunnels", "Npc Spawn Per Tick Min Military Tunnels", "npc_spawn_per_tick_min_military_tunnels defineshow many will minimum spawn at once at military tunnels. (default: 1)", "NPC / AI", ConVarType.Int, true, false);
            AddDef("ai.npc_speed_crouch_run", "Npc Speed Crouch Run", "npc_speed_crouch_run define the speed of an npc when in the crouched run state, and should be a number between 0 and 1. (Default: 0.25)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_speed_crouch_walk", "Npc Speed Crouch Walk", "npc_speed_walk define the speed of an npc when in the crouched walk state, and should be a number between 0 and 1. (Default: 0.1)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_speed_run", "Npc Speed Run", "npc_speed_walk define the speed of an npc when in the run state, and should be a number between 0 and 1. (Default: 0.4)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_speed_walk", "Npc Speed Walk", "npc_speed_walk define the speed of an npc when in the walk state, and should be a number between 0 and 1. (Default: 0.18)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_use_new_aim_system", "Npc Use New Aim System", "If npc_use_new_aim_system is true, npcs will miss on purpose on occasion, where the old system would randomize aim cone. (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_use_thrown_weapons", "Npc Use Thrown Weapons", "If npc_use_thrown_weapons is true, npcs will throw grenades, etc. This is an experimental feature. (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.npc_valid_aim_cone", "Npc Valid Aim Cone", "npc_valid_aim_cone defines how close their aim needs to be on target in order to fire. (default: 0.8)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npc_valid_mounted_aim_cone", "Npc Valid Mounted Aim Cone", "npc_valid_mounted_aim_cone defines how close their aim needs to be on target in order to fire while mounted. (default: 0.92)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.npchealthmultiplier", "Npchealthmultiplier", "", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.npcswimming", "Npcswimming", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.ocean_patrol_path_iterations", "Ocean Patrol Path Iterations", "", "NPC / AI", ConVarType.Int, true, false);
            AddDef("ai.scientist_spawners_enabled", "Scientist Spawners Enabled", "Do any kind of scientists spawn on the map (default: true)", "NPC / AI", ConVarType.Bool, false, false);
            AddDef("ai.sensetime", "Sensetime", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("ai.setdestinationsamplenavmesh", "Setdestinationsamplenavmesh", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.sleepwake", "Sleepwake", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.spliceupdates", "Spliceupdates", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.think", "Think", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.tickrate", "Tickrate", "", "NPC / AI", ConVarType.Float, false, false);
            AddDef("ai.usecalculatepath", "Usecalculatepath", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.usegrid", "Usegrid", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.usesetdestinationfallback", "Usesetdestinationfallback", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("ai.watchedangle", "Watchedangle", "The angle under which the AI will think it's being watched by another entity", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aibrainsenses.humanknownplayerslosupdateinterval", "Humanknownplayerslosupdateinterval", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aibrainsenses.knownplayerslosupdateinterval", "Knownplayerslosupdateinterval", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aibrainsenses.updateinterval", "Updateinterval", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aiinformationzone.usesimpleloscheck", "Usesimpleloscheck", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("aimanager.ai_dormant", "Ai Dormant", "If ai_dormant is true, any npc outside the range of players will render itself dormant and take up less resources, but wildlife won't simulate as well.", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("aimanager.ai_dormant_max_wakeup_per_tick", "Ai Dormant Max Wakeup Per Tick", "ai_dormant_max_wakeup_per_tick defines the maximum number of dormant agents we will wake up in a single tick. (default: 30)", "NPC / AI", ConVarType.Int, true, false);
            AddDef("aimanager.ai_htn_animal_tick_budget", "Ai Htn Animal Tick Budget", "ai_htn_animal_tick_budget defines the maximum amount of milliseconds ticking htn animal agents are allowed to consume. (default: 4 ms)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aimanager.ai_htn_player_junkpile_tick_budget", "Ai Htn Player Junkpile Tick Budget", "ai_htn_player_junkpile_tick_budget defines the maximum amount of milliseconds ticking htn player junkpile agents are allowed to consume. (default: 4 ms)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aimanager.ai_htn_player_tick_budget", "Ai Htn Player Tick Budget", "ai_htn_player_tick_budget defines the maximum amount of milliseconds ticking htn player agents are allowed to consume. (default: 4 ms)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aimanager.ai_htn_use_agency_tick", "Ai Htn Use Agency Tick", "If ai_htn_use_agency_tick is true, the ai manager's agency system will tick htn agents at the ms budgets defined in ai_htn_player_tick_budget and ai_htn_animal_tick_budget. If it's false, each agent registers with the invoke system individually, with no frame-budget restrictions. (default: true)", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("aimanager.ai_to_player_distance_wakeup_range", "Ai To Player Distance Wakeup Range", "If an agent is beyond this distance to a player, it's flagged for becoming dormant.", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aimanager.nav_disable", "Nav Disable", "If set to true the navmesh won't generate.. which means Ai that uses the navmesh won't be able to move", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("aimanager.nav_obstacles_carve_state", "Nav Obstacles Carve State", "nav_obstacles_carve_state defines which obstacles can carve the terrain. 0 - No carving, 1 - Only player construction carves, 2 - All obstacles carve.", "NPC / AI", ConVarType.Int, true, false);
            AddDef("aimanager.nav_wait", "Nav Wait", "If true we'll wait for the navmesh to generate before completely starting the server. This might cause your server to hitch and lag as it generates in the background.", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("aimanager.setdestination_navmesh_failsafe", "Setdestination Navmesh Failsafe", "If set to true, npcs will attempt to place themselves on the navmesh if not on a navmesh when set destination is called.", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("aimountedweaponcontroller.burst_length", "Burst Length", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aimountedweaponcontroller.fire_rate", "Fire Rate", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("aimountedweaponcontroller.time_between_bursts", "Time Between Bursts", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("basenavigator.basenavmovementframeinterval", "Basenavmovementframeinterval", "How many frames between base navigation movement updates", "NPC / AI", ConVarType.Int, true, false);
            AddDef("basenavigator.maxstepupdistance", "Maxstepupdistance", "The max step-up height difference for pet base navigation", "NPC / AI", ConVarType.Float, true, false);
            AddDef("basenavigator.navtypedistance", "Navtypedistance", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("basenavigator.navtypeheightoffset", "Navtypeheightoffset", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("basenavigator.stucktriggerduration", "Stucktriggerduration", "How long we are not moving for before trigger the stuck event", "NPC / AI", ConVarType.Float, true, false);
            AddDef("basepet.onlyqueuebasenavmovements", "Onlyqueuebasenavmovements", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("basepet.queuedmovementsallowed", "Queuedmovementsallowed", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("coverpointvolume.cover_point_sample_step_height", "Cover Point Sample Step Height", "cover_point_sample_step_height defines the height of the steps we do vertically for the cover point volume's cover point generation (smaller steps gives more accurate cover points, but at a higher processing cost). (default: 2.0)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("coverpointvolume.cover_point_sample_step_size", "Cover Point Sample Step Size", "cover_point_sample_step_size defines the size of the steps we do horizontally for the cover point volume's cover point generation (smaller steps gives more accurate cover points, but at a higher processing cost). (default: 6.0)", "NPC / AI", ConVarType.Float, true, false);
            AddDef("dungeonnavmesh.use_baked_terrain_mesh", "Use Baked Terrain Mesh", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("dynamicnavmesh.use_baked_terrain_mesh", "Use Baked Terrain Mesh", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("frankensteinbrain.movetowardsrate", "Movetowardsrate", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("frankensteinpet.decayminutes", "Decayminutes", "How long before a Frankenstein Pet dies un controlled and not asleep on table", "NPC / AI", ConVarType.Float, true, false);
            AddDef("monumentnavmesh.use_baked_terrain_mesh", "Use Baked Terrain Mesh", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("petbrain.drownindeepwater", "Drownindeepwater", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("petbrain.drowntimer", "Drowntimer", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("petbrain.idlewhenownermounted", "Idlewhenownermounted", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("petbrain.idlewhenownerofflineordead", "Idlewhenownerofflineordead", "", "NPC / AI", ConVarType.Bool, true, false);
            AddDef("sensecomponent.maxrefreshintervalseconds", "Maxrefreshintervalseconds", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("sensecomponent.minrefreshintervalseconds", "Minrefreshintervalseconds", "", "NPC / AI", ConVarType.Float, true, false);
            AddDef("tigerfsm.chargerange", "Chargerange", "The range at which the tiger will charge instead of fleeing if aimed at", "NPC / AI", ConVarType.Float, true, false);
            AddDef("tigersneaktelegraphgrowl.minangle", "Minangle", "Minimum angle for the tiger to growl when stalking a player", "NPC / AI", ConVarType.Float, true, false);
            AddDef("tigersneaktelegraphgrowl.mintimebetweengrowls", "Mintimebetweengrowls", "Time between growls when stalking a player", "NPC / AI", ConVarType.Float, true, false);

            // ── Nexus ──
            AddDef("nexus.clanclatbatchduration", "Clanclatbatchduration", "Maximum duration in seconds to batch clan chat messages to send to other servers on the nexus", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.defaultzonecontactradius", "Defaultzonecontactradius", "Default distance between zones to allow boat travel, if map.contactRadius isn't set in the nexus (uses normalized coordinates)", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.islandspawndistance", "Islandspawndistance", "How far away islands should be spawned, as a factor of the map size", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.loadingtimeout", "Loadingtimeout", "Time in seconds to keep players in the loading state before going to sleep", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.mapimagescale", "Mapimagescale", "Scale of the map to render and upload to the nexus", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.messagelockduration", "Messagelockduration", "Time in seconds to allow the server to process nexus messages before re-sending (requires restart)", "Nexus", ConVarType.Int, true, false);
            AddDef("nexus.pinginterval", "Pinginterval", "Time in seconds to wait between server status pings", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.playermanifestinterval", "Playermanifestinterval", "Interval in seconds to broadcast the player manifest to other servers on the nexus", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.protectionduration", "Protectionduration", "Maximum time in seconds to keep transfer protection enabled on entities", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.rpctimeoutmultiplier", "Rpctimeoutmultiplier", "Multiplier for nexus RPC timeout durations in case we expect different latencies", "Nexus", ConVarType.Float, false, false);
            AddDef("nexus.secretkey", "Secretkey", "", "Nexus", ConVarType.String, true, false);
            AddDef("nexus.timeoffset", "Timeoffset", "Time offset in hours from the nexus clock", "Nexus", ConVarType.Float, true, false);
            AddDef("nexus.transferflushtime", "Transferflushtime", "Maximum amount of time in seconds that transfers should be cached before auto-saving", "Nexus", ConVarType.Int, true, false);
            AddDef("nexus.zonecontroller", "Zonecontroller", "", "Nexus", ConVarType.String, true, false);

            // ── Performance ──
            AddDef("clothlod.clothloddist", "Clothloddist", "distance cloth will simulate until", "Performance", ConVarType.Float, true, false);
            AddDef("treemanager.cellsize", "Cellsize", "Define cell size(in m) of a grid for trees  - only has effect on world load and must be > 1. This affects how much data we send per tree cell(bigger the cell - more trees we have to send). The smaller the cell, the more cells we have to process and the more memory we need per player to track what's left to send(gridSize ^ 2 / 8 bytes). We readjust CellSize to ensure gridSize never exceeds 512.", "Performance", ConVarType.Int, true, false);
            AddDef("treemanager.enabletreestreaming", "Enabletreestreaming", "", "Performance", ConVarType.Bool, true, false);
            AddDef("treemanager.uselazyserialization", "Uselazyserialization", "Instead of reserializing grid cell on every tree add/removal(which can cost 0.25ms on 4.5k world), defer it to the streaming update. This reduces amount of times we need to serialize the tree list, but causes the player queue to take longer to process, as that's where evaluation happens.", "Performance", ConVarType.Bool, true, false);
            AddDef("triggerparent.allowtriggersleeping", "Allowtriggersleeping", "Allow triggers to sleep if both they and their contents are stationary (TickMode 1 only)", "Performance", ConVarType.Bool, true, false);
            AddDef("triggerparent.useplayerv2shortcuts", "Useplayerv2Shortcuts", "Can we use cached state from ticks when UsePlayerUpdateJobs == 2", "Performance", ConVarType.Bool, true, false);
            AddDef("triggerparentdelayedexit.disable_delayed_exit", "Disable Delayed Exit", "Makes TriggerParentDelayedExit act as a TriggerParent again", "Performance", ConVarType.Bool, true, false);

            // ── Physik ──
            AddDef("physicstumblingentity.player_impulse_multiplier", "Player Impulse Multiplier", "Multiplier for impulse applied to players when ragdolled by this entity", "Physik", ConVarType.Float, false, false);

            // ── RCON ──
            AddDef("rcon.ip", "Ip", "IP Address to listen for RCON connections", "RCON", ConVarType.String, false, false);

            // ── Server ──
            AddDef("server.allowsorting", "Allowsorting", "Set to false to disable the storage adaptor sorting functionality", "Server", ConVarType.Bool, true, false);
            AddDef("server.allowvineswinging", "Allowvineswinging", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.anticheatid", "Anticheatid", "", "Server", ConVarType.String, true, false);
            AddDef("server.anticheatkey", "Anticheatkey", "", "Server", ConVarType.String, true, false);
            AddDef("server.anticheattoken", "Anticheattoken", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.arrowarmor", "Arrowarmor", "", "Server", ConVarType.Float, true, false);
            AddDef("server.arrowdamage", "Arrowdamage", "", "Server", ConVarType.Float, true, false);
            AddDef("server.authtimeout", "Authtimeout", "", "Server", ConVarType.Int, true, false);
            AddDef("server.autouploadmap", "Autouploadmap", "Automatically upload procedurally generated maps so that players download them (faster) instead of re-generating them", "Server", ConVarType.Bool, true, false);
            AddDef("server.autouploadmapimages", "Autouploadmapimages", "Automatically upload an image of the map, used to show the map in the server browser", "Server", ConVarType.Bool, true, false);
            AddDef("server.bansserverendpoint", "Bansserverendpoint", "HTTP API endpoint for centralized banning (see wiki)", "Server", ConVarType.String, true, false);
            AddDef("server.bansserverfailuremode", "Bansserverfailuremode", "Failure mode for centralized banning, set to 1 to reject players from joining if it's down (see wiki)", "Server", ConVarType.Int, true, false);
            AddDef("server.bansservertimeout", "Bansservertimeout", "Timeout (in seconds) for centralized banning web server requests", "Server", ConVarType.Int, true, false);
            AddDef("server.bleedingarmor", "Bleedingarmor", "", "Server", ConVarType.Float, true, false);
            AddDef("server.bleedingdamage", "Bleedingdamage", "", "Server", ConVarType.Float, true, false);
            AddDef("server.branch", "Branch", "", "Server", ConVarType.String, true, false);
            AddDef("server.bulletarmor", "Bulletarmor", "", "Server", ConVarType.Float, true, false);
            AddDef("server.bulletdamage", "Bulletdamage", "", "Server", ConVarType.Float, true, false);
            AddDef("server.canequipbackpacksinair", "Canequipbackpacksinair", "Allows backpack equipping while not grounded", "Server", ConVarType.Bool, false, false);
            AddDef("server.ceilinglightgrowablerange", "Ceilinglightgrowablerange", "", "Server", ConVarType.Float, true, false);
            AddDef("server.ceilinglightheightoffset", "Ceilinglightheightoffset", "", "Server", ConVarType.Float, true, false);
            AddDef("server.censorplayerlist", "Censorplayerlist", "Censors the Steam player list to make player tracking more difficult", "Server", ConVarType.Bool, true, false);
            AddDef("server.composterupdateinterval", "Composterupdateinterval", "", "Server", ConVarType.Float, true, false);
            AddDef("server.conveyormovefrequency", "Conveyormovefrequency", "How often industrial conveyors attempt to move items (value is an interval measured in seconds). Setting to 0 will disable all movement", "Server", ConVarType.Float, true, false);
            AddDef("server.corpsedespawn", "Corpsedespawn", "", "Server", ConVarType.Float, true, false);
            AddDef("server.corpses", "Corpses", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.crawlingenabled", "Crawlingenabled", "Do players go into the crawling wounded state", "Server", ConVarType.Bool, false, false);
            AddDef("server.crawlingmaximumhealth", "Crawlingmaximumhealth", "Maximum initial health given when a player dies and moves to crawling wounded state", "Server", ConVarType.Int, true, false);
            AddDef("server.crawlingminimumhealth", "Crawlingminimumhealth", "Minimum initial health given when a player dies and moves to crawling wounded state", "Server", ConVarType.Int, true, false);
            AddDef("server.cycletime", "Cycletime", "", "Server", ConVarType.Float, true, false);
            AddDef("server.debrisdespawn", "Debrisdespawn", "", "Server", ConVarType.Float, true, false);
            AddDef("server.destroytaskbatchcount", "Destroytaskbatchcount", "UsePlayerUpdateJobs 2 related - how many destroy messages to batch into 1 task", "Server", ConVarType.Int, true, false);
            AddDef("server.dropitems", "Dropitems", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.emergencydisableplayerjobs", "Emergencydisableplayerjobs", "Runs extra validation checks to prevent crashes and instead switch back to vanilla processing", "Server", ConVarType.Bool, true, false);
            AddDef("server.emojiownershipcheck", "Emojiownershipcheck", "Whether emoji ownership is checked server side. Could be performance draining in high chat volumes", "Server", ConVarType.Bool, false, false);
            AddDef("server.encryption", "Encryption", "", "Server", ConVarType.Int, true, false);
            AddDef("server.entitybatchsize", "Entitybatchsize", "", "Server", ConVarType.Int, true, false);
            AddDef("server.entitybatchtime", "Entitybatchtime", "", "Server", ConVarType.Float, true, false);
            AddDef("server.entityrate", "Entityrate", "", "Server", ConVarType.Int, true, false);
            AddDef("server.events", "Events", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.farmchickenlocalavoidance", "Farmchickenlocalavoidance", "Whether to run local avoidance for chickens, disabling might get a slight performance improvement but chickens will clip", "Server", ConVarType.Bool, true, false);
            AddDef("server.homingmissiletargetshab", "Homingmissiletargetshab", "If true hot air balloons can be shot down with homing missiles", "Server", ConVarType.Bool, true, false);
            AddDef("server.identity", "Identity", "", "Server", ConVarType.String, true, false);
            AddDef("server.idlekick", "Idlekick", "", "Server", ConVarType.Int, true, false);
            AddDef("server.idlekickadmins", "Idlekickadmins", "", "Server", ConVarType.Int, true, false);
            AddDef("server.idlekickmode", "Idlekickmode", "", "Server", ConVarType.Int, true, false);
            AddDef("server.incapacitatedrecoverchance", "Incapacitatedrecoverchance", "Base chance of recovery after incapacitated wounded state", "Server", ConVarType.Float, true, false);
            AddDef("server.industrialallowquickmove", "Industrialallowquickmove", "Enables a faster way to move items around during conveyor transfers. Should be on unless there's a issue", "Server", ConVarType.Bool, true, false);
            AddDef("server.industrialcrafterfrequency", "Industrialcrafterfrequency", "How often industrial crafters attempt to craft items (value is an interval measured in seconds). Setting to 0 will disable all crafting", "Server", ConVarType.Float, true, false);
            AddDef("server.industrialtransferstricttimelimits", "Industrialtransferstricttimelimits", "When enabled industrial transfers will abort if they start to take too long. Will lead to inconsistent splitting but should retain performance", "Server", ConVarType.Bool, true, false);
            AddDef("server.ip", "Ip", "", "Server", ConVarType.String, false, false);
            AddDef("server.ipqueriespermin", "Ipqueriespermin", "", "Server", ConVarType.Int, false, false);
            AddDef("server.itemdespawn", "Itemdespawn", "", "Server", ConVarType.Float, true, false);
            AddDef("server.itemdespawn_container_max_multiplier", "Itemdespawn Container Max Multiplier", "", "Server", ConVarType.Int, false, false);
            AddDef("server.itemdespawn_container_scale", "Itemdespawn Container Scale", "", "Server", ConVarType.Float, true, false);
            AddDef("server.itemdespawn_quick", "Itemdespawn Quick", "", "Server", ConVarType.Float, true, false);
            AddDef("server.level", "Level", "", "Server", ConVarType.String, true, false);
            AddDef("server.leveltransfer", "Leveltransfer", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.levelurl", "Levelurl", "", "Server", ConVarType.String, true, false);
            AddDef("server.long_distance_sounds", "Long Distance Sounds", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.lowprioritybuoyancyrange", "Lowprioritybuoyancyrange", "If no players are in this range kayaks, boogie boards and inner tubes will switch to a cheaper buoyancy system", "Server", ConVarType.Float, true, false);
            AddDef("server.maxfoodspoiltimediffforitemstack", "Maxfoodspoiltimediffforitemstack", "Maximum difference (in seconds) that two items with spoil timers can have and still be stackable", "Server", ConVarType.Float, true, false);
            AddDef("server.maximumpings", "Maximumpings", "How many pings can be placed by each player", "Server", ConVarType.Int, true, false);
            AddDef("server.maxitemstacksmovedpertickindustrial", "Maxitemstacksmovedpertickindustrial", "How many stacks a single conveyor can move in a single tick", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketsize_command", "Maxpacketsize Command", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketsize_globalentities", "Maxpacketsize Globalentities", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketsize_globaltrees", "Maxpacketsize Globaltrees", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketspersecond_command", "Maxpacketspersecond Command", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketspersecond_rpc", "Maxpacketspersecond Rpc", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketspersecond_rpc_signal", "Maxpacketspersecond Rpc Signal", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketspersecond_syncvar", "Maxpacketspersecond Syncvar", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketspersecond_tick", "Maxpacketspersecond Tick", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketspersecond_voice", "Maxpacketspersecond Voice", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxpacketspersecond_world", "Maxpacketspersecond World", "", "Server", ConVarType.Int, true, false);
            AddDef("server.maxunack", "Maxunack", "", "Server", ConVarType.Int, true, false);
            AddDef("server.meleearmor", "Meleearmor", "", "Server", ConVarType.Float, true, false);
            AddDef("server.meleedamage", "Meleedamage", "", "Server", ConVarType.Float, true, false);
            AddDef("server.metabolismtick", "Metabolismtick", "", "Server", ConVarType.Float, true, false);
            AddDef("server.modifiertickrate", "Modifiertickrate", "", "Server", ConVarType.Float, false, false);
            AddDef("server.monumentpuzzleresetradiation", "Monumentpuzzleresetradiation", "Allows radiation to flood monuments to force puzzles to reset", "Server", ConVarType.Bool, true, false);
            AddDef("server.monumentpuzzleresetradiationamount", "Monumentpuzzleresetradiationamount", "", "Server", ConVarType.Float, true, false);
            AddDef("server.monumentpuzzleresetradiationmaxradiusincrease", "Monumentpuzzleresetradiationmaxradiusincrease", "Clamp radiation multiplier to this amount of meters, -1 = ignored", "Server", ConVarType.Float, true, false);
            AddDef("server.monumentpuzzleresetradiationplayeremptytime", "Monumentpuzzleresetradiationplayeremptytime", "How long does a monument puzzle need to be empty with full rads before it can reset", "Server", ConVarType.Float, true, false);
            AddDef("server.monumentpuzzleresetradiationpreresettime", "Monumentpuzzleresetradiationpreresettime", "How long before the reset happens do we start applying radiation", "Server", ConVarType.Float, true, false);
            AddDef("server.monumentpuzzleresetradiationradiusmultiplier", "Monumentpuzzleresetradiationradiusmultiplier", "", "Server", ConVarType.Float, false, false);
            AddDef("server.monumentpuzzleresetwarnings", "Monumentpuzzleresetwarnings", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.netcachesize", "Netcachesize", "", "Server", ConVarType.Int, true, false);
            AddDef("server.nonplanterdeathchancepertick", "Nonplanterdeathchancepertick", "", "Server", ConVarType.Float, true, false);
            AddDef("server.normalisedfoodspoiltimestackthreshold", "Normalisedfoodspoiltimestackthreshold", "If two spoiled food items are both above this threshold then we will allow them to be stacked", "Server", ConVarType.Float, true, false);
            AddDef("server.npcammolootmultiplier", "Npcammolootmultiplier", "All ammo drops from NPC loot will be multiplied by this", "Server", ConVarType.Float, false, false);
            AddDef("server.official", "Official", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.oilrig_radiation_alarm_threshold", "Oilrig Radiation Alarm Threshold", "", "Server", ConVarType.Float, true, false);
            AddDef("server.oilrig_radiation_amount_scale", "Oilrig Radiation Amount Scale", "", "Server", ConVarType.Float, true, false);
            AddDef("server.oilrig_radiation_time_scale", "Oilrig Radiation Time Scale", "", "Server", ConVarType.Float, true, false);
            AddDef("server.optimalplanterqualitysaturation", "Optimalplanterqualitysaturation", "", "Server", ConVarType.Float, true, false);
            AddDef("server.paintballoverallsdamage", "Paintballoverallsdamage", "How much to scale paintball damage when both the hit player and initiator player have paintball overalls on (see paintballstandarddamage for scaling standard paintball damage)", "Server", ConVarType.Float, true, false);
            AddDef("server.paintballstandarddamage", "Paintballstandarddamage", "How much to scale standard paintball damage (see paintballoverallsdamage for scaling damage for when players have overalls on)", "Server", ConVarType.Float, true, false);
            AddDef("server.pauseindustrialduringsave", "Pauseindustrialduringsave", "Should indusrial be paused during autosaves", "Server", ConVarType.Bool, true, false);
            AddDef("server.pauseunlootedpuzzles", "Pauseunlootedpuzzles", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.pingduration", "Pingduration", "How long a ping should last", "Server", ConVarType.Float, true, false);
            AddDef("server.plantlightdetection", "Plantlightdetection", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.planttickscale", "Planttickscale", "", "Server", ConVarType.Float, true, false);
            AddDef("server.playerserverfall", "Playerserverfall", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.playertimeout", "Playertimeout", "", "Server", ConVarType.Int, true, false);
            AddDef("server.port", "Port", "", "Server", ConVarType.Int, false, false);
            AddDef("server.premium", "Premium", "Require a premium status account to connect to this server", "Server", ConVarType.Bool, true, false);
            AddDef("server.premiumrecheckinterval", "Premiumrecheckinterval", "How often to do premium status rechecks", "Server", ConVarType.Float, true, false);
            AddDef("server.premiumrecheckmaxbatchsize", "Premiumrecheckmaxbatchsize", "Maximum number of players to recheck at a time", "Server", ConVarType.Int, true, false);
            AddDef("server.premiumrecheckminseconds", "Premiumrecheckminseconds", "Minimum time to recheck premium status for already connected players (in seconds)", "Server", ConVarType.Float, true, false);
            AddDef("server.premiumverifyendpoint", "Premiumverifyendpoint", "Endpoint to use to check if players have premium status", "Server", ConVarType.String, true, false);
            AddDef("server.pvebulletdamagemultiplier", "Pvebulletdamagemultiplier", "", "Server", ConVarType.Float, false, false);
            AddDef("server.pvp_ttk_bullet", "Pvp Ttk Bullet", "How much to increase time to kill bullets in pvp globally, 2.0 = twice as long, 0.5 = half as long", "Server", ConVarType.Float, true, false);
            AddDef("server.pvp_ttk_global", "Pvp Ttk Global", "How much to increase time to kill in pvp globally, 2.0 = twice as long, 0.5 = half as long", "Server", ConVarType.Float, true, false);
            AddDef("server.pvp_ttk_melee", "Pvp Ttk Melee", "How much to increase time to kill with melee in pvp globally, 2.0 = twice as long, 0.5 = half as long", "Server", ConVarType.Float, true, false);
            AddDef("server.pvpbulletdamagemultiplier", "Pvpbulletdamagemultiplier", "", "Server", ConVarType.Float, false, false);
            AddDef("server.queriespersecond", "Queriespersecond", "", "Server", ConVarType.Int, true, false);
            AddDef("server.queryport", "Queryport", "", "Server", ConVarType.Int, false, false);
            AddDef("server.radiation", "Radiation", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.rejoin_delay", "Rejoin Delay", "", "Server", ConVarType.Int, true, false);
            AddDef("server.reportsserverendpoint", "Reportsserverendpoint", "HTTP API endpoint for receiving F7 reports", "Server", ConVarType.String, false, false);
            AddDef("server.reportsserverendpointkey", "Reportsserverendpointkey", "If set, this key will be included with any reports sent via reportsServerEndpoint (for validation)", "Server", ConVarType.String, false, false);
            AddDef("server.respawnatdeathposition", "Respawnatdeathposition", "If a player presses the respawn button, respawn at their death location (for trailer filming)", "Server", ConVarType.Bool, true, false);
            AddDef("server.respawnresetrange", "Respawnresetrange", "", "Server", ConVarType.Float, true, false);
            AddDef("server.respawntimeadditionbag", "Respawntimeadditionbag", "Bags will increase their respawn time by this much", "Server", ConVarType.Float, true, false);
            AddDef("server.respawntimeadditionbed", "Respawntimeadditionbed", "Beds will increase their respawn time by this much", "Server", ConVarType.Float, true, false);
            AddDef("server.respawnwithloadout", "Respawnwithloadout", "When a player respawns give them the loadout assigned to client.RespawnLoadout (created with inventory.saveloadout)", "Server", ConVarType.Bool, true, false);
            AddDef("server.rewounddelay", "Rewounddelay", "", "Server", ConVarType.Float, true, false);
            AddDef("server.salt", "Salt", "", "Server", ConVarType.Int, true, false);
            AddDef("server.savebackupcount", "Savebackupcount", "", "Server", ConVarType.Int, true, false);
            AddDef("server.savecachesize", "Savecachesize", "", "Server", ConVarType.Int, true, false);
            AddDef("server.schematime", "Schematime", "", "Server", ConVarType.Float, true, false);
            AddDef("server.showholstereditems", "Showholstereditems", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.snapshottaskbatchcount", "Snapshottaskbatchcount", "UsePlayerUpdateJobs 2 related - how many snapshot messages to batch into 1 task", "Server", ConVarType.Int, true, false);
            AddDef("server.spawnvinetrees", "Spawnvinetrees", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.sprinklereyeheightoffset", "Sprinklereyeheightoffset", "", "Server", ConVarType.Float, true, false);
            AddDef("server.statbackup", "Statbackup", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.stats", "Stats", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.strictauth_eac", "Strictauth Eac", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.strictauth_steam", "Strictauth Steam", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.updatebatch", "Updatebatch", "", "Server", ConVarType.Int, true, false);
            AddDef("server.updatebatchspawn", "Updatebatchspawn", "", "Server", ConVarType.Int, true, false);
            AddDef("server.uselegacysprinklerloadprocess", "Uselegacysprinklerloadprocess", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.useminimumplantcondition", "Useminimumplantcondition", "", "Server", ConVarType.Bool, true, false);
            AddDef("server.useplayerupdatejobs", "Useplayerupdatejobs", "Player Update parallelism mode. 0 - serial(def); 1 - burst jobs; 2 - 1 + managed tasks", "Server", ConVarType.Int, true, false);
            AddDef("server.watercontainersleavewaterbehind", "Watercontainersleavewaterbehind", "When transferring water, should containers keep 1 water behind. Enabling this should help performance if water IO is causing performance loss", "Server", ConVarType.Bool, true, false);
            AddDef("server.waterwellnpcsalesrefreshfrequency", "Waterwellnpcsalesrefreshfrequency", "How often (in hours) the water well NPC's update their sell orders", "Server", ConVarType.Float, true, false);
            AddDef("server.woundedmaxfoodandwaterbonus", "Woundedmaxfoodandwaterbonus", "Maximum percent chance added to base wounded/incapacitated recovery chance, based on the player's food and water level", "Server", ConVarType.Float, true, false);
            AddDef("server.woundedrecoverchance", "Woundedrecoverchance", "Base chance of recovery after crawling wounded state", "Server", ConVarType.Float, true, false);
            AddDef("server.woundingenabled", "Woundingenabled", "Can players be wounded after receiving fatal damage", "Server", ConVarType.Bool, false, false);

            // ── Sicherheit ──
            AddDef("autoturret.ammo_update_ms", "Ammo Update Ms", "How many milliseconds to spend on ammo updating per frame", "Sicherheit", ConVarType.Float, true, false);
            AddDef("autoturret.tick_update_ms", "Tick Update Ms", "How many milliseconds to spend on a tick per frame", "Sicherheit", ConVarType.Float, true, false);
            AddDef("cctv.cameradisableseconds", "Cameradisableseconds", "", "Sicherheit", ConVarType.Float, true, false);
            AddDef("codelock.lockoutcooldown", "Lockoutcooldown", "", "Sicherheit", ConVarType.Float, true, false);
            AddDef("codelock.maxfailedattempts", "Maxfailedattempts", "", "Sicherheit", ConVarType.Float, true, false);
            AddDef("handcuffs.maxconditionrepairlossonpush", "Maxconditionrepairlossonpush", "", "Sicherheit", ConVarType.Float, true, false);
            AddDef("handcuffs.restrainedpushdamage", "Restrainedpushdamage", "", "Sicherheit", ConVarType.Float, true, false);
            AddDef("mlrs.brokendownminutes", "Brokendownminutes", "How many minutes before the MLRS recovers from use and can be used again", "Sicherheit", ConVarType.Float, true, false);
            AddDef("mountedweapon.antihack_level", "Antihack Level", "", "Sicherheit", ConVarType.Int, true, true);
            AddDef("mountedweapon.antihack_max_degrees_per_second_pitch", "Antihack Max Degrees Per Second Pitch", "", "Sicherheit", ConVarType.Float, true, true);
            AddDef("mountedweapon.antihack_max_degrees_per_second_yaw", "Antihack Max Degrees Per Second Yaw", "", "Sicherheit", ConVarType.Float, true, true);
            AddDef("mountedweapon.antihack_max_snap_degrees", "Antihack Max Snap Degrees", "", "Sicherheit", ConVarType.Float, true, true);
            AddDef("samsite.autoreloaddelay", "Autoreloaddelay", "Delay before SAM sites that haven't shot a target will auto-reload", "Sicherheit", ConVarType.Float, true, false);
            AddDef("samsite.staticrepairseconds", "Staticrepairseconds", "how long until static sam sites auto repair", "Sicherheit", ConVarType.Float, true, false);
            AddDef("sentry.hostileduration", "Hostileduration", "how long until something is considered hostile after it attacked", "Sicherheit", ConVarType.Float, true, false);
            AddDef("sentry.scantimer", "Scantimer", "How quickly can a turret acquire a potential target. Less is faster, but perf taxing", "Sicherheit", ConVarType.Float, true, false);
            AddDef("sentry.targetall", "Targetall", "target everyone regardless of authorization", "Sicherheit", ConVarType.Bool, true, false);

            // ── Sonstiges ──
            AddDef("debug.bag_respawn_parenting", "Bag Respawn Parenting", "Whether to parent players immediately on spawning to a boat if the bag is on a boat", "Sonstiges", ConVarType.Bool, true, false);
            AddDef("debug.callbacks", "Callbacks", "", "Sonstiges", ConVarType.Bool, true, false);
            AddDef("debug.checkparentingtriggers", "Checkparentingtriggers", "", "Sonstiges", ConVarType.Bool, true, false);
            AddDef("debug.checktriggers", "Checktriggers", "", "Sonstiges", ConVarType.Bool, true, false);
            AddDef("debug.disablecondition", "Disablecondition", "Do not damage any items", "Sonstiges", ConVarType.Bool, true, false);
            AddDef("debug.puzzleresettimemultiplier", "Puzzleresettimemultiplier", "", "Sonstiges", ConVarType.Float, false, false);
            AddDef("debug.tutorial_start_cooldown", "Tutorial Start Cooldown", "", "Sonstiges", ConVarType.Int, true, false);
            AddDef("tree.global_broadcast", "Global Broadcast", "", "Sonstiges", ConVarType.Bool, true, false);
            AddDef("tree.simplified_collider", "Simplified Collider", "", "Sonstiges", ConVarType.Bool, true, false);

            // ── Spawning ──
            AddDef("spawn.max_density", "Max Density", "", "Spawning", ConVarType.Float, true, false);
            AddDef("spawn.max_rate", "Max Rate", "", "Spawning", ConVarType.Float, true, false);
            AddDef("spawn.min_density", "Min Density", "", "Spawning", ConVarType.Float, true, false);
            AddDef("spawn.min_rate", "Min Rate", "", "Spawning", ConVarType.Float, true, false);
            AddDef("spawn.player_base", "Player Base", "", "Spawning", ConVarType.Float, true, false);
            AddDef("spawn.player_scale", "Player Scale", "", "Spawning", ConVarType.Float, true, false);
            AddDef("spawn.population_cap_rate", "Population Cap Rate", "When scaling loot respawn rates by population, this will be considered the 'max' population, preventing loot speeding up if player counts are above this", "Spawning", ConVarType.Int, true, false);
            AddDef("spawn.respawn_groups", "Respawn Groups", "", "Spawning", ConVarType.Bool, true, false);
            AddDef("spawn.respawn_individuals", "Respawn Individuals", "", "Spawning", ConVarType.Bool, true, false);
            AddDef("spawn.respawn_populations", "Respawn Populations", "", "Spawning", ConVarType.Bool, true, false);
            AddDef("spawn.tick_individuals", "Tick Individuals", "", "Spawning", ConVarType.Float, true, false);
            AddDef("spawn.tick_populations", "Tick Populations", "", "Spawning", ConVarType.Float, true, false);

            // ── Spieler ──
            AddDef("basefishingrod.immediatehook", "Immediatehook", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("basemountable.canpausemountedplayersync", "Canpausemountedplayersync", "Toggles the usage of mountable MountedPlayerSync optimisations (only used by boat scientists currently)", "Spieler", ConVarType.Bool, true, false);
            AddDef("baseplayer.allowrelationshipserverocclusion", "Allowrelationshipserverocclusion", "", "Spieler", ConVarType.Bool, false, false);
            AddDef("gamemodesoftcore.reclaim_building_auth", "Reclaim Building Auth", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("gamemodesoftcore.reclaim_fraction_belt", "Reclaim Fraction Belt", "", "Spieler", ConVarType.Float, true, false);
            AddDef("gamemodesoftcore.reclaim_fraction_main", "Reclaim Fraction Main", "", "Spieler", ConVarType.Float, true, false);
            AddDef("gamemodesoftcore.reclaim_fraction_wear", "Reclaim Fraction Wear", "", "Spieler", ConVarType.Float, true, false);
            AddDef("gamemodesoftcore.reclaim_suicide", "Reclaim Suicide", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("parachute.bypassrepack", "Bypassrepack", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("parachute.landinganimations", "Landinganimations", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("player.dropbackpackondeath", "Dropbackpackondeath", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("player.dropbackpackondowned", "Dropbackpackondowned", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("player.keepteaondeath", "Keepteaondeath", "", "Spieler", ConVarType.Bool, true, false);
            AddDef("player.woundforever", "Woundforever", "Whether the crawling state expires", "Spieler", ConVarType.Bool, true, false);
            AddDef("reclaimmanager.reclaim_expire_minutes", "Reclaim Expire Minutes", "", "Spieler", ConVarType.Float, true, false);
            AddDef("stash.playerdetectiontickrate", "Playerdetectiontickrate", "", "Spieler", ConVarType.Float, false, false);

            // ── Tiere ──
            AddDef("bear.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("beeswarmai.breakrange", "Breakrange", "Range to leave current target alone (should be higher than search)", "Tiere", ConVarType.Float, true, false);
            AddDef("beeswarmai.disable", "Disable", "", "Tiere", ConVarType.Bool, true, false);
            AddDef("beeswarmai.flamesettingdistance", "Flamesettingdistance", "How far away fire has to be to set the swarm on fire", "Tiere", ConVarType.Float, true, false);
            AddDef("beeswarmai.killwithouttargettime", "Killwithouttargettime", "How long a swarm will stick around without a target", "Tiere", ConVarType.Float, true, false);
            AddDef("beeswarmai.searchrange", "Searchrange", "Range to find new targets", "Tiere", ConVarType.Float, true, false);
            AddDef("beeswarmai.waterthreshold", "Waterthreshold", "How much water a player needs to be in to be ignored", "Tiere", ConVarType.Float, true, false);
            AddDef("beeswarmmaster.amounttospawn", "Amounttospawn", "How many child swarms a master swarm will create", "Tiere", ConVarType.Int, true, false);
            AddDef("beeswarmmaster.killwithoutatargettime", "Killwithoutatargettime", "How long a master swarm will stick around without a target", "Tiere", ConVarType.Float, true, false);
            AddDef("beeswarmmaster.secondsbetweenspawns", "Secondsbetweenspawns", "How long before a master swarm will create a child", "Tiere", ConVarType.Float, true, false);
            AddDef("boar.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("chicken.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("crocodile.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("panther.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("polarbear.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("ridablehorse.autoavoidance", "Autoavoidance", "", "Tiere", ConVarType.Bool, true, false);
            AddDef("ridablehorse.decayminutes", "Decayminutes", "How long before a horse dies unattended", "Tiere", ConVarType.Float, true, false);
            AddDef("ridablehorse.dungtimescale", "Dungtimescale", "", "Tiere", ConVarType.Float, true, false);
            AddDef("ridablehorse.groundangleupdaterate", "Groundangleupdaterate", "", "Tiere", ConVarType.Float, true, false);
            AddDef("ridablehorse.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("ridablehorse.throttledgroundangleupdate", "Throttledgroundangleupdate", "", "Tiere", ConVarType.Bool, true, false);
            AddDef("simpleshark.disable", "Disable", "", "Tiere", ConVarType.Bool, true, false);
            AddDef("snakehazard.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("stag.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("tiger.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("wildlifehazard.chancetorepositionmultiplier", "Chancetorepositionmultiplier", "", "Tiere", ConVarType.Float, false, false);
            AddDef("wildlifehazard.clienttickrate", "Clienttickrate", "", "Tiere", ConVarType.Float, false, false);
            AddDef("wildlifehazard.reactiontimemultiplier", "Reactiontimemultiplier", "", "Tiere", ConVarType.Float, false, false);
            AddDef("wildlifehazard.repositionattempts", "Repositionattempts", "", "Tiere", ConVarType.Int, true, false);
            AddDef("wildlifehazard.repositionradiusmultiplier", "Repositionradiusmultiplier", "", "Tiere", ConVarType.Float, false, false);
            AddDef("wildlifehazard.repositiontimermultiplier", "Repositiontimermultiplier", "", "Tiere", ConVarType.Float, false, false);
            AddDef("wolf.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);
            AddDef("zombie.population", "Population", "Population active on the server, per square km", "Tiere", ConVarType.Float, true, false);

            // ── Tutorial ──
            AddDef("tutorialisland.spawntutorialislandfornewplayer", "Spawntutorialislandfornewplayer", "", "Tutorial", ConVarType.Bool, true, false);

            // ── Umgebung ──
            AddDef("radiation.water_inventory_damage", "Water Inventory Damage", "", "Umgebung", ConVarType.Bool, true, false);
            AddDef("radiation.water_loot_damage", "Water Loot Damage", "", "Umgebung", ConVarType.Bool, true, false);
            AddDef("time.pausewhileloading", "Pausewhileloading", "", "Umgebung", ConVarType.Bool, true, false);
            AddDef("weather.wetness_rain", "Wetness Rain", "", "Umgebung", ConVarType.Float, true, false);
            AddDef("weather.wetness_snow", "Wetness Snow", "", "Umgebung", ConVarType.Float, true, false);

            // ── Welt ──
            AddDef("world.cache", "Cache", "", "Welt", ConVarType.Bool, true, false);
            AddDef("world.configfile", "Configfile", "", "Welt", ConVarType.String, true, false);
            AddDef("world.configstring", "Configstring", "", "Welt", ConVarType.String, true, false);

            // ── Wipe ──
            AddDef("wipetimer.wipedayofweek", "Wipedayofweek", "0=sun,1=mon,2=tues,3=wed,4=thur,5=fri,6=sat", "Wipe", ConVarType.Int, false, false);
            AddDef("wipetimer.wipehourofday", "Wipehourofday", "Which hour to wipe? 14.5 = 2:30pm", "Wipe", ConVarType.Float, false, false);
            AddDef("wipetimer.wipetimezone", "Wipetimezone", "The timezone to use for wipes. Defaults to the server's time zone if not set or invalid. Value should be a TZ identifier as seen here: https://en.wikipedia.org/wiki/List_of_tz_database_time_zones", "Wipe", ConVarType.String, false, false);

            categories = schema.Values.Select(d => d.Category).Distinct().ToList();
        }

        private void AddDef(string key, string displayName, string description, string category, ConVarType type, bool live, bool critical, double? min = null, double? max = null, string[] options = null)
        {
            schema[key] = new ConVarDef
            {
                Key = key,
                DisplayName = displayName,
                Description = description,
                Category = category,
                Type = type,
                LiveApply = live,
                Critical = critical,
                Min = min,
                Max = max,
                Options = options
            };
        }

        #endregion

        #region Oxide Hooks

        private void Init()
        {
            permission.RegisterPermission(PermView, this);
            permission.RegisterPermission(PermEdit, this);
            permission.RegisterPermission(PermEditCritical, this);

            InitSchema();
        }

        private void OnServerInitialized()
        {
            generatedCfgPath = Path.Combine(ConVar.Server.GetServerFolder("cfg"), "generated_server.cfg");

            LoadPersistedValues();
            ApplyLiveSettings();
            RegenerateCfg();

            cmd.AddChatCommand("cfg", this, nameof(CmdOpenCfg));
        }

        private void Unload()
        {
            foreach (var player in BasePlayer.activePlayerList)
            {
                CuiHelper.DestroyUi(player, "CfgUI_InfoPopup");
                CuiHelper.DestroyUi(player, MainPanel);
            }

            sessions.Clear();
        }

        #endregion

        #region Commands

        private void CmdOpenCfg(BasePlayer player, string command, string[] args)
        {
            if (player == null) return;

            if (!permission.UserHasPermission(player.UserIDString, PermView))
            {
                SendReply(player, Lang("NoPermission", player));
                return;
            }

            if (!sessions.ContainsKey(player.userID))
                sessions[player.userID] = new PlayerSession();

            ShowMainUI(player);
        }

        [ConsoleCommand("cfgui.cmd")]
        private void CmdCfgUI(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null) return;

            if (!permission.UserHasPermission(player.UserIDString, PermView))
                return;

            var session = GetSession(player);
            string action = arg.GetString(0, "");

            switch (action)
            {
                case "close":
                    CuiHelper.DestroyUi(player, "CfgUI_InfoPopup");
                    CuiHelper.DestroyUi(player, MainPanel);
                    sessions.Remove(player.userID);
                    break;

                case "category":
                    session.Category = string.Join(" ", Enumerable.Range(1, arg.Args.Length - 1).Select(i => arg.GetString(i, ""))).Trim().Trim('"');
                    session.SearchQuery = "";
                    ShowSidebar(player);
                    ShowContent(player);
                    break;

                case "edit":
                    session.EditingKey = arg.GetString(1, "");
                    ShowEditPopup(player, session.EditingKey);
                    break;

                case "edit_close":
                    CuiHelper.DestroyUi(player, EditPanel);
                    session.EditingKey = "";
                    break;

                case "toggle":
                    string toggleKey = arg.GetString(1, "");
                    ToggleBoolValue(player, toggleKey);
                    break;

                case "save":
                    string saveKey = arg.GetString(1, "");
                    string saveVal = arg.GetString(2, "");
                    SaveValue(player, saveKey, saveVal);
                    break;

                case "apply":
                    string applyKey = arg.GetString(1, "");
                    ApplySingleSetting(player, applyKey);
                    break;

                case "apply_all":
                    ApplyAllLiveSettings(player);
                    break;

                case "search":
                    session.SearchQuery = arg.GetString(1, "").Trim();
                    session.Category = "";
                    ShowSidebar(player);
                    ShowContent(player);
                    break;

                case "search_clear":
                    session.SearchQuery = "";
                    session.Category = categories.FirstOrDefault() ?? "Server";
                    ShowSidebar(player);
                    ShowContent(player);
                    break;

                case "revert":
                    string revertKey = arg.GetString(1, "");
                    RevertValue(player, revertKey);
                    break;

                case "info":
                    string infoKey = arg.GetString(1, "");
                    ShowInfoPopup(player, infoKey);
                    break;

                case "info_close":
                    CuiHelper.DestroyUi(player, "CfgUI_InfoPopup");
                    break;
            }
        }

        [ConsoleCommand("cfgui.search")]
        private void CmdCfgSearch(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null) return;

            var session = GetSession(player);
            session.SearchQuery = arg.GetString(0, "").Trim();

            if (!string.IsNullOrEmpty(session.SearchQuery))
                session.Category = "";

            ShowSidebar(player);
            ShowContent(player);
        }

        [ConsoleCommand("cfgui.editval")]
        private void CmdCfgEditVal(ConsoleSystem.Arg arg)
        {
            var player = arg.Player();
            if (player == null) return;

            string key = arg.GetString(0, "");
            string rawVal = arg.FullString;

            if (!string.IsNullOrEmpty(key) && rawVal.Length > key.Length)
            {
                rawVal = rawVal.Substring(key.Length).Trim();
            }
            else
            {
                rawVal = "";
            }

            SaveValue(player, key, rawVal);
        }

        #endregion

        #region UI Building

        private void ShowMainUI(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, MainPanel);
            var session = GetSession(player);
            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = { Color = "0 0 0 0.85" },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" },
                CursorEnabled = true
            }, "Overlay", MainPanel);

            container.Add(new CuiPanel
            {
                Image = { Color = ColBg },
                RectTransform = { AnchorMin = "0.08 0.05", AnchorMax = "0.92 0.95" }
            }, MainPanel, "CfgUI_Frame");

            container.Add(new CuiPanel
            {
                Image = { Color = ColHeader },
                RectTransform = { AnchorMin = "0 0.93", AnchorMax = "1 1" }
            }, "CfgUI_Frame", "CfgUI_Header");

            container.Add(new CuiLabel
            {
                Text = { Text = "⚙", FontSize = 22, Align = TextAnchor.MiddleCenter, Color = ColAccent },
                RectTransform = { AnchorMin = "0.01 0", AnchorMax = "0.04 1" }
            }, "CfgUI_Header");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("HeaderTitle", player), FontSize = 16, Align = TextAnchor.MiddleLeft, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.045 0", AnchorMax = "0.25 1" }
            }, "CfgUI_Header");

            container.Add(new CuiLabel
            {
                Text = { Text = "v.0.0.58 by RustFlash", FontSize = 10, Align = TextAnchor.MiddleLeft, Color = ColTextMuted },
                RectTransform = { AnchorMin = "0.19 0", AnchorMax = "0.25 1" }
            }, "CfgUI_Header");

            container.Add(new CuiPanel
            {
                Image = { Color = ColSearchBg },
                RectTransform = { AnchorMin = "0.35 0.2", AnchorMax = "0.65 0.8" }
            }, "CfgUI_Header", "CfgUI_SearchBox");

            container.Add(new CuiLabel
            {
                Text = { Text = "🔍", FontSize = 12, Align = TextAnchor.MiddleCenter, Color = ColTextMuted },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "0.08 1" }
            }, "CfgUI_SearchBox");

            container.Add(new CuiElement
            {
                Parent = "CfgUI_SearchBox",
                Components =
                {
                    new CuiInputFieldComponent
                    {
                        Text = session.SearchQuery,
                        FontSize = 12,
                        Color = ColTextPrimary,
                        Command = "cfgui.search ",
                        Font = "robotocondensed-regular.ttf",
                        CharsLimit = 50
                    },
                    new CuiRectTransformComponent { AnchorMin = "0.09 0", AnchorMax = "0.92 1" }
                }
            });

            if (!string.IsNullOrEmpty(session.SearchQuery))
            {
                container.Add(new CuiButton
                {
                    Button = { Color = "0 0 0 0", Command = "cfgui.cmd search_clear" },
                    Text = { Text = "✕", FontSize = 12, Align = TextAnchor.MiddleCenter, Color = ColTextSecondary },
                    RectTransform = { AnchorMin = "0.90 0", AnchorMax = "1 1" }
                }, "CfgUI_SearchBox");
            }

            container.Add(new CuiPanel
            {
                Image = { Color = "0 0 0 0" },
                RectTransform = { AnchorMin = "0.68 0.2", AnchorMax = "0.88 0.8" }
            }, "CfgUI_Header", "CfgUI_ApplyBtn");

            container.Add(new CuiButton
            {
                Button = { Color = ColBtnDanger, Command = "cfgui.cmd close" },
                Text = { Text = "✕", FontSize = 16, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary },
                RectTransform = { AnchorMin = "0.955 0.15", AnchorMax = "0.99 0.85" }
            }, "CfgUI_Header");

            container.Add(new CuiPanel
            {
                Image = { Color = ColBgDark },
                RectTransform = { AnchorMin = "0.17 0", AnchorMax = "1 0.93" }
            }, "CfgUI_Frame", ContentPanel);

            CuiHelper.AddUi(player, container);

            RefreshApplyButton(player);
            ShowSidebar(player);
            ShowContent(player);
        }

        private void RefreshApplyButton(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, "CfgUI_ApplyBtnInner");
            var container = new CuiElementContainer();

            if (dirtyValues.Count == 0)
            {
                container.Add(new CuiButton
                {
                    Button = { Color = ColBtnSuccess, Command = "cfgui.cmd apply_all" },
                    Text = { Text = Lang("AllSaved", player), FontSize = 9, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                    RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
                }, "CfgUI_ApplyBtn", "CfgUI_ApplyBtnInner");
            }
            else
            {
                container.Add(new CuiButton
                {
                    Button = { Color = ColBtnDanger, Command = "cfgui.cmd apply_all" },
                    Text = { Text = Lang("ApplyCount", player, dirtyValues.Count), FontSize = 9, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                    RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
                }, "CfgUI_ApplyBtn", "CfgUI_ApplyBtnInner");
            }

            CuiHelper.AddUi(player, container);
        }

        private void ShowSidebar(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, "CfgUI_Sidebar");
            var session = GetSession(player);
            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = { Color = ColSidebar },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "0.17 0.93" }
            }, "CfgUI_Frame", "CfgUI_Sidebar");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("Categories", player), FontSize = 10, Align = TextAnchor.MiddleCenter, Color = ColTextMuted, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0 0.94", AnchorMax = "1 1" }
            }, "CfgUI_Sidebar");

            var catIcons = new Dictionary<string, string>
            {
                {"Server", "◈"}, {"RCON", "⚷"}, {"Performance", "⚡"}, {"Decay", "↓"},
                {"Umgebung", "☀"}, {"Events", "☢"}, {"Crafting", "⚒"}, {"Chat", "💬"},
                {"Deep Sea", "🌊"}, {"NPC / AI", "🤖"}, {"Fahrzeuge", "🚤"}, {"Tiere", "🐗"},
                {"Antihack", "🛡"}, {"Loot", "📦"}, {"Elektrik", "⚡"}, {"Farming", "🌿"},
                {"Sicherheit", "🔒"}, {"Spawning", "🔵"}, {"Welt", "🌍"}, {"Wipe", "🗑"},
                {"Nexus", "🔗"}, {"Clan / Social", "👥"}, {"Missionen", "📋"}, {"Spieler", "👤"},
                {"Inventar", "🎒"}, {"Gebäude", "🏗"}, {"Kommunikation", "📡"}, {"Kamera / CCTV", "📷"},
                {"Companion App", "📱"}, {"Monumente", "🏛"}, {"Tutorial", "📖"}, {"Physik", "⚙"},
                {"Debug / Internal", "🔧"}, {"Sonstiges", "●"}
            };

            float catHeightPx = 36f;
            float catGapPx = 3f;
            float totalSidebarHeight = categories.Count * (catHeightPx + catGapPx) + catGapPx;

            container.Add(new CuiElement
            {
                Name = "CfgUI_SidebarScroll",
                Parent = "CfgUI_Sidebar",
                Components =
                {
                    new CuiScrollViewComponent
                    {
                        ContentTransform = new CuiRectTransform
                        {
                            AnchorMin = "0 1",
                            AnchorMax = "1 1",
                            OffsetMin = $"0 -{totalSidebarHeight}",
                            OffsetMax = "0 0"
                        },
                        Vertical = true,
                        Horizontal = false,
                        MovementType = ScrollRect.MovementType.Clamped,
                        ScrollSensitivity = 30f,
                        Inertia = true,
                        DecelerationRate = 0.1f
                    },
                    new CuiRawImageComponent { Color = "0 0 0 0" },
                    new CuiRectTransformComponent { AnchorMin = "0 0.08", AnchorMax = "1 0.93" }
                }
            });

            float catYOffset = 0f;

            foreach (var cat in categories)
            {
                bool isActive = session.Category == cat && string.IsNullOrEmpty(session.SearchQuery);
                string catColor = isActive ? ColCatActive : ColCatInactive;
                string catPanel = $"CfgUI_Cat_{cat.Replace(" ", "_").Replace("/", "_")}";
                float catTop = -(catYOffset + catGapPx);
                float catBottom = -(catYOffset + catGapPx + catHeightPx);

                container.Add(new CuiPanel
                {
                    Image = { Color = catColor },
                    RectTransform =
                    {
                        AnchorMin = "0.03 1",
                        AnchorMax = "0.97 1",
                        OffsetMin = $"0 {catBottom}",
                        OffsetMax = $"0 {catTop}"
                    }
                }, "CfgUI_SidebarScroll", catPanel);

                if (isActive)
                {
                    container.Add(new CuiPanel
                    {
                        Image = { Color = ColAccent },
                        RectTransform = { AnchorMin = "0 0", AnchorMax = "0.03 1" }
                    }, catPanel);
                }

                string icon = catIcons.ContainsKey(cat) ? catIcons[cat] : "●";
                container.Add(new CuiLabel
                {
                    Text = { Text = icon, FontSize = 13, Align = TextAnchor.MiddleCenter, Color = isActive ? ColAccent : ColTextSecondary },
                    RectTransform = { AnchorMin = "0.05 0", AnchorMax = "0.22 1" }
                }, catPanel);

                int catCount = schema.Values.Count(d => d.Category == cat);
                container.Add(new CuiLabel
                {
                    Text = { Text = cat, FontSize = 11, Align = TextAnchor.MiddleLeft, Color = isActive ? ColTextPrimary : ColTextSecondary, Font = "robotocondensed-regular.ttf" },
                    RectTransform = { AnchorMin = "0.24 0", AnchorMax = "0.82 1" }
                }, catPanel);

                container.Add(new CuiLabel
                {
                    Text = { Text = catCount.ToString(), FontSize = 9, Align = TextAnchor.MiddleCenter, Color = ColTextMuted },
                    RectTransform = { AnchorMin = "0.82 0.2", AnchorMax = "0.98 0.8" }
                }, catPanel);

                container.Add(new CuiButton
                {
                    Button = { Color = "0 0 0 0", Command = $"cfgui.cmd category \"{cat}\"" },
                    Text = { Text = "", FontSize = 1 },
                    RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
                }, catPanel);

                catYOffset += catHeightPx + catGapPx;
            }

            int dirtyCount = dirtyValues.Count;
            int totalManaged = savedValues.Count;

            container.Add(new CuiPanel
            {
                Image = { Color = ColHeader },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 0.08" }
            }, "CfgUI_Sidebar", "CfgUI_SideStatus");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("SavedCount", player, totalManaged), FontSize = 9, Align = TextAnchor.MiddleCenter, Color = ColTextMuted },
                RectTransform = { AnchorMin = "0 0.5", AnchorMax = "1 1" }
            }, "CfgUI_SideStatus");

            if (dirtyCount > 0)
            {
                container.Add(new CuiLabel
                {
                    Text = { Text = Lang("PendingCount", player, dirtyCount), FontSize = 9, Align = TextAnchor.MiddleCenter },
                    RectTransform = { AnchorMin = "0 0", AnchorMax = "1 0.5" }
                }, "CfgUI_SideStatus");
            }

            CuiHelper.AddUi(player, container);
        }

        private void ShowContent(BasePlayer player)
        {
            CuiHelper.DestroyUi(player, "CfgUI_ContentInner");
            var session = GetSession(player);
            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = { Color = "0 0 0 0" },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
            }, ContentPanel, "CfgUI_ContentInner");

            List<ConVarDef> items;

            if (!string.IsNullOrEmpty(session.SearchQuery))
            {
                string q = session.SearchQuery.ToLower();
                items = schema.Values.Where(d =>
                    d.Key.ToLower().Contains(q) ||
                    d.DisplayName.ToLower().Contains(q) ||
                    d.Description.ToLower().Contains(q) ||
                    d.Category.ToLower().Contains(q)
                ).OrderBy(d => d.Category).ThenBy(d => d.Key).ToList();
            }
            else
            {
                items = schema.Values
                    .Where(d => d.Category == session.Category)
                    .OrderBy(d => d.Key).ToList();
            }

            string headerText = !string.IsNullOrEmpty(session.SearchQuery)
                ? Lang("SearchResults", player, session.SearchQuery, items.Count)
                : $"{session.Category}";

            container.Add(new CuiPanel
            {
                Image = { Color = ColHeader },
                RectTransform = { AnchorMin = "0 0.94", AnchorMax = "1 1" }
            }, "CfgUI_ContentInner", "CfgUI_ContentHeader");

            container.Add(new CuiLabel
            {
                Text = { Text = headerText, FontSize = 14, Align = TextAnchor.MiddleLeft, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.02 0", AnchorMax = "0.7 1" }
            }, "CfgUI_ContentHeader");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("EntryCount", player, items.Count), FontSize = 10, Align = TextAnchor.MiddleRight, Color = ColTextMuted },
                RectTransform = { AnchorMin = "0.7 0", AnchorMax = "0.98 1" }
            }, "CfgUI_ContentHeader");

            float cardHeightPx = 90f;
            float cardGapPx = 6f;
            float totalContentHeight = items.Count * (cardHeightPx + cardGapPx) + cardGapPx;

            container.Add(new CuiElement
            {
                Name = "CfgUI_ScrollView",
                Parent = "CfgUI_ContentInner",
                Components =
                {
                    new CuiScrollViewComponent
                    {
                        ContentTransform = new CuiRectTransform
                        {
                            AnchorMin = "0 1",
                            AnchorMax = "1 1",
                            OffsetMin = $"0 -{totalContentHeight}",
                            OffsetMax = "0 0"
                        },
                        Vertical = true,
                        Horizontal = false,
                        MovementType = ScrollRect.MovementType.Clamped,
                        ScrollSensitivity = 30f,
                        Inertia = true,
                        DecelerationRate = 0.1f
                    },
                    new CuiRawImageComponent { Color = "0 0 0 0" },
                    new CuiRectTransformComponent { AnchorMin = "0 0", AnchorMax = "1 0.94" }
                }
            });

            bool canEdit = permission.UserHasPermission(player.UserIDString, PermEdit);
            bool canEditCrit = permission.UserHasPermission(player.UserIDString, PermEditCritical);

            float yOffset = 0f;

            foreach (var def in items)
            {
                bool userCanEdit = canEdit && (!def.Critical || canEditCrit);
                string cardName = $"CfgUI_Card_{def.Key.Replace(".", "_")}";
                float cardTop = -(yOffset + cardGapPx);
                float cardBottom = -(yOffset + cardGapPx + cardHeightPx);

                container.Add(new CuiPanel
                {
                    Image = { Color = ColCard },
                    RectTransform =
                    {
                        AnchorMin = "0.015 1",
                        AnchorMax = "0.985 1",
                        OffsetMin = $"0 {cardBottom}",
                        OffsetMax = $"0 {cardTop}"
                    }
                }, "CfgUI_ScrollView", cardName);

                string accentColor = def.LiveApply ? ColGreen : ColRed;
                container.Add(new CuiPanel
                {
                    Image = { Color = accentColor },
                    RectTransform = { AnchorMin = "0 0", AnchorMax = "0.004 1" }
                }, cardName);

                container.Add(new CuiLabel
                {
                    Text = { Text = def.DisplayName, FontSize = 13, Align = TextAnchor.MiddleLeft, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                    RectTransform = { AnchorMin = "0.015 0.55", AnchorMax = "0.35 0.95" }
                }, cardName);

                container.Add(new CuiLabel
                {
                    Text = { Text = def.Key, FontSize = 9, Align = TextAnchor.MiddleLeft, Color = ColTextMuted },
                    RectTransform = { AnchorMin = "0.015 0.35", AnchorMax = "0.35 0.55" }
                }, cardName);

                float badgeX = 0.36f;

                container.Add(new CuiButton
                {
                    Button = { Color = ColBadgeInfo, Command = $"cfgui.cmd info {def.Key}" },
                    Text = { Text = "i", FontSize = 9, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                    RectTransform = { AnchorMin = $"{badgeX} 0.62", AnchorMax = $"{badgeX + 0.025} 0.88" }
                }, cardName);

                float liveBadgeX = badgeX + 0.03f;

                string badgeColor = def.LiveApply ? ColBadgeLive : ColBadgeRestart;
                string badgeText = def.LiveApply ? Lang("BadgeLive", player) : Lang("BadgeRestart", player);
                container.Add(new CuiPanel
                {
                    Image = { Color = badgeColor },
                    RectTransform = { AnchorMin = $"{liveBadgeX} 0.62", AnchorMax = $"{liveBadgeX + 0.06} 0.88" }
                }, cardName, $"{cardName}_badge_live");
                container.Add(new CuiLabel
                {
                    Text = { Text = badgeText, FontSize = 8, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                    RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
                }, $"{cardName}_badge_live");

                if (def.Critical)
                {
                    container.Add(new CuiPanel
                    {
                        Image = { Color = ColBadgeRestart },
                        RectTransform = { AnchorMin = $"{badgeX} 0.32", AnchorMax = $"{badgeX + 0.09} 0.58" }
                    }, cardName, $"{cardName}_badge_crit");
                    container.Add(new CuiLabel
                    {
                        Text = { Text = Lang("BadgeCritical", player), FontSize = 8, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                        RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
                    }, $"{cardName}_badge_crit");
                }

                if (dirtyValues.ContainsKey(def.Key))
                {
                    container.Add(new CuiPanel
                    {
                        Image = { Color = ColBadgeDirty },
                        RectTransform = { AnchorMin = $"{liveBadgeX + 0.065} 0.62", AnchorMax = $"{liveBadgeX + 0.155} 0.88" }
                    }, cardName, $"{cardName}_badge_dirty");
                    container.Add(new CuiLabel
                    {
                        Text = { Text = Lang("BadgePending", player), FontSize = 8, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                        RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
                    }, $"{cardName}_badge_dirty");
                }

                container.Add(new CuiPanel
                {
                    Image = { Color = "0 0 0 0" },
                    RectTransform = { AnchorMin = "0.52 0", AnchorMax = "1 1" }
                }, cardName, $"{cardName}_dyn");

                BuildCardDynamic(container, $"{cardName}_dyn", def, userCanEdit, player);

                yOffset += cardHeightPx + cardGapPx;
            }

            if (items.Count == 0)
            {
                container.Add(new CuiLabel
                {
                    Text = { Text = Lang("NoSettingsFound", player), FontSize = 16, Align = TextAnchor.MiddleCenter, Color = ColTextMuted },
                    RectTransform = { AnchorMin = "0 0.4", AnchorMax = "1 0.6" }
                }, "CfgUI_ContentInner");
            }

            CuiHelper.AddUi(player, container);
        }

        private void BuildCardDynamic(CuiElementContainer container, string dynParent, ConVarDef def, bool userCanEdit, BasePlayer player)
        {
            string runtimeVal = GetRuntimeValue(def.Key);
            string savedVal = GetSavedValue(def.Key);

            container.Add(new CuiPanel
            {
                Image = { Color = ColInputBg },
                RectTransform = { AnchorMin = "0 0.15", AnchorMax = "0.54 0.85" }
            }, dynParent, $"{dynParent}_valbox");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("LabelCurrent", player), FontSize = 7, Align = TextAnchor.UpperLeft, Color = ColTextMuted, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.05 0.55", AnchorMax = "0.95 0.95" }
            }, $"{dynParent}_valbox");

            string displayVal = dirtyValues.ContainsKey(def.Key)
                ? FormatValueForConVar(def, dirtyValues[def.Key])
                : (!string.IsNullOrEmpty(runtimeVal) ? runtimeVal : savedVal);
            if (displayVal.Length > 30) displayVal = displayVal.Substring(0, 27) + "...";

            container.Add(new CuiLabel
            {
                Text = { Text = displayVal, FontSize = 11, Align = TextAnchor.LowerLeft, Color = ColTextPrimary, Font = "robotocondensed-regular.ttf" },
                RectTransform = { AnchorMin = "0.05 0.05", AnchorMax = "0.95 0.55" }
            }, $"{dynParent}_valbox");

            if (userCanEdit)
            {
                if (def.Type == ConVarType.Bool)
                {
                    bool currentBool = dirtyValues.ContainsKey(def.Key)
                        ? (dirtyValues[def.Key] is bool db ? db : GetBoolValue(def.Key))
                        : GetBoolValue(def.Key);
                    string toggleColor = currentBool ? ColBtnSuccess : ColBtnDanger;
                    string toggleText = currentBool ? Lang("BoolOn", player) : Lang("BoolOff", player);

                    container.Add(new CuiButton
                    {
                        Button = { Color = toggleColor, Command = $"cfgui.cmd toggle {def.Key}" },
                        Text = { Text = toggleText, FontSize = 11, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                        RectTransform = { AnchorMin = "0.58 0.25", AnchorMax = "0.75 0.75" }
                    }, dynParent);
                }
                else
                {
                    container.Add(new CuiButton
                    {
                        Button = { Color = ColBtnPrimary, Command = $"cfgui.cmd edit {def.Key}" },
                        Text = { Text = "✎", FontSize = 14, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary },
                        RectTransform = { AnchorMin = "0.58 0.25", AnchorMax = "0.75 0.75" }
                    }, dynParent);
                }

                if (dirtyValues.ContainsKey(def.Key))
                {
                    if (def.LiveApply)
                    {
                        container.Add(new CuiButton
                        {
                            Button = { Color = ColBtnSuccess, Command = $"cfgui.cmd apply {def.Key}" },
                            Text = { Text = "▶", FontSize = 12, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary },
                            RectTransform = { AnchorMin = "0.77 0.25", AnchorMax = "0.88 0.75" }
                        }, dynParent);
                    }

                    container.Add(new CuiButton
                    {
                        Button = { Color = "0.4 0.4 0.4 0.6", Command = $"cfgui.cmd revert {def.Key}" },
                        Text = { Text = "↺", FontSize = 12, Align = TextAnchor.MiddleCenter, Color = ColTextSecondary },
                        RectTransform = { AnchorMin = "0.90 0.25", AnchorMax = "0.97 0.75" }
                    }, dynParent);
                }
            }
            else
            {
                container.Add(new CuiLabel
                {
                    Text = { Text = "🔒", FontSize = 12, Align = TextAnchor.MiddleCenter, Color = ColTextMuted },
                    RectTransform = { AnchorMin = "0.58 0.25", AnchorMax = "0.75 0.75" }
                }, dynParent);
            }
        }

        private void RefreshCard(BasePlayer player, string key)
        {
            if (!schema.ContainsKey(key)) return;

            var def = schema[key];
            string cardName = $"CfgUI_Card_{key.Replace(".", "_")}";
            string dynName = $"{cardName}_dyn";
            string badgeDirtyName = $"{cardName}_badge_dirty";

            CuiHelper.DestroyUi(player, dynName);
            CuiHelper.DestroyUi(player, badgeDirtyName);

            bool canEdit = permission.UserHasPermission(player.UserIDString, PermEdit);
            bool canEditCrit = permission.UserHasPermission(player.UserIDString, PermEditCritical);
            bool userCanEdit = canEdit && (!def.Critical || canEditCrit);

            var container = new CuiElementContainer();

            float badgeX = 0.36f;
            float liveBadgeX = badgeX + 0.03f;
            if (dirtyValues.ContainsKey(def.Key))
            {
                container.Add(new CuiPanel
                {
                    Image = { Color = ColBadgeDirty },
                    RectTransform = { AnchorMin = $"{liveBadgeX + 0.065} 0.62", AnchorMax = $"{liveBadgeX + 0.155} 0.88" }
                }, cardName, badgeDirtyName);
                container.Add(new CuiLabel
                {
                    Text = { Text = Lang("BadgePending", player), FontSize = 8, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                    RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
                }, badgeDirtyName);
            }

            container.Add(new CuiPanel
            {
                Image = { Color = "0 0 0 0" },
                RectTransform = { AnchorMin = "0.52 0", AnchorMax = "1 1" }
            }, cardName, dynName);

            BuildCardDynamic(container, dynName, def, userCanEdit, player);

            CuiHelper.AddUi(player, container);
        }

        private void ShowInfoPopup(BasePlayer player, string key)
        {
            if (!schema.ContainsKey(key)) return;

            CuiHelper.DestroyUi(player, "CfgUI_InfoPopup");
            var def = schema[key];
            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = { Color = "0 0 0 0.5" },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" },
                CursorEnabled = true
            }, "Overlay", "CfgUI_InfoPopup");

            container.Add(new CuiButton
            {
                Button = { Color = "0 0 0 0", Command = "cfgui.cmd info_close" },
                Text = { Text = "", FontSize = 1 },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" }
            }, "CfgUI_InfoPopup");

            container.Add(new CuiPanel
            {
                Image = { Color = ColBg },
                RectTransform = { AnchorMin = "0.3 0.38", AnchorMax = "0.7 0.62" }
            }, "CfgUI_InfoPopup", "CfgUI_InfoCard");

            container.Add(new CuiPanel
            {
                Image = { Color = ColBadgeInfo },
                RectTransform = { AnchorMin = "0 0.82", AnchorMax = "1 1" }
            }, "CfgUI_InfoCard", "CfgUI_InfoHeader");

            container.Add(new CuiLabel
            {
                Text = { Text = $"i  {def.DisplayName}", FontSize = 14, Align = TextAnchor.MiddleLeft, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.04 0", AnchorMax = "0.85 1" }
            }, "CfgUI_InfoHeader");

            container.Add(new CuiButton
            {
                Button = { Color = "0.15 0.30 0.55 1", Command = "cfgui.cmd info_close" },
                Text = { Text = "✕", FontSize = 14, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary },
                RectTransform = { AnchorMin = "0.92 0.15", AnchorMax = "0.98 0.85" }
            }, "CfgUI_InfoHeader");

            container.Add(new CuiLabel
            {
                Text = { Text = def.Key, FontSize = 10, Align = TextAnchor.UpperLeft, Color = ColTextMuted, Font = "robotocondensed-regular.ttf" },
                RectTransform = { AnchorMin = "0.04 0.62", AnchorMax = "0.96 0.78" }
            }, "CfgUI_InfoCard");

            string descText = Lang("Desc_" + def.Key, player);
            string infoText = (descText != "Desc_" + def.Key) ? descText : Lang("NoDescription", player);

            container.Add(new CuiLabel
            {
                Text = { Text = infoText, FontSize = 12, Align = TextAnchor.UpperLeft, Color = ColTextPrimary, Font = "robotocondensed-regular.ttf" },
                RectTransform = { AnchorMin = "0.04 0.18", AnchorMax = "0.96 0.60" }
            }, "CfgUI_InfoCard");

            string typeInfo = "";
            if (def.Min.HasValue) typeInfo += Lang("InfoMin", player, def.Min.Value);
            if (def.Max.HasValue) typeInfo += (typeInfo.Length > 0 ? "  |  " : "") + Lang("InfoMax", player, def.Max.Value);
            typeInfo += (typeInfo.Length > 0 ? "  |  " : "") + (def.LiveApply ? Lang("InfoLive", player) : Lang("InfoRestart", player));
            if (def.Critical) typeInfo += "  |  " + Lang("InfoCritical", player);

            container.Add(new CuiLabel
            {
                Text = { Text = typeInfo, FontSize = 9, Align = TextAnchor.LowerLeft, Color = ColTextMuted, Font = "robotocondensed-regular.ttf" },
                RectTransform = { AnchorMin = "0.04 0.04", AnchorMax = "0.96 0.16" }
            }, "CfgUI_InfoCard");

            CuiHelper.AddUi(player, container);
        }

        private void ShowEditPopup(BasePlayer player, string key)
        {
            if (!schema.ContainsKey(key)) return;

            CuiHelper.DestroyUi(player, EditPanel);
            var def = schema[key];
            var container = new CuiElementContainer();

            container.Add(new CuiPanel
            {
                Image = { Color = "0 0 0 0.7" },
                RectTransform = { AnchorMin = "0 0", AnchorMax = "1 1" },
                CursorEnabled = true
            }, "Overlay", EditPanel);

            container.Add(new CuiPanel
            {
                Image = { Color = ColBg },
                RectTransform = { AnchorMin = "0.3 0.3", AnchorMax = "0.7 0.7" }
            }, EditPanel, "CfgUI_EditCard");

            container.Add(new CuiPanel
            {
                Image = { Color = ColHeader },
                RectTransform = { AnchorMin = "0 0.85", AnchorMax = "1 1" }
            }, "CfgUI_EditCard", "CfgUI_EditHeader");

            container.Add(new CuiLabel
            {
                Text = { Text = $"✎  {def.DisplayName}", FontSize = 15, Align = TextAnchor.MiddleLeft, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.04 0", AnchorMax = "0.85 1" }
            }, "CfgUI_EditHeader");

            container.Add(new CuiButton
            {
                Button = { Color = ColBtnDanger, Command = "cfgui.cmd edit_close" },
                Text = { Text = "✕", FontSize = 14, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary },
                RectTransform = { AnchorMin = "0.92 0.15", AnchorMax = "0.98 0.85" }
            }, "CfgUI_EditHeader");

            container.Add(new CuiLabel
            {
                Text = { Text = $"ConVar: {def.Key}", FontSize = 10, Align = TextAnchor.MiddleLeft, Color = ColTextMuted },
                RectTransform = { AnchorMin = "0.04 0.72", AnchorMax = "0.96 0.82" }
            }, "CfgUI_EditCard");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("Desc_" + def.Key, player), FontSize = 11, Align = TextAnchor.MiddleLeft, Color = ColTextSecondary, Font = "robotocondensed-regular.ttf" },
                RectTransform = { AnchorMin = "0.04 0.62", AnchorMax = "0.96 0.72" }
            }, "CfgUI_EditCard");

            string constraintText = Lang("TypeLabel", player, def.Type);
            if (def.Min.HasValue) constraintText += $"  |  Min: {def.Min}";
            if (def.Max.HasValue) constraintText += $"  |  Max: {def.Max}";
            constraintText += def.LiveApply ? "  |  " + Lang("LiveApplicable", player) : "  |  " + Lang("RequiresRestartShort", player);

            container.Add(new CuiLabel
            {
                Text = { Text = constraintText, FontSize = 9, Align = TextAnchor.MiddleLeft, Color = ColTextMuted },
                RectTransform = { AnchorMin = "0.04 0.54", AnchorMax = "0.96 0.62" }
            }, "CfgUI_EditCard");

            string currentVal = GetRuntimeValue(def.Key);
            container.Add(new CuiLabel
            {
                Text = { Text = Lang("CurrentValue", player), FontSize = 10, Align = TextAnchor.MiddleLeft, Color = ColTextMuted, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.04 0.44", AnchorMax = "0.25 0.52" }
            }, "CfgUI_EditCard");

            container.Add(new CuiPanel
            {
                Image = { Color = ColInputBg },
                RectTransform = { AnchorMin = "0.25 0.44", AnchorMax = "0.96 0.52" }
            }, "CfgUI_EditCard", "CfgUI_EditCurrent");

            container.Add(new CuiLabel
            {
                Text = { Text = currentVal, FontSize = 11, Align = TextAnchor.MiddleLeft, Color = ColAccent, Font = "robotocondensed-regular.ttf" },
                RectTransform = { AnchorMin = "0.03 0", AnchorMax = "0.97 1" }
            }, "CfgUI_EditCurrent");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("NewValue", player), FontSize = 10, Align = TextAnchor.MiddleLeft, Color = ColTextMuted, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.04 0.32", AnchorMax = "0.25 0.40" }
            }, "CfgUI_EditCard");

            container.Add(new CuiPanel
            {
                Image = { Color = ColInputBg },
                RectTransform = { AnchorMin = "0.25 0.32", AnchorMax = "0.96 0.40" }
            }, "CfgUI_EditCard", "CfgUI_EditInput");

            container.Add(new CuiElement
            {
                Parent = "CfgUI_EditInput",
                Components =
                {
                    new CuiInputFieldComponent
                    {
                        Text = currentVal,
                        FontSize = 12,
                        Color = ColTextPrimary,
                        Command = $"cfgui.editval {def.Key} ",
                        Font = "robotocondensed-regular.ttf",
                        CharsLimit = 256
                    },
                    new CuiRectTransformComponent { AnchorMin = "0.02 0", AnchorMax = "0.98 1" }
                }
            });

            container.Add(new CuiButton
            {
                Button = { Color = "0.3 0.3 0.3 0.8", Command = "cfgui.cmd edit_close" },
                Text = { Text = Lang("Cancel", player), FontSize = 11, Align = TextAnchor.MiddleCenter, Color = ColTextSecondary, Font = "robotocondensed-bold.ttf" },
                RectTransform = { AnchorMin = "0.04 0.08", AnchorMax = "0.30 0.2" }
            }, "CfgUI_EditCard");

            container.Add(new CuiLabel
            {
                Text = { Text = Lang("EditHint", player), FontSize = 9, Align = TextAnchor.MiddleCenter, Color = ColTextMuted },
                RectTransform = { AnchorMin = "0.04 0.22", AnchorMax = "0.96 0.30" }
            }, "CfgUI_EditCard");

            if (def.LiveApply)
            {
                container.Add(new CuiButton
                {
                    Button = { Color = ColBtnSuccess, Command = $"cfgui.cmd apply {def.Key}" },
                    Text = { Text = Lang("ApplyNow", player), FontSize = 11, Align = TextAnchor.MiddleCenter, Color = ColTextPrimary, Font = "robotocondensed-bold.ttf" },
                    RectTransform = { AnchorMin = "0.55 0.08", AnchorMax = "0.96 0.2" }
                }, "CfgUI_EditCard");
            }
            else
            {
                container.Add(new CuiLabel
                {
                    Text = { Text = Lang("ChangeAfterRestart", player), FontSize = 10, Align = TextAnchor.MiddleCenter, Color = ColYellow },
                    RectTransform = { AnchorMin = "0.55 0.08", AnchorMax = "0.96 0.2" }
                }, "CfgUI_EditCard");
            }

            CuiHelper.AddUi(player, container);
        }

        #endregion

        #region Data Management

        private void SaveValue(BasePlayer player, string key, string rawValue)
        {
            if (!schema.ContainsKey(key)) return;

            if (!HasEditPermission(player, key))
            {
                SendReply(player, Lang("NoPermissionFor", player, key));
                return;
            }

            var def = schema[key];
            object parsed;

            if (!ValidateAndParse(def, rawValue, out parsed, out string error, player))
            {
                SendReply(player, Lang("InvalidValue", player, error));
                return;
            }

            savedValues[key] = parsed;
            dirtyValues[key] = parsed;
            SavePersistedValues();
            RegenerateCfg();

            CuiHelper.DestroyUi(player, EditPanel);
            SendReply(player, Lang("ValueSaved", player, def.DisplayName, parsed));

            RefreshCard(player, key);
            RefreshApplyButton(player);
        }

        private void ToggleBoolValue(BasePlayer player, string key)
        {
            if (!schema.ContainsKey(key)) return;

            if (!HasEditPermission(player, key))
            {
                SendReply(player, Lang("NoPermissionGeneral", player));
                return;
            }

            var def = schema[key];
            if (def.Type != ConVarType.Bool) return;

            bool current = GetBoolValue(key);
            bool newVal = !current;

            savedValues[key] = newVal;
            dirtyValues[key] = newVal;
            SavePersistedValues();
            RegenerateCfg();

            SendReply(player, Lang("BoolToggled", player, def.DisplayName, newVal ? Lang("BoolOn", player) : Lang("BoolOff", player)));

            RefreshCard(player, key);
            RefreshApplyButton(player);
        }

        private void ApplySingleSetting(BasePlayer player, string key)
        {
            if (!schema.ContainsKey(key)) return;

            var def = schema[key];

            if (!HasEditPermission(player, key))
            {
                SendReply(player, Lang("NoPermissionGeneral", player));
                return;
            }

            if (!savedValues.ContainsKey(key))
            {
                SendReply(player, Lang("NoSavedValue", player, def.DisplayName));
                return;
            }

            if (def.LiveApply)
            {
                string val = FormatValueForConVar(def, savedValues[key]);
                ApplyConVar(key, val);
                dirtyValues.Remove(key);
                SavePersistedValues();
                SendReply(player, Lang("Applied", player, def.DisplayName, val));
            }
            else
            {
                dirtyValues.Remove(key);
                SavePersistedValues();
                RegenerateCfg();
                SendReply(player, Lang("RequiresRestart", player, def.DisplayName));
            }

            CuiHelper.DestroyUi(player, EditPanel);
            RefreshCard(player, key);
            RefreshApplyButton(player);
        }

        private void ApplyAllLiveSettings(BasePlayer player)
        {
            if (!HasEditPermission(player, null))
            {
                SendReply(player, Lang("NoPermissionGeneral", player));
                return;
            }

            int applied = 0;
            int pending = 0;
            var appliedKeys = new List<string>();

            foreach (var kvp in dirtyValues.ToList())
            {
                if (!schema.ContainsKey(kvp.Key)) continue;

                var def = schema[kvp.Key];
                if (def.LiveApply && savedValues.ContainsKey(kvp.Key))
                {
                    string val = FormatValueForConVar(def, savedValues[kvp.Key]);
                    ApplyConVar(kvp.Key, val);
                    dirtyValues.Remove(kvp.Key);
                    appliedKeys.Add(kvp.Key);
                    applied++;
                }
                else
                {
                    pending++;
                }
            }

            SavePersistedValues();
            RegenerateCfg();

            string msg = Lang("ApplyAllResult", player, applied);
            if (pending > 0) msg += Lang("ApplyAllPending", player, pending);
            SendReply(player, msg);

            foreach (var appliedKey in appliedKeys)
                RefreshCard(player, appliedKey);

            RefreshApplyButton(player);
        }

        private void RevertValue(BasePlayer player, string key)
        {
            if (!HasEditPermission(player, key))
            {
                SendReply(player, Lang("NoPermissionGeneral", player));
                return;
            }

            if (dirtyValues.ContainsKey(key))
            {
                string runtimeVal = GetRuntimeValue(key);
                if (!string.IsNullOrEmpty(runtimeVal))
                {
                    var def = schema[key];
                    object parsed;
                    if (ValidateAndParse(def, runtimeVal, out parsed, out _))
                        savedValues[key] = parsed;
                }

                dirtyValues.Remove(key);
                SavePersistedValues();
                RegenerateCfg();

                SendReply(player, Lang("Reverted", player, key));
                RefreshCard(player, key);
                RefreshApplyButton(player);
            }
        }

        #endregion

        #region Validation

        private bool ValidateAndParse(ConVarDef def, string rawValue, out object result, out string error, BasePlayer player = null)
        {
            result = null;
            error = null;

            switch (def.Type)
            {
                case ConVarType.String:
                    if (string.IsNullOrEmpty(rawValue))
                    {
                        result = "";
                        return true;
                    }
                    rawValue = rawValue.Replace("\"", "").Replace("\\", "");
                    result = rawValue;
                    return true;

                case ConVarType.Int:
                    if (!int.TryParse(rawValue.Trim(), out int intVal))
                    {
                        error = Lang("ExpectedInt", player, rawValue);
                        return false;
                    }
                    if (def.Min.HasValue && intVal < def.Min.Value)
                    {
                        error = Lang("ValueBelowMin", player, intVal, def.Min.Value);
                        return false;
                    }
                    if (def.Max.HasValue && intVal > def.Max.Value)
                    {
                        error = Lang("ValueAboveMax", player, intVal, def.Max.Value);
                        return false;
                    }
                    result = intVal;
                    return true;

                case ConVarType.Float:
                    rawValue = rawValue.Trim().Replace(",", ".");
                    if (!float.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out float floatVal))
                    {
                        error = Lang("ExpectedFloat", player, rawValue);
                        return false;
                    }
                    if (def.Min.HasValue && floatVal < def.Min.Value)
                    {
                        error = Lang("ValueBelowMin", player, floatVal, def.Min.Value);
                        return false;
                    }
                    if (def.Max.HasValue && floatVal > def.Max.Value)
                    {
                        error = Lang("ValueAboveMax", player, floatVal, def.Max.Value);
                        return false;
                    }
                    result = floatVal;
                    return true;

                case ConVarType.Bool:
                    string boolStr = rawValue.Trim().ToLower();
                    if (boolStr == "true" || boolStr == "1" || boolStr == "an" || boolStr == "on" || boolStr == "yes" || boolStr == "ja")
                    {
                        result = true;
                        return true;
                    }
                    if (boolStr == "false" || boolStr == "0" || boolStr == "aus" || boolStr == "off" || boolStr == "no" || boolStr == "nein")
                    {
                        result = false;
                        return true;
                    }
                    error = Lang("ExpectedBool", player, rawValue);
                    return false;
            }

            error = Lang("UnknownType", player);
            return false;
        }

        #endregion

        #region ConVar Interaction

        private string GetRuntimeValue(string key)
        {
            try
            {
                var cvar = ConsoleSystem.Index.All?.FirstOrDefault(c => c.FullName == key);
                if (cvar != null)
                {
                    string val = cvar.String;
                    if (val != null) return val;
                }

                var output = ConsoleSystem.Run(ConsoleSystem.Option.Server.Quiet(), key);
                if (!string.IsNullOrEmpty(output))
                    return output.Trim().Replace("\"", "");
            }
            catch { }

            return savedValues.ContainsKey(key) ? savedValues[key]?.ToString() ?? "" : "";
        }

        private string GetSavedValue(string key)
        {
            if (savedValues.ContainsKey(key))
                return savedValues[key]?.ToString() ?? "";
            return "";
        }

        private bool GetBoolValue(string key)
        {
            if (savedValues.ContainsKey(key))
            {
                var val = savedValues[key];
                if (val is bool b) return b;
                if (val is string s) return s.ToLower() == "true" || s == "1";
                if (val is int i) return i != 0;
                if (val is long l) return l != 0;
            }

            string rv = GetRuntimeValue(key);
            return rv.ToLower() == "true" || rv == "1";
        }

        private void ApplyConVar(string key, string value)
        {
            try
            {
                ConsoleSystem.Run(ConsoleSystem.Option.Server, key, value);
                Puts($"[ConfigUI] Applied: {key} = {value}");
            }
            catch (Exception ex)
            {
                PrintError($"[ConfigUI] Failed to apply {key}: {ex.Message}");
            }
        }

        private string FormatValueForConVar(ConVarDef def, object value)
        {
            if (value == null) return "";

            switch (def.Type)
            {
                case ConVarType.Bool:
                    if (value is bool b) return b ? "true" : "false";
                    return value.ToString().ToLower();
                case ConVarType.Float:
                    if (value is float f) return f.ToString(CultureInfo.InvariantCulture);
                    if (value is double d) return d.ToString(CultureInfo.InvariantCulture);
                    return value.ToString();
                default:
                    return value.ToString();
            }
        }

        #endregion

        #region Persistence

        private void LoadPersistedValues()
        {
            try
            {
                savedValues = Interface.Oxide.DataFileSystem.ReadObject<Dictionary<string, object>>("cfg_values") ?? new Dictionary<string, object>();
                Puts($"[ConfigUI] {savedValues.Count} settings loaded.");
            }
            catch
            {
                savedValues = new Dictionary<string, object>();
                Puts("[ConfigUI] No saved config found – starting fresh.");
            }
        }

        private void SavePersistedValues()
        {
            Interface.Oxide.DataFileSystem.WriteObject("cfg_values", savedValues);
        }

        private void ApplyLiveSettings()
        {
            int count = 0;
            foreach (var kvp in savedValues)
            {
                if (!schema.ContainsKey(kvp.Key)) continue;
                var def = schema[kvp.Key];
                if (!def.LiveApply) continue;

                string val = FormatValueForConVar(def, kvp.Value);
                ApplyConVar(kvp.Key, val);
                count++;
            }

            Puts($"[ConfigUI] {count} live settings applied on startup.");
        }

        #endregion

        #region CFG Generator

        private void RegenerateCfg()
        {
            try
            {
                var sb = new StringBuilder();
                sb.AppendLine("// ============================================");
                sb.AppendLine("// Generated by RustFlash");
                sb.AppendLine("// DO NOT EDIT – Changes will be overwritten");
                sb.AppendLine($"// Last updated: {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                sb.AppendLine("// Join – https://discord.gg/2ftdtaTQ6S");
                sb.AppendLine("// ============================================");
                sb.AppendLine();

                string lastCategory = "";

                foreach (var kvp in savedValues.OrderBy(v => schema.ContainsKey(v.Key) ? schema[v.Key].Category : "ZZZ").ThenBy(v => v.Key))
                {
                    if (!schema.ContainsKey(kvp.Key)) continue;
                    var def = schema[kvp.Key];

                    if (def.Category != lastCategory)
                    {
                        if (!string.IsNullOrEmpty(lastCategory)) sb.AppendLine();
                        sb.AppendLine($"// ── {def.Category} ──");
                        lastCategory = def.Category;
                    }

                    string val = FormatValueForConVar(def, kvp.Value);

                    if (def.Type == ConVarType.String)
                        sb.AppendLine($"{def.Key} \"{EscapeCfgString(val)}\"");
                    else
                        sb.AppendLine($"{def.Key} {val}");
                }

                File.WriteAllText(generatedCfgPath, sb.ToString());
                Puts($"[ConfigUI] generated_server.cfg updated ({savedValues.Count} entries).");
            }
            catch (Exception ex)
            {
                PrintError($"[ConfigUI] Failed to write generated_server.cfg: {ex.Message}");
            }
        }

        private string EscapeCfgString(string input)
        {
            if (string.IsNullOrEmpty(input)) return "";
            return input.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }

        #endregion

        #region Localization

        private string Lang(string key, BasePlayer player = null, params object[] args)
        {
            string msg = lang.GetMessage(key, this, player?.UserIDString);
            return args.Length > 0 ? string.Format(msg, args) : msg;
        }

        protected override void LoadDefaultMessages()
        {
            lang.RegisterMessages(new Dictionary<string, string>
            {
                // ── Chat Messages ──
                ["NoPermission"] = "<color=#CD4632>No permission.</color> You need the permission <color=#CC5533>cfg.view</color>",
                ["NoPermissionFor"] = "<color=#CD4632>No permission</color> for {0}",
                ["NoPermissionGeneral"] = "<color=#CD4632>No permission</color>",
                ["InvalidValue"] = "<color=#CD4632>Invalid value:</color> {0}",
                ["ValueSaved"] = "<color=#DAC020>Saved:</color> {0} = {1} (pending)",
                ["BoolToggled"] = "<color=#DAC020>{0}:</color> {1} (pending)",
                ["BoolOn"] = "ON",
                ["BoolOff"] = "OFF",
                ["NoSavedValue"] = "<color=#DAC020>No saved value</color> for {0}",
                ["Applied"] = "<color=#8BC34A>Applied:</color> {0} = {1}",
                ["RequiresRestart"] = "<color=#DAC020>{0}</color> will take effect after the next restart.",
                ["ApplyAllResult"] = "<color=#8BC34A>{0} settings applied live.</color>",
                ["ApplyAllPending"] = " <color=#DAC020>{0} require restart.</color>",
                ["Reverted"] = "<color=#8BC34A>Reverted:</color> {0}",

                // ── Validation ──
                ["ExpectedInt"] = "Expected: Integer. Received: \"{0}\"",
                ["ExpectedFloat"] = "Expected: Decimal number. Received: \"{0}\"",
                ["ExpectedBool"] = "Expected: true/false. Received: \"{0}\"",
                ["ValueBelowMin"] = "Value {0} is below minimum {1}",
                ["ValueAboveMax"] = "Value {0} is above maximum {1}",
                ["UnknownType"] = "Unknown type",

                // ── UI Header ──
                ["HeaderTitle"] = "cfg",
                ["Categories"] = "CATEGORIES",

                // ── Sidebar ──
                ["SavedCount"] = "{0} saved",
                ["PendingCount"] = "<color=#DAC020>{0} pending</color>",

                // ── Content Header ──
                ["SearchResults"] = "Search results for \"{0}\" ({1} results)",
                ["EntryCount"] = "{0} entries",
                ["NoSettingsFound"] = "No settings found.",

                // ── Badges ──
                ["BadgeLive"] = "LIVE",
                ["BadgeRestart"] = "RESTART",
                ["BadgeCritical"] = "CRITICAL",
                ["BadgePending"] = "PENDING",

                // ── Card ──
                ["LabelCurrent"] = "CURRENT",

                // ── Buttons ──
                ["AllSaved"] = "✔ ALL SAVED",
                ["ApplyCount"] = "▶ APPLY ({0})",
                ["Cancel"] = "CANCEL",
                ["ApplyNow"] = "APPLY NOW",

                // ── Edit Popup ──
                ["CurrentValue"] = "Current value:",
                ["NewValue"] = "New value:",
                ["EditHint"] = "Enter new value and confirm with Enter",
                ["LiveApplicable"] = "✓ Can be applied live",
                ["RequiresRestartShort"] = "⚠ Requires restart",
                ["ChangeAfterRestart"] = "⚠ Change will take effect after restart",

                // ── Info Popup ──
                ["NoDescription"] = "No description available for this setting.",
                ["InfoMin"] = "Min: {0}",
                ["InfoMax"] = "Max: {0}",
                ["InfoLive"] = "Can be applied live",
                ["InfoRestart"] = "Requires server restart",
                ["InfoCritical"] = "CRITICAL",

                // ── Type Label ──
                ["TypeLabel"] = "Type: {0}",

// ── ConVar Descriptions ──
                ["Desc_server.hostname"] = "Der angezeigte Servername in der Serverliste",
                ["Desc_server.description"] = "Serverbeschreibung (wird im Serverinfo angezeigt)",
                ["Desc_server.url"] = "Link zur Server-Website",
                ["Desc_server.headerimage"] = "URL zum Server-Headerbild (Serverliste)",
                ["Desc_server.tags"] = "Komma-getrennte Tags (z.B. monthly,vanilla,eu)",
                ["Desc_server.maxplayers"] = "Maximale Spieleranzahl auf dem Server",
                ["Desc_server.worldsize"] = "Map-Größe in Metern (z.B. 3000-6000)",
                ["Desc_server.seed"] = "Seed für die prozedurale Map-Generierung",
                ["Desc_server.saveinterval"] = "Automatisches Speichern alle X Sekunden",
                ["Desc_server.globalchat"] = "Globalen Chat aktivieren (true/false)",
                ["Desc_server.pve"] = "PvE Modus aktivieren (kein Spieler-Schaden)",
                ["Desc_server.stability"] = "Stabilitätssystem aktivieren",
                ["Desc_rcon.port"] = "Port für Remote Console Zugriff",
                ["Desc_rcon.password"] = "Passwort für RCON-Zugang (KRITISCH!)",
                ["Desc_rcon.web"] = "WebSocket RCON aktivieren (1=an, 0=aus)",
                ["Desc_fps.limit"] = "Server Framerate Limit (-1 = unbegrenzt)",
                ["Desc_server.tickrate"] = "Server Tickrate (Standard: 10)",
                ["Desc_server.netcache"] = "Netzwerk-Cache aktivieren",
                ["Desc_decay.scale"] = "Multiplikator für Verfall (0=aus, 1=normal, 2=doppelt)",
                ["Desc_decay.tick"] = "Sekunden zwischen Decay-Berechnungen",
                ["Desc_decay.upkeep"] = "Upkeep-System aktivieren",
                ["Desc_env.time"] = "Aktuelle In-Game Tageszeit (0-24)",
                ["Desc_env.daylength"] = "Dauer eines Tages in Minuten",
                ["Desc_env.nightlength"] = "Dauer einer Nacht in Minuten",
                ["Desc_heli.lifetimeminutes"] = "Patrol Helicopter Lebensdauer in Minuten",
                ["Desc_heli.guns"] = "Helicopter Waffen aktivieren",
                ["Desc_heli.bulletdamagescale"] = "Schadens-Multiplikator für Heli-Kugeln",
                ["Desc_heli.bulletaccuracy"] = "Treffgenauigkeit des Helicopters",
                ["Desc_bradley.enabled"] = "Bradley APC Spawn aktivieren",
                ["Desc_bradley.respawndelayminutes"] = "Bradley Respawn-Zeit in Minuten",
                ["Desc_crafting.instant"] = "Sofortiges Craften aktivieren",
                ["Desc_crafting.timescale"] = "Multiplikator für Craftzeit (kleiner=schneller)",
                ["Desc_chat.enabled"] = "Chat-System ein/ausschalten",
                ["Desc_chat.serverlog"] = "Chat-Nachrichten im Server-Log speichern",
                ["Desc_boatai.enable_mount_sync_distance"] = "Distanz, ab der montierte Sitze synchronisiert werden",
                ["Desc_ai.npc_spawn_on_deep_sea_islands"] = "NPCs auf Deep Sea Inseln spawnen",
                ["Desc_debug.disablelootnavobstaclesindeepsea"] = "Loot-Navigations-Hindernisse in Deep Sea deaktivieren",
                ["Desc_deepsea.block_building"] = "Bauen im Deep Sea blockieren",
                ["Desc_deepsea.boat_drift_deep_sea"] = "Boot-Drift-Verhalten im Deep Sea aktivieren",
                ["Desc_deepsea.debug_portal_spawnattempts"] = "Debug-Logging für Portal-Spawn-Versuche",
                ["Desc_deepsea.enabled"] = "Deep Sea ein-/ausschalten. Benötigt Server-Neustart. Gespeicherte Entities werden beim nächsten Start gelöscht.",
                ["Desc_deepsea.floatingcity_count"] = "Anzahl der zu spawnenden Floating Cities",
                ["Desc_deepsea.floatingcity_edgemargin"] = "Minimaler Abstand der Floating City vom Deep Sea Rand",
                ["Desc_deepsea.floatingcity_mindist"] = "Minimaler Abstand zwischen Floating Cities",
                ["Desc_deepsea.floatingcity_radius"] = "Platzierungsradius für Floating City Abstände",
                ["Desc_deepsea.forceentranceportaldirection"] = "Eingangsportal-Richtung: 0=Kartenbasiert, 1=Nord, 2=Ost, 3=Süd, 4=West",
                ["Desc_deepsea.ghostship_count"] = "Anzahl der zu spawnenden Ghost Ships",
                ["Desc_deepsea.ghostship_edgemargin"] = "Minimaler Abstand des Ghost Ships vom Deep Sea Rand",
                ["Desc_deepsea.ghostship_mindist"] = "Minimaler Abstand zwischen Ghost Ships",
                ["Desc_deepsea.ghostship_radius"] = "Platzierungsradius für Ghost Ship Abstände",
                ["Desc_deepsea.hackablecrate_count"] = "Anzahl der hackbaren Crates im Deep Sea",
                ["Desc_deepsea.island_count"] = "Anzahl der zu spawnenden Inseln",
                ["Desc_deepsea.island_edgemargin"] = "Minimaler Abstand der Insel vom Deep Sea Rand",
                ["Desc_deepsea.island_mindist"] = "Minimaler Abstand zwischen Inseln",
                ["Desc_deepsea.island_portal_terrain_distance"] = "Distanz für Portal/Terrain-Prüfungen nahe Inseln",
                ["Desc_deepsea.island_radius"] = "Platzierungsradius für Insel-Abstände",
                ["Desc_deepsea.logs"] = "Deep Sea Logging aktivieren",
                ["Desc_deepsea.portals_use_whitelist"] = "Portale nur für Whitelist-Fahrzeuge öffnen",
                ["Desc_deepsea.rhib_count"] = "Anzahl der zu spawnenden RHIB-Gruppen",
                ["Desc_deepsea.rhib_edgemargin"] = "Minimaler Abstand der RHIB-Gruppe vom Deep Sea Rand",
                ["Desc_deepsea.rhib_mindist"] = "Minimaler Abstand zwischen RHIB-Gruppen",
                ["Desc_deepsea.rhib_radius"] = "Platzierungsradius für RHIB-Abstände",
                ["Desc_deepsea.wipecooldown"] = "Sekunden bevor Deep Sea nach dem Schließen wieder öffnet",
                ["Desc_deepsea.wipeduration"] = "Dauer des Deep Sea Events in Sekunden",
                ["Desc_deepsea.wipeendphaseduration"] = "Dauer der finalen Wipe-Phase in Sekunden (schlechtes Wetter etc.)",
                ["Desc_deepsea.wiperadiationphaseduration"] = "Sekunden bevor die Strahlung vor dem Wipe einsetzt",
                ["Desc_server.deepseafogofwar"] = "Deep Sea Karte mit Fog of War abdecken",
                ["Desc_vehicle.deepseaportal_boundary_force_start_distance"] = "Distanz von der Portalgrenze, ab der die Grenzkraft wirkt",
                ["Desc_planterboxstatic.deepsearespawnchecktimer"] = "Respawn-Check-Timer (Sekunden) für statische Pflanzboxen im Deep Sea",
                ["Desc_playerboat.deepseatransitionpowerdowngraceduration"] = "Sekunden Toleranz beim Power-Down während Deep Sea Transition",
                ["Desc_antihack.admincheat"] = "Admin-Cheat-Modus aktivieren (deaktiviert Antihack-Checks für Admins)",
                ["Desc_antihack.build_inside_check"] = "Prüft ob Spieler innerhalb eines Gebäudes bauen (0=aus, 1=prüfen, 2=blockieren)",
                ["Desc_antihack.build_losradius"] = "Sichtlinien-Radius für Bau-Antihack-Prüfung (Meter)",
                ["Desc_antihack.build_losradius_sleepingbag"] = "Sichtlinien-Radius für Schlafsack-Platzierungs-Prüfung (Meter)",
                ["Desc_antihack.build_terraincheck"] = "Terrain-Kollisionsprüfung beim Bauen aktivieren",
                ["Desc_antihack.build_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung beim Bauen aktivieren",
                ["Desc_antihack.explosive_vehicle_parent_damage_deployables"] = "Should explosives parented to vehicles damage deployables",
                ["Desc_antihack.eye_clientframes"] = "Anzahl Client-Frames für Eye-Check-Backtracking (Verzögerungspuffer)",
                ["Desc_antihack.eye_distance_parented_mounted_forgiveness"] = "Toleranz für Eye-Check-Distanz bei montierten/angehängten Spielern (Meter)",
                ["Desc_antihack.eye_forgiveness"] = "Toleranzwert für Eye-Position-Validierung (Meter)",
                ["Desc_antihack.eye_history_forgiveness"] = "Toleranz für historische Eye-Positions-Prüfung (Meter)",
                ["Desc_antihack.eye_history_penalty"] = "Strafpunkte bei Eye-History-Verletzung",
                ["Desc_antihack.eye_losradius"] = "Sichtlinien-Radius für Eye-Antihack-Prüfung (Meter)",
                ["Desc_antihack.eye_noclip_cutoff"] = "Schwellenwert ab dem Eye-Noclip als Verstoß gilt",
                ["Desc_antihack.eye_noclip_margin"] = "Toleranzabstand für Eye-Noclip-Erkennung (Meter)",
                ["Desc_antihack.eye_penalty"] = "Strafpunkte bei Eye-Check-Verletzung",
                ["Desc_antihack.eye_protection"] = "Schutzstufe für Eye-Checks (0=aus, höher=strenger)",
                ["Desc_antihack.eye_serverframes"] = "Anzahl Server-Frames für Eye-Check-Backtracking",
                ["Desc_antihack.eye_terraincheck"] = "Terrain-Kollisionsprüfung für Eye-Position aktivieren",
                ["Desc_antihack.eye_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung für Eye-Position aktivieren",
                ["Desc_antihack.flyhack_extrusion"] = "Extrusionstiefe bei Flyhack-Kollisionsprüfung (Meter)",
                ["Desc_antihack.flyhack_forgiveness_horizontal"] = "Horizontale Toleranz bei Flyhack-Erkennung (Meter)",
                ["Desc_antihack.flyhack_forgiveness_horizontal_inertia"] = "Trägheits-Toleranz für horizontale Flyhack-Erkennung",
                ["Desc_antihack.flyhack_forgiveness_vertical"] = "Vertikale Toleranz bei Flyhack-Erkennung (Meter)",
                ["Desc_antihack.flyhack_forgiveness_vertical_inertia"] = "Trägheits-Toleranz für vertikale Flyhack-Erkennung",
                ["Desc_antihack.flyhack_margin"] = "Toleranzabstand für Flyhack-Kollisionsprüfung (Meter)",
                ["Desc_antihack.flyhack_maxsteps"] = "Maximale Schritte bei der Flyhack-Positionsvalidierung",
                ["Desc_antihack.flyhack_penalty"] = "Strafpunkte bei Flyhack-Verletzung",
                ["Desc_antihack.flyhack_protection"] = "Schutzstufe für Flyhack-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.flyhack_reject"] = "Ungültige Positionen bei Flyhack-Erkennung direkt ablehnen",
                ["Desc_antihack.flyhack_stepsize"] = "Schrittgröße bei der Flyhack-Positionsvalidierung (Meter)",
                ["Desc_antihack.flyhack_usecachedstate"] = "Gecachten Spielerzustand für Flyhack-Prüfung verwenden (Performance)",
                ["Desc_antihack.impact_effect_distance_forgiveness"] = "Distanztoleranz für Einschlag-Effekt-Validierung (Meter)",
                ["Desc_antihack.maxdeltatime"] = "Maximale Delta-Zeit pro Tick für Antihack-Berechnungen (Sekunden)",
                ["Desc_antihack.maxdesync"] = "Maximale erlaubte Desynchronisation zwischen Client und Server (Sekunden)",
                ["Desc_antihack.maxviolation"] = "Maximale Verstoßpunkte bevor eine Maßnahme ausgelöst wird",
                ["Desc_antihack.melee_clientframes"] = "Anzahl Client-Frames für Nahkampf-Backtracking",
                ["Desc_antihack.melee_forgiveness"] = "Toleranz bei Nahkampf-Treffervalidierung (Meter)",
                ["Desc_antihack.melee_losforgiveness"] = "Sichtlinien-Toleranz bei Nahkampf-Prüfung (Meter)",
                ["Desc_antihack.melee_penalty"] = "Strafpunkte bei Nahkampf-Antihack-Verletzung",
                ["Desc_antihack.melee_protection"] = "Schutzstufe für Nahkampf-Validierung (0=aus, höher=strenger)",
                ["Desc_antihack.melee_serverframes"] = "Anzahl Server-Frames für Nahkampf-Backtracking",
                ["Desc_antihack.melee_terraincheck"] = "Terrain-Kollisionsprüfung für Nahkampftreffer aktivieren",
                ["Desc_antihack.melee_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung für Nahkampftreffer aktivieren",
                ["Desc_antihack.mesh_inside_check_distance"] = "Prüfdistanz für Mesh-Inside-Check (erkennt Spieler innerhalb von Objekten)",
                ["Desc_antihack.modelstate"] = "Model-State-Validierung aktivieren (prüft Spieleranimationszustand)",
                ["Desc_antihack.noclip_margin"] = "Toleranzabstand für Noclip-Kollisionsprüfung (Meter)",
                ["Desc_antihack.noclip_maxsteps"] = "Maximale Schritte bei der Noclip-Positionsvalidierung",
                ["Desc_antihack.noclip_penalty"] = "Strafpunkte bei Noclip-Verletzung",
                ["Desc_antihack.noclip_protection"] = "Schutzstufe für Noclip-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.noclip_reject"] = "Ungültige Positionen bei Noclip-Erkennung direkt ablehnen",
                ["Desc_antihack.noclip_stepsize"] = "Schrittgröße bei der Noclip-Positionsvalidierung (Meter)",
                ["Desc_antihack.objectplacement"] = "Objekt-Platzierungs-Validierung aktivieren (verhindert Platzierung durch Wände)",
                ["Desc_antihack.projectile_anglechange"] = "Maximal erlaubte Winkeländerung eines Projektils pro Frame (Grad)",
                ["Desc_antihack.projectile_clientframes"] = "Anzahl Client-Frames für Projektil-Backtracking",
                ["Desc_antihack.projectile_damagedepth"] = "Tiefe der Schadens-Kollisionsprüfung für Projektile (Meter)",
                ["Desc_antihack.projectile_desync"] = "Maximal erlaubte Desynchronisation für Projektil-Positionen (Sekunden)",
                ["Desc_antihack.projectile_distance_forgiveness_minimum"] = "Minimale Distanztoleranz bei Projektil-Validierung (Meter)",
                ["Desc_antihack.projectile_forgiveness"] = "Toleranz bei Projektil-Treffervalidierung (Meter)",
                ["Desc_antihack.projectile_impactspawndepth"] = "Tiefe des Einschlag-Spawn-Checks für Projektile (Meter)",
                ["Desc_antihack.projectile_losforgiveness"] = "Sichtlinien-Toleranz bei Projektil-Validierung (Meter)",
                ["Desc_antihack.projectile_penalty"] = "Strafpunkte bei Projektil-Antihack-Verletzung",
                ["Desc_antihack.projectile_positionoffset"] = "Positionsoffset-Toleranz bei Projektil-Validierung (Meter)",
                ["Desc_antihack.projectile_protection"] = "Schutzstufe für Projektil-Validierung (0=aus, höher=strenger)",
                ["Desc_antihack.projectile_serverframes"] = "Anzahl Server-Frames für Projektil-Backtracking",
                ["Desc_antihack.projectile_terraincheck"] = "Terrain-Kollisionsprüfung für Projektile aktivieren",
                ["Desc_antihack.projectile_trajectory"] = "Trajektorien-Validierung für Projektile aktivieren",
                ["Desc_antihack.projectile_trajectory_update"] = "Trajektorien-Updates für Projektile verarbeiten (Live-Positionskorrektur)",
                ["Desc_antihack.projectile_update_limit"] = "Maximale Anzahl Trajektorien-Updates pro Projektil",
                ["Desc_antihack.projectile_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung für Projektile aktivieren",
                ["Desc_antihack.projectile_velocitychange"] = "Maximal erlaubte Geschwindigkeitsänderung eines Projektils pro Frame",
                ["Desc_antihack.relaxationpause"] = "Pause nach einem Verstoß bevor Violations wieder abgebaut werden (Sekunden)",
                ["Desc_antihack.relaxationrate"] = "Rate mit der Verstoßpunkte pro Sekunde abgebaut werden",
                ["Desc_antihack.rpc_timer_forgiveness"] = "Zeittoleranz für RPC-Timer-Validierung (Sekunden)",
                ["Desc_antihack.rpcstallfade"] = "Abbaurate für RPC-Stall-Zähler pro Sekunde",
                ["Desc_antihack.rpcstallmode"] = "Reaktionsmodus bei RPC-Stall-Erkennung (0=aus, 1=loggen, 2=kicken)",
                ["Desc_antihack.rpcstallthreshold"] = "Schwellenwert für RPC-Stall-Erkennung (Anzahl blockierter RPCs)",
                ["Desc_antihack.server_occlusion_admin_bypass"] = "Admins umgehen die Server-Okklusion (sehen alle Spieler immer)",
                ["Desc_antihack.server_occlusion_blocked_grid_threshold"] = "Schwellenwert für blockierte Grid-Zellen bei Server-Okklusion",
                ["Desc_antihack.server_occlusion_caching"] = "Okklusions-Ergebnisse cachen für bessere Performance",
                ["Desc_antihack.server_occlusion_disable_los"] = "Sichtlinien-Check bei Server-Okklusion deaktivieren",
                ["Desc_antihack.server_occlusion_disable_sleeper_los"] = "Sichtlinien-Check für Schläfer bei Server-Okklusion deaktivieren",
                ["Desc_antihack.server_occlusion_neighbour_threshold"] = "Schwellenwert für Nachbar-Grid-Zellen bei Server-Okklusion",
                ["Desc_antihack.server_occlusion_save_grid"] = "Okklusions-Grid zwischen Restarts auf Disk speichern",
                ["Desc_antihack.server_occlusion_use_neighbour_thresholds"] = "Nachbar-Schwellenwerte bei Server-Okklusion verwenden",
                ["Desc_antihack.serverside_fall_damage"] = "Fallschaden serverseitig berechnen und anwenden",
                ["Desc_antihack.speedhack_forgiveness"] = "Geschwindigkeitstoleranz bei Speedhack-Erkennung (m/s)",
                ["Desc_antihack.speedhack_forgiveness_inertia"] = "Trägheits-Toleranz bei Speedhack-Erkennung",
                ["Desc_antihack.speedhack_penalty"] = "Strafpunkte bei Speedhack-Verletzung",
                ["Desc_antihack.speedhack_protection"] = "Schutzstufe für Speedhack-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.speedhack_reject"] = "Ungültige Positionen bei Speedhack-Erkennung direkt ablehnen",
                ["Desc_antihack.speedhack_slopespeed"] = "Zusätzliche Geschwindigkeitstoleranz auf Hängen/Steigungen (m/s)",
                ["Desc_antihack.terrain_check_geometry"] = "Geometrie-Kollisionsprüfung für Terrain-Antihack aktivieren",
                ["Desc_antihack.terrain_kill"] = "Spieler beim Erkennen von Terrain-Hack töten",
                ["Desc_antihack.terrain_padding"] = "Toleranzabstand zum Terrain bei Terrain-Antihack-Prüfung (Meter)",
                ["Desc_antihack.terrain_penalty"] = "Strafpunkte bei Terrain-Hack-Verletzung",
                ["Desc_antihack.terrain_protection"] = "Schutzstufe für Terrain-Hack-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.tick_buffer_noclip_threshold"] = "Schwellenwert im Tick-Buffer für Noclip-Erkennung",
                ["Desc_antihack.tick_buffer_preventions"] = "Tick-Buffer-basierte Prävention aktivieren",
                ["Desc_antihack.tick_buffer_reject_threshold"] = "Schwellenwert für Tick-Buffer-Ablehnung bei zu vielen Verstößen",
                ["Desc_antihack.tick_buffer_server_lag_threshold"] = "Lag-Schwellenwert bei dem Tick-Buffer-Prüfungen ausgesetzt werden (ms)",
                ["Desc_antihack.tick_distance_forgiveness"] = "Distanztoleranz zwischen aufeinanderfolgenden Tick-Positionen (Meter)",
                ["Desc_antihack.tick_max_distance"] = "Maximale Distanz die ein Spieler pro Tick zurücklegen darf (Meter)",
                ["Desc_antihack.tick_max_distance_falling"] = "Maximale Distanz pro Tick beim Fallen (Meter)",
                ["Desc_antihack.tick_max_distance_parented"] = "Maximale Distanz pro Tick bei angehängten Spielern (z.B. auf Fahrzeugen) (Meter)",
                ["Desc_antihack.tickhistoryforgiveness"] = "Toleranz bei der Tick-History-Validierung (Meter)",
                ["Desc_antihack.tickhistorytime"] = "Zeitfenster der gespeicherten Tick-History (Sekunden)",
                ["Desc_antihack.use_legacy_mesh_inside_check"] = "Alten Mesh-Inside-Check-Algorithmus verwenden (Kompatibilität)",
                ["Desc_antihack.userlevel"] = "Minimales Trust-Level das Spieler benötigen um dem Server beizutreten",
                ["Desc_chat.historysize"] = "Number of messages to keep in memory for chat history",
                ["Desc_chat.localchatrange"] = "Range in meters for local chat visibility",
                ["Desc_clan.enabled"] = "Enables the clan system if set to true (must be set at boot, requires restart)",
                ["Desc_clan.maxmembercount"] = "Maximum number of members each clan can have (local backend only!)",
                ["Desc_clan.scorefordestroyingbradley"] = "How much score players earn for destroying bradley",
                ["Desc_clan.scorefordestroyingtoolcupboards"] = "How much score players earn for destroying other player's tool cupboards",
                ["Desc_clan.scoreforhackingcrates"] = "How much score players earn for hacking crates",
                ["Desc_clan.scoreforkilledbyplayerinotherclan"] = "How much score players earn for being killed by a player in another clan (this value should be negative)",
                ["Desc_clan.scoreforkillingplayerinotherclan"] = "How much score players earn for killing a player in another clan",
                ["Desc_clan.scoreforkillingunarmedplayer"] = "How much score players earn for killing unarmed players (this value should be negative)",
                ["Desc_clan.scoreforlootingelitecrate"] = "How much score players earn for looting an elite crate",
                ["Desc_clan.scoreforopeninghackedcrates"] = "How much score players earn for opening hacked crates",
                ["Desc_clan.scoreforreachingcargoship"] = "How much score players earn for reaching cargo ship",
                ["Desc_clan.scoreforrunningexcavator"] = "How much score players earn for running the excavator",
                ["Desc_party.maxpartyspawnattempts"] = "Maximum spawn attempts when creating a party",
                ["Desc_party.maxpartyspawndistance"] = "Maximum distance in meters for party spawn locations",
                ["Desc_party.nearbypartyspawns"] = "Allows party members to spawn near each other",
                ["Desc_relationshipmanager.forgetafterminutes"] = "Time in minutes after which NPCs will forget about a player",
                ["Desc_relationshipmanager.maxplayerrelationships"] = "Maximum number of player relationships an NPC can maintain",
                ["Desc_relationshipmanager.mugshotupdateinterval"] = "Interval in seconds to update mugshot information",
                ["Desc_relationshipmanager.seendistance"] = "Distance in meters at which NPCs can see players",
                ["Desc_app.alarmcooldown"] = "Cooldown time before alarms can send another notification (in seconds)",
                ["Desc_app.listenip"] = "IP address the app service should listen on",
                ["Desc_app.maxconnections"] = "Maximum number of concurrent connections to the app service",
                ["Desc_app.maxconnectionsperip"] = "Maximum connections allowed per IP address",
                ["Desc_app.maxmessagesize"] = "Maximum size of messages in bytes",
                ["Desc_app.notifications"] = "Enables sending push notifications",
                ["Desc_app.port"] = "Port for the app service to listen on",
                ["Desc_app.publicip"] = "Public IP address for the app service",
                ["Desc_app.queuelimit"] = "Max number of queued messages - set to 0 to disable message processing",
                ["Desc_app.update"] = "Disables updating entirely - emergency use only",
                ["Desc_craft.instant"] = "Enable instant crafting for all items",
                ["Desc_adventcalendar.overrideadventcalendarday"] = "Override the current advent calendar day (0-24)",
                ["Desc_adventcalendar.overrideadventcalendarmonth"] = "Override the current advent calendar month (1-12)",
                ["Desc_ai.logissues"] = "Enable logging of AI issues and errors",
                ["Desc_ai.npc_speed_sprint"] = "npc_speed_walk define the speed of an npc when in the sprint state, and should be a number between 0 and 1. (Default: 1.0)",
                ["Desc_aithinkmanager.animalframebudgetms"] = "Maximum milliseconds per frame to spend on animal AI thinking",
                ["Desc_aithinkmanager.framebudgetms"] = "Maximum milliseconds per frame to spend on NPC AI thinking",
                ["Desc_aithinkmanager.petframebudgetms"] = "Maximum milliseconds per frame to spend on pet AI thinking",
                ["Desc_antihack.debuglevel"] = "Debug-Level für Antihack-Logging (0=aus, höher=mehr Details)",
                ["Desc_antihack.enforcementlevel"] = "Durchsetzungsstufe bei Antihack-Verstößen (0=loggen, 1=kicken, 2=bannen)",
                ["Desc_antihack.eye_noclip_backtracking"] = "Backtracking-Frames für Eye-Noclip-Erkennung",
                ["Desc_antihack.forceposition"] = "Spielerposition bei Verstoß zwangsweise korrigieren",
                ["Desc_antihack.melee_backtracking"] = "Backtracking-Zeit für Nahkampf-Validierung (Sekunden)",
                ["Desc_antihack.projectile_backtracking"] = "Backtracking-Zeit für Projektil-Validierung (Sekunden)",
                ["Desc_antihack.reporting"] = "Antihack-Verstöße an den Rust-Reporting-Server senden",
                ["Desc_antihack.terrain_timeslice"] = "Zeitscheibe für Terrain-Antihack-Berechnungen (ms)",
                ["Desc_autoturret.scan_budget_ms"] = "How many milliseconds to spend on target scanning per frame",
                ["Desc_baseboat.debug_eject_ai"] = "Enable debug mode for boat AI ejection",
                ["Desc_basefishingrod.forcefail"] = "Force fishing rod to always fail",
                ["Desc_basefishingrod.forcesuccess"] = "Force fishing rod to always succeed",
                ["Desc_basepet.movementupdatebudgetms"] = "Maximum milliseconds per frame for pet movement updates",
                ["Desc_baseplayer.botcolliderframebudgetms"] = "Maximum milliseconds per frame for bot collider updates",
                ["Desc_baseplayer.lifestoryframebudgetms"] = "Maximum milliseconds per frame for player life story updates",
                ["Desc_baseplayer.relationshipupdatequeueframebudgetms"] = "Maximum milliseconds per frame for relationship update queue processing",
                ["Desc_batching.verbose"] = "Enable verbose batching logging",
                ["Desc_beeswarmai.think_budget_ms"] = "How many milliseconds to spend on thinking per frame",
                ["Desc_boatai.boat_ai_frame_budget_ms"] = "How long per frame to spend on boat ai",
                ["Desc_boatai.draw_debugs"] = "Draw debug information for boat AI",
                ["Desc_boatai.print_debugs"] = "Print debug information for boat AI to console",
                ["Desc_boatbuildingstation.logboatbuildingevents"] = "Log all boat building events to console",
                ["Desc_boombox.backtracklength"] = "Number of previous songs to keep in boombox history",
                ["Desc_camerarenderer.completionframebudgetms"] = "Maximum milliseconds per frame for camera rendering completion",
                ["Desc_cargoship.docking_debug"] = "Enable debug logging for cargo ship docking",
                ["Desc_cctv.inputbudgetms"] = "Maximum milliseconds per frame for CCTV input processing",
                ["Desc_commandblock.commands_enabled"] = "Can command blocks execute commands",
                ["Desc_commandblock.log_executions"] = "Print a log message when a command block is executed",
                ["Desc_commandblock.use_player"] = "If enabled, commands from command blocks will run using the last player who set them, allowing for a wider range of commands to be used",
                ["Desc_convartimedprefabspawner.prefab_despawn_time"] = "Time in seconds before spawned prefabs are despawned. Set to 0 to disable despawning.",
                ["Desc_convartimedprefabspawner.prefab_spawn_interval"] = "Time in seconds between prefab spawns. Set to 0 to disable spawning.",
                ["Desc_convartimedprefabspawner.prefab_spawn_interval_variance"] = "Variance in seconds to add/subtract from the spawn interval",
                ["Desc_convartimedprefabspawner.prefab_spawn_random_position_offset"] = "Maximum random offset (sphere radius) from the spawner's position when spawning prefabs",
                ["Desc_convartimedprefabspawner.prefab_spawn_random_rotation"] = "If true, spawned prefabs will have a random rotation",
                ["Desc_creative.alwaysonenabled"] = "Enable creative mode always on server",
                ["Desc_debug.debugclippingchecks"] = "Shows debug info for what objects are causing clipping checks to fail.",
                ["Desc_debug.debugdismounts"] = "Enable debug logging for player dismounting",
                ["Desc_debug.printmissionspeakinfo"] = "Print mission peak information to console",
                ["Desc_decay.debug"] = "Enable decay system debug logging",
                ["Desc_decay.delay_override"] = "When set to a value above 0 everything will decay with this delay",
                ["Desc_decay.duration_override"] = "When set to a value above 0 everything will decay with this duration",
                ["Desc_decay.outside_test_range"] = "Maximum distance to test to see if a structure is outside, higher values are slower but accurate for huge buildings",
                ["Desc_demo.recordlist"] = "List of demos to record",
                ["Desc_demo.splitmegabytes"] = "Split demo recordings at this megabyte size",
                ["Desc_demo.splitseconds"] = "Split demo recordings at this time interval in seconds",
                ["Desc_drone.altitudespeedoverride"] = "If greater than zero, overrides the drone's vertical movement speed",
                ["Desc_drone.movementspeedoverride"] = "If greater than zero, overrides the drone's planar movement speed",
                ["Desc_droppeditem.underwater_drag_budget_ms"] = "How many milliseconds to spend on updating underwater drag levels",
                ["Desc_electricbattery.dischargebudgetms"] = "Maximum milliseconds per frame for battery discharge calculations",
                ["Desc_global.cinematicgingerbreadcorpses"] = "When enabled a player wearing a gingerbread suit will gib like the gingerbread NPC's",
                ["Desc_global.disablebagdropping"] = "Disables the backpacks that appear after a corpse times out",
                ["Desc_global.forceunloadbundles"] = "Force unload asset bundles to free memory",
                ["Desc_global.legacymonumentnotifications"] = "Forces old monument event notification behaviour (UI popup, no sounds)",
                ["Desc_global.maxspraysperplayer"] = "If a player sprays more than this, the oldest spray will be destroyed. 0 will disable",
                ["Desc_global.maxthreads"] = "Maximum number of worker threads available",
                ["Desc_global.perf"] = "Performance profiling mode",
                ["Desc_global.sprayduration"] = "Base time (in seconds) that sprays last",
                ["Desc_global.sprayoutofauthmultiplier"] = "Multiplier applied to SprayDuration if a spray isn't in the sprayers auth (cannot go above 1f)",
                ["Desc_global.updatenetworkpositionwithdebugcamerawhilespectating"] = "Update network position while spectating with debug camera",
                ["Desc_growableentity.framebudgetms"] = "Maximum milliseconds per frame for growable entity updates",
                ["Desc_guntrap.gun_trap_budget_ms"] = "How many milliseconds to spend on target scanning per frame",
                ["Desc_ioentity.backtracking"] = "Enable IO entity backtracking for validation",
                ["Desc_ioentity.debugbudget"] = "Print out what is taking so long in the IO frame budget",
                ["Desc_ioentity.debugbudgetthreshold"] = "Ignore frames with a lower ms than this while debugBudget is active",
                ["Desc_ioentity.framebudgetelectrichighpriorityms"] = "Frame budget for high priority electric entities in milliseconds",
                ["Desc_ioentity.framebudgetelectriclowpriorityms"] = "Frame budget for low priority electric entities in milliseconds",
                ["Desc_ioentity.framebudgetfluidms"] = "Frame budget for fluid entities in milliseconds",
                ["Desc_ioentity.framebudgetgenericms"] = "Frame budget for generic IO entities in milliseconds",
                ["Desc_ioentity.framebudgetindustrialms"] = "Frame budget for industrial entities in milliseconds",
                ["Desc_ioentity.framebudgetkineticms"] = "Frame budget for kinetic entities in milliseconds",
                ["Desc_junkpilewater.framebudgetms"] = "Maximum milliseconds per frame for water junk pile updates",
                ["Desc_net.global_network_debug"] = "Toggle printing time taken to send all global entities to client when they connect",
                ["Desc_net.globalnetworkedbases"] = "Enable global networking for bases",
                ["Desc_net.limit_global_update_broadcast"] = "(default) true = only broadcast to clients with global networking enabled, false = broadcast to every client regardless",
                ["Desc_net.network_group_debug"] = "Toggle checking network group bounds whenever an entity changes its network group",
                ["Desc_net.visdebug"] = "Enable visibility debugging",
                ["Desc_net.visibilityradiusdeepsea"] = "Visibility radius for deep sea area",
                ["Desc_net.visibilityradiusfaroverride"] = "Override far visibility radius value",
                ["Desc_net.visibilityradiusnearoverride"] = "Override near visibility radius value",
                ["Desc_nexus.logging"] = "Enable nexus system logging",
                ["Desc_physics.allowhorsetempragdoll"] = "Allow temporary ragdoll state for horses",
                ["Desc_physics.allowplayertempragdoll"] = "Allow temporary ragdoll state for players",
                ["Desc_physics.batchsynctransforms"] = "Batch sync transforms for better performance",
                ["Desc_physics.droppedmode"] = "The collision detection mode that dropped items and corpses should use",
                ["Desc_physics.groundwatchdebug"] = "Enable ground watch debug logging",
                ["Desc_physics.groundwatchdelay"] = "Delay in seconds for ground watch checks",
                ["Desc_physics.groundwatchfails"] = "Number of ground watch check failures before triggering event",
                ["Desc_physics.sendeffects"] = "Send effects to clients when physics objects collide",
                ["Desc_physics.serverragdollmode"] = "The collision detection mode that server-side ragdolls should use",
                ["Desc_physics.towingmaxlinearaccelfromjoint"] = "Maximum linear acceleration from towing joint",
                ["Desc_physicstumblingentity.angular_drag_override"] = "Override for rigidbody angular drag. Set to -1 to disable.",
                ["Desc_physicstumblingentity.drag_override"] = "Override for rigidbody drag. Set to -1 to disable.",
                ["Desc_physicstumblingentity.max_tumbling_force"] = "Maximum force applied on collision to cause tumbling",
                ["Desc_physicstumblingentity.min_tumbling_force"] = "Minimum force applied on collision to cause tumbling",
                ["Desc_physicstumblingentity.tumbling_force_cone_angle"] = "Cone angle in degrees for randomizing tumbling force direction",
                ["Desc_physicstumblingentity.velocity_threshold_for_tumbling_force"] = "Minimum velocity required for an object to get tumbling force applied on collision",
                ["Desc_planterbox.outsidetestdistance"] = "Distance to test for outside detection on planter boxes",
                ["Desc_playerinventory.forcebirthday"] = "Force a specific birthday for testing purposes",
                ["Desc_pool.debug"] = "Enable object pool debug logging",
                ["Desc_pool.enabled"] = "Enable object pooling system",
                ["Desc_pool.mode"] = "Object pooling mode (0=disabled, 1=enabled, 2=debug)",
                ["Desc_pool.prewarm"] = "Pre-warm object pool with allocated objects",
                ["Desc_profile.quiet"] = "Controls whether perfsnapshot commands emit chat messages",
                ["Desc_rcon.print"] = "If true, RCON commands will be printed in the console",
                ["Desc_ridablehorse.debug"] = "Enable debug mode for ridable horses",
                ["Desc_sentry.debugpreventduplicates"] = "Prevents auto turrets getting added more than once to the IO queue",
                ["Desc_server.combatlogdelay"] = "Delay in seconds before combat log is cleared",
                ["Desc_server.combatlogsize"] = "Maximum size of combat log in entries",
                ["Desc_server.drawpuzzleresets"] = "Draw debug visualization of puzzle resets",
                ["Desc_server.enforcepipechecksonbuildingblockchanges"] = "Whether to check for illegal industrial pipes when changing building block states (roof bunkers)",
                ["Desc_server.explosive_testing_mode"] = "Lower damage of explosives to 1 and allow them to be triggered multiple times",
                ["Desc_server.filefolderoverride"] = "Override the file folder path for server data",
                ["Desc_server.foodspoilingbudgetms"] = "Maximum milliseconds per frame for food spoiling calculations",
                ["Desc_server.hopperanimationbudgetms"] = "How long per frame to spend animating items moving into the hopper (will be instant if <= 0)",
                ["Desc_server.industrialframebudgetms"] = "How long per frame to spend on industrial jobs",
                ["Desc_server.logoimage"] = "URL to custom server logo image",
                ["Desc_server.monumentpuzzleresetradiationoverride"] = "Force enable radiation in monument puzzles to confirm they work",
                ["Desc_server.ovencookbudgetms"] = "Maximum milliseconds per frame for oven cooking updates",
                ["Desc_server.packetlog_enabled"] = "Enable packet logging for debugging",
                ["Desc_server.ping_region_code_override"] = "Override ping region code",
                ["Desc_server.printreportstoconsole"] = "Should F7 reports from players be printed to console",
                ["Desc_server.rpclog_enabled"] = "Enable RPC call logging",
                ["Desc_server.saveframebudget"] = "MS per frame to spend warming up entity save caches",
                ["Desc_simpleshark.forcesurfaceamount"] = "Force sharks to surface at this percentage",
                ["Desc_slotmachine.forcepayoutindex"] = "Force slot machine to pay out a specific index",
                ["Desc_solarpanel.sunupdatebudgetms"] = "Maximum milliseconds per frame for solar panel sun updates",
                ["Desc_spawn.loot_population_test"] = "If set the loot spawn system will consider this the player count, not the actual player count. Useful for testing",
                ["Desc_stability.log_ground_missing_death"] = "Log when structures collapse due to missing ground",
                ["Desc_stability.log_stability_death"] = "Log when structures collapse due to stability",
                ["Desc_stability.log_stability_updates"] = "Log stability calculation updates",
                ["Desc_treemanager.playerbudgetms"] = "Maximum milliseconds per frame for player tree updates",
                ["Desc_treemanager.updatebudgetms"] = "Maximum milliseconds per frame for tree manager updates",
                ["Desc_tutorialisland.enforcetrespasschecks"] = "Enforce trespass checks on tutorial island",
                ["Desc_tutorialisland.overridetutoriallocation"] = "Will place the tutorial as close as possible to this pos, only for debugging",
                ["Desc_vehicle.world_boundary_force_offset"] = "Offset for world boundary force on vehicles",
                ["Desc_vehicle.world_boundary_force_start_distance"] = "Distance from world boundary where force starts affecting vehicles",
                ["Desc_vis.attack"] = "Visualization mode for attack indicators",
                ["Desc_vis.damage"] = "Visualization mode for damage indicators",
                ["Desc_vis.hitboxes"] = "Visualization mode for hitboxes",
                ["Desc_vis.lineofsight"] = "Visualization mode for line of sight",
                ["Desc_vis.protection"] = "Visualization mode for protection areas",
                ["Desc_vis.sense"] = "Visualization mode for NPC senses",
                ["Desc_vis.triggers"] = "Visualization mode for trigger zones",
                ["Desc_vis.weakspots"] = "Visualization mode for weak spots",
                ["Desc_wipetimer.daystoaddtest"] = "Days to add for wipe timer testing",
                ["Desc_wipetimer.hourstoaddtest"] = "Hours to add for wipe timer testing",
                ["Desc_wipetimer.wipecronoverride"] = "Custom cron expression for the wipe schedule. Overrides all other convars (except wipeUnixTimestampOverride) if set. Uses Cronos as a parser: https://github.com/HangfireIO/Cronos/",
                ["Desc_wipetimer.wipeunixtimestampoverride"] = "Unix timestamp (seconds) for the upcoming wipe. Overrides all other convars if set to a time in the future.",
                ["Desc_decay.bracket_0_blockcount"] = "Number of blocks in the 1st upkeep bracket",
                ["Desc_decay.bracket_0_costfraction"] = "Blocks in the 1st upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_0_doorcount"] = "Number of doors in the 1st upkeep bracket",
                ["Desc_decay.bracket_0_doorfraction"] = "Doors in the 1st upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_1_blockcount"] = "Number of blocks in the 2nd upkeep bracket",
                ["Desc_decay.bracket_1_costfraction"] = "Blocks in the 2nd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_1_doorcount"] = "Number of doors in the 2nd upkeep bracket",
                ["Desc_decay.bracket_1_doorfraction"] = "Doors in the 2nd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_2_blockcount"] = "The number of blocks in the 3rd upkeep bracket",
                ["Desc_decay.bracket_2_costfraction"] = "Blocks in the 3rd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_2_doorcount"] = "The number of doors in the 3rd upkeep bracket",
                ["Desc_decay.bracket_2_doorfraction"] = "Doors in the 3rd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_3_costfraction"] = "Blocks in the 4th upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_3_doorfraction"] = "Doors in the 4th upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.delay_metal"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_stone"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_toptier"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_twig"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_wood"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.duration_metal"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_stone"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_toptier"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_twig"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_wood"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.upkeep_grief_protection"] = "How many minutes can the upkeep cost last after the cupboard was destroyed? default : 1440 (24 hours)",
                ["Desc_decay.upkeep_heal_scale"] = "Scale at which objects heal when upkeep conditions are met, default of 1 is same rate at which they decay",
                ["Desc_decay.upkeep_inside_decay_scale"] = "Scale at which objects decay when they are inside, default of 0.1",
                ["Desc_decay.upkeep_period_minutes"] = "How many minutes does the upkeep cost last? default : 1440 (24 hours)",
                ["Desc_decay.use_door_upkeep_brackets"] = "Should doors have their own upkeep brackets separate from building blocks",
                ["Desc_decayentity.demolish_seconds"] = "Time in seconds before a decaying entity is demolished",
                ["Desc_ioentity.responsetime"] = "Response time in milliseconds for IO entities",
                ["Desc_basefirework.maxactivefireworks"] = "Maximum number of active fireworks at once",
                ["Desc_bigwheelgame.spinfrequencyseconds"] = "How often the big wheel spins in seconds",
                ["Desc_bradley.respawndelayvariance"] = "Variance in seconds for bradley respawn delay",
                ["Desc_bradleyapc.deployattackdistancemax"] = "Maximum distance for bradley to deploy when attacking",
                ["Desc_bradleyapc.deployhealthrangemax"] = "Maximum health range for bradley deployment",
                ["Desc_bradleyapc.deployhealthrangemin"] = "Minimum health range for bradley deployment",
                ["Desc_bradleyapc.deployinterval"] = "Interval in seconds between bradley deployments",
                ["Desc_bradleyapc.deployondamagecheckinterval"] = "Interval to check if bradley should deploy on damage",
                ["Desc_bradleyapc.killscientistsonbradleydeath"] = "Kill all scientists when bradley is destroyed",
                ["Desc_bradleyapc.mountafternotattackedduration"] = "Time before bradley mounts after not being attacked",
                ["Desc_bradleyapc.mountafternotfiredduration"] = "Time before bradley mounts after not firing",
                ["Desc_bradleyapc.mountafternottargetsduration"] = "Time before bradley mounts after not having targets",
                ["Desc_bradleyapc.scientistredeploymentmininterval"] = "Minimum interval between scientist redeployments",
                ["Desc_bradleyapc.usesmokegrenades"] = "Bradley uses smoke grenades",
                ["Desc_cargoship.cargo_escape_boat_rhib"] = "Use RHIB boat for cargo ship escape",
                ["Desc_cargoship.dock_time"] = "Time in minutes for cargo ship to remain docked",
                ["Desc_cargoship.egress_duration_minutes"] = "Duration of cargo ship egress phase in minutes",
                ["Desc_cargoship.event_duration_minutes"] = "Total duration of cargo ship event in minutes",
                ["Desc_cargoship.event_enabled"] = "Enable cargo ship event",
                ["Desc_cargoship.loot_round_spacing_minutes"] = "Time between loot rounds in minutes",
                ["Desc_cargoship.loot_rounds"] = "Number of loot rounds during cargo ship event",
                ["Desc_cargoship.refresh_loot_on_dock"] = "Refresh loot when cargo ship docks",
                ["Desc_cargoship.should_dock"] = "Cargo ship should dock at destination",
                ["Desc_egghuntevent.includebots"] = "Will spawn eggs for bots, only for debug purposes - don't enable it!",
                ["Desc_eventschedulewipeoffset.hoursbeforewiperealtime"] = "Hours before wipe in real time",
                ["Desc_halloween.enabled"] = "Enable Halloween event",
                ["Desc_halloween.murdererpopulation"] = "Population active on the server, per square km",
                ["Desc_halloween.scarecrow_beancan_vs_player_dmg_modifier"] = "Modified damage from beancan explosion vs players (Default: 0.1).",
                ["Desc_halloween.scarecrow_body_dmg_modifier"] = "Modifier to how much damage scarecrows take to the body. (Default: 0.25)",
                ["Desc_halloween.scarecrow_chase_stopping_distance"] = "Stopping distance for destinations set while chasing a target (Default: 0.5)",
                ["Desc_halloween.scarecrow_throw_beancan_global_delay"] = "The delay globally on a server between each time a scarecrow throws a beancan (Default: 8 seconds).",
                ["Desc_halloween.scarecrowpopulation"] = "Population active on the server, per square km",
                ["Desc_halloween.scarecrows_throw_beancans"] = "Scarecrows can throw beancans (Default: true).",
                ["Desc_halloweendungeon.lifetime"] = "How long each active dungeon should last before dying",
                ["Desc_halloweendungeon.population"] = "Population active on the server",
                ["Desc_patrolhelicopterai.flee_damage_percentage"] = "Percentage of damage before helicopter flees",
                ["Desc_patrolhelicopterai.monument_crash"] = "Helicopter can crash into monuments",
                ["Desc_patrolhelicopterai.use_danger_zones"] = "Use danger zones for helicopter AI",
                ["Desc_santasleigh.altitudeaboveterrain"] = "Altitude above terrain for Santa's sleigh",
                ["Desc_santasleigh.desiredaltitude"] = "Desired altitude for Santa's sleigh",
                ["Desc_waypointrace.racetimeout"] = "How long a race can go until it times out (in seconds)",
                ["Desc_xmas.enabled"] = "Enable Christmas event",
                ["Desc_xmas.giftsperplayer"] = "Number of gifts to spawn per player",
                ["Desc_xmas.spawnattempts"] = "Number of attempts to spawn Christmas gifts",
                ["Desc_xmas.spawnrange"] = "Range for Christmas gift spawning",
                ["Desc_xmasdungeon.playerdetectrange"] = "How far we detect players from our inside/outside",
                ["Desc_xmasdungeon.xmaslifetime"] = "How long each active dungeon should last before dying",
                ["Desc_xmasdungeon.xmaspopulation"] = "Population active on the server",
                ["Desc_baseboat.do_shore_drift"] = "Enable shore drift behavior for boats",
                ["Desc_baseboat.drift_speed"] = "Speed of boat drift behavior",
                ["Desc_baseboat.generate_paths"] = "Generate paths for boat navigation",
                ["Desc_basesiegeweapon.outsidedecayminutes"] = "How many minutes before a siege weapon loses all its health while outside",
                ["Desc_basesubmarine.deepwaterdecayminutes"] = "How long before a submarine loses all its health while in deep water",
                ["Desc_basesubmarine.outsidedecayminutes"] = "How long before a submarine loses all its health while outside. If it's in deep water, deepwaterdecayminutes is used",
                ["Desc_basesubmarine.oxygenminutes"] = "How long a submarine can stay underwater until players start taking damage from low oxygen",
                ["Desc_batteringram.maxbuildingblockgrade"] = "Maximum building block grade that can be broken by battering ram",
                ["Desc_bike.doplayerdamage"] = "Can bike crashes cause damage or death to the rider?",
                ["Desc_bike.motorbikemonumentpopulation"] = "Motorbike population in monuments",
                ["Desc_bike.outsidedecayminutes"] = "How long before a bike loses all its health while outside",
                ["Desc_bike.pedalmonumentpopulation"] = "Pedal bike population in monuments",
                ["Desc_bike.pedalroadsidepopulation"] = "Pedal bike population active on the server (roadside spawns)",
                ["Desc_bike.playerdamageragdolltheshold"] = "Amount of collision damage on a bike required to ragdoll the player",
                ["Desc_boatai.allow_sleeping"] = "Allow boat AI to sleep when inactive",
                ["Desc_boatai.avoidance_update_interval"] = "How often to update the avoidance cache. Lower number means a more accurate cache at the expensive of performance.",
                ["Desc_boatai.max_speed_percentage"] = "Maximum speed percentage for boat AI",
                ["Desc_boatai.seconds_until_sleep"] = "Seconds before boat AI goes to sleep",
                ["Desc_boatbuildingblock.forwarddamagetoparentboat"] = "Forward damage to parent boat",
                ["Desc_boatbuildingblockdecay.decaydelayminutes"] = "Multiplied by the base BuildingBlockDecay duration",
                ["Desc_boatbuildingblockdecay.decaydurationmultiplier"] = "Multiplied by the base BuildingBlockDecay duration",
                ["Desc_boatbuildingstation.autocloseplayercheckinterval"] = "Interval to check if player is still using building station",
                ["Desc_boatbuildingstation.autocloseplayerchecktriggercount"] = "Number of check failures before auto-closing building station",
                ["Desc_boatbuildingstation.globaleditfinishuseinterval"] = "Interval for global edit finish on boat building station",
                ["Desc_buoyancy.use_batching"] = "Use batching for buoyancy calculations",
                ["Desc_cannon.ignore_boat_mount_restrictions"] = "Allows mounting cannons outside of boats for testing.",
                ["Desc_drone.disablesamtargeting"] = "Disable SAM targeting for drones",
                ["Desc_hotairballoon.minimumaltitudeterrain"] = "Minimum altitude above terrain for hot air balloon",
                ["Desc_hotairballoon.outsidedecayminutes"] = "How long before a HAB loses all its health while outside",
                ["Desc_hotairballoon.population"] = "Population active on the server",
                ["Desc_hotairballoon.serviceceiling"] = "Maximum altitude for hot air balloon",
                ["Desc_minicopter.population"] = "Population active on the server",
                ["Desc_modularcar.outsidedecayminutes"] = "How many minutes before a ModularCar loses all its health while outside",
                ["Desc_modularcar.population"] = "Population active on the server",
                ["Desc_motorrowboat.decaystartdelayminutes"] = "How long until decay begins after the boat was last used",
                ["Desc_motorrowboat.deepwaterdecayminutes"] = "How long before a boat loses all its health while in deep water",
                ["Desc_motorrowboat.outsidedecayminutes"] = "How long before a boat loses all its health while outside. If it's in deep water, deepwaterdecayminutes is used",
                ["Desc_motorrowboat.population"] = "Population active on the server",
                ["Desc_playerboat.aboardplayercheckinterval"] = "Interval to check if players are aboard the boat",
                ["Desc_playerboat.anchoreddriftdelayseconds"] = "Delay before anchored boat starts drifting",
                ["Desc_playerboat.corpseseconds"] = "Time before boat corpse disappears",
                ["Desc_playerboat.decayminutes"] = "How long before a boat loses all its health while outside",
                ["Desc_playerboat.decaystartdelayminutes"] = "How long until decay begins after the boat was last used",
                ["Desc_playerboat.enginepositioninfluences"] = "0 - 1",
                ["Desc_playerboat.powerdownonnoplayers"] = "Power down boat when no players are aboard",
                ["Desc_playerboat.sailpositioninfluence"] = "0 - 1",
                ["Desc_playerhelicopter.insidedecayminutes"] = "How long before a player helicopter loses all its health while indoors",
                ["Desc_playerhelicopter.outsidedecayminutes"] = "How long before a player helicopter loses all its health while outside",
                ["Desc_rhib.rhibpopulation"] = "Population active on the server",
                ["Desc_scraptransporthelicopter.population"] = "Population active on the server",
                ["Desc_snowmobile.allowpassengeronly"] = "Allow mounting as a passenger when there's no driver",
                ["Desc_snowmobile.allterrain"] = "If true, snowmobile goes fast on all terrain types",
                ["Desc_snowmobile.outsidedecayminutes"] = "How long before a snowmobile loses all its health while outside",
                ["Desc_traincar.decayminutes"] = "How long before a train car despawns",
                ["Desc_traincar.killofftracktrains"] = "Should train cars that are not spawned near train tracks be killed instantly (default = true)",
                ["Desc_traincar.population"] = "Population active on the server",
                ["Desc_traincar.trainturretinaccuratepervelocity"] = "Chance to miss per m/s of velocity for turrets shooting players on moving trains",
                ["Desc_traincar.wagons_per_engine"] = "Ratio of wagons to train engines that spawn",
                ["Desc_traincarunloadable.decayminutesafterunload"] = "How long before an unloadable train car despawns afer being unloaded",
                ["Desc_traincouplingcontroller.max_couple_speed"] = "Maximum difference in velocity for train cars to couple",
                ["Desc_tugboat.tugcorpseseconds"] = "Time before tugboat corpse disappears",
                ["Desc_tugboat.tugdecayminutes"] = "How long before a tugboat loses all its health while outside",
                ["Desc_tugboat.tugdecaystartdelayminutes"] = "How long until decay begins after the tugboat was last used",
                ["Desc_vehicle.boat_corpse_seconds"] = "Time before boat corpse disappears",
                ["Desc_vehicle.carwrecks"] = "Determines whether modular cars turn into wrecks when destroyed, or just immediately gib. Default: true",
                ["Desc_vehicle.cinematictrains"] = "If true, trains always explode when destroyed, and hitting a barrier always destroys the train immediately. Default: false",
                ["Desc_vehicle.disable_wheels_when_sleeping"] = "Disable wheels for sleeping vehicles to save performance",
                ["Desc_vehicle.trainskeeprunning"] = "Determines whether trains stop automatically when there's no-one on them. Default: false",
                ["Desc_vehicle.vehiclesdroploot"] = "Determines whether vehicles drop storage items when destroyed. Default: true",
                ["Desc_beehive.updatehiveinterval"] = "How long before a Beehive will update",
                ["Desc_beehive.updatehivestatsinterval"] = "How long before the Beehive will perform temperature and inside checks",
                ["Desc_beehive.xpincreaseperhoneycomb"] = "How much the Nucleus's XP should be increased per honeycomb generated",
                ["Desc_planterboxstatic.favourablegenechance"] = "Chance of a favourable gene being picked [0-1]. Setting this to 0 does not ensure no favourable genes are picked up, but it greatly reduces the chances.",
                ["Desc_construct.frameminutes"] = "Time in minutes for construction frames",
                ["Desc_stability.accuracy"] = "Accuracy level for stability calculations",
                ["Desc_stability.collapse"] = "Enable structure collapse from stability",
                ["Desc_stability.stabilityqueue"] = "Queue size for stability calculations",
                ["Desc_stability.strikes"] = "Number of stability strikes before collapse",
                ["Desc_stability.surroundingsqueue"] = "Queue size for surroundings calculations",
                ["Desc_stability.verbose"] = "Enable verbose stability logging",
                ["Desc_inventory.stackable_item_ownership"] = "Track ownership of stackable items",
                ["Desc_itemmanager.enablepooling"] = "Enable object pooling for items",
                ["Desc_playerinventory.directionaldropenabled"] = "Enable directional drops from player inventory",
                ["Desc_camerarenderer.enabled"] = "Enable camera rendering",
                ["Desc_camerarenderer.entitymaxage"] = "Maximum age for rendered entities",
                ["Desc_camerarenderer.entitymaxdistance"] = "Maximum distance for entity rendering",
                ["Desc_camerarenderer.farplane"] = "Far clipping plane distance for camera",
                ["Desc_camerarenderer.height"] = "Height of rendered image in pixels",
                ["Desc_camerarenderer.layermask"] = "Layer mask for rendering",
                ["Desc_camerarenderer.maxraysperframe"] = "Maximum rays cast per frame",
                ["Desc_camerarenderer.maxrendersperframe"] = "Maximum renders per frame",
                ["Desc_camerarenderer.nearplane"] = "Near clipping plane distance for camera",
                ["Desc_camerarenderer.playermaxdistance"] = "Maximum distance for player rendering",
                ["Desc_camerarenderer.playernamemaxdistance"] = "Maximum distance for player name rendering",
                ["Desc_camerarenderer.renderinterval"] = "Interval in seconds between render updates",
                ["Desc_camerarenderer.samplesperrender"] = "Samples per render for quality",
                ["Desc_camerarenderer.verticalfov"] = "Vertical field of view in degrees",
                ["Desc_camerarenderer.width"] = "Width of rendered image in pixels",
                ["Desc_telephonemanager.maxcalllength"] = "Maximum call length in seconds",
                ["Desc_telephonemanager.maxconcurrentcalls"] = "Maximum number of concurrent calls",
                ["Desc_basemetaldetector.detectlongrangetick"] = "Tick rate for long range metal detection",
                ["Desc_basemetaldetector.detectminmovementdistance"] = "Minimum movement distance to trigger detection",
                ["Desc_basemetaldetector.nearestdistancetick"] = "Tick rate for nearest distance detection",
                ["Desc_burieditems.burieditemweight"] = "Metal detector loot weight is 100.",
                ["Desc_burieditems.buryitemchance"] = "[0.0 to 1.0]",
                ["Desc_burieditems.expirytime"] = "Time in seconds before an item expires.",
                ["Desc_burieditems.maxburieditems"] = "Maximum number of buried items allowed",
                ["Desc_hackablelockedcrate.decayseconds"] = "How many seconds until the crate is destroyed without any hack attempts",
                ["Desc_hackablelockedcrate.requiredhackseconds"] = "How many seconds for the crate to unlock",
                ["Desc_junkpilewater.destroyablebyplayerboats"] = "Can player boats destroy water junk piles",
                ["Desc_junkpilewater.minimumplayerboatmasstobedestroyed"] = "Minimum boat mass to destroy junk pile",
                ["Desc_junkpilewater.minimumplayerboatvelocitytobedestroyed"] = "Minimum boat velocity to destroy junk pile",
                ["Desc_metaldetectorflag.timeoutduration"] = "Timeout duration for metal detector flag",
                ["Desc_metaldetectorsource.attemptspersubsourcespawn"] = "Attempts per sub-source spawn",
                ["Desc_metaldetectorsource.mindistancebetweensubsources"] = "Minimum distance between sub-sources",
                ["Desc_metaldetectorsource.population"] = "Population active on the server, per square km",
                ["Desc_metaldetectorsource.timeoutduration"] = "Timeout duration for metal detector source",
                ["Desc_npcvendingmachine.dynamicpricingenabled"] = "Whether to run the the dynamic pricing system",
                ["Desc_npcvendingmachine.maximumpricemultiplier"] = "The maximum point that a price can increase to (2 = 200%)",
                ["Desc_npcvendingmachine.minimumpricemultiplier"] = "The Minimum point that the price can drop to (0.5 = 50% off)",
                ["Desc_npcvendingmachine.pricedecreaseamount"] = "How much to decrease the price for if it is underselling (0.05 = 5%)",
                ["Desc_npcvendingmachine.priceincreaseamount"] = "How much to increase the price by if it is selling a lot (0.05 = 5%)",
                ["Desc_npcvendingmachine.priceupdatefrequencybiweekly"] = "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)",
                ["Desc_npcvendingmachine.priceupdatefrequencydefault"] = "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)",
                ["Desc_npcvendingmachine.priceupdatefrequencyweekly"] = "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)",
                ["Desc_npcvendingmachine.startingpricemultiplier"] = "What discount surcharge should be applied to items when the server starts",
                ["Desc_storagecontainer.canrequireauthifnolock"] = "Storage requires auth if not locked",
                ["Desc_storagecontainer.corpseitemssavedpercent"] = "Percentage of items saved in corpse storage",
                ["Desc_storagecontainer.dropcorpseondeath"] = "Drop corpse on death",
                ["Desc_vendingmachine.max_history"] = "Maximum vending machine history size",
                ["Desc_vendingmachine.max_processed"] = "Maximum processed transactions",
                ["Desc_vendingmachine.max_returned"] = "Maximum returned transactions",
                ["Desc_basemission.missionsenabled"] = "Enable mission system",
                ["Desc_basemission.missionvalidstateworkqueuebudget"] = "How long per frame (ms) to spend processing which missions are valid",
                ["Desc_excavatorsignalcomputer.automaticchargeneededforsupplies"] = "Auto-calculate power needed for excavator supplies",
                ["Desc_excavatorsignalcomputer.chargeneededforsupplies"] = "Power charge needed for excavator supplies",
                ["Desc_travellingvendor.alive_time_seconds"] = "Time in seconds the travelling vendor stays alive",
                ["Desc_travellingvendor.attempt_pullovers"] = "Travelling vendor attempts to pull over players",
                ["Desc_travellingvendor.should_destroy_buildings"] = "Travelling vendor destroys buildings in its path",
                ["Desc_travellingvendor.should_spawn"] = "Enable travelling vendor spawning",
                ["Desc_vinemountable.allowchaining"] = "Allow chaining of vine mountables",
                ["Desc_ai.accuratevisiondistance"] = "Distance for accurate AI vision",
                ["Desc_ai.aimedatangle"] = "The angle under which the AI will think it's being aimed at at by a player",
                ["Desc_ai.animal_ignore_food"] = "If animal_ignore_food is true, animals will not sense food sources or interact with them (server optimization). (default: true)",
                ["Desc_ai.defaultinterpolationdelay"] = "Default interpolation delay for AI movement",
                ["Desc_ai.effectaiweapons"] = "Use effect AI for weapons",
                ["Desc_ai.frametime"] = "Frame time for AI calculations",
                ["Desc_ai.groups"] = "Enable AI groups",
                ["Desc_ai.ignoreplayers"] = "AI ignores players",
                ["Desc_ai.move"] = "Enable AI movement",
                ["Desc_ai.nav_carve_height"] = "The height of the carve volume. (default: 2)",
                ["Desc_ai.nav_carve_min_base_size"] = "The minimum size we allow a carving volume to be. (default: 2)",
                ["Desc_ai.nav_carve_min_building_blocks_to_apply_optimization"] = "The minimum number of building blocks a building needs to consist of for this optimization to be applied. (default: 25)",
                ["Desc_ai.nav_carve_size_multiplier"] = "The size multiplier applied to the size of the carve volume. The smaller the value, the tighter the skirt around foundation edges, but too small and animals can attack through walls. (default: 4)",
                ["Desc_ai.nav_carve_use_building_optimization"] = "If nav_carve_use_building_optimization is true, we attempt to reduce the amount of navmesh carves for a building. (default: false)",
                ["Desc_ai.navthink"] = "Enable navmesh thinking",
                ["Desc_ai.npc_alertness_drain_rate"] = "npc_alertness_drain_rate define the rate at which we drain the alertness level of an NPC when there are no enemies in sight. (Default: 0.01)",
                ["Desc_ai.npc_alertness_to_aim_modifier"] = "This is multiplied with the current alertness (0-10) to decide how long it will take for the NPC to deliberately miss again. (default: 0.33)",
                ["Desc_ai.npc_alertness_zero_detection_mod"] = "npc_alertness_zero_detection_mod define the threshold of visibility required to detect an enemy when alertness is zero. (Default: 0.5)",
                ["Desc_ai.npc_check_spawner_is_on_navmesh"] = "Check if NPC spawner is on navmesh",
                ["Desc_ai.npc_cover_compromised_cooldown"] = "npc_cover_compromised_cooldown defines how long a cover point is marked as compromised before it's cleared again for selection. (default: 10)",
                ["Desc_ai.npc_cover_info_tick_rate_multiplier"] = "The rate at which we gather information about available cover points. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 20)",
                ["Desc_ai.npc_cover_path_vs_straight_dist_max_diff"] = "npc_cover_path_vs_straight_dist_max_diff defines what the maximum difference between straight-line distance and path distance can be when evaluating cover points. (default: 2)",
                ["Desc_ai.npc_cover_use_path_distance"] = "If npc_cover_use_path_distance is set to true then npcs will look at the distance between the cover point and their target using the path between the two, rather than the straight-line distance.",
                ["Desc_ai.npc_deliberate_hit_randomizer"] = "The percentage away from a maximum miss the randomizer is allowed to travel when shooting to deliberately hit the target (we don't want perfect hits with every shot). (default: 0.85f)",
                ["Desc_ai.npc_deliberate_miss_offset_multiplier"] = "The offset with which the NPC will maximum miss the target. (default: 1.25)",
                ["Desc_ai.npc_deliberate_miss_to_hit_alignment_time"] = "The time it takes for the NPC to deliberately miss to the time the NPC tries to hit its target. (default: 1.5)",
                ["Desc_ai.npc_door_trigger_size"] = "npc_door_trigger_size defines the size of the trigger box on doors that opens the door as npcs walk close to it (default: 1.5)",
                ["Desc_ai.npc_enable"] = "If npc_enable is set to false then npcs won't spawn. (default: true)",
                ["Desc_ai.npc_families_no_hurt"] = "If npc_families_no_hurt is true, npcs of the same family won't be able to hurt each other. (default: true)",
                ["Desc_ai.npc_gun_noise_silencer_modifier"] = "The modifier by which a silencer reduce the noise that a gun makes when shot. (Default: 0.15)",
                ["Desc_ai.npc_htn_player_base_damage_modifier"] = "Baseline damage modifier for the new HTN Player NPCs to nerf their damage compared to the old NPCs. (default: 1.15f)",
                ["Desc_ai.npc_htn_player_frustration_threshold"] = "npc_htn_player_frustration_threshold defines where the frustration threshold for NPCs go, where they have the opportunity to change to a more aggressive tactic. (default: 3)",
                ["Desc_ai.npc_ignore_chairs"] = "If npc_ignore_chairs is true, npcs won't care about seeking out and sitting in chairs. (default: true)",
                ["Desc_ai.npc_junkpile_dist_aggro_gate"] = "npc_junkpile_dist_aggro_gate define at what range (or closer) a junkpile scientist will get aggressive. (Default: 8)",
                ["Desc_ai.npc_junkpilespawn_chance"] = "defines the chance for scientists to spawn at NPC junkpiles. (Default: 0.1)",
                ["Desc_ai.npc_max_junkpile_count"] = "npc_max_junkpile_count define how many npcs can spawn into the world at junkpiles at the same time (does not include monuments) (Default: 30)",
                ["Desc_ai.npc_max_population_military_tunnels"] = "npc_max_population_military_tunnels defines the size of the npc population at military tunnels. (default: 3)",
                ["Desc_ai.npc_max_roam_multiplier"] = "This is multiplied with the max roam range stat of an NPC to determine how far from its spawn point the NPC is allowed to roam. (default: 3)",
                ["Desc_ai.npc_only_hurt_active_target_in_safezone"] = "If npc_only_hurt_active_target_in_safezone is true, npcs won't any player other than their actively targeted player when in a safe zone. (default: true)",
                ["Desc_ai.npc_patrol_point_cooldown"] = "npc_patrol_point_cooldown defines the cooldown time on a patrol point until it's available again (default: 5)",
                ["Desc_ai.npc_reasoning_system_tick_rate_multiplier"] = "The rate at which we tick the reasoning system. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 1)",
                ["Desc_ai.npc_respawn_delay_max_military_tunnels"] = "npc_respawn_delay_max_military_tunnels defines the maximum delay between spawn ticks at military tunnels. (default: 1920)",
                ["Desc_ai.npc_respawn_delay_min_military_tunnels"] = "npc_respawn_delay_min_military_tunnels defines the minimum delay between spawn ticks at military tunnels. (default: 480)",
                ["Desc_ai.npc_sensory_system_tick_rate_multiplier"] = "The rate at which we tick the sensory system. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 5)",
                ["Desc_ai.npc_spawn_on_cargo_ship"] = "Spawn NPCs on the Cargo Ship. (default: true)",
                ["Desc_ai.npc_spawn_on_junkpile"] = "Spawn NPCs on junkpiles (default: true)",
                ["Desc_ai.npc_spawn_per_tick_max_military_tunnels"] = "npc_spawn_per_tick_max_military_tunnels defines how many can maximum spawn at once at military tunnels. (default: 1)",
                ["Desc_ai.npc_spawn_per_tick_min_military_tunnels"] = "npc_spawn_per_tick_min_military_tunnels defineshow many will minimum spawn at once at military tunnels. (default: 1)",
                ["Desc_ai.npc_speed_crouch_run"] = "npc_speed_crouch_run define the speed of an npc when in the crouched run state, and should be a number between 0 and 1. (Default: 0.25)",
                ["Desc_ai.npc_speed_crouch_walk"] = "npc_speed_walk define the speed of an npc when in the crouched walk state, and should be a number between 0 and 1. (Default: 0.1)",
                ["Desc_ai.npc_speed_run"] = "npc_speed_walk define the speed of an npc when in the run state, and should be a number between 0 and 1. (Default: 0.4)",
                ["Desc_ai.npc_speed_walk"] = "npc_speed_walk define the speed of an npc when in the walk state, and should be a number between 0 and 1. (Default: 0.18)",
                ["Desc_ai.npc_use_new_aim_system"] = "If npc_use_new_aim_system is true, npcs will miss on purpose on occasion, where the old system would randomize aim cone. (default: true)",
                ["Desc_ai.npc_use_thrown_weapons"] = "If npc_use_thrown_weapons is true, npcs will throw grenades, etc. This is an experimental feature. (default: true)",
                ["Desc_ai.npc_valid_aim_cone"] = "npc_valid_aim_cone defines how close their aim needs to be on target in order to fire. (default: 0.8)",
                ["Desc_ai.npc_valid_mounted_aim_cone"] = "npc_valid_mounted_aim_cone defines how close their aim needs to be on target in order to fire while mounted. (default: 0.92)",
                ["Desc_ai.npchealthmultiplier"] = "Multiplier for NPC health",
                ["Desc_ai.npcswimming"] = "Enable NPC swimming",
                ["Desc_ai.ocean_patrol_path_iterations"] = "Number of ocean patrol path iterations",
                ["Desc_ai.scientist_spawners_enabled"] = "Do any kind of scientists spawn on the map (default: true)",
                ["Desc_ai.sensetime"] = "Time between AI sense checks",
                ["Desc_ai.setdestinationsamplenavmesh"] = "Sample navmesh for AI destination setting",
                ["Desc_ai.sleepwake"] = "Enable AI sleep/wake cycles",
                ["Desc_ai.spliceupdates"] = "Enable AI update splicing",
                ["Desc_ai.think"] = "Enable AI thinking",
                ["Desc_ai.tickrate"] = "Tick rate for AI updates",
                ["Desc_ai.usecalculatepath"] = "Use calculate path for AI pathfinding",
                ["Desc_ai.usegrid"] = "Use grid system for AI",
                ["Desc_ai.usesetdestinationfallback"] = "Use fallback when setting AI destination fails",
                ["Desc_ai.watchedangle"] = "The angle under which the AI will think it's being watched by another entity",
                ["Desc_aibrainsenses.humanknownplayerslosupdateinterval"] = "Interval for human known players LOS update",
                ["Desc_aibrainsenses.knownplayerslosupdateinterval"] = "Interval for known players LOS update",
                ["Desc_aibrainsenses.updateinterval"] = "Update interval for AI brain senses",
                ["Desc_aiinformationzone.usesimpleloscheck"] = "Use simple line of sight check",
                ["Desc_aimanager.ai_dormant"] = "If ai_dormant is true, any npc outside the range of players will render itself dormant and take up less resources, but wildlife won't simulate as well.",
                ["Desc_aimanager.ai_dormant_max_wakeup_per_tick"] = "ai_dormant_max_wakeup_per_tick defines the maximum number of dormant agents we will wake up in a single tick. (default: 30)",
                ["Desc_aimanager.ai_htn_animal_tick_budget"] = "ai_htn_animal_tick_budget defines the maximum amount of milliseconds ticking htn animal agents are allowed to consume. (default: 4 ms)",
                ["Desc_aimanager.ai_htn_player_junkpile_tick_budget"] = "ai_htn_player_junkpile_tick_budget defines the maximum amount of milliseconds ticking htn player junkpile agents are allowed to consume. (default: 4 ms)",
                ["Desc_aimanager.ai_htn_player_tick_budget"] = "ai_htn_player_tick_budget defines the maximum amount of milliseconds ticking htn player agents are allowed to consume. (default: 4 ms)",
                ["Desc_aimanager.ai_htn_use_agency_tick"] = "If ai_htn_use_agency_tick is true, the ai manager's agency system will tick htn agents at the ms budgets defined in ai_htn_player_tick_budget and ai_htn_animal_tick_budget. If it's false, each agent registers with the invoke system individually, with no frame-budget restrictions. (default: true)",
                ["Desc_aimanager.ai_to_player_distance_wakeup_range"] = "If an agent is beyond this distance to a player, it's flagged for becoming dormant.",
                ["Desc_aimanager.nav_disable"] = "If set to true the navmesh won't generate.. which means Ai that uses the navmesh won't be able to move",
                ["Desc_aimanager.nav_obstacles_carve_state"] = "nav_obstacles_carve_state defines which obstacles can carve the terrain. 0 - No carving, 1 - Only player construction carves, 2 - All obstacles carve.",
                ["Desc_aimanager.nav_wait"] = "If true we'll wait for the navmesh to generate before completely starting the server. This might cause your server to hitch and lag as it generates in the background.",
                ["Desc_aimanager.setdestination_navmesh_failsafe"] = "If set to true, npcs will attempt to place themselves on the navmesh if not on a navmesh when set destination is called.",
                ["Desc_aimountedweaponcontroller.burst_length"] = "Length of weapon burst in rounds",
                ["Desc_aimountedweaponcontroller.fire_rate"] = "Fire rate for mounted weapons",
                ["Desc_aimountedweaponcontroller.time_between_bursts"] = "Time between weapon bursts",
                ["Desc_basenavigator.basenavmovementframeinterval"] = "How many frames between base navigation movement updates",
                ["Desc_basenavigator.maxstepupdistance"] = "The max step-up height difference for pet base navigation",
                ["Desc_basenavigator.navtypedistance"] = "Navigation type distance",
                ["Desc_basenavigator.navtypeheightoffset"] = "Navigation type height offset",
                ["Desc_basenavigator.stucktriggerduration"] = "How long we are not moving for before trigger the stuck event",
                ["Desc_basepet.onlyqueuebasenavmovements"] = "Only queue base navigation movements for pets",
                ["Desc_basepet.queuedmovementsallowed"] = "Allow queued movements for pets",
                ["Desc_coverpointvolume.cover_point_sample_step_height"] = "cover_point_sample_step_height defines the height of the steps we do vertically for the cover point volume's cover point generation (smaller steps gives more accurate cover points, but at a higher processing cost). (default: 2.0)",
                ["Desc_coverpointvolume.cover_point_sample_step_size"] = "cover_point_sample_step_size defines the size of the steps we do horizontally for the cover point volume's cover point generation (smaller steps gives more accurate cover points, but at a higher processing cost). (default: 6.0)",
                ["Desc_dungeonnavmesh.use_baked_terrain_mesh"] = "Use baked terrain mesh for dungeon navmesh",
                ["Desc_dynamicnavmesh.use_baked_terrain_mesh"] = "Use baked terrain mesh for dynamic navmesh",
                ["Desc_frankensteinbrain.movetowardsrate"] = "Rate at which Frankenstein moves towards target",
                ["Desc_frankensteinpet.decayminutes"] = "How long before a Frankenstein Pet dies un controlled and not asleep on table",
                ["Desc_monumentnavmesh.use_baked_terrain_mesh"] = "Use baked terrain mesh for monument navmesh",
                ["Desc_petbrain.drownindeepwater"] = "Pets drown in deep water",
                ["Desc_petbrain.drowntimer"] = "Time before pet drowns",
                ["Desc_petbrain.idlewhenownermounted"] = "Pet idle when owner is mounted",
                ["Desc_petbrain.idlewhenownerofflineordead"] = "Pet idle when owner is offline or dead",
                ["Desc_sensecomponent.maxrefreshintervalseconds"] = "Maximum refresh interval for sense component in seconds",
                ["Desc_sensecomponent.minrefreshintervalseconds"] = "Minimum refresh interval for sense component in seconds",
                ["Desc_tigerfsm.chargerange"] = "The range at which the tiger will charge instead of fleeing if aimed at",
                ["Desc_tigersneaktelegraphgrowl.minangle"] = "Minimum angle for the tiger to growl when stalking a player",
                ["Desc_tigersneaktelegraphgrowl.mintimebetweengrowls"] = "Time between growls when stalking a player",
                ["Desc_nexus.clanclatbatchduration"] = "Maximum duration in seconds to batch clan chat messages to send to other servers on the nexus",
                ["Desc_nexus.defaultzonecontactradius"] = "Default distance between zones to allow boat travel, if map.contactRadius isn't set in the nexus (uses normalized coordinates)",
                ["Desc_nexus.islandspawndistance"] = "How far away islands should be spawned, as a factor of the map size",
                ["Desc_nexus.loadingtimeout"] = "Time in seconds to keep players in the loading state before going to sleep",
                ["Desc_nexus.mapimagescale"] = "Scale of the map to render and upload to the nexus",
                ["Desc_nexus.messagelockduration"] = "Time in seconds to allow the server to process nexus messages before re-sending (requires restart)",
                ["Desc_nexus.pinginterval"] = "Time in seconds to wait between server status pings",
                ["Desc_nexus.playermanifestinterval"] = "Interval in seconds to broadcast the player manifest to other servers on the nexus",
                ["Desc_nexus.protectionduration"] = "Maximum time in seconds to keep transfer protection enabled on entities",
                ["Desc_nexus.rpctimeoutmultiplier"] = "Multiplier for nexus RPC timeout durations in case we expect different latencies",
                ["Desc_nexus.secretkey"] = "Secret key for nexus authentication",
                ["Desc_nexus.timeoffset"] = "Time offset in hours from the nexus clock",
                ["Desc_nexus.transferflushtime"] = "Maximum amount of time in seconds that transfers should be cached before auto-saving",
                ["Desc_nexus.zonecontroller"] = "Zone controller configuration",
                ["Desc_clothlod.clothloddist"] = "distance cloth will simulate until",
                ["Desc_treemanager.cellsize"] = "Define cell size(in m) of a grid for trees  - only has effect on world load and must be > 1. This affects how much data we send per tree cell(bigger the cell - more trees we have to send). The smaller the cell, the more cells we have to process and the more memory we need per player to track what's left to send(gridSize ^ 2 / 8 bytes). We readjust CellSize to ensure gridSize never exceeds 512.",
                ["Desc_treemanager.enabletreestreaming"] = "Enable streaming of tree data",
                ["Desc_treemanager.uselazyserialization"] = "Instead of reserializing grid cell on every tree add/removal(which can cost 0.25ms on 4.5k world), defer it to the streaming update. This reduces amount of times we need to serialize the tree list, but causes the player queue to take longer to process, as that's where evaluation happens.",
                ["Desc_triggerparent.allowtriggersleeping"] = "Allow triggers to sleep if both they and their contents are stationary (TickMode 1 only)",
                ["Desc_triggerparent.useplayerv2shortcuts"] = "Can we use cached state from ticks when UsePlayerUpdateJobs == 2",
                ["Desc_triggerparentdelayedexit.disable_delayed_exit"] = "Makes TriggerParentDelayedExit act as a TriggerParent again",
                ["Desc_physicstumblingentity.player_impulse_multiplier"] = "Multiplier for impulse applied to players when ragdolled by this entity",
                ["Desc_rcon.ip"] = "IP Address to listen for RCON connections",
                ["Desc_server.allowsorting"] = "Set to false to disable the storage adaptor sorting functionality",
                ["Desc_server.allowvineswinging"] = "Allow vine swinging for players",
                ["Desc_server.anticheatid"] = "Anti-cheat system identifier",
                ["Desc_server.anticheatkey"] = "Anti-cheat system key",
                ["Desc_server.anticheattoken"] = "Anti-cheat system token",
                ["Desc_server.arrowarmor"] = "Armor protection against arrows",
                ["Desc_server.arrowdamage"] = "Damage multiplier for arrows",
                ["Desc_server.authtimeout"] = "Time in seconds before auth expires",
                ["Desc_server.autouploadmap"] = "Automatically upload procedurally generated maps so that players download them (faster) instead of re-generating them",
                ["Desc_server.autouploadmapimages"] = "Automatically upload an image of the map, used to show the map in the server browser",
                ["Desc_server.bansserverendpoint"] = "HTTP API endpoint for centralized banning (see wiki)",
                ["Desc_server.bansserverfailuremode"] = "Failure mode for centralized banning, set to 1 to reject players from joining if it's down (see wiki)",
                ["Desc_server.bansservertimeout"] = "Timeout (in seconds) for centralized banning web server requests",
                ["Desc_server.bleedingarmor"] = "Armor protection against bleeding",
                ["Desc_server.bleedingdamage"] = "Damage multiplier for bleeding",
                ["Desc_server.branch"] = "Game branch to use",
                ["Desc_server.bulletarmor"] = "Armor protection against bullets",
                ["Desc_server.bulletdamage"] = "Damage multiplier for bullets",
                ["Desc_server.canequipbackpacksinair"] = "Allows backpack equipping while not grounded",
                ["Desc_server.ceilinglightgrowablerange"] = "Range for ceiling light to affect growables",
                ["Desc_server.ceilinglightheightoffset"] = "Height offset for ceiling light detection",
                ["Desc_server.censorplayerlist"] = "Censors the Steam player list to make player tracking more difficult",
                ["Desc_server.composterupdateinterval"] = "Interval for composter updates",
                ["Desc_server.conveyormovefrequency"] = "How often industrial conveyors attempt to move items (value is an interval measured in seconds). Setting to 0 will disable all movement",
                ["Desc_server.corpsedespawn"] = "Time in seconds before corpses despawn",
                ["Desc_server.corpses"] = "Enable corpse system",
                ["Desc_server.crawlingenabled"] = "Do players go into the crawling wounded state",
                ["Desc_server.crawlingmaximumhealth"] = "Maximum initial health given when a player dies and moves to crawling wounded state",
                ["Desc_server.crawlingminimumhealth"] = "Minimum initial health given when a player dies and moves to crawling wounded state",
                ["Desc_server.cycletime"] = "Cycle time for server updates",
                ["Desc_server.debrisdespawn"] = "Time in seconds before debris despawns",
                ["Desc_server.destroytaskbatchcount"] = "UsePlayerUpdateJobs 2 related - how many destroy messages to batch into 1 task",
                ["Desc_server.dropitems"] = "Enable item dropping",
                ["Desc_server.emergencydisableplayerjobs"] = "Runs extra validation checks to prevent crashes and instead switch back to vanilla processing",
                ["Desc_server.emojiownershipcheck"] = "Whether emoji ownership is checked server side. Could be performance draining in high chat volumes",
                ["Desc_server.encryption"] = "Enable network encryption",
                ["Desc_server.entitybatchsize"] = "Entity batch size for updates",
                ["Desc_server.entitybatchtime"] = "Entity batch time for updates",
                ["Desc_server.entityrate"] = "Rate of entity updates",
                ["Desc_server.events"] = "Enable server events",
                ["Desc_server.farmchickenlocalavoidance"] = "Whether to run local avoidance for chickens, disabling might get a slight performance improvement but chickens will clip",
                ["Desc_server.homingmissiletargetshab"] = "If true hot air balloons can be shot down with homing missiles",
                ["Desc_server.identity"] = "Server identity name",
                ["Desc_server.idlekick"] = "Time in seconds before idle players are kicked",
                ["Desc_server.idlekickadmins"] = "Kick idle admins",
                ["Desc_server.idlekickmode"] = "Mode for idle kick (0=off, 1=kick, 2=sleep)",
                ["Desc_server.incapacitatedrecoverchance"] = "Base chance of recovery after incapacitated wounded state",
                ["Desc_server.industrialallowquickmove"] = "Enables a faster way to move items around during conveyor transfers. Should be on unless there's a issue",
                ["Desc_server.industrialcrafterfrequency"] = "How often industrial crafters attempt to craft items (value is an interval measured in seconds). Setting to 0 will disable all crafting",
                ["Desc_server.industrialtransferstricttimelimits"] = "When enabled industrial transfers will abort if they start to take too long. Will lead to inconsistent splitting but should retain performance",
                ["Desc_server.ip"] = "Server IP address",
                ["Desc_server.ipqueriespermin"] = "Maximum IP queries per minute",
                ["Desc_server.itemdespawn"] = "Time in seconds before items despawn",
                ["Desc_server.itemdespawn_container_max_multiplier"] = "Maximum multiplier for container item despawn",
                ["Desc_server.itemdespawn_container_scale"] = "Scale factor for container item despawn time",
                ["Desc_server.itemdespawn_quick"] = "Quick item despawn time in seconds",
                ["Desc_server.level"] = "Server level/world name",
                ["Desc_server.leveltransfer"] = "Enable level transfer",
                ["Desc_server.levelurl"] = "URL to download server level",
                ["Desc_server.long_distance_sounds"] = "Enable long distance sounds",
                ["Desc_server.lowprioritybuoyancyrange"] = "If no players are in this range kayaks, boogie boards and inner tubes will switch to a cheaper buoyancy system",
                ["Desc_server.maxfoodspoiltimediffforitemstack"] = "Maximum difference (in seconds) that two items with spoil timers can have and still be stackable",
                ["Desc_server.maximumpings"] = "How many pings can be placed by each player",
                ["Desc_server.maxitemstacksmovedpertickindustrial"] = "How many stacks a single conveyor can move in a single tick",
                ["Desc_server.maxpacketsize_command"] = "Maximum command packet size",
                ["Desc_server.maxpacketsize_globalentities"] = "Maximum global entities packet size",
                ["Desc_server.maxpacketsize_globaltrees"] = "Maximum global trees packet size",
                ["Desc_server.maxpacketspersecond_command"] = "Maximum command packets per second",
                ["Desc_server.maxpacketspersecond_rpc"] = "Maximum RPC packets per second",
                ["Desc_server.maxpacketspersecond_rpc_signal"] = "Maximum RPC signal packets per second",
                ["Desc_server.maxpacketspersecond_syncvar"] = "Maximum sync var packets per second",
                ["Desc_server.maxpacketspersecond_tick"] = "Maximum tick packets per second",
                ["Desc_server.maxpacketspersecond_voice"] = "Maximum voice packets per second",
                ["Desc_server.maxpacketspersecond_world"] = "Maximum world packets per second",
                ["Desc_server.maxunack"] = "Maximum unacknowledged packets",
                ["Desc_server.meleearmor"] = "Armor protection against melee",
                ["Desc_server.meleedamage"] = "Damage multiplier for melee weapons",
                ["Desc_server.metabolismtick"] = "Tick rate for player metabolism",
                ["Desc_server.modifiertickrate"] = "Tick rate for modifier updates",
                ["Desc_server.monumentpuzzleresetradiation"] = "Allows radiation to flood monuments to force puzzles to reset",
                ["Desc_server.monumentpuzzleresetradiationamount"] = "Amount of radiation for monument puzzle reset",
                ["Desc_server.monumentpuzzleresetradiationmaxradiusincrease"] = "Clamp radiation multiplier to this amount of meters, -1 = ignored",
                ["Desc_server.monumentpuzzleresetradiationplayeremptytime"] = "How long does a monument puzzle need to be empty with full rads before it can reset",
                ["Desc_server.monumentpuzzleresetradiationpreresettime"] = "How long before the reset happens do we start applying radiation",
                ["Desc_server.monumentpuzzleresetradiationradiusmultiplier"] = "Multiplier for radiation radius on monument puzzle reset",
                ["Desc_server.monumentpuzzleresetwarnings"] = "Show warnings for monument puzzle resets",
                ["Desc_server.netcachesize"] = "Network cache size",
                ["Desc_server.nonplanterdeathchancepertick"] = "Chance of death per tick for non-planter entities",
                ["Desc_server.normalisedfoodspoiltimestackthreshold"] = "If two spoiled food items are both above this threshold then we will allow them to be stacked",
                ["Desc_server.npcammolootmultiplier"] = "All ammo drops from NPC loot will be multiplied by this",
                ["Desc_server.official"] = "Official server flag",
                ["Desc_server.oilrig_radiation_alarm_threshold"] = "Oil rig radiation alarm threshold",
                ["Desc_server.oilrig_radiation_amount_scale"] = "Oil rig radiation amount scale",
                ["Desc_server.oilrig_radiation_time_scale"] = "Oil rig radiation time scale",
                ["Desc_server.optimalplanterqualitysaturation"] = "Optimal planter quality saturation value",
                ["Desc_server.paintballoverallsdamage"] = "How much to scale paintball damage when both the hit player and initiator player have paintball overalls on (see paintballstandarddamage for scaling standard paintball damage)",
                ["Desc_server.paintballstandarddamage"] = "How much to scale standard paintball damage (see paintballoverallsdamage for scaling damage for when players have overalls on)",
                ["Desc_server.pauseindustrialduringsave"] = "Should indusrial be paused during autosaves",
                ["Desc_server.pauseunlootedpuzzles"] = "Pause unlooted puzzle updates",
                ["Desc_server.pingduration"] = "How long a ping should last",
                ["Desc_server.plantlightdetection"] = "Enable light detection for plants",
                ["Desc_server.planttickscale"] = "Tick scale multiplier for plant updates",
                ["Desc_server.playerserverfall"] = "Enable player fall damage on server",
                ["Desc_server.playertimeout"] = "Time in seconds before player timeout",
                ["Desc_server.port"] = "Server port",
                ["Desc_server.premium"] = "Require a premium status account to connect to this server",
                ["Desc_server.premiumrecheckinterval"] = "How often to do premium status rechecks",
                ["Desc_server.premiumrecheckmaxbatchsize"] = "Maximum number of players to recheck at a time",
                ["Desc_server.premiumrecheckminseconds"] = "Minimum time to recheck premium status for already connected players (in seconds)",
                ["Desc_server.premiumverifyendpoint"] = "Endpoint to use to check if players have premium status",
                ["Desc_server.pvebulletdamagemultiplier"] = "PvE bullet damage multiplier",
                ["Desc_server.pvp_ttk_bullet"] = "How much to increase time to kill bullets in pvp globally, 2.0 = twice as long, 0.5 = half as long",
                ["Desc_server.pvp_ttk_global"] = "How much to increase time to kill in pvp globally, 2.0 = twice as long, 0.5 = half as long",
                ["Desc_server.pvp_ttk_melee"] = "How much to increase time to kill with melee in pvp globally, 2.0 = twice as long, 0.5 = half as long",
                ["Desc_server.pvpbulletdamagemultiplier"] = "PvP bullet damage multiplier",
                ["Desc_server.queriespersecond"] = "Maximum queries per second",
                ["Desc_server.queryport"] = "Query port",
                ["Desc_server.radiation"] = "Enable radiation system",
                ["Desc_server.rejoin_delay"] = "Delay in seconds before player can rejoin after disconnect",
                ["Desc_server.reportsserverendpoint"] = "HTTP API endpoint for receiving F7 reports",
                ["Desc_server.reportsserverendpointkey"] = "If set, this key will be included with any reports sent via reportsServerEndpoint (for validation)",
                ["Desc_server.respawnatdeathposition"] = "If a player presses the respawn button, respawn at their death location (for trailer filming)",
                ["Desc_server.respawnresetrange"] = "Range for respawn position reset",
                ["Desc_server.respawntimeadditionbag"] = "Bags will increase their respawn time by this much",
                ["Desc_server.respawntimeadditionbed"] = "Beds will increase their respawn time by this much",
                ["Desc_server.respawnwithloadout"] = "When a player respawns give them the loadout assigned to client.RespawnLoadout (created with inventory.saveloadout)",
                ["Desc_server.rewounddelay"] = "Delay in seconds before rewind occurs",
                ["Desc_server.salt"] = "Salt for password hashing",
                ["Desc_server.savebackupcount"] = "Number of save backups to keep",
                ["Desc_server.savecachesize"] = "Size of save cache in entities",
                ["Desc_server.schematime"] = "Time for schema validation",
                ["Desc_server.showholstereditems"] = "Show holstered items in inventory",
                ["Desc_server.snapshottaskbatchcount"] = "UsePlayerUpdateJobs 2 related - how many snapshot messages to batch into 1 task",
                ["Desc_server.spawnvinetrees"] = "Spawn vine trees on map",
                ["Desc_server.sprinklereyeheightoffset"] = "Eye height offset for sprinkler detection",
                ["Desc_server.statbackup"] = "Enable statistics backup",
                ["Desc_server.stats"] = "Enable statistics tracking",
                ["Desc_server.strictauth_eac"] = "Strict EAC authentication",
                ["Desc_server.strictauth_steam"] = "Strict Steam authentication",
                ["Desc_server.updatebatch"] = "Entity update batch size",
                ["Desc_server.updatebatchspawn"] = "Spawn entity update batch size",
                ["Desc_server.uselegacysprinklerloadprocess"] = "Use legacy sprinkler load process",
                ["Desc_server.useminimumplantcondition"] = "Use minimum plant condition requirements",
                ["Desc_server.useplayerupdatejobs"] = "Player Update parallelism mode. 0 - serial(def); 1 - burst jobs; 2 - 1 + managed tasks",
                ["Desc_server.watercontainersleavewaterbehind"] = "When transferring water, should containers keep 1 water behind. Enabling this should help performance if water IO is causing performance loss",
                ["Desc_server.waterwellnpcsalesrefreshfrequency"] = "How often (in hours) the water well NPC's update their sell orders",
                ["Desc_server.woundedmaxfoodandwaterbonus"] = "Maximum percent chance added to base wounded/incapacitated recovery chance, based on the player's food and water level",
                ["Desc_server.woundedrecoverchance"] = "Base chance of recovery after crawling wounded state",
                ["Desc_server.woundingenabled"] = "Can players be wounded after receiving fatal damage",
                ["Desc_autoturret.ammo_update_ms"] = "How many milliseconds to spend on ammo updating per frame",
                ["Desc_autoturret.tick_update_ms"] = "How many milliseconds to spend on a tick per frame",
                ["Desc_cctv.cameradisableseconds"] = "Time in seconds before camera disables",
                ["Desc_codelock.lockoutcooldown"] = "Cooldown time for code lock after failed attempt",
                ["Desc_codelock.maxfailedattempts"] = "Maximum failed code lock attempts before lockout",
                ["Desc_handcuffs.maxconditionrepairlossonpush"] = "Maximum condition loss on handcuff push",
                ["Desc_handcuffs.restrainedpushdamage"] = "Damage from pushing restrained player",
                ["Desc_mlrs.brokendownminutes"] = "How many minutes before the MLRS recovers from use and can be used again",
                ["Desc_mountedweapon.antihack_level"] = "Anti-hack level for mounted weapons",
                ["Desc_mountedweapon.antihack_max_degrees_per_second_pitch"] = "Maximum degrees per second pitch for mounted weapon",
                ["Desc_mountedweapon.antihack_max_degrees_per_second_yaw"] = "Maximum degrees per second yaw for mounted weapon",
                ["Desc_mountedweapon.antihack_max_snap_degrees"] = "Maximum snap degrees for mounted weapon",
                ["Desc_samsite.autoreloaddelay"] = "Delay before SAM sites that haven't shot a target will auto-reload",
                ["Desc_samsite.staticrepairseconds"] = "how long until static sam sites auto repair",
                ["Desc_sentry.hostileduration"] = "how long until something is considered hostile after it attacked",
                ["Desc_sentry.scantimer"] = "How quickly can a turret acquire a potential target. Less is faster, but perf taxing",
                ["Desc_sentry.targetall"] = "target everyone regardless of authorization",
                ["Desc_debug.bag_respawn_parenting"] = "Whether to parent players immediately on spawning to a boat if the bag is on a boat",
                ["Desc_debug.callbacks"] = "Enable debug callbacks",
                ["Desc_debug.checkparentingtriggers"] = "Check for parenting trigger issues",
                ["Desc_debug.checktriggers"] = "Check trigger functionality",
                ["Desc_debug.disablecondition"] = "Do not damage any items",
                ["Desc_debug.puzzleresettimemultiplier"] = "Multiplier for puzzle reset time",
                ["Desc_debug.tutorial_start_cooldown"] = "Cooldown for tutorial start",
                ["Desc_tree.global_broadcast"] = "Broadcast tree updates globally",
                ["Desc_tree.simplified_collider"] = "Use simplified colliders for trees",
                ["Desc_spawn.max_density"] = "Maximum spawn density",
                ["Desc_spawn.max_rate"] = "Maximum spawn rate",
                ["Desc_spawn.min_density"] = "Minimum spawn density",
                ["Desc_spawn.min_rate"] = "Minimum spawn rate",
                ["Desc_spawn.player_base"] = "Base spawn multiplier per player",
                ["Desc_spawn.player_scale"] = "Scale factor for player-based spawning",
                ["Desc_spawn.population_cap_rate"] = "When scaling loot respawn rates by population, this will be considered the 'max' population, preventing loot speeding up if player counts are above this",
                ["Desc_spawn.respawn_groups"] = "Respawn entity groups",
                ["Desc_spawn.respawn_individuals"] = "Respawn individual entities",
                ["Desc_spawn.respawn_populations"] = "Respawn entity populations",
                ["Desc_spawn.tick_individuals"] = "Tick individual entities",
                ["Desc_spawn.tick_populations"] = "Tick entity populations",
                ["Desc_basefishingrod.immediatehook"] = "Hook immediately on cast",
                ["Desc_basemountable.canpausemountedplayersync"] = "Toggles the usage of mountable MountedPlayerSync optimisations (only used by boat scientists currently)",
                ["Desc_baseplayer.allowrelationshipserverocclusion"] = "Allow relationship server occlusion",
                ["Desc_gamemodesoftcore.reclaim_building_auth"] = "Reclaim building auth on death",
                ["Desc_gamemodesoftcore.reclaim_fraction_belt"] = "Reclaim fraction for belt items",
                ["Desc_gamemodesoftcore.reclaim_fraction_main"] = "Reclaim fraction for main inventory",
                ["Desc_gamemodesoftcore.reclaim_fraction_wear"] = "Reclaim fraction for wearing items",
                ["Desc_gamemodesoftcore.reclaim_suicide"] = "Reclaim on suicide",
                ["Desc_parachute.bypassrepack"] = "Bypass parachute repacking",
                ["Desc_parachute.landinganimations"] = "Enable landing animations for parachutes",
                ["Desc_player.dropbackpackondeath"] = "Drop backpack on player death",
                ["Desc_player.dropbackpackondowned"] = "Drop backpack when player is downed",
                ["Desc_player.keepteamoneath"] = "Keep team on death",
                ["Desc_player.woundforever"] = "Whether the crawling state expires",
                ["Desc_reclaimmanager.reclaim_expire_minutes"] = "Time in minutes before reclaim items expire",
                ["Desc_stash.playerdetectiontickrate"] = "Tick rate for stash player detection",
                ["Desc_bear.population"] = "Population active on the server, per square km",
                ["Desc_beeswarmai.breakrange"] = "Range to leave current target alone (should be higher than search)",
                ["Desc_beeswarmai.disable"] = "Disable bee swarm AI",
                ["Desc_beeswarmai.flamesettingdistance"] = "How far away fire has to be to set the swarm on fire",
                ["Desc_beeswarmai.killwithouttargettime"] = "How long a swarm will stick around without a target",
                ["Desc_beeswarmai.searchrange"] = "Range to find new targets",
                ["Desc_beeswarmai.waterthreshold"] = "How much water a player needs to be in to be ignored",
                ["Desc_beeswarmmaster.amounttospawn"] = "How many child swarms a master swarm will create",
                ["Desc_beeswarmmaster.killwithoutatargettime"] = "How long a master swarm will stick around without a target",
                ["Desc_beeswarmmaster.secondsbetweenspawns"] = "How long before a master swarm will create a child",
                ["Desc_boar.population"] = "Population active on the server, per square km",
                ["Desc_chicken.population"] = "Population active on the server, per square km",
                ["Desc_crocodile.population"] = "Population active on the server, per square km",
                ["Desc_panther.population"] = "Population active on the server, per square km",
                ["Desc_polarbear.population"] = "Population active on the server, per square km",
                ["Desc_ridablehorse.autoavoidance"] = "Enable auto-avoidance for ridable horses",
                ["Desc_ridablehorse.decayminutes"] = "How long before a horse dies unattended",
                ["Desc_ridablehorse.dungtimescale"] = "Time scale for horse dung production",
                ["Desc_ridablehorse.groundangleupdaterate"] = "Rate for ground angle updates",
                ["Desc_ridablehorse.population"] = "Population active on the server, per square km",
                ["Desc_ridablehorse.throttledgroundangleupdate"] = "Throttle ground angle updates",
                ["Desc_simpleshark.disable"] = "Disable simple shark AI",
                ["Desc_snakehazard.population"] = "Population active on the server, per square km",
                ["Desc_stag.population"] = "Population active on the server, per square km",
                ["Desc_tiger.population"] = "Population active on the server, per square km",
                ["Desc_wildlifehazard.chancetorepositionmultiplier"] = "Multiplier for chance to reposition",
                ["Desc_wildlifehazard.clienttickrate"] = "Client tick rate for wildlife",
                ["Desc_wildlifehazard.reactiontimemultiplier"] = "Multiplier for reaction time",
                ["Desc_wildlifehazard.repositionattempts"] = "Number of reposition attempts",
                ["Desc_wildlifehazard.repositionradiusmultiplier"] = "Multiplier for reposition radius",
                ["Desc_wildlifehazard.repositiontimermultiplier"] = "Multiplier for reposition timer",
                ["Desc_wolf.population"] = "Population active on the server, per square km",
                ["Desc_zombie.population"] = "Population active on the server, per square km",
                ["Desc_tutorialisland.spawntutorialislandfornewplayer"] = "Spawn tutorial island for new players",
                ["Desc_radiation.water_inventory_damage"] = "Enable radiation damage in water inventory",
                ["Desc_radiation.water_loot_damage"] = "Enable radiation damage to water loot",
                ["Desc_time.pausewhileloading"] = "Pause time while loading",
                ["Desc_weather.wetness_rain"] = "Wetness effect from rain",
                ["Desc_weather.wetness_snow"] = "Wetness effect from snow",
                ["Desc_world.cache"] = "Enable world caching",
                ["Desc_world.configfile"] = "World configuration file path",
                ["Desc_world.configstring"] = "World configuration string",
                ["Desc_wipetimer.wipedayofweek"] = "0=sun,1=mon,2=tues,3=wed,4=thur,5=fri,6=sat",
                ["Desc_wipetimer.wipehourofday"] = "Which hour to wipe? 14.5 = 2:30pm",
                ["Desc_wipetimer.wipetimezone"] = "The timezone to use for wipes. Defaults to the server's time zone if not set or invalid. Value should be a TZ identifier as seen here: https://en.wikipedia.org/wiki/List_of_tz_database_time_zones",
            }, this);

            lang.RegisterMessages(new Dictionary<string, string>
            {
                // ── Chat-Nachrichten ──
                ["NoPermission"] = "<color=#CD4632>Keine Berechtigung.</color> Du benötigst die Permission <color=#CC5533>cfg.view</color>",
                ["NoPermissionFor"] = "<color=#CD4632>Keine Berechtigung</color> für {0}",
                ["NoPermissionGeneral"] = "<color=#CD4632>Keine Berechtigung</color>",
                ["InvalidValue"] = "<color=#CD4632>Ungültiger Wert:</color> {0}",
                ["ValueSaved"] = "<color=#DAC020>Gespeichert:</color> {0} = {1} (ausstehend)",
                ["BoolToggled"] = "<color=#DAC020>{0}:</color> {1} (ausstehend)",
                ["BoolOn"] = "AN",
                ["BoolOff"] = "AUS",
                ["NoSavedValue"] = "<color=#DAC020>Kein gespeicherter Wert</color> für {0}",
                ["Applied"] = "<color=#8BC34A>Angewendet:</color> {0} = {1}",
                ["RequiresRestart"] = "<color=#DAC020>{0}</color> wird nach dem nächsten Restart aktiv.",
                ["ApplyAllResult"] = "<color=#8BC34A>{0} Settings live angewendet.</color>",
                ["ApplyAllPending"] = " <color=#DAC020>{0} erfordern Restart.</color>",
                ["Reverted"] = "<color=#8BC34A>Zurückgesetzt:</color> {0}",

                // ── Validierung ──
                ["ExpectedInt"] = "Erwartet: Ganzzahl. Erhalten: \"{0}\"",
                ["ExpectedFloat"] = "Erwartet: Dezimalzahl. Erhalten: \"{0}\"",
                ["ExpectedBool"] = "Erwartet: true/false. Erhalten: \"{0}\"",
                ["ValueBelowMin"] = "Wert {0} ist unter Minimum {1}",
                ["ValueAboveMax"] = "Wert {0} ist über Maximum {1}",
                ["UnknownType"] = "Unbekannter Typ",

                // ── UI Header ──
                ["HeaderTitle"] = "cfg",
                ["Categories"] = "KATEGORIEN",

                // ── Sidebar ──
                ["SavedCount"] = "{0} gespeichert",
                ["PendingCount"] = "<color=#DAC020>{0} ausstehend</color>",

                // ── Content Header ──
                ["SearchResults"] = "Suchergebnisse für \"{0}\" ({1} Treffer)",
                ["EntryCount"] = "{0} Einträge",
                ["NoSettingsFound"] = "Keine Einstellungen gefunden.",

                // ── Badges ──
                ["BadgeLive"] = "LIVE",
                ["BadgeRestart"] = "RESTART",
                ["BadgeCritical"] = "KRITISCH",
                ["BadgePending"] = "AUSSTEHEND",

                // ── Card ──
                ["LabelCurrent"] = "AKTUELL",

                // ── Buttons ──
                ["AllSaved"] = "✔ ALLES GESPEICHERT",
                ["ApplyCount"] = "▶ ANWENDEN ({0})",
                ["Cancel"] = "ABBRECHEN",
                ["ApplyNow"] = "JETZT ANWENDEN",

                // ── Edit Popup ──
                ["CurrentValue"] = "Aktueller Wert:",
                ["NewValue"] = "Neuer Wert:",
                ["EditHint"] = "Neuen Wert eingeben und mit Enter bestätigen",
                ["LiveApplicable"] = "✓ Live anwendbar",
                ["RequiresRestartShort"] = "⚠ Erfordert Restart",
                ["ChangeAfterRestart"] = "⚠ Änderung wird nach Restart wirksam",

                // ── Info Popup ──
                ["NoDescription"] = "Keine Beschreibung für diese Einstellung verfügbar.",
                ["InfoMin"] = "Min: {0}",
                ["InfoMax"] = "Max: {0}",
                ["InfoLive"] = "Kann live angewendet werden",
                ["InfoRestart"] = "Erfordert Server-Neustart",
                ["InfoCritical"] = "KRITISCH",

                // ── Type Label ──
                ["TypeLabel"] = "Typ: {0}",

                // ── ConVar-Beschreibungen ──
                ["Desc_server.hostname"] = "Der angezeigte Servername in der Serverliste",
                ["Desc_server.description"] = "Serverbeschreibung (wird im Serverinfo angezeigt)",
                ["Desc_server.url"] = "Link zur Server-Website",
                ["Desc_server.headerimage"] = "URL zum Server-Headerbild (Serverliste)",
                ["Desc_server.tags"] = "Komma-getrennte Tags (z.B. monthly,vanilla,eu)",
                ["Desc_server.maxplayers"] = "Maximale Spieleranzahl auf dem Server",
                ["Desc_server.worldsize"] = "Map-Größe in Metern (z.B. 3000-6000)",
                ["Desc_server.seed"] = "Seed für die prozedurale Map-Generierung",
                ["Desc_server.saveinterval"] = "Automatisches Speichern alle X Sekunden",
                ["Desc_server.globalchat"] = "Globalen Chat aktivieren (true/false)",
                ["Desc_server.pve"] = "PvE Modus aktivieren (kein Spieler-Schaden)",
                ["Desc_server.stability"] = "Stabilitätssystem aktivieren",
                ["Desc_rcon.port"] = "Port für Remote Console Zugriff",
                ["Desc_rcon.password"] = "Passwort für RCON-Zugang (KRITISCH!)",
                ["Desc_rcon.web"] = "WebSocket RCON aktivieren (1=an, 0=aus)",
                ["Desc_fps.limit"] = "Server Framerate Limit (-1 = unbegrenzt)",
                ["Desc_server.tickrate"] = "Server Tickrate (Standard: 10)",
                ["Desc_server.netcache"] = "Netzwerk-Cache aktivieren",
                ["Desc_decay.scale"] = "Multiplikator für Verfall (0=aus, 1=normal, 2=doppelt)",
                ["Desc_decay.tick"] = "Sekunden zwischen Decay-Berechnungen",
                ["Desc_decay.upkeep"] = "Upkeep-System aktivieren",
                ["Desc_env.time"] = "Aktuelle In-Game Tageszeit (0-24)",
                ["Desc_env.daylength"] = "Dauer eines Tages in Minuten",
                ["Desc_env.nightlength"] = "Dauer einer Nacht in Minuten",
                ["Desc_heli.lifetimeminutes"] = "Patrol Helicopter Lebensdauer in Minuten",
                ["Desc_heli.guns"] = "Helicopter Waffen aktivieren",
                ["Desc_heli.bulletdamagescale"] = "Schadens-Multiplikator für Heli-Kugeln",
                ["Desc_heli.bulletaccuracy"] = "Treffgenauigkeit des Helicopters",
                ["Desc_bradley.enabled"] = "Bradley APC Spawn aktivieren",
                ["Desc_bradley.respawndelayminutes"] = "Bradley Respawn-Zeit in Minuten",
                ["Desc_crafting.instant"] = "Sofortiges Craften aktivieren",
                ["Desc_crafting.timescale"] = "Multiplikator für Craftzeit (kleiner=schneller)",
                ["Desc_chat.enabled"] = "Chat-System ein/ausschalten",
                ["Desc_chat.serverlog"] = "Chat-Nachrichten im Server-Log speichern",
                ["Desc_boatai.enable_mount_sync_distance"] = "Distanz, ab der montierte Sitze synchronisiert werden",
                ["Desc_ai.npc_spawn_on_deep_sea_islands"] = "NPCs auf Deep Sea Inseln spawnen",
                ["Desc_debug.disablelootnavobstaclesindeepsea"] = "Loot-Navigations-Hindernisse in Deep Sea deaktivieren",
                ["Desc_deepsea.block_building"] = "Bauen im Deep Sea blockieren",
                ["Desc_deepsea.boat_drift_deep_sea"] = "Boot-Drift-Verhalten im Deep Sea aktivieren",
                ["Desc_deepsea.debug_portal_spawnattempts"] = "Debug-Logging für Portal-Spawn-Versuche",
                ["Desc_deepsea.enabled"] = "Deep Sea ein-/ausschalten. Benötigt Server-Neustart. Gespeicherte Entities werden beim nächsten Start gelöscht.",
                ["Desc_deepsea.floatingcity_count"] = "Anzahl der zu spawnenden Floating Cities",
                ["Desc_deepsea.floatingcity_edgemargin"] = "Minimaler Abstand der Floating City vom Deep Sea Rand",
                ["Desc_deepsea.floatingcity_mindist"] = "Minimaler Abstand zwischen Floating Cities",
                ["Desc_deepsea.floatingcity_radius"] = "Platzierungsradius für Floating City Abstände",
                ["Desc_deepsea.forceentranceportaldirection"] = "Eingangsportal-Richtung: 0=Kartenbasiert, 1=Nord, 2=Ost, 3=Süd, 4=West",
                ["Desc_deepsea.ghostship_count"] = "Anzahl der zu spawnenden Ghost Ships",
                ["Desc_deepsea.ghostship_edgemargin"] = "Minimaler Abstand des Ghost Ships vom Deep Sea Rand",
                ["Desc_deepsea.ghostship_mindist"] = "Minimaler Abstand zwischen Ghost Ships",
                ["Desc_deepsea.ghostship_radius"] = "Platzierungsradius für Ghost Ship Abstände",
                ["Desc_deepsea.hackablecrate_count"] = "Anzahl der hackbaren Crates im Deep Sea",
                ["Desc_deepsea.island_count"] = "Anzahl der zu spawnenden Inseln",
                ["Desc_deepsea.island_edgemargin"] = "Minimaler Abstand der Insel vom Deep Sea Rand",
                ["Desc_deepsea.island_mindist"] = "Minimaler Abstand zwischen Inseln",
                ["Desc_deepsea.island_portal_terrain_distance"] = "Distanz für Portal/Terrain-Prüfungen nahe Inseln",
                ["Desc_deepsea.island_radius"] = "Platzierungsradius für Insel-Abstände",
                ["Desc_deepsea.logs"] = "Deep Sea Logging aktivieren",
                ["Desc_deepsea.portals_use_whitelist"] = "Portale nur für Whitelist-Fahrzeuge öffnen",
                ["Desc_deepsea.rhib_count"] = "Anzahl der zu spawnenden RHIB-Gruppen",
                ["Desc_deepsea.rhib_edgemargin"] = "Minimaler Abstand der RHIB-Gruppe vom Deep Sea Rand",
                ["Desc_deepsea.rhib_mindist"] = "Minimaler Abstand zwischen RHIB-Gruppen",
                ["Desc_deepsea.rhib_radius"] = "Platzierungsradius für RHIB-Abstände",
                ["Desc_deepsea.wipecooldown"] = "Sekunden bevor Deep Sea nach dem Schließen wieder öffnet",
                ["Desc_deepsea.wipeduration"] = "Dauer des Deep Sea Events in Sekunden",
                ["Desc_deepsea.wipeendphaseduration"] = "Dauer der finalen Wipe-Phase in Sekunden (schlechtes Wetter etc.)",
                ["Desc_deepsea.wiperadiationphaseduration"] = "Sekunden bevor die Strahlung vor dem Wipe einsetzt",
                ["Desc_server.deepseafogofwar"] = "Deep Sea Karte mit Fog of War abdecken",
                ["Desc_vehicle.deepseaportal_boundary_force_start_distance"] = "Distanz von der Portalgrenze, ab der die Grenzkraft wirkt",
                ["Desc_planterboxstatic.deepsearespawnchecktimer"] = "Respawn-Check-Timer (Sekunden) für statische Pflanzboxen im Deep Sea",
                ["Desc_playerboat.deepseatransitionpowerdowngraceduration"] = "Sekunden Toleranz beim Power-Down während Deep Sea Transition",
                ["Desc_antihack.admincheat"] = "Admin-Cheat-Modus aktivieren (deaktiviert Antihack-Checks für Admins)",
                ["Desc_antihack.build_inside_check"] = "Prüft ob Spieler innerhalb eines Gebäudes bauen (0=aus, 1=prüfen, 2=blockieren)",
                ["Desc_antihack.build_losradius"] = "Sichtlinien-Radius für Bau-Antihack-Prüfung (Meter)",
                ["Desc_antihack.build_losradius_sleepingbag"] = "Sichtlinien-Radius für Schlafsack-Platzierungs-Prüfung (Meter)",
                ["Desc_antihack.build_terraincheck"] = "Terrain-Kollisionsprüfung beim Bauen aktivieren",
                ["Desc_antihack.build_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung beim Bauen aktivieren",
                ["Desc_antihack.explosive_vehicle_parent_damage_deployables"] = "Should explosives parented to vehicles damage deployables",
                ["Desc_antihack.eye_clientframes"] = "Anzahl Client-Frames für Eye-Check-Backtracking (Verzögerungspuffer)",
                ["Desc_antihack.eye_distance_parented_mounted_forgiveness"] = "Toleranz für Eye-Check-Distanz bei montierten/angehängten Spielern (Meter)",
                ["Desc_antihack.eye_forgiveness"] = "Toleranzwert für Eye-Position-Validierung (Meter)",
                ["Desc_antihack.eye_history_forgiveness"] = "Toleranz für historische Eye-Positions-Prüfung (Meter)",
                ["Desc_antihack.eye_history_penalty"] = "Strafpunkte bei Eye-History-Verletzung",
                ["Desc_antihack.eye_losradius"] = "Sichtlinien-Radius für Eye-Antihack-Prüfung (Meter)",
                ["Desc_antihack.eye_noclip_cutoff"] = "Schwellenwert ab dem Eye-Noclip als Verstoß gilt",
                ["Desc_antihack.eye_noclip_margin"] = "Toleranzabstand für Eye-Noclip-Erkennung (Meter)",
                ["Desc_antihack.eye_penalty"] = "Strafpunkte bei Eye-Check-Verletzung",
                ["Desc_antihack.eye_protection"] = "Schutzstufe für Eye-Checks (0=aus, höher=strenger)",
                ["Desc_antihack.eye_serverframes"] = "Anzahl Server-Frames für Eye-Check-Backtracking",
                ["Desc_antihack.eye_terraincheck"] = "Terrain-Kollisionsprüfung für Eye-Position aktivieren",
                ["Desc_antihack.eye_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung für Eye-Position aktivieren",
                ["Desc_antihack.flyhack_extrusion"] = "Extrusionstiefe bei Flyhack-Kollisionsprüfung (Meter)",
                ["Desc_antihack.flyhack_forgiveness_horizontal"] = "Horizontale Toleranz bei Flyhack-Erkennung (Meter)",
                ["Desc_antihack.flyhack_forgiveness_horizontal_inertia"] = "Trägheits-Toleranz für horizontale Flyhack-Erkennung",
                ["Desc_antihack.flyhack_forgiveness_vertical"] = "Vertikale Toleranz bei Flyhack-Erkennung (Meter)",
                ["Desc_antihack.flyhack_forgiveness_vertical_inertia"] = "Trägheits-Toleranz für vertikale Flyhack-Erkennung",
                ["Desc_antihack.flyhack_margin"] = "Toleranzabstand für Flyhack-Kollisionsprüfung (Meter)",
                ["Desc_antihack.flyhack_maxsteps"] = "Maximale Schritte bei der Flyhack-Positionsvalidierung",
                ["Desc_antihack.flyhack_penalty"] = "Strafpunkte bei Flyhack-Verletzung",
                ["Desc_antihack.flyhack_protection"] = "Schutzstufe für Flyhack-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.flyhack_reject"] = "Ungültige Positionen bei Flyhack-Erkennung direkt ablehnen",
                ["Desc_antihack.flyhack_stepsize"] = "Schrittgröße bei der Flyhack-Positionsvalidierung (Meter)",
                ["Desc_antihack.flyhack_usecachedstate"] = "Gecachten Spielerzustand für Flyhack-Prüfung verwenden (Performance)",
                ["Desc_antihack.impact_effect_distance_forgiveness"] = "Distanztoleranz für Einschlag-Effekt-Validierung (Meter)",
                ["Desc_antihack.maxdeltatime"] = "Maximale Delta-Zeit pro Tick für Antihack-Berechnungen (Sekunden)",
                ["Desc_antihack.maxdesync"] = "Maximale erlaubte Desynchronisation zwischen Client und Server (Sekunden)",
                ["Desc_antihack.maxviolation"] = "Maximale Verstoßpunkte bevor eine Maßnahme ausgelöst wird",
                ["Desc_antihack.melee_clientframes"] = "Anzahl Client-Frames für Nahkampf-Backtracking",
                ["Desc_antihack.melee_forgiveness"] = "Toleranz bei Nahkampf-Treffervalidierung (Meter)",
                ["Desc_antihack.melee_losforgiveness"] = "Sichtlinien-Toleranz bei Nahkampf-Prüfung (Meter)",
                ["Desc_antihack.melee_penalty"] = "Strafpunkte bei Nahkampf-Antihack-Verletzung",
                ["Desc_antihack.melee_protection"] = "Schutzstufe für Nahkampf-Validierung (0=aus, höher=strenger)",
                ["Desc_antihack.melee_serverframes"] = "Anzahl Server-Frames für Nahkampf-Backtracking",
                ["Desc_antihack.melee_terraincheck"] = "Terrain-Kollisionsprüfung für Nahkampftreffer aktivieren",
                ["Desc_antihack.melee_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung für Nahkampftreffer aktivieren",
                ["Desc_antihack.mesh_inside_check_distance"] = "Prüfdistanz für Mesh-Inside-Check (erkennt Spieler innerhalb von Objekten)",
                ["Desc_antihack.modelstate"] = "Model-State-Validierung aktivieren (prüft Spieleranimationszustand)",
                ["Desc_antihack.noclip_margin"] = "Toleranzabstand für Noclip-Kollisionsprüfung (Meter)",
                ["Desc_antihack.noclip_maxsteps"] = "Maximale Schritte bei der Noclip-Positionsvalidierung",
                ["Desc_antihack.noclip_penalty"] = "Strafpunkte bei Noclip-Verletzung",
                ["Desc_antihack.noclip_protection"] = "Schutzstufe für Noclip-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.noclip_reject"] = "Ungültige Positionen bei Noclip-Erkennung direkt ablehnen",
                ["Desc_antihack.noclip_stepsize"] = "Schrittgröße bei der Noclip-Positionsvalidierung (Meter)",
                ["Desc_antihack.objectplacement"] = "Objekt-Platzierungs-Validierung aktivieren (verhindert Platzierung durch Wände)",
                ["Desc_antihack.projectile_anglechange"] = "Maximal erlaubte Winkeländerung eines Projektils pro Frame (Grad)",
                ["Desc_antihack.projectile_clientframes"] = "Anzahl Client-Frames für Projektil-Backtracking",
                ["Desc_antihack.projectile_damagedepth"] = "Tiefe der Schadens-Kollisionsprüfung für Projektile (Meter)",
                ["Desc_antihack.projectile_desync"] = "Maximal erlaubte Desynchronisation für Projektil-Positionen (Sekunden)",
                ["Desc_antihack.projectile_distance_forgiveness_minimum"] = "Minimale Distanztoleranz bei Projektil-Validierung (Meter)",
                ["Desc_antihack.projectile_forgiveness"] = "Toleranz bei Projektil-Treffervalidierung (Meter)",
                ["Desc_antihack.projectile_impactspawndepth"] = "Tiefe des Einschlag-Spawn-Checks für Projektile (Meter)",
                ["Desc_antihack.projectile_losforgiveness"] = "Sichtlinien-Toleranz bei Projektil-Validierung (Meter)",
                ["Desc_antihack.projectile_penalty"] = "Strafpunkte bei Projektil-Antihack-Verletzung",
                ["Desc_antihack.projectile_positionoffset"] = "Positionsoffset-Toleranz bei Projektil-Validierung (Meter)",
                ["Desc_antihack.projectile_protection"] = "Schutzstufe für Projektil-Validierung (0=aus, höher=strenger)",
                ["Desc_antihack.projectile_serverframes"] = "Anzahl Server-Frames für Projektil-Backtracking",
                ["Desc_antihack.projectile_terraincheck"] = "Terrain-Kollisionsprüfung für Projektile aktivieren",
                ["Desc_antihack.projectile_trajectory"] = "Trajektorien-Validierung für Projektile aktivieren",
                ["Desc_antihack.projectile_trajectory_update"] = "Trajektorien-Updates für Projektile verarbeiten (Live-Positionskorrektur)",
                ["Desc_antihack.projectile_update_limit"] = "Maximale Anzahl Trajektorien-Updates pro Projektil",
                ["Desc_antihack.projectile_vehiclecheck"] = "Fahrzeug-Kollisionsprüfung für Projektile aktivieren",
                ["Desc_antihack.projectile_velocitychange"] = "Maximal erlaubte Geschwindigkeitsänderung eines Projektils pro Frame",
                ["Desc_antihack.relaxationpause"] = "Pause nach einem Verstoß bevor Violations wieder abgebaut werden (Sekunden)",
                ["Desc_antihack.relaxationrate"] = "Rate mit der Verstoßpunkte pro Sekunde abgebaut werden",
                ["Desc_antihack.rpc_timer_forgiveness"] = "Zeittoleranz für RPC-Timer-Validierung (Sekunden)",
                ["Desc_antihack.rpcstallfade"] = "Abbaurate für RPC-Stall-Zähler pro Sekunde",
                ["Desc_antihack.rpcstallmode"] = "Reaktionsmodus bei RPC-Stall-Erkennung (0=aus, 1=loggen, 2=kicken)",
                ["Desc_antihack.rpcstallthreshold"] = "Schwellenwert für RPC-Stall-Erkennung (Anzahl blockierter RPCs)",
                ["Desc_antihack.server_occlusion_admin_bypass"] = "Admins umgehen die Server-Okklusion (sehen alle Spieler immer)",
                ["Desc_antihack.server_occlusion_blocked_grid_threshold"] = "Schwellenwert für blockierte Grid-Zellen bei Server-Okklusion",
                ["Desc_antihack.server_occlusion_caching"] = "Okklusions-Ergebnisse cachen für bessere Performance",
                ["Desc_antihack.server_occlusion_disable_los"] = "Sichtlinien-Check bei Server-Okklusion deaktivieren",
                ["Desc_antihack.server_occlusion_disable_sleeper_los"] = "Sichtlinien-Check für Schläfer bei Server-Okklusion deaktivieren",
                ["Desc_antihack.server_occlusion_neighbour_threshold"] = "Schwellenwert für Nachbar-Grid-Zellen bei Server-Okklusion",
                ["Desc_antihack.server_occlusion_save_grid"] = "Okklusions-Grid zwischen Restarts auf Disk speichern",
                ["Desc_antihack.server_occlusion_use_neighbour_thresholds"] = "Nachbar-Schwellenwerte bei Server-Okklusion verwenden",
                ["Desc_antihack.serverside_fall_damage"] = "Fallschaden serverseitig berechnen und anwenden",
                ["Desc_antihack.speedhack_forgiveness"] = "Geschwindigkeitstoleranz bei Speedhack-Erkennung (m/s)",
                ["Desc_antihack.speedhack_forgiveness_inertia"] = "Trägheits-Toleranz bei Speedhack-Erkennung",
                ["Desc_antihack.speedhack_penalty"] = "Strafpunkte bei Speedhack-Verletzung",
                ["Desc_antihack.speedhack_protection"] = "Schutzstufe für Speedhack-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.speedhack_reject"] = "Ungültige Positionen bei Speedhack-Erkennung direkt ablehnen",
                ["Desc_antihack.speedhack_slopespeed"] = "Zusätzliche Geschwindigkeitstoleranz auf Hängen/Steigungen (m/s)",
                ["Desc_antihack.terrain_check_geometry"] = "Geometrie-Kollisionsprüfung für Terrain-Antihack aktivieren",
                ["Desc_antihack.terrain_kill"] = "Spieler beim Erkennen von Terrain-Hack töten",
                ["Desc_antihack.terrain_padding"] = "Toleranzabstand zum Terrain bei Terrain-Antihack-Prüfung (Meter)",
                ["Desc_antihack.terrain_penalty"] = "Strafpunkte bei Terrain-Hack-Verletzung",
                ["Desc_antihack.terrain_protection"] = "Schutzstufe für Terrain-Hack-Erkennung (0=aus, höher=strenger)",
                ["Desc_antihack.tick_buffer_noclip_threshold"] = "Schwellenwert im Tick-Buffer für Noclip-Erkennung",
                ["Desc_antihack.tick_buffer_preventions"] = "Tick-Buffer-basierte Prävention aktivieren",
                ["Desc_antihack.tick_buffer_reject_threshold"] = "Schwellenwert für Tick-Buffer-Ablehnung bei zu vielen Verstößen",
                ["Desc_antihack.tick_buffer_server_lag_threshold"] = "Lag-Schwellenwert bei dem Tick-Buffer-Prüfungen ausgesetzt werden (ms)",
                ["Desc_antihack.tick_distance_forgiveness"] = "Distanztoleranz zwischen aufeinanderfolgenden Tick-Positionen (Meter)",
                ["Desc_antihack.tick_max_distance"] = "Maximale Distanz die ein Spieler pro Tick zurücklegen darf (Meter)",
                ["Desc_antihack.tick_max_distance_falling"] = "Maximale Distanz pro Tick beim Fallen (Meter)",
                ["Desc_antihack.tick_max_distance_parented"] = "Maximale Distanz pro Tick bei angehängten Spielern (z.B. auf Fahrzeugen) (Meter)",
                ["Desc_antihack.tickhistoryforgiveness"] = "Toleranz bei der Tick-History-Validierung (Meter)",
                ["Desc_antihack.tickhistorytime"] = "Zeitfenster der gespeicherten Tick-History (Sekunden)",
                ["Desc_antihack.use_legacy_mesh_inside_check"] = "Alten Mesh-Inside-Check-Algorithmus verwenden (Kompatibilität)",
                ["Desc_antihack.userlevel"] = "Minimales Trust-Level das Spieler benötigen um dem Server beizutreten",
                ["Desc_chat.historysize"] = "Number of messages to keep in memory for chat history",
                ["Desc_chat.localchatrange"] = "",
                ["Desc_clan.enabled"] = "Enables the clan system if set to true (must be set at boot, requires restart)",
                ["Desc_clan.maxmembercount"] = "Maximum number of members each clan can have (local backend only!)",
                ["Desc_clan.scorefordestroyingbradley"] = "How much score players earn for destroying bradley",
                ["Desc_clan.scorefordestroyingtoolcupboards"] = "How much score players earn for destroying other player's tool cupboards",
                ["Desc_clan.scoreforhackingcrates"] = "How much score players earn for hacking crates",
                ["Desc_clan.scoreforkilledbyplayerinotherclan"] = "How much score players earn for being killed by a player in another clan (this value should be negative)",
                ["Desc_clan.scoreforkillingplayerinotherclan"] = "How much score players earn for killing a player in another clan",
                ["Desc_clan.scoreforkillingunarmedplayer"] = "How much score players earn for killing unarmed players (this value should be negative)",
                ["Desc_clan.scoreforlootingelitecrate"] = "How much score players earn for looting an elite crate",
                ["Desc_clan.scoreforopeninghackedcrates"] = "How much score players earn for opening hacked crates",
                ["Desc_clan.scoreforreachingcargoship"] = "How much score players earn for reaching cargo ship",
                ["Desc_clan.scoreforrunningexcavator"] = "How much score players earn for running the excavator",
                ["Desc_party.maxpartyspawnattempts"] = "",
                ["Desc_party.maxpartyspawndistance"] = "",
                ["Desc_party.nearbypartyspawns"] = "",
                ["Desc_relationshipmanager.forgetafterminutes"] = "",
                ["Desc_relationshipmanager.maxplayerrelationships"] = "",
                ["Desc_relationshipmanager.mugshotupdateinterval"] = "",
                ["Desc_relationshipmanager.seendistance"] = "",
                ["Desc_app.alarmcooldown"] = "Cooldown time before alarms can send another notification (in seconds)",
                ["Desc_app.listenip"] = "",
                ["Desc_app.maxconnections"] = "",
                ["Desc_app.maxconnectionsperip"] = "",
                ["Desc_app.maxmessagesize"] = "",
                ["Desc_app.notifications"] = "Enables sending push notifications",
                ["Desc_app.port"] = "",
                ["Desc_app.publicip"] = "",
                ["Desc_app.queuelimit"] = "Max number of queued messages - set to 0 to disable message processing",
                ["Desc_app.update"] = "Disables updating entirely - emergency use only",
                ["Desc_craft.instant"] = "",
                ["Desc_adventcalendar.overrideadventcalendarday"] = "",
                ["Desc_adventcalendar.overrideadventcalendarmonth"] = "",
                ["Desc_ai.logissues"] = "",
                ["Desc_ai.npc_speed_sprint"] = "npc_speed_walk define the speed of an npc when in the sprint state, and should be a number between 0 and 1. (Default: 1.0)",
                ["Desc_aithinkmanager.animalframebudgetms"] = "",
                ["Desc_aithinkmanager.framebudgetms"] = "",
                ["Desc_aithinkmanager.petframebudgetms"] = "",
                ["Desc_antihack.debuglevel"] = "Debug-Level für Antihack-Logging (0=aus, höher=mehr Details)",
                ["Desc_antihack.enforcementlevel"] = "Durchsetzungsstufe bei Antihack-Verstößen (0=loggen, 1=kicken, 2=bannen)",
                ["Desc_antihack.eye_noclip_backtracking"] = "Backtracking-Frames für Eye-Noclip-Erkennung",
                ["Desc_antihack.forceposition"] = "Spielerposition bei Verstoß zwangsweise korrigieren",
                ["Desc_antihack.melee_backtracking"] = "Backtracking-Zeit für Nahkampf-Validierung (Sekunden)",
                ["Desc_antihack.projectile_backtracking"] = "Backtracking-Zeit für Projektil-Validierung (Sekunden)",
                ["Desc_antihack.reporting"] = "Antihack-Verstöße an den Rust-Reporting-Server senden",
                ["Desc_antihack.terrain_timeslice"] = "Zeitscheibe für Terrain-Antihack-Berechnungen (ms)",
                ["Desc_autoturret.scan_budget_ms"] = "How many milliseconds to spend on target scanning per frame",
                ["Desc_baseboat.debug_eject_ai"] = "",
                ["Desc_basefishingrod.forcefail"] = "",
                ["Desc_basefishingrod.forcesuccess"] = "",
                ["Desc_basepet.movementupdatebudgetms"] = "",
                ["Desc_baseplayer.botcolliderframebudgetms"] = "",
                ["Desc_baseplayer.lifestoryframebudgetms"] = "",
                ["Desc_baseplayer.relationshipupdatequeueframebudgetms"] = "",
                ["Desc_batching.verbose"] = "",
                ["Desc_beeswarmai.think_budget_ms"] = "How many milliseconds to spend on thinking per frame",
                ["Desc_boatai.boat_ai_frame_budget_ms"] = "How long per frame to spend on boat ai",
                ["Desc_boatai.draw_debugs"] = "",
                ["Desc_boatai.print_debugs"] = "",
                ["Desc_boatbuildingstation.logboatbuildingevents"] = "",
                ["Desc_boombox.backtracklength"] = "",
                ["Desc_camerarenderer.completionframebudgetms"] = "",
                ["Desc_cargoship.docking_debug"] = "",
                ["Desc_cctv.inputbudgetms"] = "",
                ["Desc_commandblock.commands_enabled"] = "Can command blocks execute commands",
                ["Desc_commandblock.log_executions"] = "Print a log message when a command block is executed",
                ["Desc_commandblock.use_player"] = "If enabled, commands from command blocks will run using the last player who set them, allowing for a wider range of commands to be used",
                ["Desc_convartimedprefabspawner.prefab_despawn_time"] = "Time in seconds before spawned prefabs are despawned. Set to 0 to disable despawning.",
                ["Desc_convartimedprefabspawner.prefab_spawn_interval"] = "Time in seconds between prefab spawns. Set to 0 to disable spawning.",
                ["Desc_convartimedprefabspawner.prefab_spawn_interval_variance"] = "Variance in seconds to add/subtract from the spawn interval",
                ["Desc_convartimedprefabspawner.prefab_spawn_random_position_offset"] = "Maximum random offset (sphere radius) from the spawner's position when spawning prefabs",
                ["Desc_convartimedprefabspawner.prefab_spawn_random_rotation"] = "If true, spawned prefabs will have a random rotation",
                ["Desc_creative.alwaysonenabled"] = "",
                ["Desc_debug.debugclippingchecks"] = "Shows debug info for what objects are causing clipping checks to fail.",
                ["Desc_debug.debugdismounts"] = "",
                ["Desc_debug.printmissionspeakinfo"] = "",
                ["Desc_decay.debug"] = "",
                ["Desc_decay.delay_override"] = "When set to a value above 0 everything will decay with this delay",
                ["Desc_decay.duration_override"] = "When set to a value above 0 everything will decay with this duration",
                ["Desc_decay.outside_test_range"] = "Maximum distance to test to see if a structure is outside, higher values are slower but accurate for huge buildings",
                ["Desc_demo.recordlist"] = "",
                ["Desc_demo.splitmegabytes"] = "",
                ["Desc_demo.splitseconds"] = "",
                ["Desc_drone.altitudespeedoverride"] = "If greater than zero, overrides the drone's vertical movement speed",
                ["Desc_drone.movementspeedoverride"] = "If greater than zero, overrides the drone's planar movement speed",
                ["Desc_droppeditem.underwater_drag_budget_ms"] = "How many milliseconds to spend on updating underwater drag levels",
                ["Desc_electricbattery.dischargebudgetms"] = "",
                ["Desc_global.cinematicgingerbreadcorpses"] = "When enabled a player wearing a gingerbread suit will gib like the gingerbread NPC's",
                ["Desc_global.disablebagdropping"] = "Disables the backpacks that appear after a corpse times out",
                ["Desc_global.forceunloadbundles"] = "",
                ["Desc_global.legacymonumentnotifications"] = "Forces old monument event notification behaviour (UI popup, no sounds)",
                ["Desc_global.maxspraysperplayer"] = "If a player sprays more than this, the oldest spray will be destroyed. 0 will disable",
                ["Desc_global.maxthreads"] = "",
                ["Desc_global.perf"] = "",
                ["Desc_global.sprayduration"] = "Base time (in seconds) that sprays last",
                ["Desc_global.sprayoutofauthmultiplier"] = "Multiplier applied to SprayDuration if a spray isn't in the sprayers auth (cannot go above 1f)",
                ["Desc_global.updatenetworkpositionwithdebugcamerawhilespectating"] = "",
                ["Desc_growableentity.framebudgetms"] = "",
                ["Desc_guntrap.gun_trap_budget_ms"] = "How many milliseconds to spend on target scanning per frame",
                ["Desc_ioentity.backtracking"] = "",
                ["Desc_ioentity.debugbudget"] = "Print out what is taking so long in the IO frame budget",
                ["Desc_ioentity.debugbudgetthreshold"] = "Ignore frames with a lower ms than this while debugBudget is active",
                ["Desc_ioentity.framebudgetelectrichighpriorityms"] = "",
                ["Desc_ioentity.framebudgetelectriclowpriorityms"] = "",
                ["Desc_ioentity.framebudgetfluidms"] = "",
                ["Desc_ioentity.framebudgetgenericms"] = "",
                ["Desc_ioentity.framebudgetindustrialms"] = "",
                ["Desc_ioentity.framebudgetkineticms"] = "",
                ["Desc_junkpilewater.framebudgetms"] = "",
                ["Desc_net.global_network_debug"] = "Toggle printing time taken to send all global entities to client when they connect",
                ["Desc_net.globalnetworkedbases"] = "",
                ["Desc_net.limit_global_update_broadcast"] = "(default) true = only broadcast to clients with global networking enabled, false = broadcast to every client regardless",
                ["Desc_net.network_group_debug"] = "Toggle checking network group bounds whenever an entity changes its network group",
                ["Desc_net.visdebug"] = "",
                ["Desc_net.visibilityradiusdeepsea"] = "",
                ["Desc_net.visibilityradiusfaroverride"] = "",
                ["Desc_net.visibilityradiusnearoverride"] = "",
                ["Desc_nexus.logging"] = "",
                ["Desc_physics.allowhorsetempragdoll"] = "",
                ["Desc_physics.allowplayertempragdoll"] = "",
                ["Desc_physics.batchsynctransforms"] = "",
                ["Desc_physics.droppedmode"] = "The collision detection mode that dropped items and corpses should use",
                ["Desc_physics.groundwatchdebug"] = "",
                ["Desc_physics.groundwatchdelay"] = "",
                ["Desc_physics.groundwatchfails"] = "",
                ["Desc_physics.sendeffects"] = "Send effects to clients when physics objects collide",
                ["Desc_physics.serverragdollmode"] = "The collision detection mode that server-side ragdolls should use",
                ["Desc_physics.towingmaxlinearaccelfromjoint"] = "",
                ["Desc_physicstumblingentity.angular_drag_override"] = "Override for rigidbody angular drag. Set to -1 to disable.",
                ["Desc_physicstumblingentity.drag_override"] = "Override for rigidbody drag. Set to -1 to disable.",
                ["Desc_physicstumblingentity.max_tumbling_force"] = "Maximum force applied on collision to cause tumbling",
                ["Desc_physicstumblingentity.min_tumbling_force"] = "Minimum force applied on collision to cause tumbling",
                ["Desc_physicstumblingentity.tumbling_force_cone_angle"] = "Cone angle in degrees for randomizing tumbling force direction",
                ["Desc_physicstumblingentity.velocity_threshold_for_tumbling_force"] = "Minimum velocity required for an object to get tumbling force applied on collision",
                ["Desc_planterbox.outsidetestdistance"] = "",
                ["Desc_playerinventory.forcebirthday"] = "",
                ["Desc_pool.debug"] = "",
                ["Desc_pool.enabled"] = "",
                ["Desc_pool.mode"] = "",
                ["Desc_pool.prewarm"] = "",
                ["Desc_profile.quiet"] = "Controls whether perfsnapshot commands emit chat messages",
                ["Desc_rcon.print"] = "If true, RCON commands will be printed in the console",
                ["Desc_ridablehorse.debug"] = "",
                ["Desc_sentry.debugpreventduplicates"] = "Prevents auto turrets getting added more than once to the IO queue",
                ["Desc_server.combatlogdelay"] = "",
                ["Desc_server.combatlogsize"] = "",
                ["Desc_server.drawpuzzleresets"] = "",
                ["Desc_server.enforcepipechecksonbuildingblockchanges"] = "Whether to check for illegal industrial pipes when changing building block states (roof bunkers)",
                ["Desc_server.explosive_testing_mode"] = "Lower damage of explosives to 1 and allow them to be triggered multiple times",
                ["Desc_server.filefolderoverride"] = "",
                ["Desc_server.foodspoilingbudgetms"] = "",
                ["Desc_server.hopperanimationbudgetms"] = "How long per frame to spend animating items moving into the hopper (will be instant if <= 0)",
                ["Desc_server.industrialframebudgetms"] = "How long per frame to spend on industrial jobs",
                ["Desc_server.logoimage"] = "",
                ["Desc_server.monumentpuzzleresetradiationoverride"] = "Force enable radiation in monument puzzles to confirm they work",
                ["Desc_server.ovencookbudgetms"] = "",
                ["Desc_server.packetlog_enabled"] = "",
                ["Desc_server.ping_region_code_override"] = "",
                ["Desc_server.printreportstoconsole"] = "Should F7 reports from players be printed to console",
                ["Desc_server.rpclog_enabled"] = "",
                ["Desc_server.saveframebudget"] = "MS per frame to spend warming up entity save caches",
                ["Desc_simpleshark.forcesurfaceamount"] = "",
                ["Desc_slotmachine.forcepayoutindex"] = "",
                ["Desc_solarpanel.sunupdatebudgetms"] = "",
                ["Desc_spawn.loot_population_test"] = "If set the loot spawn system will consider this the player count, not the actual player count. Useful for testing",
                ["Desc_stability.log_ground_missing_death"] = "",
                ["Desc_stability.log_stability_death"] = "",
                ["Desc_stability.log_stability_updates"] = "",
                ["Desc_treemanager.playerbudgetms"] = "",
                ["Desc_treemanager.updatebudgetms"] = "",
                ["Desc_tutorialisland.enforcetrespasschecks"] = "",
                ["Desc_tutorialisland.overridetutoriallocation"] = "Will place the tutorial as close as possible to this pos, only for debugging",
                ["Desc_vehicle.world_boundary_force_offset"] = "",
                ["Desc_vehicle.world_boundary_force_start_distance"] = "",
                ["Desc_vis.attack"] = "",
                ["Desc_vis.damage"] = "",
                ["Desc_vis.hitboxes"] = "",
                ["Desc_vis.lineofsight"] = "",
                ["Desc_vis.protection"] = "",
                ["Desc_vis.sense"] = "",
                ["Desc_vis.triggers"] = "",
                ["Desc_vis.weakspots"] = "",
                ["Desc_wipetimer.daystoaddtest"] = "",
                ["Desc_wipetimer.hourstoaddtest"] = "",
                ["Desc_wipetimer.wipecronoverride"] = "Custom cron expression for the wipe schedule. Overrides all other convars (except wipeUnixTimestampOverride) if set. Uses Cronos as a parser: https://github.com/HangfireIO/Cronos/",
                ["Desc_wipetimer.wipeunixtimestampoverride"] = "Unix timestamp (seconds) for the upcoming wipe. Overrides all other convars if set to a time in the future.",
                ["Desc_decay.bracket_0_blockcount"] = "Number of blocks in the 1st upkeep bracket",
                ["Desc_decay.bracket_0_costfraction"] = "Blocks in the 1st upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_0_doorcount"] = "Number of doors in the 1st upkeep bracket",
                ["Desc_decay.bracket_0_doorfraction"] = "Doors in the 1st upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_1_blockcount"] = "Number of blocks in the 2nd upkeep bracket",
                ["Desc_decay.bracket_1_costfraction"] = "Blocks in the 2nd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_1_doorcount"] = "Number of doors in the 2nd upkeep bracket",
                ["Desc_decay.bracket_1_doorfraction"] = "Doors in the 2nd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_2_blockcount"] = "The number of blocks in the 3rd upkeep bracket",
                ["Desc_decay.bracket_2_costfraction"] = "Blocks in the 3rd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_2_doorcount"] = "The number of doors in the 3rd upkeep bracket",
                ["Desc_decay.bracket_2_doorfraction"] = "Doors in the 3rd upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_3_costfraction"] = "Blocks in the 4th upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.bracket_3_doorfraction"] = "Doors in the 4th upkeep bracket will cost this value per day to maintain",
                ["Desc_decay.delay_metal"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_stone"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_toptier"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_twig"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.delay_wood"] = "How long should this building grade decay be delayed when not protected by upkeep, in hours",
                ["Desc_decay.duration_metal"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_stone"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_toptier"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_twig"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.duration_wood"] = "How long should this building grade take to decay when not protected by upkeep, in hours",
                ["Desc_decay.upkeep_grief_protection"] = "How many minutes can the upkeep cost last after the cupboard was destroyed? default : 1440 (24 hours)",
                ["Desc_decay.upkeep_heal_scale"] = "Scale at which objects heal when upkeep conditions are met, default of 1 is same rate at which they decay",
                ["Desc_decay.upkeep_inside_decay_scale"] = "Scale at which objects decay when they are inside, default of 0.1",
                ["Desc_decay.upkeep_period_minutes"] = "How many minutes does the upkeep cost last? default : 1440 (24 hours)",
                ["Desc_decay.use_door_upkeep_brackets"] = "Should doors have their own upkeep brackets separate from building blocks",
                ["Desc_decayentity.demolish_seconds"] = "",
                ["Desc_ioentity.responsetime"] = "",
                ["Desc_basefirework.maxactivefireworks"] = "",
                ["Desc_bigwheelgame.spinfrequencyseconds"] = "",
                ["Desc_bradley.respawndelayvariance"] = "",
                ["Desc_bradleyapc.deployattackdistancemax"] = "",
                ["Desc_bradleyapc.deployhealthrangemax"] = "",
                ["Desc_bradleyapc.deployhealthrangemin"] = "",
                ["Desc_bradleyapc.deployinterval"] = "",
                ["Desc_bradleyapc.deployondamagecheckinterval"] = "",
                ["Desc_bradleyapc.killscientistsonbradleydeath"] = "",
                ["Desc_bradleyapc.mountafternotattackedduration"] = "",
                ["Desc_bradleyapc.mountafternotfiredduration"] = "",
                ["Desc_bradleyapc.mountafternottargetsduration"] = "",
                ["Desc_bradleyapc.scientistredeploymentmininterval"] = "",
                ["Desc_bradleyapc.usesmokegrenades"] = "",
                ["Desc_cargoship.cargo_escape_boat_rhib"] = "",
                ["Desc_cargoship.dock_time"] = "",
                ["Desc_cargoship.egress_duration_minutes"] = "",
                ["Desc_cargoship.event_duration_minutes"] = "",
                ["Desc_cargoship.event_enabled"] = "",
                ["Desc_cargoship.loot_round_spacing_minutes"] = "",
                ["Desc_cargoship.loot_rounds"] = "",
                ["Desc_cargoship.refresh_loot_on_dock"] = "",
                ["Desc_cargoship.should_dock"] = "",
                ["Desc_egghuntevent.includebots"] = "Will spawn eggs for bots, only for debug purposes - don't enable it!",
                ["Desc_eventschedulewipeoffset.hoursbeforewiperealtime"] = "",
                ["Desc_halloween.enabled"] = "",
                ["Desc_halloween.murdererpopulation"] = "Population active on the server, per square km",
                ["Desc_halloween.scarecrow_beancan_vs_player_dmg_modifier"] = "Modified damage from beancan explosion vs players (Default: 0.1).",
                ["Desc_halloween.scarecrow_body_dmg_modifier"] = "Modifier to how much damage scarecrows take to the body. (Default: 0.25)",
                ["Desc_halloween.scarecrow_chase_stopping_distance"] = "Stopping distance for destinations set while chasing a target (Default: 0.5)",
                ["Desc_halloween.scarecrow_throw_beancan_global_delay"] = "The delay globally on a server between each time a scarecrow throws a beancan (Default: 8 seconds).",
                ["Desc_halloween.scarecrowpopulation"] = "Population active on the server, per square km",
                ["Desc_halloween.scarecrows_throw_beancans"] = "Scarecrows can throw beancans (Default: true).",
                ["Desc_halloweendungeon.lifetime"] = "How long each active dungeon should last before dying",
                ["Desc_halloweendungeon.population"] = "Population active on the server",
                ["Desc_patrolhelicopterai.flee_damage_percentage"] = "",
                ["Desc_patrolhelicopterai.monument_crash"] = "",
                ["Desc_patrolhelicopterai.use_danger_zones"] = "",
                ["Desc_santasleigh.altitudeaboveterrain"] = "",
                ["Desc_santasleigh.desiredaltitude"] = "",
                ["Desc_waypointrace.racetimeout"] = "How long a race can go until it times out (in seconds)",
                ["Desc_xmas.enabled"] = "",
                ["Desc_xmas.giftsperplayer"] = "",
                ["Desc_xmas.spawnattempts"] = "",
                ["Desc_xmas.spawnrange"] = "",
                ["Desc_xmasdungeon.playerdetectrange"] = "How far we detect players from our inside/outside",
                ["Desc_xmasdungeon.xmaslifetime"] = "How long each active dungeon should last before dying",
                ["Desc_xmasdungeon.xmaspopulation"] = "Population active on the server",
                ["Desc_baseboat.do_shore_drift"] = "",
                ["Desc_baseboat.drift_speed"] = "",
                ["Desc_baseboat.generate_paths"] = "",
                ["Desc_basesiegeweapon.outsidedecayminutes"] = "How many minutes before a siege weapon loses all its health while outside",
                ["Desc_basesubmarine.deepwaterdecayminutes"] = "How long before a submarine loses all its health while in deep water",
                ["Desc_basesubmarine.outsidedecayminutes"] = "How long before a submarine loses all its health while outside. If it's in deep water, deepwaterdecayminutes is used",
                ["Desc_basesubmarine.oxygenminutes"] = "How long a submarine can stay underwater until players start taking damage from low oxygen",
                ["Desc_batteringram.maxbuildingblockgrade"] = "",
                ["Desc_bike.doplayerdamage"] = "Can bike crashes cause damage or death to the rider?",
                ["Desc_bike.motorbikemonumentpopulation"] = "Motorbike population in monuments",
                ["Desc_bike.outsidedecayminutes"] = "How long before a bike loses all its health while outside",
                ["Desc_bike.pedalmonumentpopulation"] = "Pedal bike population in monuments",
                ["Desc_bike.pedalroadsidepopulation"] = "Pedal bike population active on the server (roadside spawns)",
                ["Desc_bike.playerdamageragdolltheshold"] = "Amount of collision damage on a bike required to ragdoll the player",
                ["Desc_boatai.allow_sleeping"] = "",
                ["Desc_boatai.avoidance_update_interval"] = "How often to update the avoidance cache. Lower number means a more accurate cache at the expensive of performance.",
                ["Desc_boatai.max_speed_percentage"] = "",
                ["Desc_boatai.seconds_until_sleep"] = "",
                ["Desc_boatbuildingblock.forwarddamagetoparentboat"] = "",
                ["Desc_boatbuildingblockdecay.decaydelayminutes"] = "Multiplied by the base BuildingBlockDecay duration",
                ["Desc_boatbuildingblockdecay.decaydurationmultiplier"] = "Multiplied by the base BuildingBlockDecay duration",
                ["Desc_boatbuildingstation.autocloseplayercheckinterval"] = "",
                ["Desc_boatbuildingstation.autocloseplayerchecktriggercount"] = "",
                ["Desc_boatbuildingstation.globaleditfinishuseinterval"] = "",
                ["Desc_buoyancy.use_batching"] = "",
                ["Desc_cannon.ignore_boat_mount_restrictions"] = "Allows mounting cannons outside of boats for testing.",
                ["Desc_drone.disablesamtargeting"] = "",
                ["Desc_hotairballoon.minimumaltitudeterrain"] = "",
                ["Desc_hotairballoon.outsidedecayminutes"] = "How long before a HAB loses all its health while outside",
                ["Desc_hotairballoon.population"] = "Population active on the server",
                ["Desc_hotairballoon.serviceceiling"] = "",
                ["Desc_minicopter.population"] = "Population active on the server",
                ["Desc_modularcar.outsidedecayminutes"] = "How many minutes before a ModularCar loses all its health while outside",
                ["Desc_modularcar.population"] = "Population active on the server",
                ["Desc_motorrowboat.decaystartdelayminutes"] = "How long until decay begins after the boat was last used",
                ["Desc_motorrowboat.deepwaterdecayminutes"] = "How long before a boat loses all its health while in deep water",
                ["Desc_motorrowboat.outsidedecayminutes"] = "How long before a boat loses all its health while outside. If it's in deep water, deepwaterdecayminutes is used",
                ["Desc_motorrowboat.population"] = "Population active on the server",
                ["Desc_playerboat.aboardplayercheckinterval"] = "",
                ["Desc_playerboat.anchoreddriftdelayseconds"] = "",
                ["Desc_playerboat.corpseseconds"] = "",
                ["Desc_playerboat.decayminutes"] = "How long before a boat loses all its health while outside",
                ["Desc_playerboat.decaystartdelayminutes"] = "How long until decay begins after the boat was last used",
                ["Desc_playerboat.enginepositioninfluences"] = "0 - 1",
                ["Desc_playerboat.powerdownonnoplayers"] = "",
                ["Desc_playerboat.sailpositioninfluence"] = "0 - 1",
                ["Desc_playerhelicopter.insidedecayminutes"] = "How long before a player helicopter loses all its health while indoors",
                ["Desc_playerhelicopter.outsidedecayminutes"] = "How long before a player helicopter loses all its health while outside",
                ["Desc_rhib.rhibpopulation"] = "Population active on the server",
                ["Desc_scraptransporthelicopter.population"] = "Population active on the server",
                ["Desc_snowmobile.allowpassengeronly"] = "Allow mounting as a passenger when there's no driver",
                ["Desc_snowmobile.allterrain"] = "If true, snowmobile goes fast on all terrain types",
                ["Desc_snowmobile.outsidedecayminutes"] = "How long before a snowmobile loses all its health while outside",
                ["Desc_traincar.decayminutes"] = "How long before a train car despawns",
                ["Desc_traincar.killofftracktrains"] = "Should train cars that are not spawned near train tracks be killed instantly (default = true)",
                ["Desc_traincar.population"] = "Population active on the server",
                ["Desc_traincar.trainturretinaccuratepervelocity"] = "Chance to miss per m/s of velocity for turrets shooting players on moving trains",
                ["Desc_traincar.wagons_per_engine"] = "Ratio of wagons to train engines that spawn",
                ["Desc_traincarunloadable.decayminutesafterunload"] = "How long before an unloadable train car despawns afer being unloaded",
                ["Desc_traincouplingcontroller.max_couple_speed"] = "Maximum difference in velocity for train cars to couple",
                ["Desc_tugboat.tugcorpseseconds"] = "",
                ["Desc_tugboat.tugdecayminutes"] = "How long before a tugboat loses all its health while outside",
                ["Desc_tugboat.tugdecaystartdelayminutes"] = "How long until decay begins after the tugboat was last used",
                ["Desc_vehicle.boat_corpse_seconds"] = "",
                ["Desc_vehicle.carwrecks"] = "Determines whether modular cars turn into wrecks when destroyed, or just immediately gib. Default: true",
                ["Desc_vehicle.cinematictrains"] = "If true, trains always explode when destroyed, and hitting a barrier always destroys the train immediately. Default: false",
                ["Desc_vehicle.disable_wheels_when_sleeping"] = "",
                ["Desc_vehicle.trainskeeprunning"] = "Determines whether trains stop automatically when there's no-one on them. Default: false",
                ["Desc_vehicle.vehiclesdroploot"] = "Determines whether vehicles drop storage items when destroyed. Default: true",
                ["Desc_beehive.updatehiveinterval"] = "How long before a Beehive will update",
                ["Desc_beehive.updatehivestatsinterval"] = "How long before the Beehive will perform temperature and inside checks",
                ["Desc_beehive.xpincreaseperhoneycomb"] = "How much the Nucleus's XP should be increased per honeycomb generated",
                ["Desc_planterboxstatic.favourablegenechance"] = "Chance of a favourable gene being picked [0-1]. Setting this to 0 does not ensure no favourable genes are picked up, but it greatly reduces the chances.",
                ["Desc_construct.frameminutes"] = "",
                ["Desc_stability.accuracy"] = "",
                ["Desc_stability.collapse"] = "",
                ["Desc_stability.stabilityqueue"] = "",
                ["Desc_stability.strikes"] = "",
                ["Desc_stability.surroundingsqueue"] = "",
                ["Desc_stability.verbose"] = "",
                ["Desc_inventory.stackable_item_ownership"] = "",
                ["Desc_itemmanager.enablepooling"] = "",
                ["Desc_playerinventory.directionaldropenabled"] = "",
                ["Desc_camerarenderer.enabled"] = "",
                ["Desc_camerarenderer.entitymaxage"] = "",
                ["Desc_camerarenderer.entitymaxdistance"] = "",
                ["Desc_camerarenderer.farplane"] = "",
                ["Desc_camerarenderer.height"] = "",
                ["Desc_camerarenderer.layermask"] = "",
                ["Desc_camerarenderer.maxraysperframe"] = "",
                ["Desc_camerarenderer.maxrendersperframe"] = "",
                ["Desc_camerarenderer.nearplane"] = "",
                ["Desc_camerarenderer.playermaxdistance"] = "",
                ["Desc_camerarenderer.playernamemaxdistance"] = "",
                ["Desc_camerarenderer.renderinterval"] = "",
                ["Desc_camerarenderer.samplesperrender"] = "",
                ["Desc_camerarenderer.verticalfov"] = "",
                ["Desc_camerarenderer.width"] = "",
                ["Desc_telephonemanager.maxcalllength"] = "",
                ["Desc_telephonemanager.maxconcurrentcalls"] = "",
                ["Desc_basemetaldetector.detectlongrangetick"] = "",
                ["Desc_basemetaldetector.detectminmovementdistance"] = "",
                ["Desc_basemetaldetector.nearestdistancetick"] = "",
                ["Desc_burieditems.burieditemweight"] = "Metal detector loot weight is 100.",
                ["Desc_burieditems.buryitemchance"] = "[0.0 to 1.0]",
                ["Desc_burieditems.expirytime"] = "Time in seconds before an item expires.",
                ["Desc_burieditems.maxburieditems"] = "",
                ["Desc_hackablelockedcrate.decayseconds"] = "How many seconds until the crate is destroyed without any hack attempts",
                ["Desc_hackablelockedcrate.requiredhackseconds"] = "How many seconds for the crate to unlock",
                ["Desc_junkpilewater.destroyablebyplayerboats"] = "",
                ["Desc_junkpilewater.minimumplayerboatmasstobedestroyed"] = "",
                ["Desc_junkpilewater.minimumplayerboatvelocitytobedestroyed"] = "",
                ["Desc_metaldetectorflag.timeoutduration"] = "",
                ["Desc_metaldetectorsource.attemptspersubsourcespawn"] = "",
                ["Desc_metaldetectorsource.mindistancebetweensubsources"] = "",
                ["Desc_metaldetectorsource.population"] = "Population active on the server, per square km",
                ["Desc_metaldetectorsource.timeoutduration"] = "",
                ["Desc_npcvendingmachine.dynamicpricingenabled"] = "Whether to run the the dynamic pricing system",
                ["Desc_npcvendingmachine.maximumpricemultiplier"] = "The maximum point that a price can increase to (2 = 200%)",
                ["Desc_npcvendingmachine.minimumpricemultiplier"] = "The Minimum point that the price can drop to (0.5 = 50% off)",
                ["Desc_npcvendingmachine.pricedecreaseamount"] = "How much to decrease the price for if it is underselling (0.05 = 5%)",
                ["Desc_npcvendingmachine.priceincreaseamount"] = "How much to increase the price by if it is selling a lot (0.05 = 5%)",
                ["Desc_npcvendingmachine.priceupdatefrequencybiweekly"] = "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)",
                ["Desc_npcvendingmachine.priceupdatefrequencydefault"] = "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)",
                ["Desc_npcvendingmachine.priceupdatefrequencyweekly"] = "How many realtime hours are checked when looking for price increases. Max 72 (10 days), min 0.5 (half an hour)",
                ["Desc_npcvendingmachine.startingpricemultiplier"] = "What discount surcharge should be applied to items when the server starts",
                ["Desc_storagecontainer.canrequireauthifnolock"] = "",
                ["Desc_storagecontainer.corpseitemssavedpercent"] = "",
                ["Desc_storagecontainer.dropcorpseondeath"] = "",
                ["Desc_vendingmachine.max_history"] = "",
                ["Desc_vendingmachine.max_processed"] = "",
                ["Desc_vendingmachine.max_returned"] = "",
                ["Desc_basemission.missionsenabled"] = "",
                ["Desc_basemission.missionvalidstateworkqueuebudget"] = "How long per frame (ms) to spend processing which missions are valid",
                ["Desc_excavatorsignalcomputer.automaticchargeneededforsupplies"] = "",
                ["Desc_excavatorsignalcomputer.chargeneededforsupplies"] = "",
                ["Desc_travellingvendor.alive_time_seconds"] = "",
                ["Desc_travellingvendor.attempt_pullovers"] = "",
                ["Desc_travellingvendor.should_destroy_buildings"] = "",
                ["Desc_travellingvendor.should_spawn"] = "",
                ["Desc_vinemountable.allowchaining"] = "",
                ["Desc_ai.accuratevisiondistance"] = "",
                ["Desc_ai.aimedatangle"] = "The angle under which the AI will think it's being aimed at at by a player",
                ["Desc_ai.animal_ignore_food"] = "If animal_ignore_food is true, animals will not sense food sources or interact with them (server optimization). (default: true)",
                ["Desc_ai.defaultinterpolationdelay"] = "",
                ["Desc_ai.effectaiweapons"] = "",
                ["Desc_ai.frametime"] = "",
                ["Desc_ai.groups"] = "",
                ["Desc_ai.ignoreplayers"] = "",
                ["Desc_ai.move"] = "",
                ["Desc_ai.nav_carve_height"] = "The height of the carve volume. (default: 2)",
                ["Desc_ai.nav_carve_min_base_size"] = "The minimum size we allow a carving volume to be. (default: 2)",
                ["Desc_ai.nav_carve_min_building_blocks_to_apply_optimization"] = "The minimum number of building blocks a building needs to consist of for this optimization to be applied. (default: 25)",
                ["Desc_ai.nav_carve_size_multiplier"] = "The size multiplier applied to the size of the carve volume. The smaller the value, the tighter the skirt around foundation edges, but too small and animals can attack through walls. (default: 4)",
                ["Desc_ai.nav_carve_use_building_optimization"] = "If nav_carve_use_building_optimization is true, we attempt to reduce the amount of navmesh carves for a building. (default: false)",
                ["Desc_ai.navthink"] = "",
                ["Desc_ai.npc_alertness_drain_rate"] = "npc_alertness_drain_rate define the rate at which we drain the alertness level of an NPC when there are no enemies in sight. (Default: 0.01)",
                ["Desc_ai.npc_alertness_to_aim_modifier"] = "This is multiplied with the current alertness (0-10) to decide how long it will take for the NPC to deliberately miss again. (default: 0.33)",
                ["Desc_ai.npc_alertness_zero_detection_mod"] = "npc_alertness_zero_detection_mod define the threshold of visibility required to detect an enemy when alertness is zero. (Default: 0.5)",
                ["Desc_ai.npc_check_spawner_is_on_navmesh"] = "",
                ["Desc_ai.npc_cover_compromised_cooldown"] = "npc_cover_compromised_cooldown defines how long a cover point is marked as compromised before it's cleared again for selection. (default: 10)",
                ["Desc_ai.npc_cover_info_tick_rate_multiplier"] = "The rate at which we gather information about available cover points. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 20)",
                ["Desc_ai.npc_cover_path_vs_straight_dist_max_diff"] = "npc_cover_path_vs_straight_dist_max_diff defines what the maximum difference between straight-line distance and path distance can be when evaluating cover points. (default: 2)",
                ["Desc_ai.npc_cover_use_path_distance"] = "If npc_cover_use_path_distance is set to true then npcs will look at the distance between the cover point and their target using the path between the two, rather than the straight-line distance.",
                ["Desc_ai.npc_deliberate_hit_randomizer"] = "The percentage away from a maximum miss the randomizer is allowed to travel when shooting to deliberately hit the target (we don't want perfect hits with every shot). (default: 0.85f)",
                ["Desc_ai.npc_deliberate_miss_offset_multiplier"] = "The offset with which the NPC will maximum miss the target. (default: 1.25)",
                ["Desc_ai.npc_deliberate_miss_to_hit_alignment_time"] = "The time it takes for the NPC to deliberately miss to the time the NPC tries to hit its target. (default: 1.5)",
                ["Desc_ai.npc_door_trigger_size"] = "npc_door_trigger_size defines the size of the trigger box on doors that opens the door as npcs walk close to it (default: 1.5)",
                ["Desc_ai.npc_enable"] = "If npc_enable is set to false then npcs won't spawn. (default: true)",
                ["Desc_ai.npc_families_no_hurt"] = "If npc_families_no_hurt is true, npcs of the same family won't be able to hurt each other. (default: true)",
                ["Desc_ai.npc_gun_noise_silencer_modifier"] = "The modifier by which a silencer reduce the noise that a gun makes when shot. (Default: 0.15)",
                ["Desc_ai.npc_htn_player_base_damage_modifier"] = "Baseline damage modifier for the new HTN Player NPCs to nerf their damage compared to the old NPCs. (default: 1.15f)",
                ["Desc_ai.npc_htn_player_frustration_threshold"] = "npc_htn_player_frustration_threshold defines where the frustration threshold for NPCs go, where they have the opportunity to change to a more aggressive tactic. (default: 3)",
                ["Desc_ai.npc_ignore_chairs"] = "If npc_ignore_chairs is true, npcs won't care about seeking out and sitting in chairs. (default: true)",
                ["Desc_ai.npc_junkpile_dist_aggro_gate"] = "npc_junkpile_dist_aggro_gate define at what range (or closer) a junkpile scientist will get aggressive. (Default: 8)",
                ["Desc_ai.npc_junkpilespawn_chance"] = "defines the chance for scientists to spawn at NPC junkpiles. (Default: 0.1)",
                ["Desc_ai.npc_max_junkpile_count"] = "npc_max_junkpile_count define how many npcs can spawn into the world at junkpiles at the same time (does not include monuments) (Default: 30)",
                ["Desc_ai.npc_max_population_military_tunnels"] = "npc_max_population_military_tunnels defines the size of the npc population at military tunnels. (default: 3)",
                ["Desc_ai.npc_max_roam_multiplier"] = "This is multiplied with the max roam range stat of an NPC to determine how far from its spawn point the NPC is allowed to roam. (default: 3)",
                ["Desc_ai.npc_only_hurt_active_target_in_safezone"] = "If npc_only_hurt_active_target_in_safezone is true, npcs won't any player other than their actively targeted player when in a safe zone. (default: true)",
                ["Desc_ai.npc_patrol_point_cooldown"] = "npc_patrol_point_cooldown defines the cooldown time on a patrol point until it's available again (default: 5)",
                ["Desc_ai.npc_reasoning_system_tick_rate_multiplier"] = "The rate at which we tick the reasoning system. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 1)",
                ["Desc_ai.npc_respawn_delay_max_military_tunnels"] = "npc_respawn_delay_max_military_tunnels defines the maximum delay between spawn ticks at military tunnels. (default: 1920)",
                ["Desc_ai.npc_respawn_delay_min_military_tunnels"] = "npc_respawn_delay_min_military_tunnels defines the minimum delay between spawn ticks at military tunnels. (default: 480)",
                ["Desc_ai.npc_sensory_system_tick_rate_multiplier"] = "The rate at which we tick the sensory system. Minimum value is 1, as it multiplies with the tick-rate of the fixed AI tick rate of 0.1 (Default: 5)",
                ["Desc_ai.npc_spawn_on_cargo_ship"] = "Spawn NPCs on the Cargo Ship. (default: true)",
                ["Desc_ai.npc_spawn_on_junkpile"] = "Spawn NPCs on junkpiles (default: true)",
                ["Desc_ai.npc_spawn_per_tick_max_military_tunnels"] = "npc_spawn_per_tick_max_military_tunnels defines how many can maximum spawn at once at military tunnels. (default: 1)",
                ["Desc_ai.npc_spawn_per_tick_min_military_tunnels"] = "npc_spawn_per_tick_min_military_tunnels defineshow many will minimum spawn at once at military tunnels. (default: 1)",
                ["Desc_ai.npc_speed_crouch_run"] = "npc_speed_crouch_run define the speed of an npc when in the crouched run state, and should be a number between 0 and 1. (Default: 0.25)",
                ["Desc_ai.npc_speed_crouch_walk"] = "npc_speed_walk define the speed of an npc when in the crouched walk state, and should be a number between 0 and 1. (Default: 0.1)",
                ["Desc_ai.npc_speed_run"] = "npc_speed_walk define the speed of an npc when in the run state, and should be a number between 0 and 1. (Default: 0.4)",
                ["Desc_ai.npc_speed_walk"] = "npc_speed_walk define the speed of an npc when in the walk state, and should be a number between 0 and 1. (Default: 0.18)",
                ["Desc_ai.npc_use_new_aim_system"] = "If npc_use_new_aim_system is true, npcs will miss on purpose on occasion, where the old system would randomize aim cone. (default: true)",
                ["Desc_ai.npc_use_thrown_weapons"] = "If npc_use_thrown_weapons is true, npcs will throw grenades, etc. This is an experimental feature. (default: true)",
                ["Desc_ai.npc_valid_aim_cone"] = "npc_valid_aim_cone defines how close their aim needs to be on target in order to fire. (default: 0.8)",
                ["Desc_ai.npc_valid_mounted_aim_cone"] = "npc_valid_mounted_aim_cone defines how close their aim needs to be on target in order to fire while mounted. (default: 0.92)",
                ["Desc_ai.npchealthmultiplier"] = "",
                ["Desc_ai.npcswimming"] = "",
                ["Desc_ai.ocean_patrol_path_iterations"] = "",
                ["Desc_ai.scientist_spawners_enabled"] = "Do any kind of scientists spawn on the map (default: true)",
                ["Desc_ai.sensetime"] = "",
                ["Desc_ai.setdestinationsamplenavmesh"] = "",
                ["Desc_ai.sleepwake"] = "",
                ["Desc_ai.spliceupdates"] = "",
                ["Desc_ai.think"] = "",
                ["Desc_ai.tickrate"] = "",
                ["Desc_ai.usecalculatepath"] = "",
                ["Desc_ai.usegrid"] = "",
                ["Desc_ai.usesetdestinationfallback"] = "",
                ["Desc_ai.watchedangle"] = "The angle under which the AI will think it's being watched by another entity",
                ["Desc_aibrainsenses.humanknownplayerslosupdateinterval"] = "",
                ["Desc_aibrainsenses.knownplayerslosupdateinterval"] = "",
                ["Desc_aibrainsenses.updateinterval"] = "",
                ["Desc_aiinformationzone.usesimpleloscheck"] = "",
                ["Desc_aimanager.ai_dormant"] = "If ai_dormant is true, any npc outside the range of players will render itself dormant and take up less resources, but wildlife won't simulate as well.",
                ["Desc_aimanager.ai_dormant_max_wakeup_per_tick"] = "ai_dormant_max_wakeup_per_tick defines the maximum number of dormant agents we will wake up in a single tick. (default: 30)",
                ["Desc_aimanager.ai_htn_animal_tick_budget"] = "ai_htn_animal_tick_budget defines the maximum amount of milliseconds ticking htn animal agents are allowed to consume. (default: 4 ms)",
                ["Desc_aimanager.ai_htn_player_junkpile_tick_budget"] = "ai_htn_player_junkpile_tick_budget defines the maximum amount of milliseconds ticking htn player junkpile agents are allowed to consume. (default: 4 ms)",
                ["Desc_aimanager.ai_htn_player_tick_budget"] = "ai_htn_player_tick_budget defines the maximum amount of milliseconds ticking htn player agents are allowed to consume. (default: 4 ms)",
                ["Desc_aimanager.ai_htn_use_agency_tick"] = "If ai_htn_use_agency_tick is true, the ai manager's agency system will tick htn agents at the ms budgets defined in ai_htn_player_tick_budget and ai_htn_animal_tick_budget. If it's false, each agent registers with the invoke system individually, with no frame-budget restrictions. (default: true)",
                ["Desc_aimanager.ai_to_player_distance_wakeup_range"] = "If an agent is beyond this distance to a player, it's flagged for becoming dormant.",
                ["Desc_aimanager.nav_disable"] = "If set to true the navmesh won't generate.. which means Ai that uses the navmesh won't be able to move",
                ["Desc_aimanager.nav_obstacles_carve_state"] = "nav_obstacles_carve_state defines which obstacles can carve the terrain. 0 - No carving, 1 - Only player construction carves, 2 - All obstacles carve.",
                ["Desc_aimanager.nav_wait"] = "If true we'll wait for the navmesh to generate before completely starting the server. This might cause your server to hitch and lag as it generates in the background.",
                ["Desc_aimanager.setdestination_navmesh_failsafe"] = "If set to true, npcs will attempt to place themselves on the navmesh if not on a navmesh when set destination is called.",
                ["Desc_aimountedweaponcontroller.burst_length"] = "",
                ["Desc_aimountedweaponcontroller.fire_rate"] = "",
                ["Desc_aimountedweaponcontroller.time_between_bursts"] = "",
                ["Desc_basenavigator.basenavmovementframeinterval"] = "How many frames between base navigation movement updates",
                ["Desc_basenavigator.maxstepupdistance"] = "The max step-up height difference for pet base navigation",
                ["Desc_basenavigator.navtypedistance"] = "",
                ["Desc_basenavigator.navtypeheightoffset"] = "",
                ["Desc_basenavigator.stucktriggerduration"] = "How long we are not moving for before trigger the stuck event",
                ["Desc_basepet.onlyqueuebasenavmovements"] = "",
                ["Desc_basepet.queuedmovementsallowed"] = "",
                ["Desc_coverpointvolume.cover_point_sample_step_height"] = "cover_point_sample_step_height defines the height of the steps we do vertically for the cover point volume's cover point generation (smaller steps gives more accurate cover points, but at a higher processing cost). (default: 2.0)",
                ["Desc_coverpointvolume.cover_point_sample_step_size"] = "cover_point_sample_step_size defines the size of the steps we do horizontally for the cover point volume's cover point generation (smaller steps gives more accurate cover points, but at a higher processing cost). (default: 6.0)",
                ["Desc_dungeonnavmesh.use_baked_terrain_mesh"] = "",
                ["Desc_dynamicnavmesh.use_baked_terrain_mesh"] = "",
                ["Desc_frankensteinbrain.movetowardsrate"] = "",
                ["Desc_frankensteinpet.decayminutes"] = "How long before a Frankenstein Pet dies un controlled and not asleep on table",
                ["Desc_monumentnavmesh.use_baked_terrain_mesh"] = "",
                ["Desc_petbrain.drownindeepwater"] = "",
                ["Desc_petbrain.drowntimer"] = "",
                ["Desc_petbrain.idlewhenownermounted"] = "",
                ["Desc_petbrain.idlewhenownerofflineordead"] = "",
                ["Desc_sensecomponent.maxrefreshintervalseconds"] = "",
                ["Desc_sensecomponent.minrefreshintervalseconds"] = "",
                ["Desc_tigerfsm.chargerange"] = "The range at which the tiger will charge instead of fleeing if aimed at",
                ["Desc_tigersneaktelegraphgrowl.minangle"] = "Minimum angle for the tiger to growl when stalking a player",
                ["Desc_tigersneaktelegraphgrowl.mintimebetweengrowls"] = "Time between growls when stalking a player",
                ["Desc_nexus.clanclatbatchduration"] = "Maximum duration in seconds to batch clan chat messages to send to other servers on the nexus",
                ["Desc_nexus.defaultzonecontactradius"] = "Default distance between zones to allow boat travel, if map.contactRadius isn't set in the nexus (uses normalized coordinates)",
                ["Desc_nexus.islandspawndistance"] = "How far away islands should be spawned, as a factor of the map size",
                ["Desc_nexus.loadingtimeout"] = "Time in seconds to keep players in the loading state before going to sleep",
                ["Desc_nexus.mapimagescale"] = "Scale of the map to render and upload to the nexus",
                ["Desc_nexus.messagelockduration"] = "Time in seconds to allow the server to process nexus messages before re-sending (requires restart)",
                ["Desc_nexus.pinginterval"] = "Time in seconds to wait between server status pings",
                ["Desc_nexus.playermanifestinterval"] = "Interval in seconds to broadcast the player manifest to other servers on the nexus",
                ["Desc_nexus.protectionduration"] = "Maximum time in seconds to keep transfer protection enabled on entities",
                ["Desc_nexus.rpctimeoutmultiplier"] = "Multiplier for nexus RPC timeout durations in case we expect different latencies",
                ["Desc_nexus.secretkey"] = "",
                ["Desc_nexus.timeoffset"] = "Time offset in hours from the nexus clock",
                ["Desc_nexus.transferflushtime"] = "Maximum amount of time in seconds that transfers should be cached before auto-saving",
                ["Desc_nexus.zonecontroller"] = "",
                ["Desc_clothlod.clothloddist"] = "distance cloth will simulate until",
                ["Desc_treemanager.cellsize"] = "Define cell size(in m) of a grid for trees  - only has effect on world load and must be > 1. This affects how much data we send per tree cell(bigger the cell - more trees we have to send). The smaller the cell, the more cells we have to process and the more memory we need per player to track what's left to send(gridSize ^ 2 / 8 bytes). We readjust CellSize to ensure gridSize never exceeds 512.",
                ["Desc_treemanager.enabletreestreaming"] = "",
                ["Desc_treemanager.uselazyserialization"] = "Instead of reserializing grid cell on every tree add/removal(which can cost 0.25ms on 4.5k world), defer it to the streaming update. This reduces amount of times we need to serialize the tree list, but causes the player queue to take longer to process, as that's where evaluation happens.",
                ["Desc_triggerparent.allowtriggersleeping"] = "Allow triggers to sleep if both they and their contents are stationary (TickMode 1 only)",
                ["Desc_triggerparent.useplayerv2shortcuts"] = "Can we use cached state from ticks when UsePlayerUpdateJobs == 2",
                ["Desc_triggerparentdelayedexit.disable_delayed_exit"] = "Makes TriggerParentDelayedExit act as a TriggerParent again",
                ["Desc_physicstumblingentity.player_impulse_multiplier"] = "Multiplier for impulse applied to players when ragdolled by this entity",
                ["Desc_rcon.ip"] = "IP Address to listen for RCON connections",
                ["Desc_server.allowsorting"] = "Set to false to disable the storage adaptor sorting functionality",
                ["Desc_server.allowvineswinging"] = "",
                ["Desc_server.anticheatid"] = "",
                ["Desc_server.anticheatkey"] = "",
                ["Desc_server.anticheattoken"] = "",
                ["Desc_server.arrowarmor"] = "",
                ["Desc_server.arrowdamage"] = "",
                ["Desc_server.authtimeout"] = "",
                ["Desc_server.autouploadmap"] = "Automatically upload procedurally generated maps so that players download them (faster) instead of re-generating them",
                ["Desc_server.autouploadmapimages"] = "Automatically upload an image of the map, used to show the map in the server browser",
                ["Desc_server.bansserverendpoint"] = "HTTP API endpoint for centralized banning (see wiki)",
                ["Desc_server.bansserverfailuremode"] = "Failure mode for centralized banning, set to 1 to reject players from joining if it's down (see wiki)",
                ["Desc_server.bansservertimeout"] = "Timeout (in seconds) for centralized banning web server requests",
                ["Desc_server.bleedingarmor"] = "",
                ["Desc_server.bleedingdamage"] = "",
                ["Desc_server.branch"] = "",
                ["Desc_server.bulletarmor"] = "",
                ["Desc_server.bulletdamage"] = "",
                ["Desc_server.canequipbackpacksinair"] = "Allows backpack equipping while not grounded",
                ["Desc_server.ceilinglightgrowablerange"] = "",
                ["Desc_server.ceilinglightheightoffset"] = "",
                ["Desc_server.censorplayerlist"] = "Censors the Steam player list to make player tracking more difficult",
                ["Desc_server.composterupdateinterval"] = "",
                ["Desc_server.conveyormovefrequency"] = "How often industrial conveyors attempt to move items (value is an interval measured in seconds). Setting to 0 will disable all movement",
                ["Desc_server.corpsedespawn"] = "",
                ["Desc_server.corpses"] = "",
                ["Desc_server.crawlingenabled"] = "Do players go into the crawling wounded state",
                ["Desc_server.crawlingmaximumhealth"] = "Maximum initial health given when a player dies and moves to crawling wounded state",
                ["Desc_server.crawlingminimumhealth"] = "Minimum initial health given when a player dies and moves to crawling wounded state",
                ["Desc_server.cycletime"] = "",
                ["Desc_server.debrisdespawn"] = "",
                ["Desc_server.destroytaskbatchcount"] = "UsePlayerUpdateJobs 2 related - how many destroy messages to batch into 1 task",
                ["Desc_server.dropitems"] = "",
                ["Desc_server.emergencydisableplayerjobs"] = "Runs extra validation checks to prevent crashes and instead switch back to vanilla processing",
                ["Desc_server.emojiownershipcheck"] = "Whether emoji ownership is checked server side. Could be performance draining in high chat volumes",
                ["Desc_server.encryption"] = "",
                ["Desc_server.entitybatchsize"] = "",
                ["Desc_server.entitybatchtime"] = "",
                ["Desc_server.entityrate"] = "",
                ["Desc_server.events"] = "",
                ["Desc_server.farmchickenlocalavoidance"] = "Whether to run local avoidance for chickens, disabling might get a slight performance improvement but chickens will clip",
                ["Desc_server.homingmissiletargetshab"] = "If true hot air balloons can be shot down with homing missiles",
                ["Desc_server.identity"] = "",
                ["Desc_server.idlekick"] = "",
                ["Desc_server.idlekickadmins"] = "",
                ["Desc_server.idlekickmode"] = "",
                ["Desc_server.incapacitatedrecoverchance"] = "Base chance of recovery after incapacitated wounded state",
                ["Desc_server.industrialallowquickmove"] = "Enables a faster way to move items around during conveyor transfers. Should be on unless there's a issue",
                ["Desc_server.industrialcrafterfrequency"] = "How often industrial crafters attempt to craft items (value is an interval measured in seconds). Setting to 0 will disable all crafting",
                ["Desc_server.industrialtransferstricttimelimits"] = "When enabled industrial transfers will abort if they start to take too long. Will lead to inconsistent splitting but should retain performance",
                ["Desc_server.ip"] = "",
                ["Desc_server.ipqueriespermin"] = "",
                ["Desc_server.itemdespawn"] = "",
                ["Desc_server.itemdespawn_container_max_multiplier"] = "",
                ["Desc_server.itemdespawn_container_scale"] = "",
                ["Desc_server.itemdespawn_quick"] = "",
                ["Desc_server.level"] = "",
                ["Desc_server.leveltransfer"] = "",
                ["Desc_server.levelurl"] = "",
                ["Desc_server.long_distance_sounds"] = "",
                ["Desc_server.lowprioritybuoyancyrange"] = "If no players are in this range kayaks, boogie boards and inner tubes will switch to a cheaper buoyancy system",
                ["Desc_server.maxfoodspoiltimediffforitemstack"] = "Maximum difference (in seconds) that two items with spoil timers can have and still be stackable",
                ["Desc_server.maximumpings"] = "How many pings can be placed by each player",
                ["Desc_server.maxitemstacksmovedpertickindustrial"] = "How many stacks a single conveyor can move in a single tick",
                ["Desc_server.maxpacketsize_command"] = "",
                ["Desc_server.maxpacketsize_globalentities"] = "",
                ["Desc_server.maxpacketsize_globaltrees"] = "",
                ["Desc_server.maxpacketspersecond_command"] = "",
                ["Desc_server.maxpacketspersecond_rpc"] = "",
                ["Desc_server.maxpacketspersecond_rpc_signal"] = "",
                ["Desc_server.maxpacketspersecond_syncvar"] = "",
                ["Desc_server.maxpacketspersecond_tick"] = "",
                ["Desc_server.maxpacketspersecond_voice"] = "",
                ["Desc_server.maxpacketspersecond_world"] = "",
                ["Desc_server.maxunack"] = "",
                ["Desc_server.meleearmor"] = "",
                ["Desc_server.meleedamage"] = "",
                ["Desc_server.metabolismtick"] = "",
                ["Desc_server.modifiertickrate"] = "",
                ["Desc_server.monumentpuzzleresetradiation"] = "Allows radiation to flood monuments to force puzzles to reset",
                ["Desc_server.monumentpuzzleresetradiationamount"] = "",
                ["Desc_server.monumentpuzzleresetradiationmaxradiusincrease"] = "Clamp radiation multiplier to this amount of meters, -1 = ignored",
                ["Desc_server.monumentpuzzleresetradiationplayeremptytime"] = "How long does a monument puzzle need to be empty with full rads before it can reset",
                ["Desc_server.monumentpuzzleresetradiationpreresettime"] = "How long before the reset happens do we start applying radiation",
                ["Desc_server.monumentpuzzleresetradiationradiusmultiplier"] = "",
                ["Desc_server.monumentpuzzleresetwarnings"] = "",
                ["Desc_server.netcachesize"] = "",
                ["Desc_server.nonplanterdeathchancepertick"] = "",
                ["Desc_server.normalisedfoodspoiltimestackthreshold"] = "If two spoiled food items are both above this threshold then we will allow them to be stacked",
                ["Desc_server.npcammolootmultiplier"] = "All ammo drops from NPC loot will be multiplied by this",
                ["Desc_server.official"] = "",
                ["Desc_server.oilrig_radiation_alarm_threshold"] = "",
                ["Desc_server.oilrig_radiation_amount_scale"] = "",
                ["Desc_server.oilrig_radiation_time_scale"] = "",
                ["Desc_server.optimalplanterqualitysaturation"] = "",
                ["Desc_server.paintballoverallsdamage"] = "How much to scale paintball damage when both the hit player and initiator player have paintball overalls on (see paintballstandarddamage for scaling standard paintball damage)",
                ["Desc_server.paintballstandarddamage"] = "How much to scale standard paintball damage (see paintballoverallsdamage for scaling damage for when players have overalls on)",
                ["Desc_server.pauseindustrialduringsave"] = "Should indusrial be paused during autosaves",
                ["Desc_server.pauseunlootedpuzzles"] = "",
                ["Desc_server.pingduration"] = "How long a ping should last",
                ["Desc_server.plantlightdetection"] = "",
                ["Desc_server.planttickscale"] = "",
                ["Desc_server.playerserverfall"] = "",
                ["Desc_server.playertimeout"] = "",
                ["Desc_server.port"] = "",
                ["Desc_server.premium"] = "Require a premium status account to connect to this server",
                ["Desc_server.premiumrecheckinterval"] = "How often to do premium status rechecks",
                ["Desc_server.premiumrecheckmaxbatchsize"] = "Maximum number of players to recheck at a time",
                ["Desc_server.premiumrecheckminseconds"] = "Minimum time to recheck premium status for already connected players (in seconds)",
                ["Desc_server.premiumverifyendpoint"] = "Endpoint to use to check if players have premium status",
                ["Desc_server.pvebulletdamagemultiplier"] = "",
                ["Desc_server.pvp_ttk_bullet"] = "How much to increase time to kill bullets in pvp globally, 2.0 = twice as long, 0.5 = half as long",
                ["Desc_server.pvp_ttk_global"] = "How much to increase time to kill in pvp globally, 2.0 = twice as long, 0.5 = half as long",
                ["Desc_server.pvp_ttk_melee"] = "How much to increase time to kill with melee in pvp globally, 2.0 = twice as long, 0.5 = half as long",
                ["Desc_server.pvpbulletdamagemultiplier"] = "",
                ["Desc_server.queriespersecond"] = "",
                ["Desc_server.queryport"] = "",
                ["Desc_server.radiation"] = "",
                ["Desc_server.rejoin_delay"] = "",
                ["Desc_server.reportsserverendpoint"] = "HTTP API endpoint for receiving F7 reports",
                ["Desc_server.reportsserverendpointkey"] = "If set, this key will be included with any reports sent via reportsServerEndpoint (for validation)",
                ["Desc_server.respawnatdeathposition"] = "If a player presses the respawn button, respawn at their death location (for trailer filming)",
                ["Desc_server.respawnresetrange"] = "",
                ["Desc_server.respawntimeadditionbag"] = "Bags will increase their respawn time by this much",
                ["Desc_server.respawntimeadditionbed"] = "Beds will increase their respawn time by this much",
                ["Desc_server.respawnwithloadout"] = "When a player respawns give them the loadout assigned to client.RespawnLoadout (created with inventory.saveloadout)",
                ["Desc_server.rewounddelay"] = "",
                ["Desc_server.salt"] = "",
                ["Desc_server.savebackupcount"] = "",
                ["Desc_server.savecachesize"] = "",
                ["Desc_server.schematime"] = "",
                ["Desc_server.showholstereditems"] = "",
                ["Desc_server.snapshottaskbatchcount"] = "UsePlayerUpdateJobs 2 related - how many snapshot messages to batch into 1 task",
                ["Desc_server.spawnvinetrees"] = "",
                ["Desc_server.sprinklereyeheightoffset"] = "",
                ["Desc_server.statbackup"] = "",
                ["Desc_server.stats"] = "",
                ["Desc_server.strictauth_eac"] = "",
                ["Desc_server.strictauth_steam"] = "",
                ["Desc_server.updatebatch"] = "",
                ["Desc_server.updatebatchspawn"] = "",
                ["Desc_server.uselegacysprinklerloadprocess"] = "",
                ["Desc_server.useminimumplantcondition"] = "",
                ["Desc_server.useplayerupdatejobs"] = "Player Update parallelism mode. 0 - serial(def); 1 - burst jobs; 2 - 1 + managed tasks",
                ["Desc_server.watercontainersleavewaterbehind"] = "When transferring water, should containers keep 1 water behind. Enabling this should help performance if water IO is causing performance loss",
                ["Desc_server.waterwellnpcsalesrefreshfrequency"] = "How often (in hours) the water well NPC's update their sell orders",
                ["Desc_server.woundedmaxfoodandwaterbonus"] = "Maximum percent chance added to base wounded/incapacitated recovery chance, based on the player's food and water level",
                ["Desc_server.woundedrecoverchance"] = "Base chance of recovery after crawling wounded state",
                ["Desc_server.woundingenabled"] = "Can players be wounded after receiving fatal damage",
                ["Desc_autoturret.ammo_update_ms"] = "How many milliseconds to spend on ammo updating per frame",
                ["Desc_autoturret.tick_update_ms"] = "How many milliseconds to spend on a tick per frame",
                ["Desc_cctv.cameradisableseconds"] = "",
                ["Desc_codelock.lockoutcooldown"] = "",
                ["Desc_codelock.maxfailedattempts"] = "",
                ["Desc_handcuffs.maxconditionrepairlossonpush"] = "",
                ["Desc_handcuffs.restrainedpushdamage"] = "",
                ["Desc_mlrs.brokendownminutes"] = "How many minutes before the MLRS recovers from use and can be used again",
                ["Desc_mountedweapon.antihack_level"] = "",
                ["Desc_mountedweapon.antihack_max_degrees_per_second_pitch"] = "",
                ["Desc_mountedweapon.antihack_max_degrees_per_second_yaw"] = "",
                ["Desc_mountedweapon.antihack_max_snap_degrees"] = "",
                ["Desc_samsite.autoreloaddelay"] = "Delay before SAM sites that haven't shot a target will auto-reload",
                ["Desc_samsite.staticrepairseconds"] = "how long until static sam sites auto repair",
                ["Desc_sentry.hostileduration"] = "how long until something is considered hostile after it attacked",
                ["Desc_sentry.scantimer"] = "How quickly can a turret acquire a potential target. Less is faster, but perf taxing",
                ["Desc_sentry.targetall"] = "target everyone regardless of authorization",
                ["Desc_debug.bag_respawn_parenting"] = "Whether to parent players immediately on spawning to a boat if the bag is on a boat",
                ["Desc_debug.callbacks"] = "",
                ["Desc_debug.checkparentingtriggers"] = "",
                ["Desc_debug.checktriggers"] = "",
                ["Desc_debug.disablecondition"] = "Do not damage any items",
                ["Desc_debug.puzzleresettimemultiplier"] = "",
                ["Desc_debug.tutorial_start_cooldown"] = "",
                ["Desc_tree.global_broadcast"] = "",
                ["Desc_tree.simplified_collider"] = "",
                ["Desc_spawn.max_density"] = "",
                ["Desc_spawn.max_rate"] = "",
                ["Desc_spawn.min_density"] = "",
                ["Desc_spawn.min_rate"] = "",
                ["Desc_spawn.player_base"] = "",
                ["Desc_spawn.player_scale"] = "",
                ["Desc_spawn.population_cap_rate"] = "When scaling loot respawn rates by population, this will be considered the 'max' population, preventing loot speeding up if player counts are above this",
                ["Desc_spawn.respawn_groups"] = "",
                ["Desc_spawn.respawn_individuals"] = "",
                ["Desc_spawn.respawn_populations"] = "",
                ["Desc_spawn.tick_individuals"] = "",
                ["Desc_spawn.tick_populations"] = "",
                ["Desc_basefishingrod.immediatehook"] = "",
                ["Desc_basemountable.canpausemountedplayersync"] = "Toggles the usage of mountable MountedPlayerSync optimisations (only used by boat scientists currently)",
                ["Desc_baseplayer.allowrelationshipserverocclusion"] = "",
                ["Desc_gamemodesoftcore.reclaim_building_auth"] = "",
                ["Desc_gamemodesoftcore.reclaim_fraction_belt"] = "",
                ["Desc_gamemodesoftcore.reclaim_fraction_main"] = "",
                ["Desc_gamemodesoftcore.reclaim_fraction_wear"] = "",
                ["Desc_gamemodesoftcore.reclaim_suicide"] = "",
                ["Desc_parachute.bypassrepack"] = "",
                ["Desc_parachute.landinganimations"] = "",
                ["Desc_player.dropbackpackondeath"] = "",
                ["Desc_player.dropbackpackondowned"] = "",
                ["Desc_player.keepteaondeath"] = "",
                ["Desc_player.woundforever"] = "Whether the crawling state expires",
                ["Desc_reclaimmanager.reclaim_expire_minutes"] = "",
                ["Desc_stash.playerdetectiontickrate"] = "",
                ["Desc_bear.population"] = "Population active on the server, per square km",
                ["Desc_beeswarmai.breakrange"] = "Range to leave current target alone (should be higher than search)",
                ["Desc_beeswarmai.disable"] = "",
                ["Desc_beeswarmai.flamesettingdistance"] = "How far away fire has to be to set the swarm on fire",
                ["Desc_beeswarmai.killwithouttargettime"] = "How long a swarm will stick around without a target",
                ["Desc_beeswarmai.searchrange"] = "Range to find new targets",
                ["Desc_beeswarmai.waterthreshold"] = "How much water a player needs to be in to be ignored",
                ["Desc_beeswarmmaster.amounttospawn"] = "How many child swarms a master swarm will create",
                ["Desc_beeswarmmaster.killwithoutatargettime"] = "How long a master swarm will stick around without a target",
                ["Desc_beeswarmmaster.secondsbetweenspawns"] = "How long before a master swarm will create a child",
                ["Desc_boar.population"] = "Population active on the server, per square km",
                ["Desc_chicken.population"] = "Population active on the server, per square km",
                ["Desc_crocodile.population"] = "Population active on the server, per square km",
                ["Desc_panther.population"] = "Population active on the server, per square km",
                ["Desc_polarbear.population"] = "Population active on the server, per square km",
                ["Desc_ridablehorse.autoavoidance"] = "",
                ["Desc_ridablehorse.decayminutes"] = "How long before a horse dies unattended",
                ["Desc_ridablehorse.dungtimescale"] = "",
                ["Desc_ridablehorse.groundangleupdaterate"] = "",
                ["Desc_ridablehorse.population"] = "Population active on the server, per square km",
                ["Desc_ridablehorse.throttledgroundangleupdate"] = "",
                ["Desc_simpleshark.disable"] = "",
                ["Desc_snakehazard.population"] = "Population active on the server, per square km",
                ["Desc_stag.population"] = "Population active on the server, per square km",
                ["Desc_tiger.population"] = "Population active on the server, per square km",
                ["Desc_wildlifehazard.chancetorepositionmultiplier"] = "",
                ["Desc_wildlifehazard.clienttickrate"] = "",
                ["Desc_wildlifehazard.reactiontimemultiplier"] = "",
                ["Desc_wildlifehazard.repositionattempts"] = "",
                ["Desc_wildlifehazard.repositionradiusmultiplier"] = "",
                ["Desc_wildlifehazard.repositiontimermultiplier"] = "",
                ["Desc_wolf.population"] = "Population active on the server, per square km",
                ["Desc_zombie.population"] = "Population active on the server, per square km",
                ["Desc_tutorialisland.spawntutorialislandfornewplayer"] = "",
                ["Desc_radiation.water_inventory_damage"] = "",
                ["Desc_radiation.water_loot_damage"] = "",
                ["Desc_time.pausewhileloading"] = "",
                ["Desc_weather.wetness_rain"] = "",
                ["Desc_weather.wetness_snow"] = "",
                ["Desc_world.cache"] = "",
                ["Desc_world.configfile"] = "",
                ["Desc_world.configstring"] = "",
                ["Desc_wipetimer.wipedayofweek"] = "0=sun,1=mon,2=tues,3=wed,4=thur,5=fri,6=sat",
                ["Desc_wipetimer.wipehourofday"] = "Which hour to wipe? 14.5 = 2:30pm",
                ["Desc_wipetimer.wipetimezone"] = "The timezone to use for wipes. Defaults to the server's time zone if not set or invalid. Value should be a TZ identifier as seen here: https://en.wikipedia.org/wiki/List_of_tz_database_time_zones",
            }, this, "de");
        }

        #endregion

        #region Helpers

        private PlayerSession GetSession(BasePlayer player)
        {
            if (!sessions.ContainsKey(player.userID))
                sessions[player.userID] = new PlayerSession();
            return sessions[player.userID];
        }

        private bool HasEditPermission(BasePlayer player, string key)
        {
            if (!permission.UserHasPermission(player.UserIDString, PermEdit))
                return false;

            if (key != null && schema.ContainsKey(key) && schema[key].Critical)
                return permission.UserHasPermission(player.UserIDString, PermEditCritical);

            return true;
        }

        #endregion
    }
}