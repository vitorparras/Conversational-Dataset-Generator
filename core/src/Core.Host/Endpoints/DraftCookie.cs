using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Core.Host.Marking;

namespace Core.Host.Endpoints;

/// <summary>
/// The place of the last sending of the draft of an item, which the page writes in a cookie as it sends it: the name of its load and the number of the sending, never a mark. A page loaded
/// before that sending arrived waits for it, so as to show what it marked.
/// </summary>
internal static class DraftCookie
{
    private const string Prefix = "__Host-rascunho-";

    /// <summary>How long the page waits for the sending.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    /// <summary>Drawn when the server starts, as the sessions and the sendings awaited live only until it stops; reading the key of the installation for it would cost each page one reading.</summary>
    private static readonly byte[] Secret = RandomNumberGenerator.GetBytes(32);

    /// <summary>
    /// The name of the cookie of the person and the item, one for each, since two tabs may mark two items at once and two people may use the same browser; a digest under a secret of the
    /// server, so the browser shows neither who nor what item.
    /// </summary>
    internal static string NameOf(long reader, long item) => NameOf(Secret, reader, item);

    internal static string NameOf(byte[] secret, long reader, long item) =>
        Prefix + Convert.ToHexStringLower(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"{reader}/{item}"))))[..32];

    /// <summary>Whether what the browser says it sent last of the item arrived, waited for up to the limit; a browser that says nothing has nothing on its way.</summary>
    internal static async Task<bool> ArrivedAsync(HttpContext context, MarkingSources sources, ServedForm target, DraftOrders orders)
    {
        if (DraftOrder.PlaceOf(target.DraftCookie is { } name ? context.Request.Cookies[name] : null) is not { } place || sources.Opened is not { } opened || await orders.Arrivals.WaitAsync(place, Limit, context.RequestAborted))
        {
            return true;
        }

        // One that came behind a slow sending of the item is there only once its turn comes.
        return await opened.KeepingAsync(target.Reader, target.Item, async () =>
        {
            if (orders.Arrivals.Has(place))
            {
                return true;
            }

            orders.Await(place, (await DraftJoin.HeldAsync(sources, target, context.RequestAborted)).Recordings);
            return false;
        });
    }
}
