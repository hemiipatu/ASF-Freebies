using System;
using System.Composition;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Plugins.Interfaces;

namespace ASFFreebiesPlugin;

/// <summary>
///     Adds a "Freebies" entry to ASF-ui's side menu. ASF-ui has no plugin menu hook, so this copies ASF's own
///     www/index.html with one extra script tag into a folder served at "/" (plugin files are served before ASF-ui's).
///     ASF-SAM does the same, and ASF serves only one of the copies: when ASF-SAM is loaded, Freebies starts from its copy
///     and writes the result to both places, so both entries show whichever copy is served.
///     Everything is made again at each start, so updates of ASF or either plugin keep working.
/// </summary>
[Export(typeof(IPlugin))]
internal sealed class AsfUiMenu : IWebInterface {
	private const string Folder = "asf-ui";
	private const string Marker = "<!-- ASFFreebiesPlugin menu -->";
	private const string SamAssembly = "ASFSamPlugin";

	private static string? GeneratedDirectory;

	/// <summary>True when ASF-ui is served with the menu script (so /Freebies/ can open inside ASF-ui).</summary>
	internal static bool Integrated => GeneratedDirectory != null;

	[JsonInclude]
	public string Name => "FreebiesPlugin ASF-ui menu";

	[JsonInclude]
	public Version Version => typeof(AsfUiMenu).Assembly.GetName().Version ?? throw new InvalidOperationException(nameof(Version));

	/// <summary>Absolute path of the generated folder; a missing folder simply means no override.</summary>
	public string PhysicalPath => GeneratedDirectory ?? Path.Join(PluginDirectory, Folder);

	[JsonInclude]
	public string WebPath => "/";

	private static string PluginDirectory => Path.GetDirectoryName(typeof(AsfUiMenu).Assembly.Location) ?? "";

	public Task OnLoaded(CancellationToken cancellationToken = default) => Task.CompletedTask;

	/// <summary>Called when every plugin has loaded, so ASF-SAM's copy (if any) is already there.</summary>
	internal static void Generate() {
		try {
			string? sam = FindSamIndex();
			string? source = sam ?? FindAsfUiIndex();

			if (source == null) {
				ASF.ArchiLogger.LogGenericInfo($"{nameof(FreebiesPlugin)}: ASF-ui not found, no menu link added.");

				return;
			}

			byte[] page = Encoding.UTF8.GetBytes(AddScript(File.ReadAllText(source), typeof(AsfUiMenu).Assembly.GetName().Version?.ToString() ?? "0"));

			string[] candidates = [
				Path.Join(PluginDirectory, Folder),
				Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), nameof(ASFFreebiesPlugin), Folder)
			];

			GeneratedDirectory = candidates.FirstOrDefault(directory => TryWrite(directory, page));

			if (GeneratedDirectory == null) {
				ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: no writable folder for the ASF-ui menu link.");

				return;
			}

			if ((sam != null) && !TryWrite(Path.GetDirectoryName(sam) ?? "", page)) {
				ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't add its menu link to ASF-SAM's page ({sam}), so ASF-ui may show only SAM.");
			}

			ASF.ArchiLogger.LogGenericInfo($"{nameof(FreebiesPlugin)}: added a Freebies link to ASF-ui's menu{(sam != null ? ", next to SAM" : "")}.");
		} catch (Exception e) {
			ASF.ArchiLogger.LogGenericWarning($"{nameof(FreebiesPlugin)}: couldn't add the Freebies link to ASF-ui's menu: {e.Message}");
		}
	}

	internal static string AddScript(string html, string version) {
		if (html.Contains(Marker, StringComparison.Ordinal)) {
			return html;
		}

		string tag = $"{Marker}<script src=\"/Freebies/asf-ui-menu.js?v={version}\" defer></script>";
		int body = html.LastIndexOf("</body>", StringComparison.OrdinalIgnoreCase);

		return body >= 0 ? html.Substring(0, body) + tag + html.Substring(body) : html + tag;
	}

	private static bool TryWrite(string directory, byte[] page) {
		try {
			Directory.CreateDirectory(directory);
			string target = Path.Join(directory, "index.html");
			string temp = target + ".tmp";

			using (FileStream stream = new(temp, FileMode.Create, FileAccess.Write, FileShare.None)) {
				stream.Write(page, 0, page.Length);
			}

			File.Move(temp, target, true);

			return true;
		} catch (Exception e) when (Storage.IsFileError(e)) {
			return false;
		}
	}

	/// <summary>The page ASF-SAM made at this start, or null when ASF-SAM isn't loaded.</summary>
	private static string? FindSamIndex() {
		// Only a loaded plugin counts: an old copy may stay behind when ASF-SAM is removed
		Assembly? sam = AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(static assembly => assembly.GetName().Name == SamAssembly);

		if (sam == null) {
			return null;
		}

		// The same two places ASF-SAM writes to, the one it prefers first
		string[] candidates = [
			Path.Join(Path.GetDirectoryName(sam.Location) ?? "", Folder, "index.html"),
			Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), SamAssembly, Path.Join(Folder, "index.html"))
		];

		return candidates.FirstOrDefault(static path => File.Exists(path));
	}

	private static string? FindAsfUiIndex() {
		// Same lookup as ASF's Kestrel setup: working directory first, then the program folder
		string[] roots = [Directory.GetCurrentDirectory(), AppContext.BaseDirectory];

		return roots.Select(static root => Path.Join(root, "www", "index.html")).FirstOrDefault(static path => File.Exists(path));
	}
}
