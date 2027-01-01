using System.Text;
using System.Text.RegularExpressions;
using Core.Export.Tests.Writing;
using Core.Export.Writing;
using Core.Ingestion.Pseudonymizing;
using Core.Tests.Support.Harness;
using CsCheck;

namespace Core.Tests.Properties.Pseudonymizing;

/// <summary>
/// The scope of the marker (docs/requisitos/006-pseudonimizacao-preserva-contexto.md): within a conversation a referent has one marker and no other referent has it, and the same person in
/// another conversation, of the same domain or of the other, has a marker that says nothing of the first, in the text and in the files that leave.
/// </summary>
public sealed partial class MarkerScopeTests
{
    /// <summary>Six standard deviations of the correlation of two independent samples, which the real draw passes once in some hundreds of millions of cases.</summary>
    private const double Limit = 6.0;

    private const int People = 400;

    private static readonly Gen<int> Met = Gen.Int[1, 4];

    /// <summary>Two conversations of one domain and one of the other, with the same people in the three.</summary>
    private static readonly Gen<DrawnConversation[]> ThreeConversations = DrawnConversation.Names.SelectMany(names => DrawnConversation.Of(names).Array[3]);

    [Fact]
    [Trait("Kind", "Property")]
    public void ReferentHasOneMarkerInTheWholeConversationAndSharesItWithNoOther() =>
        PropertyRunner.FromProcess().Check(Gen.Select(DrawnConversation.Names.SelectMany(DrawnConversation.Of), Met), generated =>
        {
            var (conversation, met) = generated;

            var swapped = new Installation(met).Pseudonymize(conversation);

            var markers = swapped.SelectMany(message => message.Entries).Select(entry => (Referent: (entry.Marker.Kind, entry.Original), Marker: entry.Marker.Text)).Distinct().ToList();
            var ofMention = markers.ToDictionary(pair => pair.Referent, pair => pair.Marker);
            Assert.Equal(markers.Count, markers.Select(pair => pair.Marker).Distinct(StringComparer.Ordinal).Count());
            Assert.Equal(
                conversation.Messages.Select(message => message.Written(mention => ofMention[(DrawnMessage.KindOf(mention), mention.Name)])),
                swapped.Select(message => message.Text));
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void NoMarkerIsInTwoConversationsOfAnyDomain() =>
        PropertyRunner.FromProcess().Check(Gen.Select(ThreeConversations, Met), generated =>
        {
            var (conversations, met) = generated;
            var installation = new Installation(met);

            var markers = conversations.Select(conversation => Installation.MarkersOf(installation.Pseudonymize(conversation))).ToList();

            string[] inUse = [.. installation.Lost, .. markers.SelectMany(ofOne => ofOne)];
            Assert.Equal(met * conversations.Length, installation.Lost.Count);
            Assert.Equal(inUse.Length, inUse.Distinct(StringComparer.Ordinal).Count());
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void NumbersOfTheSamePeopleInTwoDomainsAreUnrelated() =>
        PropertyRunner.FromProcess().Check(Gen.String[Gen.Char['a', 'z'], 4, 12].Array[People], words =>
        {
            string[] names = [.. words.Select(word => $"ZQX{word}").Distinct(StringComparer.Ordinal)];
            var conversation = new DrawnConversation([.. names.Select(name => new DrawnMessage(name, []))]);

            // Each domain starts with no marker in use, so that a number calculated from the name would come out the same in both.
            var (here, there) = (NumbersOf(new Installation(met: 0).Pseudonymize(conversation)), NumbersOf(new Installation(met: 0).Pseudonymize(conversation)));

            Assert.InRange(Independence(here, there), -Limit, Limit);
        });

    [Fact]
    [Trait("Kind", "Property")]
    public void FilesOfTwoDomainsShareNoMarkerAndHoldNoName() =>
        PropertyRunner.FromProcess().Check(Gen.Select(ThreeConversations, Met), generated =>
        {
            var (conversations, met) = generated;
            var installation = new Installation(met);
            var swapped = conversations.Select(installation.Pseudonymize).ToList();

            var (ofOne, ofOther) = (Exported("zqx-dominio-a", swapped[..2]), Exported("zqx-dominio-b", swapped[2..]));

            var (inOne, inOther) = (MarkersIn(ofOne), MarkersIn(ofOther));
            Assert.Equal(Installation.MarkersOf(swapped[..2].SelectMany(messages => messages)), inOne);
            Assert.Equal(Installation.MarkersOf(swapped[2]), inOther);
            Assert.Empty(inOne.Intersect(inOther));
            Assert.DoesNotContain(conversations[0].Messages[0].Mentions, mention => (ofOne + ofOther).Contains(mention.Name, StringComparison.Ordinal));
        });

    /// <summary>Every file of the set of a domain, the manifest included, one after the other.</summary>
    private static string Exported(string domain, IEnumerable<IReadOnlyList<Pseudonymized>> conversations)
    {
        DatasetItem[] items = [.. conversations.SelectMany((messages, conversation) => messages.Select((message, position) => new DatasetItem
        {
            Code = $"{domain}-{conversation}-{position}",
            Conversation = conversation,
            Position = position,
            AuthorMarker = message.Entries.First(entry => entry.IsAuthor).Marker.Text,
            Form = "conversation",
            Text = message.Text,
            SanitizationVersion = "7",
        }))];
        var content = DatasetCase.Content with
        {
            Domain = domain,
            Selection = DatasetCase.Content.Selection with { Items = [.. items.Select(item => item.Code)], Undecidable = [], LeftOut = [] },
            Items = items,
            Readings = [],
            Resolutions = [],
            Campaign = DatasetCase.Content.Campaign with { Drawn = [.. items.Select(item => new DatasetDrawnItem(item.Code, [], IsRepeated: false))] },
        };
        return string.Concat(DatasetWriter.Of(content).Append(DatasetCase.ManifestOf(content)).Select(file => Encoding.UTF8.GetString(file.Content.Span)));
    }

    private static HashSet<string> MarkersIn(string files) => MarkerWritten().Matches(files).Select(match => match.Value).ToHashSet(StringComparer.Ordinal);

    private static double[] NumbersOf(IEnumerable<Pseudonymized> messages) => [.. messages.Select(message => (double)message.Entries.Single().Marker.Number)];

    /// <summary>The correlation of the two samples times the square root of their count less one: close to a standard normal when they are independent.</summary>
    private static double Independence(double[] here, double[] there)
    {
        var (meanHere, meanThere) = (here.Average(), there.Average());
        var covariance = here.Zip(there, (x, y) => (x - meanHere) * (y - meanThere)).Sum();
        var spread = Math.Sqrt(here.Sum(x => (x - meanHere) * (x - meanHere)) * there.Sum(y => (y - meanThere) * (y - meanThere)));
        return covariance / spread * Math.Sqrt(here.Length - 1);
    }

    [GeneratedRegex("(PESSOA|LUGAR|ORGANIZACAO)_[0-9]{8}")]
    private static partial Regex MarkerWritten();
}
