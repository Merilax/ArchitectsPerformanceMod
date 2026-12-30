using System;
using System.IO;
using System.Text;
using System.Text.Json;
using ArchEmperorLib;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using UnityEngine;

namespace ArchPerformanceMod;

[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
[BepInProcess("BREAK ARTS III.exe")]
[BepInDependency("ArchEmperorLib", BepInDependency.DependencyFlags.HardDependency)]

public class Plugin : BasePlugin
{
	internal static new ManualLogSource Log;
	public static ConfigFile config;
	private static JsonSerializerOptions serializerOptions;
	public static ConfigData customConfig = new();
	public static UniverseLib.AssetBundle assets;
	public override void Load()
	{
		Console.InputEncoding = Encoding.UTF8;
		Console.OutputEncoding = Encoding.UTF8;

		TryCopyOldPluginConfig();

		// Plugin startup logic
		Log = BepInEx.Logging.Logger.CreateLogSource("ArchPerformance");
		LogInfo($"Loading plugin patches...");

		config = Config;

		string bundlePath = Path.Combine(Paths.PluginPath, "ArchPerformanceMod", "archperformance_assets");
		if (!File.Exists(bundlePath))
			throw new Exception($"AssetBundle could not be located found at: {bundlePath}. Aborting mod initializaton.");

		assets = UniverseLib.AssetBundle.LoadFromFile(bundlePath) ?? throw new Exception("Failed to load assets! Please report this bug to the developer, along with any game logs. Aborting mod initializaton.");

		var harmony = Harmony.CreateAndPatchAll(typeof(Localization));
		harmony.PatchAll(typeof(MainMenuPatch));
		harmony.PatchAll(typeof(QualityLevelPatch));
		harmony.PatchAll(typeof(GarageCameraPatch));
		harmony.PatchAll(typeof(ModSettings));
		harmony.PatchAll(typeof(ModPerformance));
		harmony.PatchAll(typeof(ModGameplay));
		harmony.PatchAll(typeof(EnvironmentUIPatch));

		serializerOptions = new JsonSerializerOptions() { WriteIndented = true, IncludeFields = true };
		serializerOptions.Converters.Add(new ColorConverter());

		bool configExists = File.Exists(Path.Join(Application.persistentDataPath, "/PerformanceModConfig.json"));
		if (configExists) LoadConfig();
		else SaveConfig();

		ModRecord record = new()
		{
			Id = MyPluginInfo.PLUGIN_GUID,
			Name = MyPluginInfo.PLUGIN_NAME,
			Version = MyPluginInfo.PLUGIN_VERSION,
			Scope = RequirementScope.ClientOptional,
			Strictness = VersionStrictness.None
		};
		ModRegistry.Register(record);

		LogInfo($"Done.");
	}

	public static void LogInfo(object data) => Log.LogInfo(data);
	public static void LogWarning(object data) => Log.LogWarning(data);
	public static void LogError(object data) => Log.LogError(data);
	public static void LogDebug(object data) { if (ModSettings.debugEnabled.Value == ModSettingsManager.ToggleEnum.on) Log.LogInfo(data); }

	public static void SaveConfig()
	{
		try
		{
			Log.LogInfo("Saving additional mod configuration.");
			File.WriteAllText(Path.Join(Application.persistentDataPath, "/PerformanceModConfig.json"), JsonSerializer.Serialize(customConfig, serializerOptions));
		}
		catch (Exception ex)
		{
			LogError(ex);
		}
	}
	private static void LoadConfig()
	{
		try
		{
			Log.LogInfo("Loading additional mod configuration.");
			customConfig = JsonSerializer.Deserialize<ConfigData>(File.ReadAllText(Path.Join(Application.persistentDataPath, "/PerformanceModConfig.json")), serializerOptions);
		}
		catch (Exception ex)
		{
			LogError(ex);
		}
	}

	private static void TryCopyOldPluginConfig()
	{
		if (File.Exists(Path.Combine(Paths.ConfigPath, "ArchitectsPerformanceMod.cfg")))
		{
			if (File.Exists(Path.Combine(Paths.ConfigPath, "ArchPerformanceMod.cfg")))
				File.Delete(Path.Combine(Paths.ConfigPath, "ArchPerformanceMod.cfg"));
			File.Copy(Path.Combine(Paths.ConfigPath, "ArchitectsPerformanceMod.cfg"), Path.Combine(Paths.ConfigPath, "ArchPerformanceMod.cfg"));
			File.Delete(Path.Combine(Paths.ConfigPath, "ArchitectsPerformanceMod.cfg"));
		}
	}
}

public class ConfigData
{
	// Diorama
	public bool dioramaFog = true;
	public bool dioramaTerrain = true;
	public bool dioramaGround = true;
	public bool dioramaFrame = true;
	public bool dioramaCaptions = true;
	public Color dioramaFogColor = new(0.255f, 0.255f, 0.255f, 1);
	public Color dioramaBackgroundColor = new(1f, 1f, 1f, 1f);
	public Color dioramaGroundColor = new(0.392f, 0.392f, 0.392f, 1f);

	// Designer
	public bool designerFog = true;
	public Color designerGroundColor = new(0.392f, 0.392f, 0.392f, 1f);
}

public class MainMenuPatch
{
	[HarmonyPrefix]
	[HarmonyPatch(typeof(Scene_GameInit), nameof(Scene_GameInit.Start))]
	private static void Preload()
	{
		Plugin.LogWarning("RUNNING");
		ModSettings.debugEnabled = Plugin.config.Bind("General", "Debug", ModSettingsManager.ToggleEnum.off, "Generates additional logging data for debugging purposes. Keep off otherwise.");
		ModSettings._confDebugMode = new(ArchEmperorLib.MyPluginInfo.PLUGIN_GUID, ModSettings.debugEnabled, ModSettingsManager.ConfigEnums.toggleEnums);
	}

	private static bool once = false;
	[HarmonyPostfix]
	[HarmonyPatch(typeof(Scene_MainMenu), nameof(Scene_MainMenu.Start))]
	public static void InitializeMain(ref Scene_MainMenu __instance)
	{
		if (once) return; once = true;

		Localization.RegisterTranslation();
		ModSettings.InitModConfig();

		ModManager.SetCredits(MyPluginInfo.PLUGIN_GUID, MakeCredits());
		ModManager.SetSettings(MyPluginInfo.PLUGIN_GUID, ModSettings.settingBlock);

		ModManager.OnModSettignsRefresh += guid => { if (guid == MyPluginInfo.PLUGIN_GUID) ModSettings.RefreshEntries(); };
		ModManager.OnModSettignsCancel += guid => { if (guid == MyPluginInfo.PLUGIN_GUID) ModSettings.RefreshEntries(); };
		ModManager.OnModSettignsApply += guid => { if (guid == MyPluginInfo.PLUGIN_GUID) ModSettings.OnSettingsApply(); };

		ModManager.SetModStatus(MyPluginInfo.PLUGIN_GUID, ModManager.ModStatusEnum.OK);
	}

	private static CreditBlock MakeCredits()
	{
		CreditBlock creditData = new();
		if (Plugin.assets)
			creditData.AddLogo(Plugin.assets.LoadAsset<Sprite>("PerformanceModLogo"));
		creditData.AddText(CreditBlock.FONT_SIZE.TITLE, "ARCHITECT'S PERFORMANCE MOD");
		creditData.AddSeparator();
		creditData.AddText(CreditBlock.FONT_SIZE.ROLE, "DEVELOPER");
		creditData.AddText(CreditBlock.FONT_SIZE.NORMAL, "Merilax");
		creditData.AddSeparator();
		creditData.AddText(CreditBlock.FONT_SIZE.ROLE, "SPECIAL THANKS");
		creditData.AddText(CreditBlock.FONT_SIZE.NORMAL, "Ara. - For being there in my worst times.");
		creditData.AddText(CreditBlock.FONT_SIZE.NORMAL, "CloudCluster - For taking care of the BreakArts Builders Discord.");
		creditData.AddText(CreditBlock.FONT_SIZE.NORMAL, "The Break Arts community - For making this possible.");
		creditData.AddSeparator();
		creditData.AddText(CreditBlock.FONT_SIZE.ROLE, "TRANSLATION CONTRIBUTORS");
		creditData.AddText(CreditBlock.FONT_SIZE.ROLE, "Japanese");
		creditData.AddText(CreditBlock.FONT_SIZE.NORMAL, "oresi1034");
		creditData.AddText(CreditBlock.FONT_SIZE.NORMAL, "Kai5378");
		return creditData;
	}
}