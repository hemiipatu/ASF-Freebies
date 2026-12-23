using System;
using System.Collections.Generic;
using System.Linq;

namespace ASFFreebiesPlugin.Core;

internal static class OfferList {
	/// <summary>
	///     Brings the list up to date with what Steam's store just said, and returns the offers that are new.
	///     An offer whose app was answered for but that isn't among <paramref name="found" /> ended early.
	/// </summary>
	internal static List<Offer> Merge(List<Offer> known, List<Offer> found, HashSet<uint> answered, Func<uint, string> source, long now) {
		List<Offer> added = [];
		HashSet<string> current = [];

		foreach (Offer offer in found) {
			if (!current.Add(offer.Key)) {
				continue;
			}

			int index = known.FindIndex(entry => entry.Key == offer.Key);

			if (index >= 0) {
				offer.FoundAt = known[index].FoundAt;
				offer.Source = known[index].Source;
				known[index] = offer;

				continue;
			}

			offer.FoundAt = now;
			offer.Source = source(offer.AppID);
			known.Add(offer);
			added.Add(offer);
		}

		// Packages the store doesn't describe can't be looked up again
		foreach (Offer offer in known.Where(offer => answered.Contains(offer.AppID) && !current.Contains(offer.Key) && (offer.Kind != OfferKind.Unknown) && ((offer.Ends == 0) || (offer.Ends > now)))) {
			offer.Ends = now;
		}

		return added;
	}
}
