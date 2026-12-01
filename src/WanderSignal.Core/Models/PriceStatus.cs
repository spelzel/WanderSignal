namespace WanderSignal.Core.Models;

/// <summary>
/// How much a stored price can be trusted. A stored price is NEVER "current":
/// even a LiveVerified price was only live at its ObservedAtUtc moment.
/// Re-confirm with a live search or the booking link before alerting or recommending action.
/// </summary>
public enum PriceStatus
{
    /// <summary>From a calendar, cheapest-dates or explore result. A lead, not a quote.</summary>
    Indicative = 0,

    /// <summary>From a live itinerary search, at the moment it was observed.</summary>
    LiveVerified = 1,

    /// <summary>Sandbox or test data that must never be shown as a real price (e.g., LiteAPI sandbox).</summary>
    TestOnly = 2,
}
