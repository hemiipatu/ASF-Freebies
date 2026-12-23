using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Composition;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Plugins.Interfaces;
using ArchiSteamFarm.Steam;
using SteamKit2;

namespace ASFFreebiesPlugin;

/// <summary>Finds free-to-keep games and DLC on Steam and claims them for ASF's bots.</summary>
[Export(typeof(IPlugin))]
internal sealed partial class FreebiesPlugin : IASF, IBotCommand2, IBotSteamClient, IGitHubPluginUpdates, ISteamPICSChanges, IWebInterface {
	[JsonInclude]
	public string Name => nameof(FreebiesPlugin);

	/// <summary>Static web page shipped next to the DLL in the "www" folder.</summary>
	public string PhysicalPath => "www";

	/// <summary>The page is served at http://&lt;asf&gt;:1242/Freebies/</summary>
	[JsonInclude]
	public string WebPath => "/Freebies";

	[JsonInclude]
	public Version Version => typeof(FreebiesPlugin).Assembly.GetName().Version ?? throw new InvalidOperationException(nameof(Version));

	private static readonly ConcurrentDictionary<string, SteamService> Services = new(StringComparer.OrdinalIgnoreCase);

	private static string PluginDirectory => Path.GetDirectoryName(typeof(FreebiesPlugin).Assembly.Location) ?? "";

	public Task OnLoaded() {
		ASF.ArchiLogger.LogGenericInfo($"{Name} {Version} loaded. Send \"freehelp\" for its commands. Web page: {WebPath}");

		return Task.CompletedTask;
	}

	/// <summary>Runs once every plugin has loaded and before ASF starts its web server or any bot.</summary>
	public Task OnASFInit(IReadOnlyDictionary<string, JsonElement>? additionalConfigProperties = null) {
		AsfUiMenu.Generate();
		Engine.Start(PluginDirectory);

		return Task.CompletedTask;
	}

	internal static SteamService? ServiceOf(Bot bot) => Services.TryGetValue(bot.BotName, out SteamService? service) ? service : null;

	/// <summary>Gives each bot's connection to Steam the handler that reads library collections.</summary>
	public Task<IReadOnlyCollection<ClientMsgHandler>?> OnBotSteamHandlersInit(Bot bot) {
		ArgumentNullException.ThrowIfNull(bot);

		SteamService service = new();
		Services[bot.BotName] = service;

		return Task.FromResult<IReadOnlyCollection<ClientMsgHandler>?>([service]);
	}

	public Task OnBotSteamCallbacksInit(Bot bot, CallbackManager callbackManager) => Task.CompletedTask;

	public Task<uint> GetPreferredChangeNumberToStartFrom() => Task.FromResult(Engine.ChangeNumber);

	public Task OnPICSChanges(uint currentChangeNumber, IReadOnlyDictionary<uint, SteamApps.PICSChangesCallback.PICSChangeData> appChanges, IReadOnlyDictionary<uint, SteamApps.PICSChangesCallback.PICSChangeData> packageChanges) {
		ArgumentNullException.ThrowIfNull(packageChanges);

		Engine.OnFeed(currentChangeNumber, packageChanges.Keys);

		return Task.CompletedTask;
	}

	/// <summary>The feed can't go back that far any more: carry on from here. The store search still finds running offers.</summary>
	public Task OnPICSChangesRestart(uint currentChangeNumber) {
		Engine.OnFeed(currentChangeNumber, []);

		return Task.CompletedTask;
	}
}
