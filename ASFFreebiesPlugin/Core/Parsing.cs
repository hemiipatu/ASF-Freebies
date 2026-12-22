using System;
using System.Collections.Generic;
using System.Globalization;

namespace ASFFreebiesPlugin.Core;

/// <summary>Small readers for text from the store, the community list and the user.</summary>
internal static class Parsing {
	private const string SearchMarker = "data-ds-appid=\"";

	/// <summary>App IDs in the store's search results. Bundles list several IDs with commas; those are left out.</summary>
	internal static List<uint> SearchAppIDs(string html) {
		List<uint> result = [];
		int position = 0;

		while ((position = html.IndexOf(SearchMarker, position, StringComparison.Ordinal)) >= 0) {
			position += SearchMarker.Length;
			int end = html.IndexOf('"', position);

			if (end < 0) {
				break;
			}

			if (TryID(html.Substring(position, end - position), out uint appID) && !result.Contains(appID)) {
				result.Add(appID);
			}

			position = end;
		}

		return result;
	}

	/// <summary>
	///     New entries of the ASFinfo list (one "a/123" or "s/123" per line, newest last). The first read, or one after a
	///     long break, only takes the last <paramref name="most" /> lines. Lines it doesn't know are passed over.
	/// </summary>
	internal static (List<uint> Apps, List<uint> Subs, int Lines) CommunityList(string text, int seen, int most) {
		List<string> lines = [];

		foreach (string raw in text.Split('\n')) {
			string line = raw.Trim();

			if (line.Length > 0) {
				lines.Add(line);
			}
		}

		// A shorter list than last time was rewritten, so its end is read again
		int start = Math.Max((seen > 0) && (seen <= lines.Count) ? seen : 0, lines.Count - most);
		List<uint> apps = [];
		List<uint> subs = [];

		for (int i = Math.Max(0, start); i < lines.Count; i++) {
			if (TryLicence(lines[i], out bool isSub, out uint id)) {
				(isSub ? subs : apps).Add(id);
			}
		}

		return (apps, subs, lines.Count);
	}

	/// <summary>Reads 123, app/123, a/123, sub/123, s/123 or a store link.</summary>
	internal static bool TryLicence(string text, out bool isSub, out uint id) {
		isSub = false;
		text = text.Trim();

		int host = text.IndexOf("store.steampowered.com/", StringComparison.OrdinalIgnoreCase);

		if (host >= 0) {
			text = text.Substring(host + "store.steampowered.com/".Length);
		} else if (text.Contains("://", StringComparison.Ordinal)) {
			id = 0;

			return false;
		}

		string[] parts = text.Split('/');

		if (parts.Length == 1) {
			return TryID(parts[0], out id);
		}

		string kind = parts[0].ToUpperInvariant();
		isSub = kind is "S" or "SUB";

		if (!isSub && kind is not ("A" or "APP")) {
			id = 0;

			return false;
		}

		string number = parts[1];
		int query = number.IndexOf('?', StringComparison.Ordinal);

		return TryID(query >= 0 ? number.Substring(0, query) : number, out id);
	}

	/// <summary>
	///     Adds up prices written like <paramref name="sample" /> (£4.99, 4,99€), such as "£404.61". Prices in another
	///     currency are left out, as they can't be added.
	/// </summary>
	internal static string Total(IEnumerable<(string Price, long Minor)> prices, string sample) {
		(string before, string after) = Affixes(sample);

		if ((before.Length == 0) && (after.Length == 0)) {
			return "";
		}

		long sum = 0;

		foreach ((string price, long minor) in prices) {
			if (Affixes(price) == (before, after)) {
				sum += minor;
			}
		}

		char mark = sample.LastIndexOf(',') > sample.LastIndexOf('.') ? ',' : '.';

		return before + (sum / 100).ToString(CultureInfo.InvariantCulture) + mark + (sum % 100).ToString("00", CultureInfo.InvariantCulture) + after;
	}

	private static (string Before, string After) Affixes(string price) {
		int first = -1;
		int last = -1;

		for (int i = 0; i < price.Length; i++) {
			if (char.IsAsciiDigit(price[i])) {
				first = first < 0 ? i : first;
				last = i;
			}
		}

		return first < 0 ? ("", "") : (price.Substring(0, first), price.Substring(last + 1));
	}

	private static bool TryID(string text, out uint id) => uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && (id != 0);
}
