using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using ArchiSteamFarm.Core;
using ArchiSteamFarm.Plugins.Interfaces;
using ArchiSteamFarm.Storage;
using ArchiSteamFarm.Web.GitHub;
using ArchiSteamFarm.Web.GitHub.Data;

namespace ASFFreebiesPlugin;

/// <summary>
///     Lets ASF update the plugin from this repository's GitHub releases, automatically or with the "updateplugins" command.
/// </summary>
internal sealed partial class FreebiesPlugin {
	// ASF's own folder name for the previous files during an update (SharedInfo.UpdateDirectoryOld is internal)
	private const string UpdateBackupDirectory = "_old";

	public string RepositoryName => "hemiipatu/ASF-Freebies";

	/// <summary>
	///     Each release holds one zip per ASF line, named ASFFreebiesPlugin-&lt;plugin version&gt;-ASF-&lt;ASF version&gt;.zip by
	///     tools/package.sh, where the plugin version is that of the DLL inside (6.x for ASF 6, 7.x for ASF 7). The release's own
	///     number goes up on every release, while a line's version only goes up when that line changes. So the update is the
	///     highest plugin version among the zips built for the ASF version being run (or being updated to), since ASF's trimmed
	///     build only loads a plugin built for it. A line that didn't change has the installed version, so it isn't fetched again.
	/// </summary>
	async Task<Uri?> IPluginUpdates.GetTargetReleaseURL(Version asfVersion, string asfVariant, bool asfUpdate, EUpdateChannel updateChannel, bool forced, CancellationToken cancellationToken) {
		ArgumentNullException.ThrowIfNull(asfVersion);
		ArgumentException.ThrowIfNullOrEmpty(asfVariant);

		bool stable = updateChannel != EUpdateChannel.PreRelease;

		ImmutableList<ReleaseResponse>? releases = await GitHubService.GetReleases(RepositoryName, 20, cancellationToken).ConfigureAwait(false);

		if (releases == null) {
			ASF.ArchiLogger.LogGenericWarning($"{Name}: couldn't read the releases of {RepositoryName}");

			return null;
		}

		List<(string Name, Uri Url)> zips = [];

		foreach (ReleaseResponse release in releases) {
			if (stable && release.IsPreRelease) {
				continue;
			}

			foreach (ReleaseAsset asset in release.Assets) {
				zips.Add((asset.Name, asset.DownloadURL));
			}
		}

		(Uri Url, Version Version)? best = PickZip(zips, asfVersion);

		if (best == null) {
			// Nothing to install for this ASF version; during an ASF update this means the plugin won't load after it
			ASF.ArchiLogger.LogGenericWarning(
				asfUpdate
					? $"{Name}: no release is built for ASF {asfVersion} yet, so {Name} {Version} stays installed and won't load until a matching release is out"
					: $"{Name}: no release is built for ASF {asfVersion}, keeping {Version}"
			);

			return null;
		}

		if (!forced && (Version >= best.Value.Version)) {
			ASF.ArchiLogger.LogGenericInfo($"{Name}: {Version} is up to date for ASF {asfVersion}");

			return null;
		}

		ASF.ArchiLogger.LogGenericInfo($"{Name}: updating from {Version} to {best.Value.Version} (built for ASF {asfVersion})");

		return best.Value.Url;
	}

	/// <summary>
	///     ASF moves everything in the plugin folder to "_old" before copying the new files in, and deletes "_old" at the next
	///     start. Rules and history live in the plugin folder, so copy them back before ASF restarts.
	/// </summary>
	public Task OnPluginUpdateFinished(CancellationToken cancellationToken = default) {
		string oldData = Path.Join(PluginDirectory, UpdateBackupDirectory, Storage.FolderName);

		if (!Directory.Exists(oldData)) {
			return Task.CompletedTask;
		}

		string data = Path.Join(PluginDirectory, Storage.FolderName);

		try {
			Directory.CreateDirectory(data);

			foreach (string file in Directory.GetFiles(oldData, "*")) {
				string target = Path.Join(data, Path.GetFileName(file));

				// A file already there was written after the move, so it's the newer one
				if (!File.Exists(target)) {
					File.Copy(file, target);
				}
			}
		} catch (Exception e) when (Storage.IsFileError(e)) {
			ASF.ArchiLogger.LogGenericWarning($"{Name}: couldn't restore rules and history from {oldData}: {e.Message}");
		}

		return Task.CompletedTask;
	}

	/// <summary>The zip with the highest plugin version among those built for <paramref name="asfVersion" />, or null if there's none.</summary>
	internal static (Uri Url, Version Version)? PickZip(IEnumerable<(string Name, Uri Url)> zips, Version asfVersion) {
		ArgumentNullException.ThrowIfNull(zips);
		ArgumentNullException.ThrowIfNull(asfVersion);

		(Uri Url, Version Version)? best = null;

		foreach ((string name, Uri url) in zips) {
			if (TryParseZipName(name, asfVersion, out Version? version) && ((best == null) || (version > best.Value.Version))) {
				best = (url, version);
			}
		}

		return best;
	}

	// ASFFreebiesPlugin-<plugin version>-ASF-<ASF version>.zip. Zips for other ASF versions, checksums and anything else don't match.
	private static bool TryParseZipName(string name, Version asfVersion, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Version? version) {
		version = null;

		string prefix = $"{nameof(ASFFreebiesPlugin)}-";
		string suffix = $"-ASF-{asfVersion}.zip";

		if (string.IsNullOrEmpty(name) || (name.Length <= prefix.Length + suffix.Length) || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) || !name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) {
			return false;
		}

		// The string overload: ASF's trimmed build drops the span one
		return Version.TryParse(name.Substring(prefix.Length, name.Length - prefix.Length - suffix.Length), out version);
	}
}
