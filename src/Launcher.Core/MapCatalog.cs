namespace Launcher.Core;

public sealed class MapCatalogEntry
{
    public string Code { get; init; } = "";
    public string Name { get; init; } = "";
    public string GameKey { get; init; } = "";
    public string Mode { get; init; } = "";
}

public static class MapCatalog
{
    private static readonly Dictionary<string, string> Bf3Maps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MP_001"] = "Grand Bazaar",
        ["MP_003"] = "Teheran Highway",
        ["MP_007"] = "Caspian Border",
        ["MP_011"] = "Seine Crossing",
        ["MP_012"] = "Operation Firestorm",
        ["MP_013"] = "Damavand Peak",
        ["MP_017"] = "Noshahr Canals",
        ["MP_018"] = "Kharg Island",
        ["MP_Subway"] = "Operation Metro",
        ["XP1_001"] = "Strike at Karkand",
        ["XP1_002"] = "Gulf of Oman",
        ["XP1_003"] = "Sharqi Peninsula",
        ["XP1_004"] = "Wake Island",
        ["XP2_Palace"] = "Donya Fortress",
        ["XP2_Office"] = "Operation 925",
        ["XP2_Factory"] = "Scrapmetal",
        ["XP2_Skybar"] = "Ziba Tower",
        ["XP3_Alborz"] = "Alborz Mountains",
        ["XP3_Shield"] = "Armored Shield",
        ["XP3_Desert"] = "Bandar Desert",
        ["XP3_Valley"] = "Death Valley",
        ["XP4_Parl"] = "Azadi Palace",
        ["XP4_Quake"] = "Epicenter",
        ["XP4_FD"] = "Markaz Monolith",
        ["XP4_Rubble"] = "Talah Market",
        ["XP5_001"] = "Operation Riverside",
        ["XP5_002"] = "Nebandan Flats",
        ["XP5_003"] = "Kiasar Railroad",
        ["XP5_004"] = "Sabalan Pipeline",
    };

    private static readonly Dictionary<string, string> Bf3Modes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ConquestLarge0"] = "Conquest Large",
        ["ConquestSmall0"] = "Conquest",
        ["ConquestAssaultLarge0"] = "Conquest Assault Large",
        ["ConquestAssaultSmall0"] = "Conquest Assault",
        ["ConquestAssaultSmall1"] = "Conquest Assault #2",
        ["RushLarge0"] = "Rush",
        ["TeamDeathMatch0"] = "Team Deathmatch",
        ["TeamDeathMatchC0"] = "TDM Close Quarters",
        ["SquadDeathMatch0"] = "Squad Deathmatch",
        ["Domination0"] = "Conquest Domination",
        ["SquadRush0"] = "Squad Rush",
        ["GunMaster0"] = "Gun Master",
        ["Scavenger0"] = "Scavenger",
        ["TankSuperiority0"] = "Tank Superiority",
        ["AirSuperiority0"] = "Air Superiority",
        ["CaptureTheFlag0"] = "Capture the Flag",
    };

    private static readonly Dictionary<string, string> Bf4Maps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["MP_Abandoned"] = "Zavod 311",
        ["MP_Damage"] = "Lancang Dam",
        ["MP_Flooded"] = "Flood Zone",
        ["MP_Journey"] = "Golmud Railway",
        ["MP_Naval"] = "Paracel Storm",
        ["MP_Prison"] = "Operation Locker",
        ["MP_Resort"] = "Hainan Resort",
        ["MP_Siege"] = "Siege of Shanghai",
        ["MP_TheDish"] = "Rogue Transmission",
        ["MP_Tremors"] = "Dawnbreaker",
    };

    private static readonly Dictionary<string, string> Bf4Modes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["ConquestLarge0"] = "Conquest Large",
        ["ConquestSmall0"] = "Conquest Small",
        ["RushLarge0"] = "Rush",
        ["Obliteration"] = "Obliteration",
        ["TeamDeathMatch0"] = "Team Deathmatch",
        ["SquadDeathMatch0"] = "Squad Deathmatch",
        ["Domination0"] = "Domination",
        ["GunMaster0"] = "Gun Master",
        ["Defuse"] = "Defuse",
        ["AirSuperiority0"] = "Air Superiority",
        ["CarrierAssaultLarge0"] = "Carrier Assault Large",
        ["CarrierAssaultSmall0"] = "Carrier Assault Small",
        ["CaptureTheFlag0"] = "Capture the Flag",
        ["SquadRush0"] = "Squad Rush",
        ["TeamDeathMatchC0"] = "TDM Close Quarters",
    };

    private static readonly Dictionary<string, string> BfhMaps = new(StringComparer.OrdinalIgnoreCase)
    {
        ["mp_bank"] = "Bank Job",
        ["mp_bloodout"] = "The Block",
        ["mp_desert05"] = "Dust Bowl",
        ["mp_downtown"] = "Downtown",
        ["mp_eastside"] = "Derailed",
        ["mp_glades"] = "Everglades",
        ["mp_growhouse"] = "Growhouse",
        ["mp_hills"] = "Hollywood Heights",
        ["mp_offshore"] = "Riptide",
        ["xp1_mallcops"] = "Black Friday",
        ["xp1_nights"] = "Code Blue",
        ["xp1_projects"] = "The Beat",
        ["xp1_sawmill"] = "Backwoods",
        ["xp2_museum02"] = "Museum",
        ["xp2_precinct7"] = "Precinct 7",
        ["xp2_coastal"] = "Break Pointe",
        ["xp2_cargoship"] = "The Docks",
        ["xp25_bank"] = "Bank Job (xp25)",
        ["xp25_sawmill"] = "Backwoods (xp25)",
        ["xp3_border"] = "Double Cross",
        ["xp3_cistern02"] = "Diversion",
        ["xp3_highway"] = "Pacific Highway",
        ["xp3_traindodge"] = "Train Dodge",
        ["xp4_alcatraz"] = "Alcatraz",
        ["xp4_cemetery"] = "Cemetery",
        ["xp4_chinatown"] = "Chinatown",
        ["xp4_snowcrash"] = "Snowcrash",
    };

    private static readonly Dictionary<string, string> BfhModes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["TurfWarLarge0"] = "Conquest Large",
        ["TurfWarSmall0"] = "Conquest Small",
        ["TeamDeathMatch0"] = "Team Deathmatch",
        ["Heist0"] = "Heist",
        ["BloodMoney0"] = "Blood Money",
        ["Hotwire0"] = "Hotwire",
        ["Hit0"] = "Crosshair",
        ["Hostage0"] = "Rescue",
        ["CashGrab0"] = "Bounty Hunter",
        ["SquadHeist0"] = "Squad Heist",
        ["CaptureTheFlag0"] = "Capture the Flag",
    };

    private static readonly Dictionary<string, string> Bc2Modes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["CONQUEST"] = "Conquest",
        ["RUSH"] = "Rush",
        ["SQRUSH"] = "Squad Rush",
        ["SQDM"] = "Squad Deathmatch",
    };

    private static readonly (string Code, string Name, string Mode)[] Bc2MapList =
    {
        ("MP_001", "Panama Canal", "CONQUEST"), ("MP_003", "Laguna Alta", "CONQUEST"), ("MP_005", "Atacama Desert", "CONQUEST"),
        ("MP_006CQ", "Arica Harbor", "CONQUEST"), ("MP_007", "White Pass", "CONQUEST"), ("MP_008CQ", "Nelson Bay", "CONQUEST"),
        ("MP_009CQ", "Laguna Presa", "CONQUEST"), ("MP_012CQ", "Port Valdez", "CONQUEST"), ("BC1_OASIS_CQ", "Oasis", "CONQUEST"),
        ("BC1_HARVEST_DAY_CQ", "Harvest Day", "CONQUEST"), ("MP_SP_005CQ", "Heavy Metal", "CONQUEST"),
        ("MP_002", "Valparaiso", "RUSH"), ("MP_004", "Isla Inocentes", "RUSH"), ("MP_006", "Arica Harbor", "RUSH"),
        ("MP_008", "Nelson Bay", "RUSH"), ("MP_005GR", "Atacama Desert", "RUSH"), ("MP_007GR", "White Pass", "RUSH"),
        ("MP_009GR", "Laguna Presa", "RUSH"), ("MP_012GR", "Port Valdez", "RUSH"), ("BC1_HARVEST_DAY_GR", "Harvest Day", "RUSH"),
        ("BC1_OASIS_GR", "Oasis", "RUSH"), ("MP_SP_002GR", "Cold War", "RUSH"),
        ("MP_001SR", "Panama Canal", "SQRUSH"), ("MP_002SR", "Valparaiso", "SQRUSH"), ("MP_003SR", "Laguna Alta", "SQRUSH"),
        ("MP_005SR", "Atacama Desert", "SQRUSH"), ("MP_009SR", "Laguna Presa", "SQRUSH"), ("MP_012SR", "Port Valdez", "SQRUSH"),
        ("BC1_HARVEST_DAY_SR", "Harvest Day", "SQRUSH"), ("BC1_OASIS_SR", "Oasis", "SQRUSH"), ("MP_SP_002SR", "Cold War", "SQRUSH"),
        ("MP_001SDM", "Panama Canal", "SQDM"), ("MP_004SDM", "Isla Inocentes", "SQDM"), ("MP_006SDM", "Arica Harbor", "SQDM"),
        ("MP_007SDM", "White Pass", "SQDM"), ("MP_008SDM", "Nelson Bay", "SQDM"), ("MP_009SDM", "Laguna Presa", "SQDM"),
        ("BC1_HARVEST_DAY_SDM", "Harvest Day", "SQDM"), ("BC1_OASIS_SDM", "Oasis", "SQDM"), ("MP_SP_002SDM", "Cold War", "SQDM"),
        ("MP_SP_005SDM", "Heavy Metal", "SQDM"),
        ("NAM_MP_002CQ", "Vantage Point", "CONQUEST"), ("NAM_MP_002R", "Vantage Point", "RUSH"), ("NAM_MP_002SR", "Vantage Point", "SQRUSH"), ("NAM_MP_002SDM", "Vantage Point", "SQDM"),
        ("NAM_MP_003CQ", "Hill 137", "CONQUEST"), ("NAM_MP_003R", "Hill 137", "RUSH"), ("NAM_MP_003SR", "Hill 137", "SQRUSH"), ("NAM_MP_003SDM", "Hill 137", "SQDM"),
        ("NAM_MP_005CQ", "Cao Son Temple", "CONQUEST"), ("NAM_MP_005R", "Cao Son Temple", "RUSH"), ("NAM_MP_005SR", "Cao Son Temple", "SQRUSH"), ("NAM_MP_005SDM", "Cao Son Temple", "SQDM"),
        ("NAM_MP_006CQ", "Phu Bai Valley", "CONQUEST"), ("NAM_MP_006R", "Phu Bai Valley", "RUSH"), ("NAM_MP_006SR", "Phu Bai Valley", "SQRUSH"), ("NAM_MP_006SDM", "Phu Bai Valley", "SQDM"),
        ("NAM_MP_007CQ", "Operation Hastings", "CONQUEST"), ("NAM_MP_007R", "Operation Hastings", "RUSH"), ("NAM_MP_007SR", "Operation Hastings", "SQRUSH"), ("NAM_MP_007SDM", "Operation Hastings", "SQDM"),
    };

    public static string MapName(string gameKey, string code)
    {
        var dict = MapsDict(gameKey);
        if (dict is not null && dict.TryGetValue(code, out var name)) return name;
        if (gameKey == "bc2")
        {
            foreach (var e in Bc2MapList)
                if (string.Equals(e.Code, code, StringComparison.OrdinalIgnoreCase)) return e.Name;
        }
        return code;
    }

    public static string ModeName(string gameKey, string mode)
    {
        var dict = ModesDict(gameKey);
        if (dict is not null && dict.TryGetValue(mode, out var name)) return name;
        return mode;
    }

    public static List<MapCatalogEntry> Maps(string gameKey)
    {
        if (gameKey == "bc2")
            return Bc2MapList.Select(e => new MapCatalogEntry { Code = e.Code, Name = e.Name, GameKey = gameKey, Mode = e.Mode }).ToList();
        var dict = MapsDict(gameKey);
        if (dict is null) return new List<MapCatalogEntry>();
        return dict.Select(kv => new MapCatalogEntry { Code = kv.Key, Name = kv.Value, GameKey = gameKey }).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static List<MapCatalogEntry> Modes(string gameKey)
    {
        var dict = ModesDict(gameKey);
        if (dict is null) return new List<MapCatalogEntry>();
        return dict.Select(kv => new MapCatalogEntry { Code = kv.Key, Name = kv.Value, GameKey = gameKey }).OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static Dictionary<string, string>? MapsDict(string gameKey) => gameKey switch
    {
        "bf3" => Bf3Maps,
        "bf4" => Bf4Maps,
        "bfh" => BfhMaps,
        _ => null,
    };

    private static Dictionary<string, string>? ModesDict(string gameKey) => gameKey switch
    {
        "bf3" => Bf3Modes,
        "bf4" => Bf4Modes,
        "bfh" => BfhModes,
        "bc2" => Bc2Modes,
        _ => null,
    };
}
